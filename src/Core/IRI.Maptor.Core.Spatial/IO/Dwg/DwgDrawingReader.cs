using System.Text;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.IO.Cad;

namespace IRI.Maptor.Core.Spatial.IO.Dwg;

/// <summary>
/// Puts a DWG file together into a <see cref="CadDrawing"/>: reads the layers, the block records
/// and the entities through the object map, then follows the block records, which list their
/// entities in drawing order. Model space and the active paper space become the drawing's own
/// entities (the ENTITIES section of a DXF file); every other block record becomes a block.
/// </summary>
internal sealed class DwgDrawingReader
{
    private const string ModelSpace = "*Model_Space";
    private const string PaperSpace = "*Paper_Space";

    private readonly DwgObjectReader _reader;
    private readonly List<(ulong Handle, long Offset)> _map;
    private readonly Dictionary<int, string> _classNames;

    private sealed class BlockRecord
    {
        public string Name = string.Empty;
        public double BaseX, BaseY;
        public List<ulong> EntityHandles = new();
    }

    public DwgDrawingReader(byte[] file)
    {
        var container = Dwg2004Container.Open(file);

        var objects = container.ReadSection(Dwg2004Container.ObjectsSection)
            ?? throw new InvalidDataException("The DWG file has no objects section.");

        var handles = container.ReadSection(Dwg2004Container.HandlesSection)
            ?? throw new InvalidDataException("The DWG file has no object map.");

        _map = DwgObjectMap.Read(handles);
        _reader = new DwgObjectReader(objects, container.Version, DwgCodePage.GetEncoding(container.CodePage));
        _classNames = DwgClasses.ReadNames(container);
    }

    /// <summary>
    /// The coordinate system texts (ESRI WKT, starting with PROJCS or GEOGCS) kept in the
    /// drawing's XRECORD objects, which is where GIS programs put them.
    /// </summary>
    public IEnumerable<string> FindCoordinateSystemTexts()
    {
        foreach (var (_, offset) in _map)
        {
            string? text = null;

            try
            {
                int type = _reader.PeekType(offset);

                if (type == DwgObjectType.XRecord)
                {
                    var o = _reader.Open(offset);
                    int length = o.Data.ReadBitLong();

                    if (length <= 0 || length > 1 << 24)
                        continue;

                    text = FindWkt(o.Data.ReadBytes(length));
                }
                else if (type >= DwgObjectType.FirstClassType && _reader.Version >= DwgVersion.R2007)
                {
                    // a class-defined object (GEODATA keeps a coordinate system this way): its texts
                    // are all in its string stream, so no knowledge of the class is needed
                    text = _reader.Open(offset).ReadRemainingTexts().FirstOrDefault(IsWkt);
                }
                else if (_classNames.TryGetValue(type, out var className) && className == "GEODATA")
                {
                    text = FindWktAtAnyBit(_reader.Open(offset));
                }
            }
            catch (Exception)
            {
                // a damaged object is left out
            }

            if (text != null)
                yield return text;
        }
    }

    public CadDrawing Read(int srid)
    {
        var drawing = new CadDrawing();
        var decoder = new DwgEntityDecoder(_reader.Version, srid);

        var layerNames = new Dictionary<ulong, string>();
        var blockRecords = new Dictionary<ulong, BlockRecord>();
        var blockOrder = new List<BlockRecord>();
        var blockNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var entities = new Dictionary<ulong, DwgEntity>();
        var vertices = new Dictionary<ulong, Point>();

        foreach (var (handle, offset) in _map)
        {
            try
            {
                int type = _reader.PeekType(offset);

                if (type == DwgObjectType.Layer)
                {
                    ReadLayer(_reader.Open(offset), handle, layerNames, drawing.LayerColors);
                }
                else if (type == DwgObjectType.BlockHeader)
                {
                    var record = ReadBlockRecord(_reader.Open(offset));

                    // anonymous blocks are all stored under the bare name ("*D", "*U", ...); the
                    // number that tells them apart is given on reading, as AutoCAD does
                    if (!blockNames.Add(record.Name) && !IsSpace(record.Name, ModelSpace))
                    {
                        int number = 1;

                        while (!blockNames.Add(record.Name + number))
                            number++;

                        record.Name += number;
                    }

                    blockRecords[handle] = record;
                    blockOrder.Add(record);
                }
                else if (type == DwgObjectType.Vertex2D || type == DwgObjectType.Vertex3D)
                {
                    vertices[handle] = DwgEntityDecoder.DecodeVertex(_reader.Open(offset));
                }
                else if (DwgObjectType.IsEntity(type))
                {
                    var entity = decoder.Decode(_reader.Open(offset));

                    if (entity != null)
                        entities[handle] = entity;
                }
                else if (_classNames.TryGetValue(type, out var className) && className == "WIPEOUT")
                {
                    entities[handle] = decoder.DecodeWipeout(_reader.OpenEntity(offset));
                }
            }
            catch (Exception)
            {
                // a damaged or unreadable object is left out; the rest of the drawing is still read
            }
        }

        // layer names, polyline vertices and block names are known only now
        foreach (var entity in entities.Values)
            Complete(entity, layerNames, blockRecords, vertices, srid);

        // model space first, as a DXF file lists it
        foreach (var record in blockOrder.OrderBy(r => IsSpace(r.Name, ModelSpace) ? 0 : 1))
        {
            if (IsSpace(record.Name, ModelSpace) || IsSpace(record.Name, PaperSpace))
            {
                foreach (var handle in record.EntityHandles)
                {
                    if (!entities.TryGetValue(handle, out var entity))
                        continue;

                    drawing.Entities.Add(entity.Entity);

                    // the attributes of a block reference follow it
                    if (entity.Entity.Type == "INSERT" && entity.OwnedHandles != null)
                    {
                        foreach (var attributeHandle in entity.OwnedHandles)
                        {
                            if (entities.TryGetValue(attributeHandle, out var attribute))
                                drawing.Entities.Add(attribute.Entity);
                        }
                    }
                }
            }
            else if (record.Name.Length > 0 && !drawing.Blocks.ContainsKey(record.Name))
            {
                drawing.Blocks.Add(record.Name, CreateBlock(record, entities));
            }
        }

        return drawing;
    }

    /// <summary>
    /// Up to 2004 a text sits among the object's other values and can start at any bit, so the
    /// data is searched once for each of the eight bit positions a byte can start at.
    /// </summary>
    private static string? FindWktAtAnyBit(DwgObject o)
    {
        long start = o.Data.Position;

        for (int shift = 0; shift < 8; shift++)
        {
            long count = (o.DataEnd - start - shift) / 8;

            if (count <= 0 || count > 1 << 24)
                return null;

            var text = FindWkt(o.Data.At(start + shift).ReadBytes((int)count));

            if (text != null)
                return text;
        }

        return null;
    }

    private static bool IsWkt(string text) =>
        text.StartsWith("PROJCS[", StringComparison.OrdinalIgnoreCase) || text.StartsWith("GEOGCS[", StringComparison.OrdinalIgnoreCase);

    private static bool IsSpace(string blockName, string spaceName) =>
        blockName.Equals(spaceName, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// A block keeps its plain geometry and its nested block references, like the DXF reader's blocks.
    /// </summary>
    private static CadBlock CreateBlock(BlockRecord record, Dictionary<ulong, DwgEntity> entities)
    {
        var block = new CadBlock { Name = record.Name, BaseX = record.BaseX, BaseY = record.BaseY };

        foreach (var handle in record.EntityHandles)
        {
            if (!entities.TryGetValue(handle, out var entity))
                continue;

            if (entity.Entity.Type == "INSERT")
            {
                if (entity.Entity.Insert != null)
                    block.NestedInserts.Add(entity.Entity.Insert);
            }
            else if (CadEntityTypes.IsDrawable(entity.Entity.Type) && entity.Entity.Geometry != null)
            {
                block.LocalGeometries.Add(entity.Entity.Geometry);
            }
        }

        return block;
    }

    private static void Complete(DwgEntity entity, Dictionary<ulong, string> layerNames,
        Dictionary<ulong, BlockRecord> blockRecords, Dictionary<ulong, Point> vertices, int srid)
    {
        var target = entity.Entity;

        if (layerNames.TryGetValue(entity.LayerHandle, out var layerName))
            target.Layer = layerName;

        if (entity.IsPolyline)
        {
            var points = new List<Point>();

            foreach (var handle in entity.OwnedHandles ?? new List<ulong>())
            {
                if (vertices.TryGetValue(handle, out var point))
                    points.Add(point);
            }

            target.Geometry = CadGeometryFactory.Polyline(points, entity.IsClosed, entity.IsMirrored, srid);
        }
        else if (target.Type == "INSERT")
        {
            // a reference to a block the file does not hold is left out, like an INSERT with no block name
            if (target.Insert != null && blockRecords.TryGetValue(entity.BlockHandle, out var record) && record.Name.Length > 0)
                target.Insert.BlockName = record.Name;
            else
                target.Insert = null;
        }
        else if (target.Type == "DIMENSION")
        {
            target.BlockName = blockRecords.TryGetValue(entity.BlockHandle, out var record) ? record.Name : null;
        }
    }

    private static void ReadLayer(DwgObject o, ulong handle, Dictionary<ulong, string> names, Dictionary<string, string> colors)
    {
        var d = o.Data;

        var name = o.ReadText();

        SkipXrefFlags(d, o.Version);
        d.ReadBitShort();   // frozen, on, locked, plotting, lineweight

        // the layer color: an index (0 from 2004 on), then a 32-bit color value
        int index = d.ReadBitShort();
        int value = d.ReadBitLong();

        int? aci = index, trueColor = null;

        if (((value >> 24) & 0xFF) is 0xC2 or 0xC3)
            (aci, trueColor) = DwgObjectReader.DecodeColor(value);

        names[handle] = name;

        var color = CadColor.OfLayer(aci, trueColor);

        if (color != null && name.Length > 0)
            colors[name] = color;
    }

    /// <summary>
    /// What every table record holds after its name: up to 2004 a flag bit, the xref index and a
    /// "depends on an xref" bit; from 2007 the xref index alone, which carries that bit too.
    /// </summary>
    private static void SkipXrefFlags(DwgBitReader d, DwgVersion version)
    {
        if (version >= DwgVersion.R2007)
        {
            d.ReadBitShort();
            return;
        }

        d.ReadBit();
        d.ReadBitShort();
        d.ReadBit();
    }

    private static BlockRecord ReadBlockRecord(DwgObject o)
    {
        var d = o.Data;
        var record = new BlockRecord { Name = o.ReadText() };

        SkipXrefFlags(d, o.Version);
        d.ReadBit();        // anonymous
        d.ReadBit();        // has attribute definitions
        d.ReadBit();        // is an xref
        d.ReadBit();        // is an overlaid xref
        d.ReadBit();        // loaded

        int entityCount = d.ReadBitLong();

        if (entityCount < 0 || entityCount > 50_000_000)
            throw new InvalidDataException("A DWG block holds an impossible count.");

        record.BaseX = d.ReadBitDouble();
        record.BaseY = d.ReadBitDouble();

        // the entities are the block's own handles, after a null handle and the BLOCK entity
        o.ReadHandleReference();
        o.ReadHandleReference();

        for (int i = 0; i < entityCount; i++)
            record.EntityHandles.Add(o.ReadHandleReference());

        return record;
    }

    /// <summary>
    /// Finds a WKT coordinate system in the raw data of an XRECORD: text is ANSI up to 2004 and
    /// UTF-16 from 2007, at either byte alignment.
    /// </summary>
    private static string? FindWkt(byte[] data)
    {
        var candidates = new List<string> { Encoding.ASCII.GetString(data), Encoding.Unicode.GetString(data) };

        if (data.Length > 1)
            candidates.Add(Encoding.Unicode.GetString(data, 1, data.Length - 1));

        foreach (var text in candidates)
        {
            foreach (var keyword in new[] { "PROJCS[", "GEOGCS[" })
            {
                int start = text.IndexOf(keyword, StringComparison.OrdinalIgnoreCase);

                if (start < 0)
                    continue;

                // the WKT ends where its first bracket closes
                int depth = 0;

                for (int i = start; i < text.Length; i++)
                {
                    if (text[i] == '[')
                    {
                        depth++;
                    }
                    else if (text[i] == ']' && --depth == 0)
                    {
                        return text.Substring(start, i - start + 1);
                    }
                }
            }
        }

        return null;
    }
}

/// <summary>
/// The text encoding of DWG 2004 files, from the code page number in the file header.
/// </summary>
internal static class DwgCodePage
{
    /// <summary>
    /// Falls back to Latin-1 when the code page is unknown or the platform does not offer it
    /// (code pages beyond the built-in ones need the application to register an encoding provider).
    /// </summary>
    public static Encoding GetEncoding(int dwgCodePage)
    {
        int windowsCodePage = dwgCodePage switch
        {
            28 => 1250,
            29 => 1251,
            30 => 1252,
            31 => 1253,
            32 => 1254,
            33 => 1255,
            34 => 1256,
            35 => 1257,
            36 => 874,
            37 => 932,
            38 => 936,
            39 => 949,
            40 => 950,
            43 => 1258,
            _ => 28591,
        };

        try
        {
            return Encoding.GetEncoding(windowsCodePage);
        }
        catch (Exception)
        {
            return Encoding.GetEncoding(28591);
        }
    }
}

/// <summary>
/// The class list (section AcDb:Classes): the names of the object types numbered 500 and up.
/// </summary>
internal static class DwgClasses
{
    private static readonly byte[] StartSentinel =
    {
        0x8D, 0xA1, 0xC4, 0xB8, 0xC4, 0xA9, 0xF8, 0xC5, 0xC0, 0xDC, 0xF4, 0x5F, 0xE7, 0xCF, 0xB6, 0x8A,
    };

    /// <summary>
    /// Object type number → DXF name (WIPEOUT, IMAGE, ...). Empty when the section cannot be read:
    /// class-defined entities are then left out, the rest of the drawing is unaffected.
    /// </summary>
    public static Dictionary<int, string> ReadNames(Dwg2004Container container)
    {
        var result = new Dictionary<int, string>();

        try
        {
            var section = container.ReadSection(Dwg2004Container.ClassesSection);

            if (section == null || section.Length < 24)
                return result;

            for (int i = 0; i < StartSentinel.Length; i++)
            {
                if (section[i] != StartSentinel[i])
                    return result;
            }

            int size = BitConverter.ToInt32(section, 16);
            int dataStart = 20;

            // four more bytes, possibly the high half of a 64-bit size
            if ((container.Version >= DwgVersion.R2010 && container.MaintenanceVersion > 3) || container.Version >= DwgVersion.R2018)
                dataStart += 4;

            var d = new DwgBitReader(section, dataStart * 8L);
            long end = (dataStart + (long)size) * 8;

            var encoding = DwgCodePage.GetEncoding(container.CodePage);
            DwgBitReader? strings = null;

            // 2007 and later: the size of the data in bits, and the names in a string stream at its end
            if (container.Version >= DwgVersion.R2007)
            {
                long start = d.Position;
                long flagPosition = start + (uint)d.ReadRawLong() - 1;

                strings = DwgStringStream.Find(section, flagPosition, out _);

                if (strings == null)
                    return result;

                end = strings.Position;
            }

            d.ReadBitShort();   // highest class number
            d.ReadByte();
            d.ReadByte();
            d.ReadBit();

            while (d.Position < end - 16)
            {
                int number = d.ReadBitShort();

                d.ReadBitShort();                                                           // proxy flags
                if (strings == null) d.ReadText(encoding); else strings.ReadTextUnicode();  // application name
                if (strings == null) d.ReadText(encoding); else strings.ReadTextUnicode();  // C++ class name
                var dxfName = strings == null ? d.ReadText(encoding) : strings.ReadTextUnicode();
                d.ReadBit();                        // was a zombie
                d.ReadBitShort();                   // item class id
                d.ReadBitLong();                    // number of objects
                d.ReadBitShort();                   // DWG version
                d.ReadBitShort();                   // maintenance version
                d.ReadBitLong();
                d.ReadBitLong();

                if (number < DwgObjectType.FirstClassType || dxfName.Length == 0)
                    break;

                result[number] = dxfName.ToUpperInvariant();
            }
        }
        catch (Exception)
        {
            // an unreadable class list only costs the class-defined entities
        }

        return result;
    }
}

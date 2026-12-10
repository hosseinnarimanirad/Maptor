using System.Text;

namespace IRI.Maptor.Core.Spatial.IO.Dwg;

/// <summary>
/// The object type numbers the reader uses (the fixed ones; class-defined types start at 500).
/// </summary>
internal static class DwgObjectType
{
    public const int Text = 0x01, Attrib = 0x02, Insert = 0x07, MInsert = 0x08;
    public const int Vertex2D = 0x0A, Vertex3D = 0x0B, Polyline2D = 0x0F, Polyline3D = 0x10;
    public const int Arc = 0x11, Circle = 0x12, Line = 0x13;
    public const int DimensionFirst = 0x14, DimensionLast = 0x1A;
    public const int Point = 0x1B, Face3D = 0x1C, Solid = 0x1F, Trace = 0x20;
    public const int Ellipse = 0x23, Spline = 0x24, MText = 0x2C, Leader = 0x2D;
    public const int BlockHeader = 0x31, Layer = 0x33;
    public const int LwPolyline = 0x4D, Hatch = 0x4E, XRecord = 0x4F;
    public const int FirstClassType = 500;

    /// <summary>
    /// True for the fixed types that are drawing entities (they carry the common entity data);
    /// the other fixed types are table records, dictionaries and the like.
    /// </summary>
    public static bool IsEntity(int type) =>
        (type >= 0x01 && type <= 0x29 && type != 0x09) || (type >= 0x2B && type <= 0x2F) || type == LwPolyline || type == Hatch;
}

/// <summary>
/// One object of the drawing, opened: its type and handle, and three readers placed where its
/// own data, its texts and its handle references start.
/// </summary>
internal sealed class DwgObject
{
    public int Type;

    public DwgVersion Version;

    /// <summary>
    /// The bit where the object's data ends (and its handles start).
    /// </summary>
    public long DataEnd;

    public ulong Handle;

    /// <summary>Placed after the common data: at the first value of the object's own prescription.</summary>
    public DwgBitReader Data = null!;

    /// <summary>The handle stream, placed after the common handles: at the object's own handles.</summary>
    public DwgBitReader Handles = null!;

    // 2007 and later keep texts in a string stream of their own; null when the object has none
    private DwgBitReader? _strings;
    private long _stringsEnd;
    private bool _hasStringStream;
    private Encoding _encoding = Encoding.UTF8;

    // entities only
    public int EntityMode;
    public ulong OwnerHandle;
    public ulong LayerHandle;
    public int? ColorIndex;
    public int? TrueColor;

    public bool IsInModelSpace => EntityMode == 2;

    public bool IsInPaperSpace => EntityMode == 1;

    public void SetTextSource(DwgBitReader? strings, long stringsEnd, bool hasStringStream, Encoding encoding)
    {
        _strings = strings;
        _stringsEnd = stringsEnd;
        _hasStringStream = hasStringStream;
        _encoding = encoding;
    }

    /// <summary>TV: from the string stream in 2007 and later, else from the data in the code page.</summary>
    public string ReadText()
    {
        if (!_hasStringStream)
            return Data.ReadText(_encoding);

        return _strings == null ? string.Empty : _strings.ReadTextUnicode();
    }

    /// <summary>
    /// Every text still unread in the object's string stream (2007 and later), whatever field it belongs to.
    /// </summary>
    public IEnumerable<string> ReadRemainingTexts()
    {
        while (_strings != null && _strings.Position < _stringsEnd)
            yield return _strings.ReadTextUnicode();
    }

    public ulong ReadHandleReference() => Handles.ReadHandleReference(Handle);
}

/// <summary>
/// Opens objects of the AcDb:AcDbObjects section: reads what every object starts with (size,
/// type, handle, extended data, and for entities the common entity data and common handles) and
/// leaves the object's own data to the caller.
/// </summary>
internal sealed class DwgObjectReader
{
    private readonly byte[] _objects;
    private readonly DwgVersion _version;
    private readonly Encoding _encoding;

    public DwgObjectReader(byte[] objects, DwgVersion version, Encoding encoding)
    {
        _objects = objects;
        _version = version;
        _encoding = encoding;
    }

    public DwgVersion Version => _version;

    /// <summary>
    /// Reads only the type of the object at a byte offset of the section.
    /// </summary>
    public int PeekType(long offset)
    {
        var reader = new DwgBitReader(_objects, offset * 8);
        reader.ReadModularShort();

        if (_version >= DwgVersion.R2010)
            reader.ReadModularCharUnsigned();

        return reader.ReadObjectType(_version);
    }

    public DwgObject Open(long offset) => Open(offset, isEntity: null);

    /// <summary>
    /// Opens an object of a class-defined type (500 and up) that is known to be an entity.
    /// </summary>
    public DwgObject OpenEntity(long offset) => Open(offset, isEntity: true);

    private DwgObject Open(long offset, bool? isEntity)
    {
        var data = new DwgBitReader(_objects, offset * 8);

        int size = data.ReadModularShort();
        long handleStreamBits = _version >= DwgVersion.R2010 ? data.ReadModularCharUnsigned() : 0;

        long start = data.Position;

        var result = new DwgObject { Type = data.ReadObjectType(_version), Version = _version };

        // where the handle stream starts: given as a size in bits up to 2007, derived from 2010
        long handlesStart = _version >= DwgVersion.R2010
            ? start + size * 8L - handleStreamBits
            : start + (uint)data.ReadRawLong();

        bool hasStringStream = _version >= DwgVersion.R2007;
        long stringsEnd = 0;
        var strings = hasStringStream ? DwgStringStream.Find(_objects, handlesStart - 1, out stringsEnd) : null;

        result.SetTextSource(strings, stringsEnd, hasStringStream, _encoding);

        result.Handle = data.ReadHandle(out _);

        SkipExtendedData(data);

        var handles = new DwgBitReader(_objects, handlesStart);
        result.DataEnd = handlesStart;

        result.Data = data;
        result.Handles = handles;

        if (isEntity ?? DwgObjectType.IsEntity(result.Type))
            ReadCommonEntityData(result);
        else
            ReadCommonObjectData(result);

        return result;
    }


    /// <summary>
    /// Extended data: (size, application handle, size bytes) repeated until a size of 0.
    /// </summary>
    private static void SkipExtendedData(DwgBitReader data)
    {
        for (int size = data.ReadBitShort(); size > 0; size = data.ReadBitShort())
        {
            data.ReadHandle(out _);
            data.SkipBytes(size);
        }
    }

    private void ReadCommonObjectData(DwgObject result)
    {
        var data = result.Data;

        int reactorCount = data.ReadBitLong();
        bool xDictionaryMissing = data.ReadBit();

        if (_version >= DwgVersion.R2013)
            data.ReadBit(); // has data-store binary data

        // owner, reactors, extension dictionary
        result.OwnerHandle = result.ReadHandleReference();

        for (int i = 0; i < reactorCount; i++)
            result.ReadHandleReference();

        if (!xDictionaryMissing)
            result.ReadHandleReference();
    }

    private void ReadCommonEntityData(DwgObject result)
    {
        var data = result.Data;

        if (data.ReadBit()) // a proxy graphic is present
        {
            long graphicSize = _version >= DwgVersion.R2010 ? data.ReadBitLongLong() : (uint)data.ReadRawLong();
            data.SkipBytes(graphicSize);
        }

        result.EntityMode = data.ReadBits(2);
        int reactorCount = data.ReadBitLong();
        bool xDictionaryMissing = data.ReadBit();

        if (_version >= DwgVersion.R2013)
            data.ReadBit(); // has data-store binary data

        // entity color: a number with flags in its high byte
        int colorNumber = (ushort)data.ReadBitShort();
        bool hasColorBookHandle = (colorNumber & 0x4000) != 0;

        if ((colorNumber & 0x8000) != 0)
        {
            int rgb = data.ReadBitLong();
            SetColor(result, rgb);
        }
        else
        {
            result.ColorIndex = colorNumber & 0x0FFF;
        }

        if ((colorNumber & 0x2000) != 0)
            data.ReadBitLong(); // transparency

        data.ReadBitDouble(); // linetype scale

        int linetypeFlags = data.ReadBits(2);
        int plotStyleFlags = data.ReadBits(2);
        int materialFlags = 0;

        if (_version >= DwgVersion.R2007)
        {
            materialFlags = data.ReadBits(2);
            data.ReadByte(); // shadow flags
        }

        bool fullVisualStyle = false, faceVisualStyle = false, edgeVisualStyle = false;

        if (_version >= DwgVersion.R2010)
        {
            fullVisualStyle = data.ReadBit();
            faceVisualStyle = data.ReadBit();
            edgeVisualStyle = data.ReadBit();
        }

        data.ReadBitShort(); // invisibility
        data.ReadByte();     // lineweight

        // the common handles, in the order the handle stream holds them
        if (result.EntityMode == 0)
            result.OwnerHandle = result.ReadHandleReference();

        for (int i = 0; i < reactorCount; i++)
            result.ReadHandleReference();

        if (!xDictionaryMissing)
            result.ReadHandleReference();

        if (hasColorBookHandle)
            result.ReadHandleReference();

        result.LayerHandle = result.ReadHandleReference();

        if (linetypeFlags == 3)
            result.ReadHandleReference();

        if (materialFlags == 3)
            result.ReadHandleReference();

        if (plotStyleFlags == 3)
            result.ReadHandleReference();

        if (fullVisualStyle)
            result.ReadHandleReference();

        if (faceVisualStyle)
            result.ReadHandleReference();

        if (edgeVisualStyle)
            result.ReadHandleReference();
    }

    /// <summary>
    /// A 32-bit color value: the top byte says what the rest is (0xC2 an RGB color, 0xC3 a color
    /// index in the low byte, 0xC0 ByLayer, 0xC1 ByBlock).
    /// </summary>
    public static void SetColor(DwgObject target, int value)
    {
        (target.ColorIndex, target.TrueColor) = DecodeColor(value);
    }

    public static (int? Index, int? TrueColor) DecodeColor(int value)
    {
        switch ((value >> 24) & 0xFF)
        {
            case 0xC2: return (null, value & 0xFFFFFF);
            case 0xC3: return (value & 0xFF, null);
            case 0xC1: return (0, null);
            default: return (256, null);
        }
    }
}

/// <summary>
/// Finds the string stream of an object or section of DWG 2007 and later, where its texts are kept.
/// </summary>
internal static class DwgStringStream
{
    /// <summary>
    /// The bit at <paramref name="flagPosition"/> (the last bit of the data) says whether there is
    /// a string stream. If so, a short just before that bit gives its size in bits (with a second
    /// short when 0x8000 is set), and the stream ends where that size value starts.
    /// </summary>
    public static DwgBitReader? Find(byte[] data, long flagPosition, out long end)
    {
        end = 0;
        long position = flagPosition;

        if (position < 0 || !new DwgBitReader(data, position).ReadBit())
            return null;

        position -= 16;
        int size = (ushort)new DwgBitReader(data, position).ReadRawShort();

        if ((size & 0x8000) != 0)
        {
            position -= 16;
            int high = (ushort)new DwgBitReader(data, position).ReadRawShort();
            size = (size & 0x7FFF) | (high << 15);
        }

        end = position;

        return new DwgBitReader(data, position - size);
    }
}

/// <summary>
/// The object map (section AcDb:Handles): where in the objects section each handle's object is.
/// </summary>
internal static class DwgObjectMap
{
    /// <summary>
    /// The map is a run of blocks: a big-endian size that counts itself, then (handle step,
    /// offset step) pairs as modular chars, then a two-byte check value. Handle and offset
    /// restart from 0 in every block; a block of size 2 ends the map.
    /// </summary>
    public static List<(ulong Handle, long Offset)> Read(byte[] section)
    {
        var result = new List<(ulong, long)>();
        int position = 0;

        while (position + 2 <= section.Length)
        {
            int size = (section[position] << 8) | section[position + 1];

            if (size <= 2)
                break;

            var reader = new DwgBitReader(section, (position + 2) * 8L);
            long end = Math.Min(section.Length, position + size) * 8L;

            ulong handle = 0;
            long offset = 0;

            while (reader.Position < end)
            {
                handle += (ulong)reader.ReadModularCharUnsigned();
                offset += reader.ReadModularChar();

                result.Add((handle, offset));
            }

            position += size + 2;
        }

        return result;
    }
}

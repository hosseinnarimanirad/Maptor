using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.IO.Cad;

namespace IRI.Maptor.Core.Spatial.IO.Dwg;

/// <summary>
/// An entity as decoded from its own object, before the drawing is put together: the CAD entity
/// plus the handles that tie it to its layer, its owner and the objects it owns.
/// </summary>
internal sealed class DwgEntity
{
    public CadEntity Entity = new();

    public ulong OwnerHandle;

    public ulong LayerHandle;

    public bool IsInModelSpace, IsInPaperSpace;

    /// <summary>INSERT: the block record it places. DIMENSION: the anonymous block that draws it.</summary>
    public ulong BlockHandle;

    /// <summary>POLYLINE: its vertices. INSERT: its attributes.</summary>
    public List<ulong>? OwnedHandles;

    // a POLYLINE gets its geometry when its vertices are known
    public bool IsPolyline, IsClosed, IsMirrored;
}

/// <summary>
/// Decodes the data of one entity object into a <see cref="DwgEntity"/>, following the object
/// prescriptions of the Open Design Specification. Geometry is built by
/// <see cref="CadGeometryFactory"/>, so it is the same as the DXF reader's. DWG keeps angles in
/// radians; the factory takes degrees, as DXF does.
/// </summary>
internal sealed class DwgEntityDecoder
{
    private const int MaxCount = 5_000_000;
    private const double ToDegrees = 180.0 / Math.PI;

    private readonly DwgVersion _version;
    private readonly int _srid;

    public DwgEntityDecoder(DwgVersion version, int srid)
    {
        _version = version;
        _srid = srid;
    }

    /// <summary>
    /// Decodes a supported entity; null for the types the reader leaves out.
    /// </summary>
    public DwgEntity? Decode(DwgObject o)
    {
        var entity = new DwgEntity
        {
            OwnerHandle = o.OwnerHandle,
            LayerHandle = o.LayerHandle,
            IsInModelSpace = o.IsInModelSpace,
            IsInPaperSpace = o.IsInPaperSpace,
        };

        entity.Entity.Aci = o.ColorIndex;
        entity.Entity.TrueColor = o.TrueColor;

        switch (o.Type)
        {
            case DwgObjectType.Point: DecodePoint(o, entity); break;
            case DwgObjectType.Line: DecodeLine(o, entity); break;
            case DwgObjectType.LwPolyline: DecodeLwPolyline(o, entity); break;
            case DwgObjectType.Polyline2D: DecodePolyline2D(o, entity); break;
            case DwgObjectType.Polyline3D: DecodePolyline3D(o, entity); break;
            case DwgObjectType.Circle: DecodeCircle(o, entity); break;
            case DwgObjectType.Arc: DecodeArc(o, entity); break;
            case DwgObjectType.Ellipse: DecodeEllipse(o, entity); break;
            case DwgObjectType.Spline: DecodeSpline(o, entity); break;
            case DwgObjectType.Solid: DecodeSolid(o, entity, "SOLID"); break;
            case DwgObjectType.Trace: DecodeSolid(o, entity, "TRACE"); break;
            case DwgObjectType.Face3D: DecodeFace3D(o, entity); break;
            case DwgObjectType.Insert: DecodeInsert(o, entity, isArray: false); break;
            case DwgObjectType.MInsert: DecodeInsert(o, entity, isArray: true); break;
            case DwgObjectType.Text: DecodeText(o, entity, "TEXT"); break;
            case DwgObjectType.Attrib: DecodeText(o, entity, "ATTRIB"); break;
            case DwgObjectType.MText: DecodeMText(o, entity); break;
            case DwgObjectType.Leader: DecodeLeader(o, entity); break;
            case DwgObjectType.Hatch: DecodeHatch(o, entity); break;

            default:
                if (o.Type >= DwgObjectType.DimensionFirst && o.Type <= DwgObjectType.DimensionLast)
                    DecodeDimension(o, entity);
                else
                    return null;
                break;
        }

        return entity;
    }

    /// <summary>
    /// The location of a 2D or 3D polyline vertex: a flags byte, then the point.
    /// </summary>
    public static Point DecodeVertex(DwgObject o)
    {
        o.Data.ReadByte();
        return new Point(o.Data.ReadBitDouble(), o.Data.ReadBitDouble());
    }

    /// <summary>
    /// WIPEOUT (a class-defined type, laid out as IMAGE): a masking frame.
    /// </summary>
    public DwgEntity DecodeWipeout(DwgObject o)
    {
        var entity = new DwgEntity
        {
            OwnerHandle = o.OwnerHandle,
            LayerHandle = o.LayerHandle,
            IsInModelSpace = o.IsInModelSpace,
            IsInPaperSpace = o.IsInPaperSpace,
        };

        entity.Entity.Type = "WIPEOUT";
        entity.Entity.Aci = o.ColorIndex;
        entity.Entity.TrueColor = o.TrueColor;

        var d = o.Data;

        d.ReadBitLong(); // class version

        double insertX = d.ReadBitDouble(), insertY = d.ReadBitDouble(); d.ReadBitDouble();
        double uX = d.ReadBitDouble(), uY = d.ReadBitDouble(); d.ReadBitDouble();
        double vX = d.ReadBitDouble(), vY = d.ReadBitDouble(); d.ReadBitDouble();

        d.ReadRawDouble(); d.ReadRawDouble(); // image size
        d.ReadBitShort();                     // display properties
        d.ReadBit();                          // clipping on
        d.ReadByte(); d.ReadByte(); d.ReadByte(); // brightness, contrast, fade

        if (_version >= DwgVersion.R2010)
            d.ReadBit(); // clip mode

        var boundary = new List<Point>();

        if (d.ReadBitShort() == 1)
        {
            boundary.Add(ReadRawPoint(d));
            boundary.Add(ReadRawPoint(d));
        }
        else
        {
            int count = ReadCount(d);

            for (int i = 0; i < count; i++)
                boundary.Add(ReadRawPoint(d));
        }

        entity.Entity.Geometry = CadGeometryFactory.Wipeout(insertX, insertY, uX, uY, vX, vY, boundary, _srid);

        return entity;
    }

    private void DecodePoint(DwgObject o, DwgEntity entity)
    {
        entity.Entity.Type = "POINT";
        entity.Entity.Geometry = CadGeometryFactory.Point(o.Data.ReadBitDouble(), o.Data.ReadBitDouble(), _srid);
    }

    private void DecodeLine(DwgObject o, DwgEntity entity)
    {
        var d = o.Data;

        d.ReadBit(); // the Z values are zero (they follow the X and Y values, which is all that is read)

        double x1 = d.ReadRawDouble();
        double x2 = d.ReadBitDoubleWithDefault(x1);
        double y1 = d.ReadRawDouble();
        double y2 = d.ReadBitDoubleWithDefault(y1);

        entity.Entity.Type = "LINE";
        entity.Entity.Geometry = CadGeometryFactory.Line(x1, y1, x2, y2, _srid);
    }

    private void DecodeLwPolyline(DwgObject o, DwgEntity entity)
    {
        var d = o.Data;

        int flags = d.ReadBitShort();
        bool mirrored = false;

        if ((flags & 4) != 0) d.ReadBitDouble();  // constant width
        if ((flags & 8) != 0) d.ReadBitDouble();  // elevation
        if ((flags & 2) != 0) d.ReadBitDouble();  // thickness
        if ((flags & 1) != 0) mirrored = d.Read3BitDoubleIsMirrored();

        int count = ReadCount(d);

        int bulgeCount = (flags & 16) != 0 ? d.ReadBitLong() : 0;

        if (_version >= DwgVersion.R2010 && (flags & 1024) != 0)
            d.ReadBitLong();                      // number of vertex ids

        if ((flags & 32) != 0) d.ReadBitLong();   // number of widths

        var points = new List<Point>();

        // the first vertex in full; every next one as a difference from the one before
        double x = 0, y = 0;

        for (int i = 0; i < count; i++)
        {
            x = i == 0 ? d.ReadRawDouble() : d.ReadBitDoubleWithDefault(x);
            y = i == 0 ? d.ReadRawDouble() : d.ReadBitDoubleWithDefault(y);

            points.Add(new Point(x, y));
        }

        // the bulges follow the vertices, one for each
        List<double>? bulges = null;

        if (bulgeCount > 0 && bulgeCount <= count)
        {
            bulges = new List<double>(bulgeCount);

            for (int i = 0; i < bulgeCount; i++)
                bulges.Add(d.ReadBitDouble());
        }

        entity.Entity.Type = "LWPOLYLINE";
        entity.Entity.Geometry = CadGeometryFactory.Polyline(points, isClosed: (flags & 512) != 0, mirrored, _srid, bulges);
    }

    private void DecodePolyline2D(DwgObject o, DwgEntity entity)
    {
        var d = o.Data;

        int flags = d.ReadBitShort();

        d.ReadBitShort();        // curve type
        d.ReadBitDouble();       // start width
        d.ReadBitDouble();       // end width
        d.SkipBitThickness();
        d.ReadBitDouble();       // elevation

        entity.IsMirrored = d.ReadBitExtrusionIsMirrored();
        entity.IsClosed = (flags & 1) != 0;

        ReadOwnedVertices(o, entity);
    }

    private void DecodePolyline3D(DwgObject o, DwgEntity entity)
    {
        var d = o.Data;

        d.ReadByte(); // spline flags
        entity.IsClosed = (d.ReadByte() & 1) != 0;

        ReadOwnedVertices(o, entity);
    }

    private void ReadOwnedVertices(DwgObject o, DwgEntity entity)
    {
        int count = ReadCount(o.Data);

        entity.Entity.Type = "POLYLINE";
        entity.IsPolyline = true;
        entity.OwnedHandles = new List<ulong>();

        for (int i = 0; i < count; i++)
            entity.OwnedHandles.Add(o.ReadHandleReference());
    }

    private void DecodeCircle(DwgObject o, DwgEntity entity)
    {
        var d = o.Data;

        double centerX = d.ReadBitDouble(), centerY = d.ReadBitDouble(); d.ReadBitDouble();
        double radius = d.ReadBitDouble();
        d.SkipBitThickness();
        bool mirrored = d.ReadBitExtrusionIsMirrored();

        entity.Entity.Type = "CIRCLE";
        entity.Entity.Geometry = CadGeometryFactory.Circle(centerX, centerY, radius, mirrored, _srid);
    }

    private void DecodeArc(DwgObject o, DwgEntity entity)
    {
        var d = o.Data;

        double centerX = d.ReadBitDouble(), centerY = d.ReadBitDouble(); d.ReadBitDouble();
        double radius = d.ReadBitDouble();
        d.SkipBitThickness();
        bool mirrored = d.ReadBitExtrusionIsMirrored();
        double startAngle = d.ReadBitDouble(), endAngle = d.ReadBitDouble();

        entity.Entity.Type = "ARC";
        entity.Entity.Geometry = CadGeometryFactory.Arc(centerX, centerY, radius, startAngle * ToDegrees, endAngle * ToDegrees, mirrored, _srid);
    }

    private void DecodeEllipse(DwgObject o, DwgEntity entity)
    {
        var d = o.Data;

        double centerX = d.ReadBitDouble(), centerY = d.ReadBitDouble(); d.ReadBitDouble();
        double majorX = d.ReadBitDouble(), majorY = d.ReadBitDouble(); d.ReadBitDouble();
        d.ReadBitDouble(); d.ReadBitDouble(); d.ReadBitDouble(); // extrusion
        double ratio = d.ReadBitDouble();
        double startParam = d.ReadBitDouble(), endParam = d.ReadBitDouble();

        entity.Entity.Type = "ELLIPSE";
        entity.Entity.Geometry = CadGeometryFactory.Ellipse(centerX, centerY, majorX, majorY, ratio, startParam, endParam, _srid);
    }

    private void DecodeSpline(DwgObject o, DwgEntity entity)
    {
        var d = o.Data;

        int scenario = d.ReadBitLong(); // 2 = fit points only, 1 = control points and knots
        bool isClosed = false;

        if (_version >= DwgVersion.R2013)
        {
            isClosed = (d.ReadBitLong() & 4) != 0; // spline flags 1
            d.ReadBitLong();                       // knot parameter
        }

        int degree = d.ReadBitLong();
        int fitCount = 0, knotCount = 0, controlCount = 0;
        bool hasWeights = false;

        if (scenario == 2)
        {
            d.ReadBitDouble();                                          // fit tolerance
            d.ReadBitDouble(); d.ReadBitDouble(); d.ReadBitDouble();    // start tangent
            d.ReadBitDouble(); d.ReadBitDouble(); d.ReadBitDouble();    // end tangent
            fitCount = ReadCount(d);
        }
        else if (scenario == 1)
        {
            d.ReadBit();            // rational
            isClosed = d.ReadBit();
            d.ReadBit();            // periodic
            d.ReadBitDouble();      // knot tolerance
            d.ReadBitDouble();      // control point tolerance
            knotCount = ReadCount(d);
            controlCount = ReadCount(d);
            hasWeights = d.ReadBit();
        }
        else
        {
            throw new InvalidDataException("Unknown DWG spline form.");
        }

        var knots = new List<double>();
        var weights = new List<double>();
        var controlPoints = new List<Point>();
        var fitPoints = new List<Point>();

        for (int i = 0; i < knotCount; i++)
            knots.Add(d.ReadBitDouble());

        for (int i = 0; i < controlCount; i++)
        {
            controlPoints.Add(Read3DPoint(d));

            if (hasWeights)
                weights.Add(d.ReadBitDouble());
        }

        for (int i = 0; i < fitCount; i++)
            fitPoints.Add(Read3DPoint(d));

        entity.Entity.Type = "SPLINE";
        entity.Entity.Geometry = CadGeometryFactory.Spline(controlPoints, fitPoints, knots, weights, degree, isClosed, _srid);
    }

    private void DecodeSolid(DwgObject o, DwgEntity entity, string type)
    {
        var d = o.Data;

        d.SkipBitThickness();
        d.ReadBitDouble(); // elevation

        var corners = new double[4, 2];

        for (int i = 0; i < 4; i++)
        {
            corners[i, 0] = d.ReadRawDouble();
            corners[i, 1] = d.ReadRawDouble();
        }

        bool mirrored = d.ReadBitExtrusionIsMirrored();

        entity.Entity.Type = type;
        entity.Entity.Geometry = CadGeometryFactory.FourCornerShape(corners, new[] { true, true, true, true }, zigzagOrder: true, mirrored, _srid);
    }

    private void DecodeFace3D(DwgObject o, DwgEntity entity)
    {
        var d = o.Data;

        d.ReadBit(); // has no edge flags
        bool zIsZero = d.ReadBit();

        var corners = new double[4, 2];

        double x = d.ReadRawDouble(), y = d.ReadRawDouble();
        double z = zIsZero ? 0 : d.ReadRawDouble();

        corners[0, 0] = x;
        corners[0, 1] = y;

        // every next corner is stored as a difference from the one before
        for (int i = 1; i < 4; i++)
        {
            x = d.ReadBitDoubleWithDefault(x);
            y = d.ReadBitDoubleWithDefault(y);
            z = d.ReadBitDoubleWithDefault(z);

            corners[i, 0] = x;
            corners[i, 1] = y;
        }

        entity.Entity.Type = "3DFACE";
        entity.Entity.Geometry = CadGeometryFactory.FourCornerShape(corners, new[] { true, true, true, true }, zigzagOrder: false, mirrored: false, _srid);
    }

    private void DecodeInsert(DwgObject o, DwgEntity entity, bool isArray)
    {
        var d = o.Data;
        var insert = new CadInsert();

        insert.X = d.ReadBitDouble();
        insert.Y = d.ReadBitDouble();
        d.ReadBitDouble();

        double scaleX = 1, scaleY = 1;

        switch (d.ReadBits(2))
        {
            case 0:
                scaleX = d.ReadRawDouble();
                scaleY = d.ReadBitDoubleWithDefault(scaleX);
                d.ReadBitDoubleWithDefault(scaleX);
                break;

            case 1:
                scaleY = d.ReadBitDoubleWithDefault(1.0);
                d.ReadBitDoubleWithDefault(1.0);
                break;

            case 2:
                scaleX = scaleY = d.ReadRawDouble();
                break;
        }

        // a zero scale is left at 1, as the DXF reader does
        if (scaleX != 0) insert.ScaleX = scaleX;
        if (scaleY != 0) insert.ScaleY = scaleY;

        insert.RotationDeg = d.ReadBitDouble() * ToDegrees;
        insert.IsMirrored = d.Read3BitDoubleIsMirrored();

        bool hasAttributes = d.ReadBit();
        int attributeCount = hasAttributes ? ReadCount(d) : 0;

        if (isArray)
        {
            int columns = d.ReadBitShort(), rows = d.ReadBitShort();

            if (columns > 1) insert.Columns = columns;
            if (rows > 1) insert.Rows = rows;

            insert.ColumnSpacing = d.ReadBitDouble();
            insert.RowSpacing = d.ReadBitDouble();
        }

        entity.BlockHandle = o.ReadHandleReference();

        if (attributeCount > 0)
        {
            entity.OwnedHandles = new List<ulong>();

            for (int i = 0; i < attributeCount; i++)
                entity.OwnedHandles.Add(o.ReadHandleReference());
        }

        entity.Entity.Type = "INSERT";
        entity.Entity.Insert = insert;
    }

    private void DecodeText(DwgObject o, DwgEntity entity, string type)
    {
        var d = o.Data;

        int flags = d.ReadByte(); // each bit says that one of the values below is left out

        if ((flags & 0x01) == 0) d.ReadRawDouble(); // elevation

        double x = d.ReadRawDouble(), y = d.ReadRawDouble();

        if ((flags & 0x02) == 0) // alignment point
        {
            d.ReadBitDoubleWithDefault(x);
            d.ReadBitDoubleWithDefault(y);
        }

        bool mirrored = d.ReadBitExtrusionIsMirrored();
        d.SkipBitThickness();

        if ((flags & 0x04) == 0) d.ReadRawDouble(); // oblique angle
        if ((flags & 0x08) == 0) d.ReadRawDouble(); // rotation
        d.ReadRawDouble();                          // height
        if ((flags & 0x10) == 0) d.ReadRawDouble(); // width factor

        var text = o.ReadText().Trim(); // the DXF reader trims every value

        entity.Entity.Type = type;
        entity.Entity.Geometry = CadGeometryFactory.Point(x, y, _srid, mirrored);
        entity.Entity.Text = text.Length == 0 ? null : text;
    }

    private void DecodeMText(DwgObject o, DwgEntity entity)
    {
        var d = o.Data;

        double x = d.ReadBitDouble(), y = d.ReadBitDouble(); d.ReadBitDouble();

        d.ReadBitDouble(); d.ReadBitDouble(); d.ReadBitDouble(); // extrusion
        d.ReadBitDouble(); d.ReadBitDouble(); d.ReadBitDouble(); // x-axis direction
        d.ReadBitDouble();                                       // rectangle width

        if (_version >= DwgVersion.R2007)
            d.ReadBitDouble();                                   // rectangle height

        d.ReadBitDouble();  // text height
        d.ReadBitShort();   // attachment
        d.ReadBitShort();   // drawing direction
        d.ReadBitDouble();  // extents height
        d.ReadBitDouble();  // extents width

        var text = o.ReadText().Trim(); // the DXF reader trims every value

        entity.Entity.Type = "MTEXT";
        entity.Entity.Geometry = CadGeometryFactory.Point(x, y, _srid); // the insertion point of MTEXT is WCS
        entity.Entity.Text = text.Length == 0 ? null : text;
    }

    private void DecodeLeader(DwgObject o, DwgEntity entity)
    {
        var d = o.Data;

        d.ReadBit();
        d.ReadBitShort(); // annotation type
        d.ReadBitShort(); // path type

        int count = ReadCount(d);
        var points = new List<Point>();

        for (int i = 0; i < count; i++)
            points.Add(Read3DPoint(d));

        entity.Entity.Type = "LEADER";
        entity.Entity.Geometry = CadGeometryFactory.Leader(points, _srid);
    }

    /// <summary>
    /// A DIMENSION is drawn by an anonymous block; only that block is needed. It is the second of
    /// the entity's own handles, after the dimension style.
    /// </summary>
    private void DecodeDimension(DwgObject o, DwgEntity entity)
    {
        o.ReadHandleReference(); // dimension style

        entity.BlockHandle = o.ReadHandleReference();
        entity.Entity.Type = "DIMENSION";
    }

    /// <summary>
    /// The boundary of a HATCH. As in the DXF reader: a polyline path gives its vertices, of an
    /// edge path the line edges give their start point and the arc edges are sampled; ellipse and
    /// spline edges add no point.
    /// </summary>
    private void DecodeHatch(DwgObject o, DwgEntity entity)
    {
        var d = o.Data;

        // gradient fill data (2004 and later)
        d.ReadBitLong();    // is gradient
        d.ReadBitLong();    // reserved
        d.ReadBitDouble();  // angle
        d.ReadBitDouble();  // shift
        d.ReadBitLong();    // single color
        d.ReadBitDouble();  // tint

        int colorCount = ReadCount(d);

        for (int i = 0; i < colorCount; i++)
        {
            d.ReadBitDouble();
            d.ReadBitShort();
            d.ReadBitLong();
            d.ReadByte();
        }

        o.ReadText();       // gradient name

        d.ReadBitDouble();                                       // elevation
        d.ReadBitDouble(); d.ReadBitDouble(); d.ReadBitDouble(); // extrusion
        o.ReadText();                                            // pattern name
        d.ReadBit();                                             // solid fill
        d.ReadBit();                                             // associative

        int pathCount = ReadCount(d);
        var rings = new List<List<Point>>();

        for (int p = 0; p < pathCount; p++)
        {
            var ring = new List<Point>();
            rings.Add(ring);

            int pathFlags = d.ReadBitLong();

            if ((pathFlags & 2) != 0)
            {
                bool hasBulges = d.ReadBit();
                d.ReadBit(); // closed

                int vertexCount = ReadCount(d);
                var bulges = new List<double>();

                for (int i = 0; i < vertexCount; i++)
                {
                    ring.Add(ReadRawPoint(d));
                    bulges.Add(hasBulges ? d.ReadBitDouble() : 0);
                }

                if (hasBulges)
                {
                    var followed = CadGeometryFactory.FollowBulges(ring, bulges, isClosed: true, _srid);

                    if (!ReferenceEquals(followed, ring))
                    {
                        ring = followed;
                        rings[rings.Count - 1] = ring;
                    }
                }
            }
            else
            {
                int edgeCount = ReadCount(d);

                for (int i = 0; i < edgeCount; i++)
                    ReadHatchEdge(d, ring);
            }

            d.ReadBitLong(); // number of boundary object handles
        }

        entity.Entity.Type = "HATCH";
        entity.Entity.Geometry = CadGeometryFactory.Hatch(rings, _srid);
    }

    private void ReadHatchEdge(DwgBitReader d, List<Point> ring)
    {
        switch (d.ReadByte())
        {
            case 1: // line
                ring.Add(ReadRawPoint(d));
                ReadRawPoint(d);
                break;

            case 2: // circular arc
                {
                    var center = ReadRawPoint(d);
                    double radius = d.ReadBitDouble();
                    double startAngle = d.ReadBitDouble(), endAngle = d.ReadBitDouble();
                    bool counterClockwise = d.ReadBit();

                    if (radius > 0)
                        CadGeometryFactory.AppendArc(ring, center.X, center.Y, radius,
                            startAngle * ToDegrees, endAngle * ToDegrees, counterClockwise, _srid);
                }
                break;

            case 3: // elliptical arc
                ReadRawPoint(d);
                ReadRawPoint(d);
                d.ReadBitDouble();
                d.ReadBitDouble();
                d.ReadBitDouble();
                d.ReadBit();
                break;

            case 4: // spline
                {
                    d.ReadBitLong(); // degree
                    bool isRational = d.ReadBit();
                    d.ReadBit();     // periodic

                    int knotCount = ReadCount(d), controlCount = ReadCount(d);

                    for (int i = 0; i < knotCount; i++)
                        d.ReadBitDouble();

                    for (int i = 0; i < controlCount; i++)
                    {
                        ReadRawPoint(d);

                        if (isRational)
                            d.ReadBitDouble();
                    }

                    if (_version >= DwgVersion.R2010)
                    {
                        int fitCount = ReadCount(d);

                        if (fitCount > 0)
                        {
                            for (int i = 0; i < fitCount; i++)
                                ReadRawPoint(d);

                            ReadRawPoint(d); // start tangent
                            ReadRawPoint(d); // end tangent
                        }
                    }
                }
                break;

            default:
                throw new InvalidDataException("Unknown DWG hatch edge type.");
        }
    }

    private static Point ReadRawPoint(DwgBitReader d) => new Point(d.ReadRawDouble(), d.ReadRawDouble());

    private static Point Read3DPoint(DwgBitReader d)
    {
        double x = d.ReadBitDouble(), y = d.ReadBitDouble();
        d.ReadBitDouble();

        return new Point(x, y);
    }

    /// <summary>
    /// A count read from the file; a damaged object must not make the reader loop for ever.
    /// </summary>
    private static int ReadCount(DwgBitReader d)
    {
        int count = d.ReadBitLong();

        if (count < 0 || count > MaxCount)
            throw new InvalidDataException("A DWG object holds an impossible count.");

        return count;
    }
}

using System.Collections.Generic;
using System.IO;
using System.Linq;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.FileGdb.IO;
using IRI.Maptor.Core.FileGdb.Shapes;
using IRI.Maptor.Core.FileGdb.Table;
using IRI.Maptor.Core.Spatial.Analysis;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Tests.FileGdb;

public class GdbGeometryDecoderTest
{
    // coordinates are stored as integers: real = stored / 1000 + origin
    private static readonly GdbGeometryFieldInfo Field = new() { XOrigin = -100, YOrigin = -200, XYScale = 1000 };

    private const int Srid = 4326;

    #region Blob writer

    private sealed class ShapeBlob
    {
        private readonly List<byte> _bytes = [];

        private long _dx, _dy;

        public ShapeBlob VarUInt(ulong value)
        {
            while (value >= 0x80)
            {
                _bytes.Add((byte)(value | 0x80));
                value >>= 7;
            }

            _bytes.Add((byte)value);
            return this;
        }

        public ShapeBlob VarInt(long value)
        {
            ulong magnitude = (ulong)Math.Abs(value);
            byte first = (byte)((magnitude & 0x3F) | (value < 0 ? 0x40u : 0));
            magnitude >>= 6;

            if (magnitude == 0)
            {
                _bytes.Add(first);
                return this;
            }

            _bytes.Add((byte)(first | 0x80));
            return VarUInt(magnitude);
        }

        public ShapeBlob Raw(params byte[] bytes)
        {
            _bytes.AddRange(bytes);
            return this;
        }

        public ShapeBlob BoundingBox() => VarUInt(0).VarUInt(0).VarUInt(0).VarUInt(0);

        public ShapeBlob Doubles(params double[] values)
        {
            foreach (var value in values)
                _bytes.AddRange(BitConverter.GetBytes(value));

            return this;
        }

        public ShapeBlob Int32(int value) => Raw(BitConverter.GetBytes(value));

        /// <summary>A circular arc from the vertex at <paramref name="start"/>: a point on it (bits 0x80) or its centre.</summary>
        public ShapeBlob Arc(int start, double x, double y, int bits = 0x80) => VarUInt((ulong)start).VarUInt(1).Doubles(x, y).Int32(bits);

        public ShapeBlob Bezier(int start, double x1, double y1, double x2, double y2) => VarUInt((ulong)start).VarUInt(4).Doubles(x1, y1, x2, y2);

        public ShapeBlob Ellipse(int start, double centerX, double centerY, double rotation, double semiMajor, double ratio, int bits)
            => VarUInt((ulong)start).VarUInt(5).Doubles(centerX, centerY, rotation, semiMajor, ratio).Int32(bits);

        /// <summary>Writes real coordinates as running deltas, as the format stores them.</summary>
        public ShapeBlob Points(params double[] xy)
        {
            for (int i = 0; i < xy.Length; i += 2)
            {
                long x = (long)Math.Round((xy[i] - Field.XOrigin) * Field.XYScale);
                long y = (long)Math.Round((xy[i + 1] - Field.YOrigin) * Field.XYScale);

                VarInt(x - _dx);
                VarInt(y - _dy);
                _dx = x;
                _dy = y;
            }

            return this;
        }

        public byte[] ToArray() => _bytes.ToArray();
    }

    private static GdbDecodedGeometry Decode(ShapeBlob blob) => GdbGeometryDecoder.Decode(blob.ToArray(), Field, Srid)!;

    private static double[] Xy(Geometry<Point> lineOrRing) => lineOrRing.Points!.SelectMany(p => new[] { p.X, p.Y }).ToArray();

    #endregion

    [Theory]
    [InlineData(new byte[] { 0x05 }, 5L)]
    [InlineData(new byte[] { 0x45 }, -5L)]
    [InlineData(new byte[] { 0x80, 0x01 }, 64L)]
    [InlineData(new byte[] { 0xC0, 0x01 }, -64L)]
    public void VarInt_Decodes(byte[] bytes, long expected)
    {
        Assert.Equal(expected, new GdbByteReader(bytes).ReadVarInt64());
    }

    [Fact]
    public void Point()
    {
        // points store (value + 1), so 0 can mean "empty"
        var blob = new ShapeBlob().VarUInt(1)
                                  .VarUInt((ulong)Math.Round((51.4 - Field.XOrigin) * Field.XYScale) + 1)
                                  .VarUInt((ulong)Math.Round((35.7 - Field.YOrigin) * Field.XYScale) + 1);

        var result = Decode(blob);

        Assert.Equal(GeometryType.Point, result.Geometry.Type);
        Assert.Equal(Srid, result.Geometry.Srid);
        Assert.Equal(51.4, result.Geometry.Points![0].X, 9);
        Assert.Equal(35.7, result.Geometry.Points![0].Y, 9);
        Assert.False(result.HasCurves);
    }

    [Fact]
    public void EmptyPoint_AndNullShape()
    {
        var empty = Decode(new ShapeBlob().VarUInt(1).VarUInt(0).VarUInt(0));

        Assert.Equal(GeometryType.Point, empty.Geometry.Type);
        Assert.True(empty.Geometry.IsEmpty());

        Assert.Null(GdbGeometryDecoder.Decode(new ShapeBlob().VarUInt(0).ToArray(), Field, Srid));
    }

    [Fact]
    public void MultiPoint()
    {
        var result = Decode(new ShapeBlob().VarUInt(8).VarUInt(2).BoundingBox().Points(1, 2, 2, 1.5));

        Assert.Equal(GeometryType.MultiPoint, result.Geometry.Type);
        Assert.Equal(new[] { 1.0, 2.0, 2.0, 1.5 }, result.Geometry.Geometries!.SelectMany(Xy));
    }

    [Fact]
    public void Polyline_SinglePart_IsLineString()
    {
        var result = Decode(new ShapeBlob().VarUInt(3).VarUInt(3).VarUInt(1).BoundingBox().Points(0, 0, 1, 1, 2, 0));

        Assert.Equal(GeometryType.LineString, result.Geometry.Type);
        Assert.Equal(new[] { 0.0, 0, 1, 1, 2, 0 }, Xy(result.Geometry));
    }

    [Fact]
    public void Polyline_MultiPart_DeltasContinueAcrossParts()
    {
        // 2 parts: first has 2 points (stored), second gets the remaining 3
        var result = Decode(new ShapeBlob().VarUInt(3).VarUInt(5).VarUInt(2).BoundingBox().VarUInt(2)
                                           .Points(10, 10, 11, 11, 20, 20, 21, 21, 22, 20));

        Assert.Equal(GeometryType.MultiLineString, result.Geometry.Type);
        Assert.Equal(new[] { 10.0, 10, 11, 11 }, Xy(result.Geometry.Geometries![0]));
        Assert.Equal(new[] { 20.0, 20, 21, 21, 22, 20 }, Xy(result.Geometry.Geometries![1]));
    }

    [Fact]
    public void Polygon_ClosedClockwiseRing_IsOpenedAndMadeCounterClockwise()
    {
        var result = Decode(new ShapeBlob().VarUInt(5).VarUInt(5).VarUInt(1).BoundingBox()
                                           .Points(0, 0, 0, 10, 10, 10, 10, 0, 0, 0));

        Assert.Equal(GeometryType.Polygon, result.Geometry.Type);

        var ring = result.Geometry.Geometries![0];
        Assert.Equal(4, ring.NumberOfPoints);
        Assert.False(SpatialUtility.IsClockwise(ring.Points));
    }

    [Fact]
    public void Polygon_WithHole()
    {
        var result = Decode(new ShapeBlob().VarUInt(5).VarUInt(10).VarUInt(2).BoundingBox().VarUInt(5)
                                           .Points(0, 0, 0, 10, 10, 10, 10, 0, 0, 0)      // outer, CW
                                           .Points(4, 4, 6, 4, 6, 6, 4, 6, 4, 4));       // hole, CCW

        Assert.Equal(GeometryType.Polygon, result.Geometry.Type);
        Assert.Equal(2, result.Geometry.Geometries!.Count);
        Assert.False(SpatialUtility.IsClockwise(result.Geometry.Geometries[0].Points));
        Assert.True(SpatialUtility.IsClockwise(result.Geometry.Geometries[1].Points));
    }

    [Fact]
    public void Polygon_TwoRings_IsMultiPolygon()
    {
        var result = Decode(new ShapeBlob().VarUInt(5).VarUInt(8).VarUInt(2).BoundingBox().VarUInt(4)
                                           .Points(0, 0, 0, 1, 1, 0, 0, 0)
                                           .Points(5, 5, 5, 6, 6, 5, 5, 5));

        Assert.Equal(GeometryType.MultiPolygon, result.Geometry.Type);
        Assert.Equal(2, result.Geometry.Geometries!.Count);
    }

    [Fact]
    public void Polygon_WithZAndM_IgnoresTrailingArrays()
    {
        // PolygonZM: the Z array follows XY, then M (here "no M": a single 0x42 byte)
        var result = Decode(new ShapeBlob().VarUInt(15).VarUInt(4).VarUInt(1).BoundingBox()
                                           .Points(0, 0, 0, 1, 1, 0, 0, 0)
                                           .VarInt(5).VarInt(0).VarInt(0).VarInt(0)
                                           .Raw(0x42));

        Assert.Equal(GeometryType.Polygon, result.Geometry.Type);
        Assert.Equal(3, result.Geometry.Geometries![0].NumberOfPoints);
    }

    [Fact]
    public void GeneralPolyline_WithCurvesThatCannotBeRead_KeepsVerticesAndFlagsCurves()
    {
        // general polyline + curve flag: a curve count follows the part count; the curve
        // description here is of no known kind, so the shape stays straight between its vertices
        var result = Decode(new ShapeBlob().VarUInt(50 | 0x20000000).VarUInt(3).VarUInt(1).VarUInt(1).BoundingBox()
                                           .Points(0, 0, 5, 5, 10, 0)
                                           .Raw(0, 0, 0, 0, 1, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8));

        Assert.True(result.HasCurves);
        Assert.Equal(GeometryType.LineString, result.Geometry.Type);
        Assert.Equal(new[] { 0.0, 0, 5, 5, 10, 0 }, Xy(result.Geometry));
    }

    #region Curves

    private const uint GeneralPolyline = 50, GeneralPolygon = 51, CurveFlag = 0x20000000, ZFlag = 0x80000000, MFlag = 0x40000000;

    private static void AssertOnCircle(IEnumerable<Point> points, double centerX, double centerY, double radius)
        => Assert.All(points, p => Assert.Equal(radius, Math.Sqrt((p.X - centerX) * (p.X - centerX) + (p.Y - centerY) * (p.Y - centerY)), 9));

    [Fact]
    public void Arc_ThroughAPointOnIt_IsFollowed()
    {
        var result = Decode(new ShapeBlob().VarUInt(GeneralPolyline | CurveFlag).VarUInt(2).VarUInt(1).VarUInt(1).BoundingBox()
                                           .Points(0, 0, 2, 0)
                                           .Arc(0, 1, 1));

        var points = result.Geometry.Points!;

        Assert.True(result.HasCurves);
        Assert.Equal(GeometryType.LineString, result.Geometry.Type);
        Assert.False(result.Geometry.HasCurves());

        // half a circle at a ten-thousandth of the radius: 112 segments
        Assert.Equal(113, points.Count);
        Assert.Equal(new[] { 0.0, 0 }, new[] { points[0].X, points[0].Y });
        Assert.Equal(new[] { 2.0, 0 }, new[] { points[^1].X, points[^1].Y });
        AssertOnCircle(points, 1, 0, 1);
        Assert.All(points, p => Assert.True(p.Y >= 0));
    }

    [Theory]
    [InlineData(0, true)]       // clockwise from the left end to the right one: over the top
    [InlineData(0x8, false)]    // counter-clockwise: under
    public void Arc_GivenByItsCentre_TurnsTheWayItsBitSays(int bits, bool overTheTop)
    {
        var result = Decode(new ShapeBlob().VarUInt(GeneralPolyline | CurveFlag).VarUInt(2).VarUInt(1).VarUInt(1).BoundingBox()
                                           .Points(0, 0, 2, 0)
                                           .Arc(0, 1, 0, bits));

        var points = result.Geometry.Points!;

        Assert.Equal(113, points.Count);
        AssertOnCircle(points, 1, 0, 1);
        Assert.All(points.Skip(1).Take(111), p => Assert.Equal(overTheTop, p.Y > 0));
    }

    [Fact]
    public void Arc_BetweenStraightSegments_WithZAndNoM()
    {
        // Z values (one varint a point) and the "no M" byte lie between the coordinates and the curves
        var result = Decode(new ShapeBlob().VarUInt(GeneralPolyline | CurveFlag | ZFlag | MFlag).VarUInt(4).VarUInt(1).VarUInt(1).BoundingBox()
                                           .Points(0, 0, 1, 0, 3, 0, 4, 0)
                                           .VarInt(5).VarInt(0).VarInt(70).VarInt(-3)
                                           .Raw(0x42)
                                           .Arc(1, 2, 1));

        var points = result.Geometry.Points!;

        Assert.Equal(GeometryType.LineString, result.Geometry.Type);
        Assert.Equal(1 + 113 + 1, points.Count);
        Assert.Equal(new[] { 0.0, 0, 1, 0 }, new[] { points[0].X, points[0].Y, points[1].X, points[1].Y });
        Assert.Equal(new[] { 3.0, 0, 4, 0 }, new[] { points[^2].X, points[^2].Y, points[^1].X, points[^1].Y });
        AssertOnCircle(points.Skip(1).Take(113), 2, 0, 1);
    }

    [Fact]
    public void Arc_InTheSecondPart_IsFoundByItsIndexOverAllParts()
    {
        var result = Decode(new ShapeBlob().VarUInt(GeneralPolyline | CurveFlag).VarUInt(4).VarUInt(2).VarUInt(1).BoundingBox().VarUInt(2)
                                           .Points(10, 10, 11, 11, 0, 0, 2, 0)
                                           .Arc(2, 1, 1));

        Assert.Equal(GeometryType.MultiLineString, result.Geometry.Type);
        Assert.Equal(new[] { 10.0, 10, 11, 11 }, Xy(result.Geometry.Geometries![0]));
        Assert.Equal(113, result.Geometry.Geometries![1].NumberOfPoints);
    }

    [Fact]
    public void Polygon_HalfDisc_HasTheAreaOfTheCurve()
    {
        // a ring of one straight segment and the arc back over it
        var result = Decode(new ShapeBlob().VarUInt(GeneralPolygon | CurveFlag).VarUInt(3).VarUInt(1).VarUInt(1).BoundingBox()
                                           .Points(0, 0, 2, 0, 0, 0)
                                           .Arc(1, 1, 1));

        Assert.Equal(GeometryType.Polygon, result.Geometry.Type);
        Assert.Equal(113, result.Geometry.Geometries![0].NumberOfPoints);
        Assert.InRange(result.Geometry.EuclideanArea, Math.PI / 2 * (1 - 5e-4), Math.PI / 2);
    }

    [Fact]
    public void Polygon_OfOneArcBackToItsStart_IsTheWholeCircle()
    {
        var result = Decode(new ShapeBlob().VarUInt(GeneralPolygon | CurveFlag).VarUInt(2).VarUInt(1).VarUInt(1).BoundingBox()
                                           .Points(0, 0, 0, 0)
                                           .Arc(0, 2, 0));

        Assert.Equal(GeometryType.Polygon, result.Geometry.Type);
        Assert.Equal(224, result.Geometry.Geometries![0].NumberOfPoints);

        // straight segments are inside the circle: a little less, never more
        Assert.InRange(result.Geometry.EuclideanArea, Math.PI * (1 - 5e-4), Math.PI);
    }

    [Fact]
    public void Arc_MarkedAsALine_StaysStraight()
    {
        var result = Decode(new ShapeBlob().VarUInt(GeneralPolyline | CurveFlag).VarUInt(2).VarUInt(1).VarUInt(1).BoundingBox()
                                           .Points(0, 0, 2, 0)
                                           .Arc(0, 1, 1, 0x80 | 0x20));

        Assert.True(result.HasCurves);
        Assert.Equal(new[] { 0.0, 0, 2, 0 }, Xy(result.Geometry));
    }

    [Fact]
    public void Bezier_IsFollowed()
    {
        var result = Decode(new ShapeBlob().VarUInt(GeneralPolyline | CurveFlag).VarUInt(3).VarUInt(1).VarUInt(1).BoundingBox()
                                           .Points(-1, 0, 0, 0, 3, 0)
                                           .Bezier(1, 1, 1, 2, 1));

        var points = result.Geometry.Points!;

        Assert.Equal(GeometryType.LineString, result.Geometry.Type);
        Assert.True(points.Count > 20);
        Assert.Equal(new[] { -1.0, 0, 0, 0 }, new[] { points[0].X, points[0].Y, points[1].X, points[1].Y });
        Assert.Equal(new[] { 3.0, 0 }, new[] { points[^1].X, points[^1].Y });

        // this curve is x = 3t, y = 3t(1 - t): highest at its middle, 0.75
        Assert.All(points.Skip(1), p => Assert.Equal(p.X * (3 - p.X) / 3, p.Y, 9));
        Assert.Equal(0.75, points.Max(p => p.Y), 3);
    }

    [Theory]
    [InlineData(0.0, 2.0, 0.0, 0.0, 1.0)]                  // major axis along x
    [InlineData(Math.PI / 2, 0.0, 2.0, -1.0, 0.0)]         // the same ellipse a quarter turn round
    public void EllipticArc_TheShorterWay_IsFollowed(double rotation, double fromX, double fromY, double toX, double toY)
    {
        var result = Decode(new ShapeBlob().VarUInt(GeneralPolyline | CurveFlag).VarUInt(2).VarUInt(1).VarUInt(1).BoundingBox()
                                           .Points(fromX, fromY, toX, toY)
                                           .Ellipse(0, 0, 0, rotation, 2, 0.5, 0x1000));

        var points = result.Geometry.Points!;

        Assert.True(points.Count > 20);
        Assert.Equal(new[] { fromX, fromY }, new[] { points[0].X, points[0].Y });
        Assert.Equal(new[] { toX, toY }, new[] { points[^1].X, points[^1].Y });

        Assert.All(points, p =>
        {
            // back into the ellipse's own axes
            double x = p.X * Math.Cos(rotation) + p.Y * Math.Sin(rotation);
            double y = -p.X * Math.Sin(rotation) + p.Y * Math.Cos(rotation);

            Assert.Equal(1, x * x / 4 + y * y, 9);
            Assert.True(x >= -1e-9 && y >= -1e-9, "a quarter of the ellipse, not three");
        });
    }

    [Fact]
    public void EllipticArc_TheLongerWay_GoesRoundTheOtherSide()
    {
        var result = Decode(new ShapeBlob().VarUInt(GeneralPolyline | CurveFlag).VarUInt(2).VarUInt(1).VarUInt(1).BoundingBox()
                                           .Points(2, 0, 0, 1)
                                           .Ellipse(0, 0, 0, 0, 2, 0.5, 0));

        var points = result.Geometry.Points!;

        Assert.All(points, p => Assert.Equal(1, p.X * p.X / 4 + p.Y * p.Y, 9));
        Assert.Contains(points, p => p.Y < -0.9);
        Assert.Contains(points, p => p.X < -1.9);
    }

    [Fact]
    public void CurvesCutShort_KeepTheVertices()
    {
        // the arc's numbers are missing
        var result = Decode(new ShapeBlob().VarUInt(GeneralPolyline | CurveFlag).VarUInt(2).VarUInt(1).VarUInt(1).BoundingBox()
                                           .Points(0, 0, 2, 0)
                                           .VarUInt(0).VarUInt(1).Raw(1, 2, 3));

        Assert.True(result.HasCurves);
        Assert.Equal(new[] { 0.0, 0, 2, 0 }, Xy(result.Geometry));
    }

    #endregion

    [Fact]
    public void GeneralPolygon_WithoutCurveFlag_HasNoCurveCount()
    {
        var result = Decode(new ShapeBlob().VarUInt(51).VarUInt(4).VarUInt(1).BoundingBox().Points(0, 0, 0, 1, 1, 0, 0, 0));

        Assert.False(result.HasCurves);
        Assert.Equal(GeometryType.Polygon, result.Geometry.Type);
    }

    [Fact]
    public void EmptyMultiPartShapes()
    {
        Assert.True(Decode(new ShapeBlob().VarUInt(3).VarUInt(0)).Geometry.IsEmpty());
        Assert.Equal(GeometryType.Polygon, Decode(new ShapeBlob().VarUInt(5).VarUInt(0)).Geometry.Type);
        Assert.Equal(GeometryType.MultiPoint, Decode(new ShapeBlob().VarUInt(8).VarUInt(0)).Geometry.Type);
    }

    [Fact]
    public void Unsupported_AndCorruptShapes_Throw()
    {
        Assert.Throws<NotSupportedException>(() => Decode(new ShapeBlob().VarUInt(32).VarUInt(3)));
        Assert.Throws<NotSupportedException>(() => Decode(new ShapeBlob().VarUInt(54).VarUInt(3)));
        Assert.Throws<InvalidDataException>(() => Decode(new ShapeBlob().VarUInt(99)));

        // 3 points promised, 2 present
        Assert.Throws<InvalidDataException>(() => Decode(new ShapeBlob().VarUInt(3).VarUInt(3).VarUInt(1).BoundingBox().Points(0, 0, 1, 1)));

        // part sizes larger than the point total
        Assert.Throws<InvalidDataException>(() => Decode(new ShapeBlob().VarUInt(3).VarUInt(3).VarUInt(2).BoundingBox().VarUInt(9).Points(0, 0, 1, 1, 2, 2)));
    }
}

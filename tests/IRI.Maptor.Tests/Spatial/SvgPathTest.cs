using System;
using System.Linq;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.IO.Svg;
using IRI.Maptor.Core.Spatial.Primitives;
using Xunit;

namespace IRI.Maptor.Tests.Spatial;

public class SvgPathTest
{
    private static Geometry<Point> ReadPath(string d) =>
        SvgReader.Read($"<svg xmlns=\"http://www.w3.org/2000/svg\"><path d=\"{d}\"/></svg>");

    [Theory]
    [InlineData("M 0 0 L 10 0 L 10 10 Z")]
    [InlineData("m0,0 l10,0 l0,10 z")]                 // relative
    [InlineData("M0 0 10 0 10 10z")]                   // implicit line-tos after M
    [InlineData("M0 0H10V10Z")]
    [InlineData("M 0 0 L 10 0 L 10 10 L 0 0 Z")]       // explicit return to the start
    public void ClosedPath_IsPolygonWhoseRingDoesNotRepeatTheFirstPoint(string d)
    {
        var geometry = ReadPath(d);

        Assert.Equal(GeometryType.Polygon, geometry.Type);
        var ring = geometry.Geometries![0].Points!;
        Assert.Equal(3, ring.Count);
        Assert.Equal((10.0, 10.0), (ring[2].X, ring[2].Y));
    }

    [Fact]
    public void CubicCurve_IsFlattenedThroughTheCurve()
    {
        var points = ReadPath("M0 0 C 0 10 10 10 10 0").Points!;

        Assert.True(points.Count > 17);
        Assert.Equal((10.0, 0.0), (points[^1].X, points[^1].Y));
        // t = 0.5 of this curve is (5, 7.5); the old reader put the control points (0, 10) and (10, 10) in the line
        var top = points.OrderByDescending(p => p.Y).First();
        Assert.InRange(top.X, 4.5, 5.5);
        Assert.Equal(7.5, top.Y, 2);
        Assert.DoesNotContain(points, p => p.Y > 7.5 + 1e-9);
    }

    [Fact]
    public void SmoothCubic_ReflectsThePreviousControlPoint()
    {
        var points = ReadPath("M0 0 C 0 10 10 10 10 0 S 20 -10 20 0").Points!;

        Assert.True(points.Count > 33);
        // second curve mirrors the first: t = 0.5 at (15, -7.5)
        var bottom = points.OrderBy(p => p.Y).First();
        Assert.InRange(bottom.X, 14.5, 15.5);
        Assert.Equal(-7.5, bottom.Y, 2);
    }

    [Fact]
    public void QuadraticCurve_IsFlattened()
    {
        var points = ReadPath("M0 0 Q 5 10 10 0").Points!;

        Assert.True(points.Count > 17);
        Assert.Equal(5, points.Max(p => p.Y), 2); // t = 0.5: (5, 5)

        // this curve is y = x (10 - x) / 5
        Assert.All(points, p => Assert.Equal(p.X * (10 - p.X) / 5, p.Y, 9));
    }

    [Theory]
    [InlineData("M0 0 A 10 10 0 0 1 20 0")]
    [InlineData("M0 0a10 10 0 0120 0")]                 // relative, flags written without separators
    public void Arc_StaysOnItsCircle(string d)
    {
        var points = ReadPath(d).Points!;

        Assert.True(points.Count > 10);
        Assert.Equal((20.0, 0.0), (points[^1].X, points[^1].Y));
        Assert.All(points, p => Assert.Equal(10, Math.Sqrt((p.X - 10) * (p.X - 10) + p.Y * p.Y), 9));
        // sweep flag 1 runs through increasing angles: from (0, 0) via (10, -10), the top of the screen
        Assert.Contains(points, p => p.Y < -9.9);
    }

    [Fact]
    public void Arc_WithTooSmallRadius_IsScaledUp()
    {
        var points = ReadPath("M0 0 A 1 1 0 0 1 20 0").Points!;

        Assert.All(points, p => Assert.Equal(10, Math.Sqrt((p.X - 10) * (p.X - 10) + p.Y * p.Y), 9));
    }

    [Fact]
    public void BrokenPathData_KeepsWhatWasReadBeforeTheError()
    {
        var points = ReadPath("M0 0 L 10 0 L 10 10 L x").Points!;

        Assert.Equal(3, points.Count);
    }

    [Fact]
    public void TwoSubpaths_AreTwoGeometries()
    {
        var geometry = ReadPath("M0 0 L 10 0 M 20 20 L 30 30");

        Assert.Equal(GeometryType.GeometryCollection, geometry.Type);
        Assert.Equal(2, geometry.Geometries!.Count);
    }
}

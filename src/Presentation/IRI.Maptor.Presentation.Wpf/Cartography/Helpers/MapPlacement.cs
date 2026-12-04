using System;
using System.Runtime.CompilerServices;
using System.Windows.Media;

using IRI.Maptor.Core.Common.Primitives;

namespace IRI.Maptor.Presentation.Wpf.Cartography;

/// <summary>
/// Places shapes given in map coordinates on the screen through transforms that hold small numbers only.
/// <para>
/// WPF draws with single precision numbers (about 7 digits). A shape whose points are map coordinates
/// (8 or 9 digits before the decimals) loses its last digits when drawn: from zoom level 18 it lands a few
/// pixels off, at level 24 more than 80, and it comes out stretched. So a shape is given here by its
/// place from its own corner, the corner by its place from an origin near the view, and the pan of the
/// map by its place from that same origin: every number WPF gets stays small. The origin moves when the
/// view has gone far from it, and the corners placed so far move with it.
/// </para>
/// <para>
/// The pan and the zoom of the map are followed as they change, animations included, so the map keeps
/// setting those two transforms as before. Calculations (map point to screen point and back) do not go
/// through here: they are done in double precision with the transforms of the map themselves.
/// </para>
/// </summary>
public sealed class MapPlacement
{
    /// <summary>How far, in pixels, the origin may be from the view before it is moved.</summary>
    public const double MaxPixelsFromOrigin = 100_000;

    private readonly TranslateTransform _pan;

    private readonly ScaleTransform _zoom;

    private readonly TranslateTransform _localPan = new TranslateTransform();

    private readonly TransformGroup _localView = new TransformGroup();

    // the corner of every placed shape still alive, by its transform
    private readonly ConditionalWeakTable<TranslateTransform, Point> _corners = new ConditionalWeakTable<TranslateTransform, Point>();

    private double _originX, _originY;

    /// <param name="pan">The pan of the map, in map units, applied before <paramref name="zoom"/>.</param>
    /// <param name="zoom">The zoom of the map.</param>
    public MapPlacement(TranslateTransform pan, ScaleTransform zoom)
    {
        _pan = pan;

        _zoom = zoom;

        _localView.Children.Add(_localPan);

        _localView.Children.Add(_zoom);

        _pan.Changed += (sender, e) => Follow();

        _zoom.Changed += (sender, e) => Follow();

        Follow();
    }

    /// <summary>The map point the placed shapes are measured from.</summary>
    public Point Origin => new Point(_originX, _originY);

    /// <summary>A rectangle of the map, as a geometry that draws where the map shows that rectangle.</summary>
    public Geometry Place(BoundingBox mapBoundingBox)
    {
        var width = mapBoundingBox.XMax - mapBoundingBox.XMin;

        var height = mapBoundingBox.YMax - mapBoundingBox.YMin;

        // from the top left corner; the four corners spelled out, so that two rectangles side by side share
        // an edge (a Rect would work its right edge out from a width)
        var figure = new PathFigure { StartPoint = new System.Windows.Point(0, 0), IsClosed = true };

        figure.Segments.Add(new LineSegment(new System.Windows.Point(width, 0), true));
        figure.Segments.Add(new LineSegment(new System.Windows.Point(width, -height), true));
        figure.Segments.Add(new LineSegment(new System.Windows.Point(0, -height), true));

        var geometry = new PathGeometry();

        geometry.Figures.Add(figure);

        geometry.Transform = GetTransformFrom(mapBoundingBox.XMin, mapBoundingBox.YMax);

        return geometry;
    }

    /// <summary>
    /// The transform to the screen of a shape whose points are given from the map point
    /// (<paramref name="mapX"/>, <paramref name="mapY"/>).
    /// </summary>
    public Transform GetTransformFrom(double mapX, double mapY)
    {
        var corner = new TranslateTransform(mapX - _originX, mapY - _originY);

        _corners.Add(corner, new Point(mapX, mapY));

        var result = new TransformGroup();

        result.Children.Add(corner);

        result.Children.Add(_localView);

        return result;
    }

    private void Follow()
    {
        var localX = _pan.X + _originX;

        var localY = _pan.Y + _originY;

        if (Math.Abs(localX * _zoom.ScaleX) > MaxPixelsFromOrigin || Math.Abs(localY * _zoom.ScaleY) > MaxPixelsFromOrigin)
        {
            // the origin goes to where the pan is nothing
            _originX = -_pan.X;

            _originY = -_pan.Y;

            localX = 0;

            localY = 0;

            foreach (var item in _corners)
            {
                item.Key.X = item.Value.X - _originX;

                item.Key.Y = item.Value.Y - _originY;
            }
        }

        _localPan.X = localX;

        _localPan.Y = localY;
    }
}

using System;
using System.Collections.Generic;

using IRI.Maptor.Extensions;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Labeling;
using PdfSharpCore.Drawing;

namespace IRI.Maptor.Core.Pdf;

/// <summary>
/// Decides where the feature labels of all the layers of a printed map go, with the placement
/// engine the screen uses: beside a point, inside a polygon, turned along a line, and never on
/// one another, across layers. It writes each label's place into the label; it draws nothing.
/// </summary>
internal static class PdfLabelLayout
{
    // px (1/96") -> points (1/72"): the engine counts in screen pixels, as the label sizes do
    private const double PxToPoint = 72.0 / 96.0;

    // the gap between a line and the label above it
    private const double LineGap = 2;

    /// <summary>
    /// Places the labels of the layers, given top layer first: it is placed first and so takes
    /// the room it needs. A layer without <see cref="PdfWriter.LayerPdfData.LabelPlacement"/> is
    /// left alone (its labels are drawn the old way, beside their anchors).
    /// </summary>
    public static void Place(IEnumerable<PdfWriter.LayerPdfData> layersTopFirst, MapPageTransform pageTransform, XRect area)
    {
        var width = area.Width / PxToPoint;

        var height = area.Height / PxToPoint;

        if (width < 1 || height < 1)
            return;

        // one for all the layers: this is what makes them keep clear of each other
        var placer = new LabelPlacer(width, height);

        var view = new BoundingBox(0, 0, width, height);

        Point ToPixels(Point point)
        {
            var page = pageTransform.ToPage(point);

            return new Point((page.X - area.X) / PxToPoint, (page.Y - area.Y) / PxToPoint);
        }

        foreach (var layer in layersTopFirst)
        {
            if (layer?.Labels is not { Count: > 0 } labels || layer.LabelPlacement is not { } placement)
                continue;

            var repeats = placement.LineRepeatDistance > 0 ? new RepeatedLabelFilter(placement.LineRepeatDistance) : null;

            foreach (var label in labels)
            {
                if (label is null)
                    continue;

                label.HasLayout = true;

                label.IsLeftOut = true;

                if (label.Glyphs is not { IsValid: true } || label.Anchor is null)
                    continue;

                var labelWidth = label.Glyphs.SourceWidth;

                var labelHeight = label.Glyphs.SourceHeight;

                var geometry = label.Geometry;

                var isArea = geometry is not null && (geometry.Type == GeometryType.Polygon || geometry.Type == GeometryType.MultiPolygon);

                var isLine = geometry is not null && (geometry.Type == GeometryType.LineString || geometry.Type == GeometryType.MultiLineString);

                double x, y, angle = 0;

                try
                {
                    if (placement.AutoPosition && isArea)
                    {
                        if (!PolygonLabelPoint.TryFind(geometry!.Transform(ToPixels), view, labelWidth, labelHeight, out x, out y))
                            continue;

                        if (!placer.TryPlace(x, y, labelWidth, labelHeight, placement, null, out var box))
                            continue;

                        (x, y) = ((box.XMin + box.XMax) / 2, (box.YMin + box.YMax) / 2);
                    }
                    else if (placement.AutoPosition && isLine && placement.FollowLine)
                    {
                        var path = LineLabelPath.Create(geometry!.Transform(ToPixels), view);

                        // a label longer than the visible line is left out: it would hang off its ends
                        if (path is null || !path.TryGetPosition(labelWidth, labelHeight / 2 + layer.LabelLineDistance + LineGap, out x, out y, out angle))
                            continue;

                        if (repeats?.IsRepeated(label.Text, x, y) == true || !placer.TryPlaceRotated(x, y, labelWidth, labelHeight, angle, placement))
                            continue;

                        repeats?.Add(label.Text, x, y);
                    }
                    else
                    {
                        var anchor = ToPixels(label.Anchor);

                        if (!placer.TryPlace(anchor.X, anchor.Y, labelWidth, labelHeight, placement, label.IsPoint ? layer.LabelPointDistance : (double?)null, out var box))
                            continue;

                        (x, y) = ((box.XMin + box.XMax) / 2, (box.YMin + box.YMax) / 2);
                    }
                }
                catch (Exception)
                {
                    // a damaged geometry loses its label, not the page's
                    continue;
                }

                label.IsLeftOut = false;

                label.PageCentre = new XPoint(area.X + x * PxToPoint, area.Y + y * PxToPoint);

                label.Angle = angle;
            }
        }
    }
}

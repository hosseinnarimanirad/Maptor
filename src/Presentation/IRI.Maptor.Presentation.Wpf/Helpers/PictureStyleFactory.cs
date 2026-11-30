using System;
using System.Windows.Media;

using IRI.Maptor.Core.Spatial.IO.Dxf;
using IRI.Maptor.Core.Persistence.Export;

namespace IRI.Maptor.Presentation.Wpf.Helpers;

/// <summary>
/// The picture style (SVG, EPS export) of a layer from its simple symbology: fill, line colour and width, and the
/// point symbol size. Only solid colours carry over; a gradient or image brush gives no colour (no fill, black line).
/// </summary>
public static class PictureStyleFactory
{
    public static PictureStyle FromSymbology(VisualParameters? symbology)
    {
        if (symbology is null)
            return PictureStyle.Default;

        var pointSize = symbology.PointSymbol?.SymbolWidth ?? 0;

        return new PictureStyle
        {
            FillColor = ToRgb(symbology.Fill, symbology.Opacity),
            StrokeColor = ToRgb(symbology.Stroke, symbology.Opacity),
            StrokeWidth = symbology.StrokeThickness > 0 ? symbology.StrokeThickness : 1,
            PointRadius = pointSize > 0 ? pointSize / 2 : 3,
        };
    }

    private static RgbColor? ToRgb(Brush? brush, double layerOpacity)
    {
        if (brush is not SolidColorBrush solid)
            return null;

        var alpha = solid.Color.A * solid.Opacity * (layerOpacity > 0 ? layerOpacity : 1);

        return new RgbColor(solid.Color.R, solid.Color.G, solid.Color.B, (byte)Math.Round(Math.Clamp(alpha, 0, 255)));
    }
}

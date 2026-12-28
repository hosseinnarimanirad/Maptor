using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace IRI.Maptor.Presentation.Wpf.Helpers;

/// <summary>
/// Writes WPF drawings as the pages of a PDF, one unit to a point. Texts become outlines, so they need no font to be read and
/// look as they do on the screen, but cannot be searched or copied. Solid brushes, pictures, clips and opacity are followed;
/// other brushes are left out.
/// </summary>
public static class DrawingPdfWriter
{
    /// <summary>In points; fine enough for a letter to stay smooth when enlarged.</summary>
    private const double Tolerance = 0.03;

    public static byte[] Write(IEnumerable<Drawing> pages, Size pageSize)
    {
        using var document = new PdfDocument();
        document.Options.CompressContentStreams = true;

        foreach (var drawing in pages)
        {
            var page = document.AddPage();
            page.Width = XUnit.FromPoint(pageSize.Width);
            page.Height = XUnit.FromPoint(pageSize.Height);

            using var graphics = XGraphics.FromPdfPage(page);

            Draw(graphics, drawing, Matrix.Identity, 1);
        }

        using var stream = new MemoryStream();
        document.Save(stream, false);

        return stream.ToArray();
    }

    private static void Draw(XGraphics graphics, Drawing drawing, Matrix matrix, double opacity)
    {
        switch (drawing)
        {
            case DrawingGroup group:
                var inner = group.Transform?.Value ?? Matrix.Identity;
                inner.Append(matrix);

                var state = graphics.Save();

                if (group.ClipGeometry is { } clip)
                    graphics.IntersectClip(ToPath(clip, inner));

                foreach (var child in group.Children)
                    Draw(graphics, child, inner, opacity * group.Opacity);

                graphics.Restore(state);
                break;

            case GlyphRunDrawing { GlyphRun: { } glyphs } text:
                Fill(graphics, glyphs.BuildGeometry(), text.ForegroundBrush, matrix, opacity);
                break;

            case GeometryDrawing { Geometry: { } geometry } shape:
                Fill(graphics, geometry, shape.Brush, matrix, opacity);

                if (shape.Pen is { Thickness: > 0 } pen)
                    Fill(graphics, geometry.GetWidenedPathGeometry(pen, Tolerance, ToleranceType.Absolute), pen.Brush, matrix, opacity);
                break;

            case ImageDrawing { ImageSource: BitmapSource bitmap } picture:
                var place = Rect.Transform(picture.Rect, matrix);

                using (var image = XImage.FromStream(new MemoryStream(ToPng(bitmap))))
                    graphics.DrawImage(image, place.X, place.Y, place.Width, place.Height);
                break;
        }
    }

    private static void Fill(XGraphics graphics, Geometry geometry, Brush? brush, Matrix matrix, double opacity)
    {
        if (brush is not SolidColorBrush solid || geometry.IsEmpty())
            return;

        var alpha = (int)Math.Round(solid.Color.A * solid.Opacity * opacity);

        if (alpha > 0)
            graphics.DrawPath(new XSolidBrush(XColor.FromArgb(alpha, solid.Color.R, solid.Color.G, solid.Color.B)), ToPath(geometry, matrix));
    }

    private static XGraphicsPath ToPath(Geometry geometry, Matrix matrix)
    {
        var placed = new GeometryGroup { FillRule = FillRule.Nonzero, Children = { geometry }, Transform = new MatrixTransform(matrix) };
        var flattened = placed.GetFlattenedPathGeometry(Tolerance, ToleranceType.Absolute);

        var path = new XGraphicsPath { FillMode = flattened.FillRule == FillRule.Nonzero ? XFillMode.Winding : XFillMode.Alternate };

        foreach (var figure in PdfDecorationHelper.ToMarkerFigures(flattened, p => new(p.X, p.Y)).Where(f => f.Points.Count > 2))
            path.AddPolygon(figure.Points.Select(p => new XPoint(p.X, p.Y)).ToArray());

        return path;
    }

    /// <summary>On white: a transparent picture is on paper here.</summary>
    private static byte[] ToPng(BitmapSource bitmap)
    {
        var visual = new DrawingVisual();
        var area = new Rect(0, 0, bitmap.PixelWidth, bitmap.PixelHeight);

        using (var context = visual.RenderOpen())
        {
            context.DrawRectangle(Brushes.White, null, area);
            context.DrawImage(bitmap, area);
        }

        var flat = new RenderTargetBitmap(bitmap.PixelWidth, bitmap.PixelHeight, 96, 96, PixelFormats.Pbgra32);
        flat.Render(visual);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(flat, PixelFormats.Bgr24, null, 0)));

        using var stream = new MemoryStream();
        encoder.Save(stream);

        return stream.ToArray();
    }
}

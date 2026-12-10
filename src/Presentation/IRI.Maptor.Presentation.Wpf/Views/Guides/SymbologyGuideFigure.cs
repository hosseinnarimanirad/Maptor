using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

using IRI.Maptor.Presentation.Wpf.Cartography.Legend;
using IRI.Maptor.Presentation.Wpf.Controls.Symbology.Sld;

using Strings = IRI.Maptor.Presentation.Core.Properties.Resources;

namespace IRI.Maptor.Presentation.Wpf.Controls;

/// <summary>
/// One figure of the symbology guide (Guides/Symbology*.xaml): a sample style (<see cref="SymbologyGuideSample"/>)
/// drawn by the renderer the map and the SLD editor's preview use, on a plain tile. So a figure is what the map
/// draws for that style, and it changes when the renderer does. A sample with a label gets it on top the way the
/// SLD editor's preview does: the editor's own sample word, drawn by <see cref="HaloTextBlock"/> (the picture leaves
/// labels out, as the preview's does). A picture only: it takes no input. Always left to right, so a figure looks the
/// same in a right-to-left page.
/// </summary>
public sealed class SymbologyGuideFigure : Border
{
    private const int TileWidth = 180;
    private const int TileHeight = 100;

    private readonly Image _image = new() { Width = TileWidth, Height = TileHeight, Stretch = Stretch.None };

    private readonly Canvas _canvas = new() { Width = TileWidth, Height = TileHeight };

    public SymbologyGuideFigure()
    {
        Width = TileWidth;
        Height = TileHeight;
        CornerRadius = new CornerRadius(6);
        BorderThickness = new Thickness(1);
        FlowDirection = FlowDirection.LeftToRight;
        ClipToBounds = true;
        SnapsToDevicePixels = true;
        HorizontalAlignment = HorizontalAlignment.Center;

        SetResourceReference(BackgroundProperty, "IRI.Maptor.Brushes.Surface.Canvas");
        SetResourceReference(BorderBrushProperty, "IRI.Maptor.Brushes.Surface.Border");

        _canvas.Children.Add(_image);

        Child = _canvas;

        Draw();
    }

    public SymbologyGuideSample Sample
    {
        get => (SymbologyGuideSample)GetValue(SampleProperty);
        set => SetValue(SampleProperty, value);
    }

    public static readonly DependencyProperty SampleProperty =
        DependencyProperty.Register(nameof(Sample), typeof(SymbologyGuideSample), typeof(SymbologyGuideFigure),
            new PropertyMetadata(SymbologyGuideSample.LineSimple, (d, _) => ((SymbologyGuideFigure)d).Draw()));

    private void Draw()
    {
        _image.Source = Render(Sample);

        while (_canvas.Children.Count > 1)
            _canvas.Children.RemoveAt(1);

        var label = SymbologyGuideSamples.LabelOf(Sample);

        if (label is null)
            return;

        var text = new HaloTextBlock
        {
            Text = Strings.sldEditor_preview_labelSample,
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = label.FontSize,
            FontWeight = label.IsBold ? FontWeights.Bold : FontWeights.Normal,
            Foreground = Brush(label.Color),
            HaloBrush = Brush(label.HaloColor),
            HaloWidth = label.HaloRadius * 2,
        };

        // centred on its place
        text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

        Canvas.SetLeft(text, TileWidth * label.X - text.DesiredSize.Width / 2);
        Canvas.SetTop(text, TileHeight * label.Y - text.DesiredSize.Height / 2);

        _canvas.Children.Add(text);
    }

    private static SolidColorBrush Brush(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));

        brush.Freeze();

        return brush;
    }

    /// <summary>The sample as a picture of the figure's size; null when its style cannot be read or drawn.</summary>
    public static ImageSource? Render(SymbologyGuideSample sample) => Render(sample, TileWidth, TileHeight);

    /// <summary>
    /// The sample as a picture of <paramref name="width"/> by <paramref name="height"/> pixels (the small pictures of the
    /// SLD editor's tips); null when its style cannot be read or drawn. The shape scales with the size, the line widths
    /// and marker sizes do not. Labels are left out. <paramref name="straight"/>: the legend's swatch shape (a line
    /// almost straight across) instead of the bent preview line, so a dash pattern or a line end reads in a short strip.
    /// </summary>
    public static ImageSource? Render(SymbologyGuideSample sample, int width, int height, bool straight = false)
    {
        try
        {
            var rule = SymbologyGuideSamples.RuleOf(sample);

            if (rule is null)
                return null;

            using var bitmap = straight
                ? LegendSwatchFactory.CreateSwatchBitmap(rule, new SldLegendOptions { SwatchWidth = width, SwatchHeight = height, SwatchPadding = 6 })
                : LegendSwatchFactory.CreatePreviewBitmap(rule, width, height);

            return SldLegendBuilder.ToFrozenBitmapImage(bitmap);
        }
        catch (Exception)
        {
            // a figure that cannot be drawn leaves its tile empty; the page still reads
            return null;
        }
    }
}

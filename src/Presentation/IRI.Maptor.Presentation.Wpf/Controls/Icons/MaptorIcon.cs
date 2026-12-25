using System;
using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;

namespace IRI.Maptor.Presentation.Wpf.Controls;

/// <summary>Preferred size in device-independent units. Explicit width and height take precedence.</summary>
public enum MaptorIconSize { Small = 16, Medium = 20, Large = 24, ExtraLarge = 32 }

/// <summary>Theme-aware vector glyph for a command or status. The host owns focus and interaction.</summary>
public sealed class MaptorIcon : FrameworkElement
{
    private static readonly ConcurrentDictionary<int, SolidLayer[]> Cache = new();

    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
        nameof(Kind), typeof(MaptorIconKind), typeof(MaptorIcon),
        new FrameworkPropertyMetadata(MaptorIconKind.None, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SizeProperty = DependencyProperty.Register(
        nameof(Size), typeof(MaptorIconSize), typeof(MaptorIcon),
        new FrameworkPropertyMetadata(MaptorIconSize.Small, FrameworkPropertyMetadataOptions.AffectsMeasure),
        value => Enum.IsDefined((MaptorIconSize)value));

    public static readonly DependencyProperty ForegroundProperty = Control.ForegroundProperty.AddOwner(
        typeof(MaptorIcon), new FrameworkPropertyMetadata(SystemColors.ControlTextBrush,
            FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    // Transparent backgrounds keep the whole status indicator available for tooltips.
    public static readonly DependencyProperty BackgroundProperty = Panel.BackgroundProperty.AddOwner(
        typeof(MaptorIcon), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public Brush? Background
    {
        get => (Brush?)GetValue(BackgroundProperty);
        set => SetValue(BackgroundProperty, value);
    }

    public MaptorIconKind Kind
    {
        get => (MaptorIconKind)GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public MaptorIconSize Size
    {
        get => (MaptorIconSize)GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    public Brush Foreground
    {
        get => (Brush)GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    // Tiny menu badges must fit their slot. A larger desired size makes WPF clip the glyph.
    protected override Size MeasureOverride(Size availableSize) =>
        new(Math.Min(availableSize.Width, (int)Size), Math.Min(availableSize.Height, (int)Size));

    protected override void OnRender(DrawingContext dc)
    {
        if (Background is Brush background)
            dc.DrawRectangle(background, null, new Rect(RenderSize));

        double side = Math.Min(ActualWidth, ActualHeight);
        var (small, regular, directional) = SolidCatalog.Lookup(Kind);
        if (side <= 0 || small < 0 || Foreground is not Brush brush)
            return;

        // WPF already mirrors the visual in RTL. Undo it for geographically fixed artwork.
        bool reverse = !directional && FlowDirection == FlowDirection.RightToLeft;
        double scale = side / 24;
        dc.PushTransform(new MatrixTransform(reverse ? -scale : scale, 0, 0, scale,
            (ActualWidth + (reverse ? side : -side)) / 2, (ActualHeight - side) / 2));
        foreach (var layer in Cache.GetOrAdd(side <= 18 ? small : regular, SolidCatalog.Create))
        {
            if (layer.Width == 0)
                dc.DrawGeometry(brush, null, layer.Shape);
            else
                dc.DrawGeometry(null, new Pen(brush, layer.Width)
                {
                    StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round,
                    LineJoin = PenLineJoin.Round
                }, layer.Shape);
        }
        dc.Pop();
    }
}

internal sealed class SolidLayer
{
    internal Geometry Shape { get; }
    internal double Width { get; }

    internal SolidLayer(string path, double width)
    {
        Shape = Geometry.Parse("F0 " + path);
        Shape.Freeze();
        Width = width;
    }
}

/// <summary>Creates a separate glyph for each Fluent Icon or LargeIcon property.</summary>
[MarkupExtensionReturnType(typeof(MaptorIcon))]
public sealed class SolidIconExtension : MarkupExtension
{
    public MaptorIconKind Kind { get; set; }
    public MaptorIconSize Size { get; set; } = MaptorIconSize.Small;

    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new MaptorIcon { Kind = Kind, Size = Size };
}

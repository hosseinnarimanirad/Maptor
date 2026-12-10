using System;
using System.Windows.Markup;

namespace IRI.Maptor.Presentation.Wpf.Controls;

/// <summary>
/// A small picture of a symbology sample, drawn by the map's renderer, for a tip of the SLD editor:
/// <c>Picture="{controls:SymbologyPicture LineDashed}"</c> on an <see cref="Models.InfoTipExample"/>. The same samples
/// as the guide's figures (<see cref="SymbologyGuideSamples"/>), so a tip and the guide show the same thing.
/// </summary>
[MarkupExtensionReturnType(typeof(System.Windows.Media.ImageSource))]
public sealed class SymbologyPictureExtension : MarkupExtension
{
    public SymbologyPictureExtension()
    {
    }

    public SymbologyPictureExtension(SymbologyGuideSample sample)
    {
        Sample = sample;
    }

    [ConstructorArgument("sample")]
    public SymbologyGuideSample Sample { get; set; }

    /// <summary>In pixels; the default suits a row of a tip.</summary>
    public int Width { get; set; } = 72;

    /// <summary>In pixels; the default suits a row of a tip.</summary>
    public int Height { get; set; } = 24;

    /// <summary>A line almost straight across (the legend's swatch) instead of the bent preview line: for dash patterns and line ends.</summary>
    public bool Straight { get; set; }

    public override object? ProvideValue(IServiceProvider serviceProvider) => SymbologyGuideFigure.Render(Sample, Width, Height, Straight);
}

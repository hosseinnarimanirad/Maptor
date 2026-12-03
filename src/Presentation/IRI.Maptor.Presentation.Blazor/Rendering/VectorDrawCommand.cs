namespace IRI.Maptor.Presentation.Blazor.Rendering;

/// <summary>
/// One layer's worth of geometry, already projected to screen pixels, as a single interop payload.
///
/// Paths are FLAT coordinate arrays ([x0,y0,x1,y1,…]) rather than arrays of point objects: the
/// JSON marshaling between WASM and JS is the bottleneck in a Blazor rendering loop, and a flat
/// double[] serialises to a bare number list instead of one object per vertex. A layer with 20k
/// vertices is the difference between one compact array and 20k tiny objects.
/// </summary>
public sealed class VectorDrawCommand
{
    public required string Key { get; init; }

    /// <summary>"point", "polyline" or "polygon" — tells the canvas how to stroke/fill the paths.</summary>
    public required string Kind { get; init; }

    public string Fill { get; init; } = "transparent";

    public string Stroke { get; init; } = "transparent";

    public double LineWidth { get; init; } = 1;

    /// <summary>Layer opacity, applied as globalAlpha over whatever alpha the colours carry.</summary>
    public double Alpha { get; init; } = 1;

    /// <summary>Radius in pixels for "point" kind; ignored otherwise.</summary>
    public double PointRadius { get; init; } = 4;

    /// <summary>Symbol for "point" kind: "circle", "square", "triangle", "star", "cross" or "x".</summary>
    public string PointShape { get; init; } = "circle";

    /// <summary>Dash and gap lengths in pixels, or null for a solid line.</summary>
    public double[]? Dash { get; init; }

    /// <summary>May be empty when the command only carries <see cref="Labels"/>.</summary>
    public required IReadOnlyList<double[]> Paths { get; init; }

    /// <summary>Label texts of the layer, written after every layer's shapes; null for none.</summary>
    public VectorLabelBatch? Labels { get; init; }
}

/// <summary>The labels of one layer, already placed in screen pixels.</summary>
/// <param name="Size">Text height in pixels.</param>
/// <param name="Color">CSS colour of the text.</param>
/// <param name="Items">Each label's centre and text.</param>
/// <param name="Font">CSS font-family, or null for the font of the page.</param>
public sealed record VectorLabelBatch(double Size, string Color, IReadOnlyList<VectorLabel> Items, string? Font = null);

/// <summary>One label: its centre, its text (lines separated by a line feed) and the angle (degrees, clockwise) it is turned by around that centre.</summary>
public readonly record struct VectorLabel(double X, double Y, string Text, double Angle = 0);

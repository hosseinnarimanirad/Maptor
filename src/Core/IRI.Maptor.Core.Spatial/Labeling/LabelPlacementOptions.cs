namespace IRI.Maptor.Core.Spatial.Labeling;

/// <summary>
/// How the labels of one symbolizer are placed: where a label sits against its feature's label
/// point, and what happens when that place is taken. Settings only; <see cref="LabelPlacer"/>
/// applies them.
/// </summary>
/// <remarks>
/// The anchor and the displacement follow SLD's PointPlacement: the anchor is the point of the
/// label box that sits on the label point, as fractions of the box (0,0 = its lower-left corner,
/// 1,1 = its upper-right), and the displacement moves the label in pixels, Y upwards.
/// </remarks>
public sealed class LabelPlacementOptions
{
    /// <summary>
    /// The position is chosen from the feature: beside a point (the other sides are tried when
    /// that one is taken), centred on a line or a polygon. The anchor and the displacement are
    /// not used. On by default.
    /// </summary>
    public bool AutoPosition { get; set; } = true;

    public double AnchorX { get; set; } = 0.5;

    public double AnchorY { get; set; } = 0.5;

    public double DisplacementX { get; set; }

    public double DisplacementY { get; set; }

    /// <summary>
    /// With a fixed position: when it is taken, the positions around the point are tried before
    /// the label is left out.
    /// </summary>
    public bool TryOtherPositions { get; set; }

    /// <summary>The label is drawn where it is asked for, whatever is there, and keeps no other label away.</summary>
    public bool AllowOverlap { get; set; }

    /// <summary>The free space, in pixels, a label keeps from the labels around it.</summary>
    public double Margin { get; set; } = 2;

    /// <summary>Centred on the label point and never left out: for labels whose points are already laid out (grid values).</summary>
    public static LabelPlacementOptions CreateExact() => new LabelPlacementOptions { AutoPosition = false, AllowOverlap = true };

    /// <summary>A fixed position; left out when it is taken.</summary>
    public static LabelPlacementOptions CreateFixed(double anchorX, double anchorY, double displacementX = 0, double displacementY = 0)
        => new LabelPlacementOptions
        {
            AutoPosition = false,
            AnchorX = anchorX,
            AnchorY = anchorY,
            DisplacementX = displacementX,
            DisplacementY = displacementY,
        };
}

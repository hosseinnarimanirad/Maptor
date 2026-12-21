namespace IRI.Maptor.Core.Spatial.Analysis;

/// <summary>
/// How closely straight segments must follow a curve when it is turned into points. Its one job is to hold
/// that tolerance and the standard values of it.
/// </summary>
public readonly struct CurveTolerance
{
    /// <summary>The points one arc may be given at most, whatever the deviation asks for.</summary>
    public const int DefaultMaxSegmentsPerArc = 10000;

    /// <summary>
    /// For analysis: 0.001 coordinate units, one millimetre when the coordinates are metres.
    /// </summary>
    public static CurveTolerance Analysis { get; } = new CurveTolerance(0.001);

    /// <param name="maxDeviation">The farthest a segment may be from the curve, in coordinate units; more than 0.</param>
    /// <param name="maxSegmentsPerArc">The limit on the segments of one arc; when it is reached the deviation is exceeded.</param>
    public CurveTolerance(double maxDeviation, int maxSegmentsPerArc = DefaultMaxSegmentsPerArc)
    {
        if (!(maxDeviation > 0) || double.IsInfinity(maxDeviation))
            throw new ArgumentOutOfRangeException(nameof(maxDeviation), maxDeviation, "The deviation must be a positive number.");

        if (maxSegmentsPerArc < 1)
            throw new ArgumentOutOfRangeException(nameof(maxSegmentsPerArc), maxSegmentsPerArc, "An arc needs at least one segment.");

        MaxDeviation = maxDeviation;
        MaxSegmentsPerArc = maxSegmentsPerArc;
    }

    public double MaxDeviation { get; }

    public int MaxSegmentsPerArc { get; }

    /// <summary>For drawing: half a pixel, given the size of a pixel in coordinate units.</summary>
    public static CurveTolerance ForDisplay(double unitsPerPixel) => new CurveTolerance(unitsPerPixel / 2);
}

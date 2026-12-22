namespace IRI.Maptor.Core.Spatial.Analysis;

/// <summary>
/// How closely straight segments must follow a curve when it is turned into points. Its one job is to hold
/// that tolerance and the standard values of it.
/// <para>
/// A tolerance is either one distance for every arc, or a share of each arc's radius held between a smallest
/// and a largest distance. The share gives every arc the same number of points for the same angle, whatever
/// its radius, so a wide arc does not get thousands of points.
/// </para>
/// </summary>
public readonly struct CurveTolerance
{
    /// <summary>The points one arc may be given at most, whatever the deviation asks for.</summary>
    public const int DefaultMaxSegmentsPerArc = 10000;

    /// <summary>
    /// For analysis and for the straight copy of a curve: one ten-thousandth of the arc's radius, not less than
    /// 0.001 and not more than 0.2 coordinate units (1 mm and 20 cm when the coordinates are metres). A full
    /// circle is 224 segments for any radius from 10 to 2,000. Exact length, area and extent are taken from the curve
    /// itself, never from these points.
    /// </summary>
    public static CurveTolerance Analysis { get; } = OfRadius(0.0001, 0.001, 0.2);

    /// <summary>
    /// The same share of the radius for coordinates in degrees, where 1 mm and 20 cm mean nothing: the share alone
    /// decides, between a billionth of a degree (about 0.1 mm on the ground) and one degree.
    /// </summary>
    public static CurveTolerance AnalysisInDegrees { get; } = OfRadius(0.0001, 1e-9, 1);

    /// <summary>One distance for every arc.</summary>
    /// <param name="maxDeviation">The farthest a segment may be from the curve, in coordinate units; more than 0.</param>
    /// <param name="maxSegmentsPerArc">The limit on the segments of one arc; when it is reached the deviation is exceeded.</param>
    public CurveTolerance(double maxDeviation, int maxSegmentsPerArc = DefaultMaxSegmentsPerArc)
        : this(0, maxDeviation, maxDeviation, maxSegmentsPerArc)
    {
    }

    private CurveTolerance(double radiusRatio, double minDeviation, double maxDeviation, int maxSegmentsPerArc)
    {
        if (!(maxDeviation > 0) || double.IsInfinity(maxDeviation))
            throw new ArgumentOutOfRangeException(nameof(maxDeviation), maxDeviation, "The deviation must be a positive number.");

        if (!(minDeviation > 0) || minDeviation > maxDeviation)
            throw new ArgumentOutOfRangeException(nameof(minDeviation), minDeviation, "The smallest deviation must be a positive number, not more than the largest.");

        if (!(radiusRatio >= 0) || double.IsInfinity(radiusRatio))
            throw new ArgumentOutOfRangeException(nameof(radiusRatio), radiusRatio, "The share of the radius must be a positive number.");

        if (maxSegmentsPerArc < 1)
            throw new ArgumentOutOfRangeException(nameof(maxSegmentsPerArc), maxSegmentsPerArc, "An arc needs at least one segment.");

        RadiusRatio = radiusRatio;
        MinDeviation = minDeviation;
        MaxDeviation = maxDeviation;
        MaxSegmentsPerArc = maxSegmentsPerArc;
    }

    /// <summary>
    /// A share of each arc's radius, held between two distances.
    /// </summary>
    /// <param name="radiusRatio">The farthest a segment may be from an arc, as a share of the arc's radius; more than 0.</param>
    /// <param name="minDeviation">Small arcs are not followed more closely than this, in coordinate units; more than 0.</param>
    /// <param name="maxDeviation">Wide arcs are never left by more than this, in coordinate units.</param>
    /// <param name="maxSegmentsPerArc">The limit on the segments of one arc; when it is reached the deviation is exceeded.</param>
    public static CurveTolerance OfRadius(double radiusRatio, double minDeviation, double maxDeviation, int maxSegmentsPerArc = DefaultMaxSegmentsPerArc)
    {
        if (!(radiusRatio > 0))
            throw new ArgumentOutOfRangeException(nameof(radiusRatio), radiusRatio, "The share of the radius must be a positive number.");

        return new CurveTolerance(radiusRatio, minDeviation, maxDeviation, maxSegmentsPerArc);
    }

    /// <summary>The share of an arc's radius a segment may leave it by; 0 when the tolerance is one distance.</summary>
    public double RadiusRatio { get; }

    /// <summary>The smallest deviation asked of any arc; the same as <see cref="MaxDeviation"/> when the tolerance is one distance.</summary>
    public double MinDeviation { get; }

    /// <summary>The farthest a segment may be from any arc, in coordinate units.</summary>
    public double MaxDeviation { get; }

    public int MaxSegmentsPerArc { get; }

    /// <summary>The farthest a segment may be from an arc of the given radius, in coordinate units.</summary>
    public double GetDeviation(double radius)
    {
        if (!(RadiusRatio > 0))
            return MaxDeviation;

        return Math.Max(MinDeviation, Math.Min(MaxDeviation, radius * RadiusRatio));
    }

    /// <summary>For drawing: half a pixel, given the size of a pixel in coordinate units.</summary>
    public static CurveTolerance ForDisplay(double unitsPerPixel) => new CurveTolerance(unitsPerPixel / 2);
}

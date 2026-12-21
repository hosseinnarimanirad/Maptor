using IRI.Maptor.Core.Common.Abstractions;
using IRI.Maptor.Core.Common.Primitives;

namespace IRI.Maptor.Core.Spatial.Primitives;

/// <summary>
/// The maths of one circular arc given by three points: where it starts, a point it passes through, and where
/// it ends (the way WKT's CIRCULARSTRING and SQL Server give an arc). That is its one job: centre, radius, sweep,
/// length, the area between arc and chord, extent, a point along it and the nearest point on it.
/// <para>
/// Coordinates are flat (a projected SRS); lengths are in coordinate units, angles in radians, counter-clockwise
/// positive. Three points on one line are the straight segment from start to end, also when the middle point lies
/// outside it, as in SQL Server; so is an arc flatter than the numbers can tell from a line, and one whose start
/// and end are the same point (a full circle is two arcs).
/// </para>
/// </summary>
public readonly struct CircularArc
{
    // Half the sweep below which the arc counts as straight. At this limit the arc leaves its chord by 2.5e-8 of
    // the chord's length, and the centre is 5 million chord lengths away, the most that still places a point on
    // the arc to about 1e-9 of the chord.
    private const double StraightTurnSine = 1e-7;

    // below this sweep, sweep - sin(sweep) is taken from its series: the subtraction loses its digits
    private const double SmallSweep = 0.05;

    private readonly double _startX, _startY, _middleX, _middleY, _endX, _endY, _centerX, _centerY;

    private CircularArc(double startX, double startY, double middleX, double middleY, double endX, double endY)
    {
        _startX = startX; _startY = startY;
        _middleX = middleX; _middleY = middleY;
        _endX = endX; _endY = endY;

        double ux = middleX - startX, uy = middleY - startY;
        double vx = endX - middleX, vy = endY - middleY;
        double chordX = endX - startX, chordY = endY - startY;

        double cross = ux * vy - uy * vx;
        double dot = ux * vx + uy * vy;
        double sides = Math.Sqrt(ux * ux + uy * uy) * Math.Sqrt(vx * vx + vy * vy);

        ChordLength = Math.Sqrt(chordX * chordX + chordY * chordY);

        if (sides == 0 || ChordLength == 0 || Math.Abs(cross) < StraightTurnSine * sides)
        {
            IsStraight = true;
            _centerX = double.NaN; _centerY = double.NaN;
            Radius = double.PositiveInfinity;
            StartAngle = 0;
            SweepAngle = 0;
            return;
        }

        IsStraight = false;

        // The turn from start-middle to middle-end is half the sweep (inscribed angle), with its sign.
        SweepAngle = 2 * Math.Atan2(cross, dot);

        // No trigonometry and no squared coordinates: everything is built from differences, so an arc far from
        // the origin (projected coordinates) keeps its digits.
        Radius = ChordLength * sides / (2 * Math.Abs(cross));

        double offset = dot / (2 * cross);          // centre = chord midpoint + left normal of the chord * offset
        _centerX = (startX + endX) / 2 - chordY * offset;
        _centerY = (startY + endY) / 2 + chordX * offset;

        StartAngle = Math.Atan2(startY - _centerY, startX - _centerX);
    }

    public static CircularArc FromThreePoints(IPoint start, IPoint middle, IPoint end)
        => new CircularArc(start.X, start.Y, middle.X, middle.Y, end.X, end.Y);

    public static CircularArc FromThreePoints(double startX, double startY, double middleX, double middleY, double endX, double endY)
        => new CircularArc(startX, startY, middleX, middleY, endX, endY);

    public Point Start => new Point(_startX, _startY);

    /// <summary>The point the arc was given through; any point of the arc, not necessarily its half-way point.</summary>
    public Point Middle => new Point(_middleX, _middleY);

    public Point End => new Point(_endX, _endY);

    /// <summary>True when the three points give no arc; the shape is then the segment from start to end.</summary>
    public bool IsStraight { get; }

    /// <summary>NaN when <see cref="IsStraight"/>.</summary>
    public Point Center => new Point(_centerX, _centerY);

    /// <summary>Positive infinity when <see cref="IsStraight"/>.</summary>
    public double Radius { get; }

    /// <summary>Direction from the centre to the start, in (-π, π].</summary>
    public double StartAngle { get; }

    /// <summary>Angle travelled from start to end, in (-2π, 2π): positive counter-clockwise; 0 when straight.</summary>
    public double SweepAngle { get; }

    public bool IsCounterClockwise => SweepAngle > 0;

    /// <summary>
    /// Where the given middle point is along the arc: 0 at the start, 1 at the end, 0.5 when it is half-way.
    /// For a straight arc it is the place of the point along the segment, held to 0..1.
    /// </summary>
    public double MiddleFraction
    {
        get
        {
            if (IsStraight)
            {
                double dx = _endX - _startX, dy = _endY - _startY;
                double squared = dx * dx + dy * dy;

                return squared > 0
                    ? Math.Max(0, Math.Min(1, ((_middleX - _startX) * dx + (_middleY - _startY) * dy) / squared))
                    : 0.5;
            }

            // The arc from the start to the middle is seen from the end under half its own angle.
            double ax = _startX - _endX, ay = _startY - _endY;
            double bx = _middleX - _endX, by = _middleY - _endY;

            return 2 * Math.Atan2(ax * by - ay * bx, ax * bx + ay * by) / SweepAngle;
        }
    }

    /// <summary>Straight distance from start to end.</summary>
    public double ChordLength { get; }

    public double Length => IsStraight ? ChordLength : Radius * Math.Abs(SweepAngle);

    /// <summary>
    /// The area between the arc and its chord, signed like a ring's area: positive for a counter-clockwise arc.
    /// A ring's signed area is the area of the polygon through its segment ends plus this value for each arc.
    /// </summary>
    public double SegmentArea
    {
        get
        {
            if (IsStraight)
                return 0;

            double s = SweepAngle;
            double s2 = s * s;

            double sweepMinusSine = Math.Abs(s) < SmallSweep
                ? s * s2 * (1.0 / 6 - s2 * (1.0 / 120 - s2 * (1.0 / 5040 - s2 / 362880)))
                : s - Math.Sin(s);

            return Radius * Radius / 2 * sweepMinusSine;
        }
    }

    /// <summary>The same arc travelled from end to start.</summary>
    public CircularArc Reverse() => new CircularArc(_endX, _endY, _middleX, _middleY, _startX, _startY);

    /// <summary>True when the direction <paramref name="angle"/> from the centre meets the arc.</summary>
    public bool ContainsAngle(double angle)
    {
        if (IsStraight)
            return false;

        double travelled = (angle - StartAngle) * Math.Sign(SweepAngle) % (2 * Math.PI);

        if (travelled < 0)
            travelled += 2 * Math.PI;

        // the end's own direction can come out a rounding step past the sweep
        const double slack = 1e-12;

        return travelled <= Math.Abs(SweepAngle) + slack || travelled >= 2 * Math.PI - slack;
    }

    /// <summary>
    /// The extent of the arc. It is wider than the extent of the three points wherever the arc passes the
    /// rightmost, topmost, leftmost or lowest point of its circle.
    /// </summary>
    public BoundingBox GetBoundingBox()
    {
        double xMin = Math.Min(_startX, _endX), xMax = Math.Max(_startX, _endX);
        double yMin = Math.Min(_startY, _endY), yMax = Math.Max(_startY, _endY);

        if (!IsStraight)
        {
            if (ContainsAngle(0)) xMax = Math.Max(xMax, _centerX + Radius);
            if (ContainsAngle(Math.PI / 2)) yMax = Math.Max(yMax, _centerY + Radius);
            if (ContainsAngle(Math.PI)) xMin = Math.Min(xMin, _centerX - Radius);
            if (ContainsAngle(-Math.PI / 2)) yMin = Math.Min(yMin, _centerY - Radius);
        }

        return new BoundingBox(xMin, yMin, xMax, yMax);
    }

    /// <summary>The point at a share of the length from the start: 0 is the start, 1 the end (values outside are held to them).</summary>
    public Point PointAt(double fraction)
    {
        if (!(fraction > 0))
            return Start;

        if (fraction >= 1)
            return End;

        if (IsStraight)
            return new Point(_startX + (_endX - _startX) * fraction, _startY + (_endY - _startY) * fraction);

        // Measured from the start, not from the centre: the chord from the start to the point is
        // 2 * radius * sin(angle / 2) long, and turned by half that angle from the arc's direction at the start.
        // A nearly straight arc has its centre millions of units away, and a point taken from there loses digits.
        double angle = SweepAngle * fraction;
        double reach = 2 * Radius * Math.Sin(Math.Abs(angle) / 2);
        double direction = Math.Atan2(_endY - _startY, _endX - _startX) - SweepAngle / 2 + angle / 2;

        return new Point(_startX + reach * Math.Cos(direction), _startY + reach * Math.Sin(direction));
    }

    /// <summary>The point at a distance along the arc from its start.</summary>
    public Point PointAtDistance(double distance)
    {
        double length = Length;

        return length > 0 ? PointAt(distance / length) : Start;
    }

    /// <summary>
    /// The point of the arc closest to <paramref name="point"/>, good to about 1e-16 of the radius (it is found
    /// from the centre).
    /// </summary>
    public Point NearestPoint(IPoint point)
    {
        if (IsStraight)
        {
            double dx = _endX - _startX, dy = _endY - _startY;
            double squared = dx * dx + dy * dy;

            return squared > 0
                ? PointAt(((point.X - _startX) * dx + (point.Y - _startY) * dy) / squared)
                : Start;
        }

        double fromCenterX = point.X - _centerX, fromCenterY = point.Y - _centerY;

        // from the centre itself every point of the arc is equally near
        if (fromCenterX == 0 && fromCenterY == 0)
            return Start;

        double angle = Math.Atan2(fromCenterY, fromCenterX);

        if (ContainsAngle(angle))
            return new Point(_centerX + Radius * Math.Cos(angle), _centerY + Radius * Math.Sin(angle));

        return SquaredDistance(point, _startX, _startY) <= SquaredDistance(point, _endX, _endY) ? Start : End;
    }

    public double DistanceTo(IPoint point)
    {
        var nearest = NearestPoint(point);

        return Math.Sqrt(SquaredDistance(point, nearest.X, nearest.Y));
    }

    private static double SquaredDistance(IPoint point, double x, double y)
        => (point.X - x) * (point.X - x) + (point.Y - y) * (point.Y - y);
}

using IRI.Maptor.Core.Common.Abstractions;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Analysis;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;

namespace IRI.Maptor.Core.Spatial.IO;

/// <summary>
/// What every reader does with a curve once it has read it. Its one job is the rule "a reader returns straight
/// geometry": the curve a format holds is turned into segments here, at one tolerance, so that no reader samples
/// an arc itself and none returns a curve type.
/// </summary>
internal static class CurveReading
{
    /// <summary>
    /// The straight geometry a reader returns for the curve it has read: within a ten-thousandth of each arc's
    /// radius, held between 1 mm and 20 cm for projected coordinates (<see cref="CurveTolerance.Analysis"/>).
    /// </summary>
    public static Geometry<T> ToStraight<T>(Geometry<T> curve) where T : IPoint, new()
        => curve.Linearize(ToleranceFor(curve.Srid));

    /// <summary>
    /// The points a reader puts in place of a cubic Bézier curve, which is never kept as a curve: its ends
    /// included, at the tolerance of <see cref="ToStraight"/>.
    /// </summary>
    public static List<Point> BezierToPoints(Point start, Point control1, Point control2, Point end, int srid)
        => CurveLinearizer.LinearizeBezier(start, control1, control2, end, ToleranceFor(srid));

    /// <summary>
    /// The points a reader puts in place of an arc of an ellipse, which is never kept as a curve; the parameters
    /// are those of <see cref="CurveLinearizer.LinearizeEllipticArc"/>.
    /// </summary>
    public static List<Point> EllipticArcToPoints(Point center, double semiMajor, double semiMinor, double rotation, double startAngle, double sweepAngle, int srid)
        => CurveLinearizer.LinearizeEllipticArc(center, semiMajor, semiMinor, rotation, startAngle, sweepAngle, ToleranceFor(srid));

    // only SRID 4326 is known to be in degrees
    private static CurveTolerance ToleranceFor(int srid)
        => srid == SridHelper.GeodeticWGS84 ? CurveTolerance.AnalysisInDegrees : CurveTolerance.Analysis;

    /// <summary>
    /// The points of an arc string with every full circle given as one arc (start and end on the same point)
    /// written as two half circles. PostGIS stores such an arc and reads it as the circle on the start and
    /// middle point as a diameter, drawn counter-clockwise; three points alone cannot say which way a full circle
    /// turns, and <see cref="CircularArc"/> takes them for a point. The list is returned as it is when it holds
    /// no such arc.
    /// </summary>
    public static List<T> MendFullCircles<T>(List<T> arcStringPoints) where T : IPoint, new()
    {
        List<T>? result = null;

        for (int i = 0; i + 2 < arcStringPoints.Count; i += 2)
        {
            T start = arcStringPoints[i], middle = arcStringPoints[i + 1], end = arcStringPoints[i + 2];

            bool isFullCircle = start.X == end.X && start.Y == end.Y && (start.X != middle.X || start.Y != middle.Y);

            if (isFullCircle && result is null)
                result = arcStringPoints.GetRange(0, i + 1);

            if (result is null)
                continue;

            if (isFullCircle)
            {
                // the quarter points: the radius to the start, turned a quarter to the left, and its opposite
                double centerX = (start.X + middle.X) / 2, centerY = (start.Y + middle.Y) / 2;
                double radiusX = start.X - centerX, radiusY = start.Y - centerY;

                result.Add(CurveLinearizer.Between(start, middle, 0.5, centerX - radiusY, centerY + radiusX));
                result.Add(middle);
                result.Add(CurveLinearizer.Between(middle, end, 0.5, centerX + radiusY, centerY - radiusX));
            }
            else
            {
                result.Add(middle);
            }

            result.Add(end);
        }

        return result ?? arcStringPoints;
    }
}

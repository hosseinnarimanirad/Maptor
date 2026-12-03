using System;
using System.Globalization;

using IRI.Maptor.Core.Common.Helpers;

namespace IRI.Maptor.Core.Spatial.Helpers.MapGrids;

/// <summary>
/// Turns a grid line's value into the text written beside it.
/// </summary>
/// <remarks>
/// <para>
/// The two families are written differently, and deliberately so.
/// </para>
/// <para>
/// A <strong>geodetic</strong> value follows the convention a printed sheet uses: spelled out once —
/// on the first line met along each edge, and again whenever the degree rolls over — with every line
/// after that carrying only the part that changed. <c>51°10′E</c>, then <c>20′ 30′ 40′</c>. It works
/// because the abbreviated form keeps its own unit mark, so a bare <c>30′</c> still reads as
/// minutes.
/// </para>
/// <para>
/// A <strong>metric</strong> value is written out in full on every line — <c>534000</c>. The same
/// sheet convention was tried here first (<c>⁵34⁰⁰⁰ mE</c> once, then <c>35 36 37</c>) and the user
/// rejected it: two bare digits with no unit and no anchor is a puzzle, not an abbreviation.
/// </para>
/// </remarks>
public static class MapGridLabelFormatter
{
    /// <summary>One arc-minute, in degrees.</summary>
    private const double OneMinute = 1.0 / 60.0;

    /// <summary>Tolerance for comparing a ladder interval against 1° or 1′, neither of which is exact in binary.</summary>
    private const double IntervalEpsilon = 1e-12;

    #region Geodetic

    /// <summary>
    /// A meridian's or parallel's value: <c>51°30′E</c> in full, <c>30′</c> abbreviated.
    /// </summary>
    /// <param name="degrees">The line's value, signed.</param>
    /// <param name="isLatitude">True for a parallel — decides N/S versus E/W.</param>
    /// <param name="interval">The grid interval in degrees; decides which part is the changing one.</param>
    /// <param name="full">
    /// True for the spelled-out form. At intervals of a whole degree or coarser the two forms are
    /// the same, because the degrees <em>are</em> the changing part.
    /// </param>
    public static string FormatGeodetic(double degrees, bool isLatitude, double interval, bool full)
    {
        if (double.IsNaN(degrees) || double.IsInfinity(degrees))
            return string.Empty;

        // Whole arc-seconds: every ladder step is an exact multiple of one, and rounding here
        // avoids the 59.999…″ artefacts a truncating split produces.
        var totalSeconds = (long)Math.Round(Math.Abs(degrees) * 3600.0);

        var d = totalSeconds / 3600;
        var m = (totalSeconds % 3600) / 60;
        var s = totalSeconds % 60;

        if (!full && interval < 1.0 - IntervalEpsilon)
        {
            return interval >= OneMinute - IntervalEpsilon
                ? m.ToString("00", CultureInfo.InvariantCulture) + DegreeHelper.minuteSign
                : s.ToString("00", CultureInfo.InvariantCulture) + DegreeHelper.secondSign;
        }

        var hemisphere = GetHemisphere(degrees, isLatitude);

        // Zero parts are dropped rather than printed: "51°E" beats "51°00′00″E" on a screen, and
        // the ladder guarantees the dropped parts really are zero.
        if (m == 0 && s == 0)
            return FormattableString.Invariant($"{d}°{hemisphere}");

        if (s == 0)
            return FormattableString.Invariant($"{d}°{m:00}{DegreeHelper.minuteSign}{hemisphere}");

        return FormattableString.Invariant($"{d}°{m:00}{DegreeHelper.minuteSign}{s:00}{DegreeHelper.secondSign}{hemisphere}");
    }

    /// <summary>
    /// Identifies the run of lines a geodetic value is abbreviated within: the lines that share the
    /// printed degrees (or minutes) above the changing digits. A label is spelled out in full
    /// whenever this differs from the previous line's.
    /// </summary>
    /// <remarks>
    /// At a whole-degree interval or coarser every line gets a distinct value here, which is the
    /// intended effect: there is nothing to abbreviate, so every label is written in full.
    /// </remarks>
    public static long GetGeodeticHighPart(double degrees, double interval)
    {
        if (double.IsNaN(degrees) || double.IsNaN(interval) || interval <= 0)
            return 0;

        if (interval >= 1.0 - IntervalEpsilon)
            return (long)Math.Round(degrees / interval);

        // Counted on the printed value, not the signed one. West and south the printed degrees grow
        // as the signed value falls, so flooring the signed value put 50°45′W in the same run as
        // 51°W and it was written as a bare 45′ right after it.
        var magnitude = Math.Abs(degrees) * (interval >= OneMinute - IntervalEpsilon ? 1.0 : 60.0);

        var whole = Math.Floor(magnitude + RunEpsilon);

        if (degrees >= 0)
            return (long)whole + 1;

        // The round line itself ends a run on this side of zero: 51°W is spelled out, and so is
        // the 50°45′W after it, because that one is read against 50° and not against 51°.
        var isRound = Math.Abs(magnitude - whole) <= RunEpsilon;

        return isRound ? -(2 * (long)whole + 1) : -(2 * (long)whole + 2);
    }

    /// <summary>Tolerance for telling a whole degree (or minute) from the line just short of it.</summary>
    private const double RunEpsilon = 1e-7;

    private static string GetHemisphere(double degrees, bool isLatitude)
    {
        if (degrees == 0)
            return string.Empty;

        return isLatitude
            ? (degrees < 0 ? "S" : "N")
            : (degrees < 0 ? "W" : "E");
    }

    #endregion

    #region Metric

    /// <summary>
    /// A projected grid line's value: the whole number of metres, grouped in thousands,
    /// <c>534,000</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Written out on every line, with no unit and no abbreviation. An earlier version followed the
    /// topographic-sheet convention — <c>⁵34⁰⁰⁰ mE</c> once per edge and then <c>35 36 37</c>, with
    /// the digits a sheet prints small set as Unicode superscripts — and the user rejected it on
    /// sight: abbreviating to two digits was the confusing part, not the length.
    /// </para>
    /// <para>
    /// Nothing distinguishes an easting from a northing in the text, because their positions already
    /// do: eastings are written along the bottom and top of the view, northings up the sides.
    /// </para>
    /// <para>
    /// Grouped in thousands, because a northing has seven digits and an unbroken <c>5260000</c> has
    /// to be counted to be read. A printed sheet solves the same problem with two sizes of digit;
    /// a separator is what plain text can do. Always a comma and always Latin digits, whatever the
    /// culture of the thread.
    /// </para>
    /// </remarks>
    /// <param name="value">The line's value in metres.</param>
    public static string FormatMetric(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
            return string.Empty;

        // The metric ladder stops at 10 m, so every line lands on a whole metre.
        return Math.Round(value).ToString("#,##0", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// How much of a metric value is the value, and how much only its scale: the number of leading
    /// characters of <paramref name="text"/> to write full size.
    /// </summary>
    /// <remarks>
    /// On a 10 km grid every value ends in four zeros. They say nothing a neighbouring line does
    /// not also say, so a printed sheet sets them small, and the eye reads <c>5,26</c> and
    /// <c>5,27</c>. The zeros are the ones the interval puts there, not the ones the value happens
    /// to end in: on that grid <c>5,300,000</c> splits after <c>5,30</c>, the same place as its
    /// neighbours. A separator inside the small part is small with it.
    /// </remarks>
    /// <param name="text">The value as <see cref="FormatMetric"/> wrote it.</param>
    /// <param name="interval">The spacing of the lines that carry values, in metres.</param>
    public static int GetMetricPrincipalLength(string text, double interval)
    {
        if (string.IsNullOrEmpty(text))
            return 0;

        if (!(interval >= 10) || double.IsInfinity(interval))
            return text.Length;

        // 10 000 -> 4, 20 000 -> 4, 500 -> 2.
        var zeros = (int)Math.Floor(Math.Log10(interval) + 1e-9);

        var index = text.Length;

        while (zeros > 0 && index > 0)
        {
            var character = text[index - 1];

            if (character == '0')
                zeros--;
            else if (character != ',')
                break;

            index--;
        }

        // The small part starts at a digit, and something is always left full size.
        while (index < text.Length && text[index] == ',')
            index++;

        var hasPrincipalDigit = false;

        for (var i = 0; i < index; i++)
            hasPrincipalDigit |= char.IsDigit(text[i]);

        return hasPrincipalDigit ? index : text.Length;
    }

    /// <summary>
    /// A metric value the way a chart's border writes it: the two digits that tell one line from
    /// the next full size, the digits before them and everything after them small.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The last large digit is the one the grid's interval steps in, and the large part is that
    /// digit and the one before it: on a 10 km grid northing 4 150 000 is small <c>4</c>, large
    /// <c>15</c>; on a 1 km grid small <c>41</c>, large <c>50</c>. So the convention of a chart of
    /// one scale follows a map of any scale. An interval of 2 or 5 steps in the same digit as 1.
    /// </para>
    /// <para>
    /// The full form, for the first value on an edge, adds what the others leave out: the zeros,
    /// and <c>mE</c> or <c>mN</c>. The letter names the axis, an easting or a northing, in either
    /// hemisphere. No thousands separator: the two sizes do the grouping.
    /// </para>
    /// </remarks>
    /// <param name="value">The line's value in metres.</param>
    /// <param name="interval">The spacing of the numbered lines, in metres.</param>
    /// <param name="isFull">True for the full form.</param>
    /// <param name="isNorthing">True for a northing, false for an easting.</param>
    /// <param name="principalStart">Where the large part begins in the text.</param>
    /// <param name="principalLength">How many characters the large part has.</param>
    public static string FormatMetricReference(double value, double interval, bool isFull, bool isNorthing, out int principalStart, out int principalLength)
    {
        principalStart = 0;
        principalLength = 0;

        if (double.IsNaN(value) || double.IsInfinity(value))
            return string.Empty;

        var rounded = Math.Round(value);

        var sign = rounded < 0 ? "-" : string.Empty;

        var digits = Math.Abs(rounded).ToString("0", CultureInfo.InvariantCulture);

        // 10 000 -> 4, 20 000 -> 4, 500 -> 2.
        var zeros = interval >= 10 && !double.IsInfinity(interval) ? (int)Math.Floor(Math.Log10(interval) + 1e-9) : 0;

        // A value with no digit above the interval's place (0, on the equator) is all large.
        var end = digits.Length > zeros ? digits.Length - zeros : digits.Length;

        var start = Math.Max(0, end - 2);

        var suffix = isFull ? digits.Substring(end) + (isNorthing ? "mN" : "mE") : string.Empty;

        // the sign goes with whatever comes first
        principalStart = start == 0 ? 0 : sign.Length + start;
        principalLength = sign.Length + end - principalStart;

        return sign + digits.Substring(0, end) + suffix;
    }

    #endregion

}

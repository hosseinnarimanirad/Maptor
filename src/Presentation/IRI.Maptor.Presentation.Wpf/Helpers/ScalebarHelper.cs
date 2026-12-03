using IRI.Maptor.Core.Common.Helpers;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace IRI.Maptor.Presentation.Wpf.Helpers;

public static class ScalebarHelper
{
    // consecutive ratios must stay <= 2.5 (max/min scalebar width ratio),
    // otherwise ChooseRoundScale finds no fitting length for some scales
    private static readonly List<double> _roundLengths =
        new List<double>()
        {
            0.1,        0.2,        0.5,        // meters
            1,          2,          5,          // meters
            10,         20,         50,         // meters
            100,        200,        500,        // meters
            1_000,      2_000,      5_000,      // 1k, 2k, 5k
            10_000,     20_000,     50_000,     // 10k, 20k, 50k
            100_000,    200_000,    500_000,    // 100k, 200k, 500k
            1_000_000,  2_000_000,  5_000_000,  // 1000k, 2000k, 5000k
            10_000_000, 20_000_000              // 10000k, 20000k
        };

    public static double GetUnitDistance(double dpiX) => ConversionHelper.InchToMeterFactor / dpiX;

    public static double ChooseRoundScale(double mapScale, double unitDistance)
    {
        if (mapScale <= 0 || double.IsInfinity(mapScale) || double.IsNaN(mapScale))
            return 0;

        var minScalebarWidth = 100; // in pixels
        var maxScalebarWidth = 250; // in pixels

        var minScreenLengthInMeter = minScalebarWidth * unitDistance;
        var maxScreenLengthInMeter = maxScalebarWidth * unitDistance;

        var minGroundLengthInMeter = minScreenLengthInMeter / mapScale;
        var maxGroundLengthInMeter = maxScreenLengthInMeter / mapScale;

        return _roundLengths.FirstOrDefault(l => l >= minGroundLengthInMeter && l <= maxGroundLengthInMeter);
    }

    public static double GetScalebarLength(double mapLength, double mapScale, double unitDistance)
    {
        return (mapLength * mapScale) / unitDistance;
    }

    public static string GetGroundLengthLabel(double groundLengthInMeter)
    {
        GetTickLabels(groundLengthInMeter, out _, out var end);

        return end;
    }

    /// <summary>
    /// The numbers of a ruler that runs from 0 to <paramref name="groundLengthInMeter"/>: the one at
    /// its middle and the one at its end. Both are in the end's unit (kilometres from 1000 m up), and
    /// only the end carries it: "0.5" and "1 km", "250" and "500 m". Latin digits, "." and ",".
    /// </summary>
    public static void GetTickLabels(double groundLengthInMeter, out string middle, out string end)
    {
        var isKilometer = groundLengthInMeter >= 1000;

        var length = isKilometer ? groundLengthInMeter / 1000.0 : groundLengthInMeter;

        const string format = "#,0.###";

        middle = (length / 2).ToString(format, CultureInfo.InvariantCulture);

        end = $"{length.ToString(format, CultureInfo.InvariantCulture)} {(isKilometer ? "km" : "m")}";
    }
}

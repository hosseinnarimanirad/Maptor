using IRI.Maptor.Core.Common.Model;
using IRI.Maptor.Core.Spatial.Model;
using IRI.Maptor.Core.Common.Helpers;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;


namespace IRI.Maptor.Core.Spatial.Helpers;

public static class WebMercatorUtility
{
    // 1401.03.16
    // There are 3 space
    // GROUND; WEB MERCATOR MAP; SCREEN
    // 
    private const int ImageSize = 256;

    public const double EarthRadius = 6378137;
    //private const double MinLatitude = -85.05112878;
    //private const double MaxLatitude = 85.05112878;
    //private const double MinLongitude = -180;
    //private const double MaxLongitude = 180;
    private const double EarthCircumference = 2 * Math.PI * EarthRadius;

    //
    static double MaxIsometricLatitude, MinIsometricLatitude, MaxAllowableLatitude;

    //
    public static List<ZoomScale> ZoomLevels;

    static readonly int minZoomLevel, maxZoomLevel;

    //Spherical
    static double _firstEccentricity = 0;

    static WebMercatorUtility()
    {
        MaxAllowableLatitude = 85.05112877822864;
        //MaxAllowableLatitude = 85.0;

        MaxIsometricLatitude = MapProjects.GeodeticLatitudeToIsometricLatitude(MaxAllowableLatitude, _firstEccentricity);

        MinIsometricLatitude = MapProjects.GeodeticLatitudeToIsometricLatitude(-MaxAllowableLatitude, _firstEccentricity);

        ZoomLevels = Enumerable.Range(1, 24).Reverse().Select(i => new ZoomScale(i, 591657550.50 / Math.Pow(2, i))).ToList();

        minZoomLevel = 1;

        maxZoomLevel = 24; 
    }



    // ********************************************** SCREEN (PIXEL) *************************************************
    /// <summary>
    /// In Pixel
    /// </summary>
    /// <param name="level">zoom level</param>
    /// <returns></returns>
    public static long CalculateScreenSize(int level)
    {
        if (level < 0 || level > 24)
            throw new ArgumentOutOfRangeException();

        return ImageSize * (long)Math.Pow(2, level);
    }

    /// <summary>
    /// In Pixel
    /// </summary>
    /// <param name="level"></param>
    /// <param name="webMercatorLength"></param>
    /// <returns></returns>
    public static double ToScreenLength(int level, double webMercatorLength)
    {
        return webMercatorLength * CalculateScreenSize(level) / EarthCircumference;
    }

    ////1399.06.26
    //public static System.Drawing.Size CalculateWindowSize(BoundingBox groundBoundingBox, int level, bool exactFit = false)
    //{
    //    var scale = GetGoogleMapScale(level);

    //    var marginFactor = exactFit ? 1.0 : 1.2;

    //    var width = groundBoundingBox.Width * scale * ConversionHelper.MeterToPixelFactor * marginFactor;

    //    var height = groundBoundingBox.Height * scale * ConversionHelper.MeterToPixelFactor * marginFactor;

    //    return new System.Drawing.Size((int)width, (int)height);
    //}

    // 1401.03.16
    public static System.Drawing.Size ToScreenSize(int level, BoundingBox webMercatorBoundingBox, bool exactFit = false)
    {
        var marginFactor = exactFit ? 1.0 : 1.2;

        var width = ToScreenLength(level, webMercatorBoundingBox.Width) * marginFactor;

        var height = ToScreenLength(level, webMercatorBoundingBox.Height) * marginFactor;

        return new System.Drawing.Size((int)width, (int)height);
    }



    // ********************************************** WebMercator ****************************************************
    /// <summary>
    /// Returns the length in WebMercator
    /// </summary>
    /// <param name="level">Google Zoom Level</param>
    /// <param name="screenLengthInPixel">In Pixel</param>
    /// <returns></returns>
    public static double ToWebMercatorLength(int level, double screenLengthInPixel)
    {
        return screenLengthInPixel * EarthCircumference / CalculateScreenSize(level);
    }


    // ********************************************** GROUND *********************************************************
    /// <summary>
    /// The ground resolution indicates the distance on the ground that’s represented by a single pixel in the map.
    ///  For example, at a ground resolution of 10 meters/pixel, each pixel represents a ground distance of 10 meters. 
    /// </summary>
    /// <param name="level">google zoom level</param>
    /// <param name="latitude">in degree</param>
    /// <returns>ground resolution in meter</returns>
    public static double CalculateGroundResolution(int level, double latitude)
    {
        // note: 
        // the latitude should be geocentric latitude not geodetic!

        // 1: 1 pixel
        return Math.Cos(latitude * Math.PI / 180.0) * ToWebMercatorLength(level, 1);
    }

    /// <summary>
    /// The distance on the earth equivalent to 1 pixel at the specific scale
    /// no need to consider the latitude effect as this mapScale is the true
    /// ground mapScale not webMercatorMapScale
    /// </summary>
    /// <param name="mapScale"></param>
    /// <returns></returns>
    public static double CalculateGroundResolution(double mapScale)
    {
        // 1 pixel * PixelToMeterFactor (meter) / mapScale
        return ConversionHelper.PixelToMeterFactor / mapScale;
    }




    // ********************************************** Map SCALE (GROUND) *********************************************
    /// <summary>
    /// The map scale indicates the ratio between map distance and ground distance, when measured in the same units.
    /// </summary>
    /// <param name="level"></param>
    /// <param name="latitude"></param>
    /// <returns></returns>
    public static double CalculateMapScale(int level, double latitude)
    {
        return 1.0 / (CalculateGroundResolution(level, latitude) * ConversionHelper.MeterToPixelFactor);
    }

    
    public static double WebMercatorScaleToMapScale(double webMercatorScale, double latitude)
    {
        return webMercatorScale / Math.Cos(latitude * Math.PI / 180.0);
    }


    // ********************************************** Google Zoom Level **********************************************
    /// <summary>
    /// In which scale this distance can be represented in one tile (256 pixel wide)
    /// </summary>
    /// <param name="webMercatorLength"></param>
    /// <param name="latitude">In Degree</param>
    /// <param name="screenWidth"></param>
    /// <returns></returns>
    public static int EstimateZoomLevel(double webMercatorLength/*, double latitude*/, double screenWidth)
    {
        //1 meter on ground ~ 3779.5 pixel (96 dpi)
        //1 pixel at 1/s scale ~ s/3779.5 meter on ground

        var scale = screenWidth * ConversionHelper.PixelToMeterFactor / webMercatorLength;

        return GetZoomLevel(scale);
    }

    public static int EstimateZoomLevel(BoundingBox webMercatorBoundingBox/*, double latitude*/, double screenWidth, double screenHeight)
    {
        var widthScale = screenWidth * ConversionHelper.PixelToMeterFactor / webMercatorBoundingBox.Width;

        var heightScale = screenHeight * ConversionHelper.PixelToMeterFactor / webMercatorBoundingBox.Height;

        var scale = Math.Min(widthScale, heightScale);

        return GetZoomLevel(scale);
    }

    //public static int GetZoomLevel(BoundingBox webMercatorBoundingBox, double screenWidth, double screenHeight)
    //{
    //    var scaleX = screenWidth / webMercatorBoundingBox.Width;

    //    var scaleY = screenHeight / webMercatorBoundingBox.Height;

    //    var screenSize = scaleX < scaleY ? screenWidth : screenHeight;

    //    return EstimateZoomLevel(Math.Max(webMercatorBoundingBox.Width, webMercatorBoundingBox.Height), /*35,*/ screenSize);

    //}

    public static int GetZoomLevel(double mapScale, double latitude = 0)
    {
        // a half level counts as the level above it (22.5 is 23), and so does one a hair under the half, which
        // is what a half level worked out from a scale may be: Math.Round would give 22 for 22.5 and 24 for 23.5
        var level = (int)Math.Floor(GetLevel(mapScale, latitude) + 0.5 + 1e-6);

        return AdjustLevel(level);
    }

    private static double GetLevel(double mapScale, double latitude)
    {
        return Math.Log(Math.Cos(latitude * Math.PI / 180.0) * EarthCircumference * ConversionHelper.MeterToPixelFactor / ImageSize * mapScale, 2);
    }

    /// <summary>
    /// The continuous (fractional) google zoom level of a map scale. Unlike <see cref="GetZoomLevel"/>
    /// the result is not rounded, so a scale halfway between level 13 and 14 returns 13.5.
    /// </summary>
    /// <param name="mapScale"></param>
    /// <param name="latitude">in degree</param>
    /// <returns></returns>
    public static double GetFractionalZoomLevel(double mapScale, double latitude = 0)
    {
        return GetLevel(mapScale, latitude);
    }

    /// <summary>
    /// The inverse of <see cref="GetFractionalZoomLevel"/>; the map scale at a fractional zoom level.
    /// </summary>
    /// <param name="level">fractional google zoom level</param>
    /// <param name="latitude">in degree</param>
    /// <returns></returns>
    public static double GetMapScaleAtFractionalLevel(double level, double latitude = 0)
    {
        return Math.Pow(2, level) * ImageSize /
            (Math.Cos(latitude * Math.PI / 180.0) * EarthCircumference * ConversionHelper.MeterToPixelFactor);
    }

    /// <summary>
    /// The next grid aligned fractional zoom level, where the grid subdivides each google zoom level
    /// into <paramref name="stepsPerLevel"/> equal steps. 1 means snapping to the google zoom levels
    /// themselves; higher values insert evenly spaced mid levels.
    /// The result is always the adjacent grid line, so a level that is off the grid (as a zoom to a
    /// region leaves behind) snaps onto the grid on the first step.
    /// </summary>
    /// <param name="currentLevel">current fractional google zoom level</param>
    /// <param name="zoomIn">true to move to the next level up, false for the next level down</param>
    /// <param name="stepsPerLevel">number of steps spanning one google zoom level</param>
    /// <returns></returns>
    public static double GetSteppedZoomLevel(double currentLevel, bool zoomIn, int stepsPerLevel)
    {
        var steps = Math.Max(1, stepsPerLevel);

        // position on the subdivided grid; grid lines are at integer values
        var gridPosition = currentLevel * steps;

        // the epsilon guards floating point noise: without it a level that sits a hair below a grid
        // line (26.9999999 for level 13.5 at 2 steps) would "advance" onto the line it is already on
        const double epsilon = 1e-6;

        var target = zoomIn ?
            Math.Floor(gridPosition + epsilon) + 1 :
            Math.Ceiling(gridPosition - epsilon) - 1;

        return target / steps;
    }


    #region Application Level

    public static int GetNextZoomLevel(int currentZoomLevel)
    {
        if (currentZoomLevel >= maxZoomLevel)
        {
            return maxZoomLevel;
        }

        return currentZoomLevel + 1;
    }

    public static int GetPreviousZoomLevel(int currentZoomLevel)
    {
        if (currentZoomLevel <= minZoomLevel)
        {
            return minZoomLevel;
        }

        return currentZoomLevel - 1;
    }

    public static double GetGoogleMapScale(int zoomLevel)
    { 
        return GetGoogleZoomScale(zoomLevel).Scale;

        //if (zoomLevel < minZoomLevel)
        //{
        //    return GetGoogleMapScale(minZoomLevel);
        //}
        //else if (zoomLevel > maxZoomLevel)
        //{
        //    return GetGoogleMapScale(maxZoomLevel);
        //}
        //else
        //{
        //    return ZoomLevels.Single(i => i.ZoomLevel == zoomLevel).Scale;
        //}
    }

    public static double GetGoogleMapScale(int zoomLevel, double? latitude)
    {
        var zoomScale = GetGoogleZoomScale(zoomLevel);

        return latitude is null ? zoomScale.Scale : zoomScale.GetScaleAt(latitude.Value);

        //if (latitude == null)
        //{
        //    return GetGoogleMapScale(zoomLevel);
        //}

        //if (zoomLevel < minZoomLevel)
        //{
        //    return GetGoogleMapScale(minZoomLevel, latitude);
        //}
        //else if (zoomLevel > maxZoomLevel)
        //{
        //    return GetGoogleMapScale(maxZoomLevel, latitude);
        //}
        //else
        //{
        //    return ZoomLevels.Single(i => i.ZoomLevel == zoomLevel).GetScaleAt(latitude.Value);
        //}
    }

    private static ZoomScale GetGoogleZoomScale(int zoomLevel)
    {
        zoomLevel = AdjustLevel(zoomLevel);

        return ZoomLevels.Single(i => i.ZoomLevel == zoomLevel);


        //if (zoomLevel < minZoomLevel)
        //{
        //    return GetGoogleZoomScale(minZoomLevel);
        //}
        //else if (zoomLevel > maxZoomLevel)
        //{
        //    return GetGoogleZoomScale(maxZoomLevel);
        //}
        //else
        //{
        //    return ZoomLevels.Single(i => i.ZoomLevel == zoomLevel);
        //}
    }


    private static int AdjustLevel(int level)
    {
        return Math.Clamp(level, minZoomLevel, maxZoomLevel);

        //if (level > maxZoomLevel)
        //{
        //    return maxZoomLevel;
        //}
        //else if (level < minZoomLevel)
        //{
        //    return minZoomLevel;
        //}
        //else
        //{
        //    return level;
        //}
    }

    public static ZoomScale GetUpperLevel(double scale, double latitude)
    {
        var level = AdjustLevel((int)Math.Floor(GetLevel(scale, latitude)));

        return ZoomLevels.Single(i => i.ZoomLevel == level);
    }

    public static ZoomScale GetLowerLevel(double scale, double latitude)
    {
        var level = AdjustLevel((int)Math.Ceiling(GetLevel(scale, latitude)));

        return ZoomLevels.Single(i => i.ZoomLevel == level);
    }

    public static double GetUpperLevel(double scale, List<double> availableInverseScales)
    {
        double inverseScale = 1.0 / scale;

        var temp = availableInverseScales.Where(z => z > inverseScale).OrderBy(z => z).ToList();

        return temp.Count() > 0 ? temp.First() : availableInverseScales.Max();
    }

    public static double GetLowerLevel(double scale, List<double> availableInverseScales)
    {
        double inverseScale = 1.0 / scale;

        var temp = availableInverseScales.Where(z => z < inverseScale).OrderBy(z => z).ToList();

        return temp.Count() > 0 ? temp.Last() : availableInverseScales.Min();
    }

    #endregion


    public static Point LatLonToImageNumber(double geocentricLatitude, double geocentricLongitude, int zoom)
    {
        var tempLongitude = geocentricLongitude % 360;

        if (tempLongitude >= 180)
        {
            tempLongitude -= 180;
        }
        else if (tempLongitude < -180)
        {
            tempLongitude += 360;
        }
        else
        {
            tempLongitude += 180;
        }

        //This is not the total number of images. It's the number of images per row/column
        int numberOfImages = (int)Math.Pow(2, zoom);

        var xUnit = 360.0 / numberOfImages;

        var yUnit = (MaxIsometricLatitude - MinIsometricLatitude) / numberOfImages;

        //yUnit = xUnit;

        var columnNumber = Math.Floor(tempLongitude / xUnit);

        var isoY = MapProjects.GeodeticLatitudeToIsometricLatitude(geocentricLatitude, _firstEccentricity);

        var rowNumber = isoY / yUnit;

        if (rowNumber < 0)
        {
            rowNumber = Math.Ceiling(-rowNumber) + Math.Ceiling(MaxIsometricLatitude / yUnit) - 1;
        }
        else
        {
            rowNumber = Math.Ceiling(MaxIsometricLatitude / yUnit) - Math.Ceiling(rowNumber);
        }

        return new Point(columnNumber, rowNumber);
    }

    public static List<TileInfo> GeodeticBoundingBoxToGoogleTileRegions(BoundingBox geodeticBoundingBox, int zoomLevel)
    {
        zoomLevel = AdjustLevel(zoomLevel);

        var clampedYMin = ClampLatitude(Math.Min(geodeticBoundingBox.YMin, geodeticBoundingBox.YMax));
        var clampedYMax = ClampLatitude(Math.Max(geodeticBoundingBox.YMin, geodeticBoundingBox.YMax));

        var normalizedMinLon = NormalizeLongitude(geodeticBoundingBox.XMin);
        var normalizedMaxLon = NormalizeLongitude(geodeticBoundingBox.XMax);

        if (IsWholeWorldLongitude(geodeticBoundingBox.XMin, geodeticBoundingBox.XMax))
        {
            return TileInfo.GetAllForLevel(zoomLevel);
        }

        var result = new List<TileInfo>();
        var seen = new HashSet<(int row, int col)>();

        foreach (var range in SplitLongitudeRanges(normalizedMinLon, normalizedMaxLon))
        {
            AddTilesForRange(
                lonMinInclusive: range.min,
                lonMaxInclusive: range.max,
                latMin: clampedYMin,
                latMax: clampedYMax,
                zoomLevel: zoomLevel,
                result: result,
                seen: seen);
        }

        return result;
    }

    public static List<TileInfo> WebMercatorBoundingBoxToGoogleTileRegions(BoundingBox webMercatorBoundingBox, int zoomLevel)
    {
        zoomLevel = AdjustLevel(zoomLevel);

        // Use raw WebMercator X to keep longitudinal span when viewport is panned
        // beyond +/-180 (wrapped world views). Transforming to geodetic first may clamp
        // both ends near +/-180 and collapse span to a single column.
        var rawMinLongitude = WebMercatorXToLongitude(webMercatorBoundingBox.XMin);
        var rawMaxLongitude = WebMercatorXToLongitude(webMercatorBoundingBox.XMax);

        if (Math.Abs(rawMaxLongitude - rawMinLongitude) >= 360.0 - 1E-6)
        {
            return TileInfo.GetAllForLevel(zoomLevel);
        }

        var topLeft = MapProjects.WebMercatorToGeodeticWgs84(webMercatorBoundingBox.TopLeft);
        var bottomRight = MapProjects.WebMercatorToGeodeticWgs84(webMercatorBoundingBox.BottomRight);
        var geographicBoundingBox = new BoundingBox(rawMinLongitude, bottomRight.Y, rawMaxLongitude, topLeft.Y);

        return GeodeticBoundingBoxToGoogleTileRegions(geographicBoundingBox, zoomLevel);
    }

    public static void WriteGeodeticBoundingBoxToGoogleTileRegions(string fileName, BoundingBox geodeticBoundingBox, int zoomLevel)
    {
        var lowerLeft = LatLonToImageNumber(geodeticBoundingBox.BottomRight.Y, geodeticBoundingBox.TopLeft.X, zoomLevel);

        var upperRight = LatLonToImageNumber(geodeticBoundingBox.TopLeft.Y, geodeticBoundingBox.BottomRight.X, zoomLevel);

        var result = new List<string>();

        result.Add("ZoomLevel ; RowNumber ;  ColumnNumber ; XMin ; XMax ; YMin ; YMax");

        File.AppendAllLines(fileName, result);

        for (int i = (int)lowerLeft.X; i <= upperRight.X; i++)
        {
            result = new List<string>();

            for (int j = (int)upperRight.Y; j <= lowerLeft.Y; j++)
            {
                var tile = new TileInfo(j, i, zoomLevel);

                result.Add($"{tile.ZoomLevel} ; {tile.RowNumber} ; {tile.ColumnNumber} ; {tile.GeodeticExtent.XMin} ; {tile.GeodeticExtent.XMax} ; {tile.GeodeticExtent.YMin} ; {tile.GeodeticExtent.YMax}");
            }

            File.AppendAllLines(fileName, result);
        }

    }

    public static void WriteWebMercatorBoundingBoxToGoogleTileRegions(string fileName, BoundingBox webMercatorBoundingBox, int zoomLevel)
    {
        var geographicBoundingBox = webMercatorBoundingBox.Transform(MapProjects.WebMercatorToGeodeticWgs84);

        WriteGeodeticBoundingBoxToGoogleTileRegions(fileName, geographicBoundingBox, zoomLevel);
    }

    public static BoundingBox GetWgs84ImageBoundingBox(int row, int column, int zoom)
    {
        int numberOfImages = (int)Math.Pow(2, zoom);

        var unit = 360.0 / numberOfImages;

        double minLongitude = column * unit;

        double maxLongitude = (column + 1) * unit;

        minLongitude = minLongitude - 180;

        maxLongitude = maxLongitude - 180;

        var yUnit = (MaxIsometricLatitude - MinIsometricLatitude) / numberOfImages;

        var maxTempRow = row;

        double minTempRow = row;

        if (row > numberOfImages / 2.0)
        {
            maxTempRow = (int)(row - numberOfImages / 2.0);

            minTempRow = maxTempRow + 1;

            yUnit *= -1;
        }
        else
        {
            maxTempRow = (int)(numberOfImages / 2.0) - row;

            minTempRow = maxTempRow - 1;
        }

        var latitude01 = MapProjects.IsometricLatitudeToGeodeticLatitude(maxTempRow * yUnit, _firstEccentricity);

        var latitude02 = MapProjects.IsometricLatitudeToGeodeticLatitude(minTempRow * yUnit, _firstEccentricity);

        double minLatitude, maxLatitude;

        if (latitude01 < latitude02)
        {
            minLatitude = latitude01;

            maxLatitude = latitude02;
        }
        else
        {
            minLatitude = latitude02;

            maxLatitude = latitude01;
        }

        //var min = Transformation.ChangeDatum(new Point(minLongitude, minLatitude), Ellipsoids.Sphere, Ellipsoids.WGS84);

        //var max = Transformation.ChangeDatum(new Point(maxLongitude, maxLatitude), Ellipsoids.Sphere, Ellipsoids.WGS84);

        //return new BoundingBox(min.X, min.Y, max.X, max.Y);

        return new BoundingBox(minLongitude, minLatitude, maxLongitude, maxLatitude);
    }

    private static double ClampLatitude(double latitude)
    {
        return Math.Clamp(latitude, -MaxAllowableLatitude, MaxAllowableLatitude);
    }

    private static double WebMercatorXToLongitude(double x)
    {
        return x / EarthRadius * 180.0 / Math.PI;
    }

    private static double NormalizeLongitude(double longitude)
    {
        var result = longitude % 360.0;

        if (result < -180.0)
        {
            result += 360.0;
        }
        else if (result >= 180.0)
        {
            result -= 360.0;
        }

        return result;
    }

    private static double ToTileSafeLongitude(double longitude, bool isUpperBound)
    {
        const double epsilon = 1E-10;

        // Keep explicit dateline bounds stable before normalization.
        // Otherwise +180 normalizes to -180 and collapses [min, 180] into an invalid range.
        if (isUpperBound && longitude >= 180.0 - epsilon)
        {
            return 180.0 - epsilon;
        }

        if (!isUpperBound && longitude <= -180.0)
        {
            return -180.0;
        }

        var normalized = NormalizeLongitude(longitude);

        if (isUpperBound && normalized >= 180.0 - epsilon)
        {
            return 180.0 - epsilon;
        }

        return normalized;
    }

    private static bool IsWholeWorldLongitude(double xMin, double xMax)
    {
        const double epsilon = 1E-8;
        var span = Math.Abs(xMax - xMin);

        if (span >= 360.0 - epsilon)
        {
            return true;
        }

        var normalizedMin = NormalizeLongitude(xMin);
        var normalizedMax = NormalizeLongitude(xMax);
        var wrappedSpan = normalizedMax >= normalizedMin
            ? normalizedMax - normalizedMin
            : (180.0 - normalizedMin) + (normalizedMax + 180.0);

        return wrappedSpan >= 360.0 - epsilon;
    }

    private static IEnumerable<(double min, double max)> SplitLongitudeRanges(double normalizedMin, double normalizedMax)
    {
        if (normalizedMin <= normalizedMax)
        {
            yield return (normalizedMin, normalizedMax);
            yield break;
        }

        yield return (normalizedMin, 180.0);
        yield return (-180.0, normalizedMax);
    }

    private static void AddTilesForRange(
        double lonMinInclusive,
        double lonMaxInclusive,
        double latMin,
        double latMax,
        int zoomLevel,
        List<TileInfo> result,
        HashSet<(int row, int col)> seen)
    {
        var lowerLeft = LatLonToImageNumber(latMin, ToTileSafeLongitude(lonMinInclusive, isUpperBound: false), zoomLevel);
        var upperRight = LatLonToImageNumber(latMax, ToTileSafeLongitude(lonMaxInclusive, isUpperBound: true), zoomLevel);

        int tileCount = 1 << zoomLevel;
        int minColumn = Math.Clamp((int)lowerLeft.X, 0, tileCount - 1);
        int maxColumn = Math.Clamp((int)upperRight.X, 0, tileCount - 1);
        int minRow = Math.Clamp((int)upperRight.Y, 0, tileCount - 1);
        int maxRow = Math.Clamp((int)lowerLeft.Y, 0, tileCount - 1);

        if (minColumn > maxColumn || minRow > maxRow)
        {
            return;
        }

        for (int column = minColumn; column <= maxColumn; column++)
        {
            for (int row = minRow; row <= maxRow; row++)
            {
                if (seen.Add((row, column)))
                {
                    result.Add(new TileInfo(row, column, zoomLevel));
                }
            }
        }
    }


}

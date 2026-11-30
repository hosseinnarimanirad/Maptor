using System;
using System.Threading.Tasks;

using IRI.Maptor.Extensions;
using IRI.Maptor.Core.GeoParquet;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.IO.Dxf;
using IRI.Maptor.Core.Spatial.IO.Eps;
using IRI.Maptor.Core.Spatial.IO.Svg;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;

namespace IRI.Maptor.Core.Persistence.Export;

/// <summary>
/// Writes a feature set to a file of any export format: GeoParquet, SVG and EPS here, every other format
/// through <see cref="FeatureSetExtensions.Export"/> (shapefile, KML, KMZ, DXF, GeoJSON, TopoJSON, Esri JSON).
/// GeoParquet lives here rather than there so the shapefile package does not depend on Parquet.
/// </summary>
public static class FeatureSetExporter
{
    /// <summary>The formats <see cref="ExportAsync"/> writes that <see cref="FeatureSetExtensions.Export"/> does not.</summary>
    public static bool IsHandledHere(DataSourceKind kind) => kind is DataSourceKind.GeoParquet or DataSourceKind.Svg or DataSourceKind.Eps;

    /// <summary>
    /// Projects <paramref name="featureSet"/> to <paramref name="targetSrs"/> and writes it. <paramref name="style"/>
    /// is used by the picture formats (SVG, EPS) only; null draws them plain.
    /// </summary>
    public static async Task ExportAsync(
        FeatureSet<Point> featureSet,
        string filePath,
        DataSourceKind kind,
        SrsBase targetSrs,
        bool? isLongitudeFirst = null,
        PictureStyle? style = null)
    {
        if (featureSet is null)
            return;

        // KML and KMZ write the features' style and region objects; every other format writes plain values only
        if (kind is not (DataSourceKind.Kml or DataSourceKind.Kmz))
            featureSet = ExportAttributes.WithPlainValues(featureSet);

        if (!IsHandledHere(kind))
        {
            await featureSet.Export(filePath, kind, targetSrs, isLongitudeFirst);
            return;
        }

        var projected = featureSet.Project(targetSrs);

        style ??= PictureStyle.Default;

        switch (kind)
        {
            case DataSourceKind.GeoParquet:
                await GeoParquetWriter.WriteFeaturesAsync(filePath, projected.Features);
                break;

            case DataSourceKind.Svg:
                SvgWriter.WriteFeaturesToFile(projected.Features, filePath, new SvgOptions
                {
                    FillColor = style.FillColor,
                    StrokeColor = style.StrokeColor ?? new RgbColor(0, 0, 0),
                    StrokeWidth = style.StrokeWidth,
                    PointCircleRadius = style.PointRadius,
                    CoordinatePrecision = 2,
                    PreserveFeatureAttributes = false,
                });
                break;

            case DataSourceKind.Eps:
                EpsWriter.WriteFeaturesToFile(projected.Features, filePath, new EpsOptions
                {
                    // PostScript has no transparency: a see-through fill is mixed with the white page
                    FillColor = style.FillColor is { } fill ? OnWhite(fill) : null,
                    StrokeColor = style.StrokeColor is { } stroke ? OnWhite(stroke) : null,
                    StrokeWidth = style.StrokeWidth,
                    PointRadius = style.PointRadius,
                    CoordinatePrecision = 2,
                    Title = featureSet.Title,
                    Creator = "Maptor",
                    PreserveFeatureAttributes = false,
                });
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(kind));
        }
    }

    private static RgbColor OnWhite(RgbColor color)
    {
        var a = color.A / 255.0;

        byte Mix(byte c) => (byte)Math.Round(c * a + 255 * (1 - a));

        return new RgbColor(Mix(color.R), Mix(color.G), Mix(color.B));
    }
}

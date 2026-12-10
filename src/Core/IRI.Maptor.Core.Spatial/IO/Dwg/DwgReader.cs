using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.IO.Cad;
using IRI.Maptor.Core.Spatial.IO.Dxf;
using IRI.Maptor.Core.Spatial.IO.Prj;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;

namespace IRI.Maptor.Core.Spatial.IO.Dwg;

/// <summary>
/// DWG (AutoCAD drawing) reader: turns a .dwg file into the same geometries and features the
/// <see cref="DxfReader"/> returns for the drawing saved as DXF. Read-only. Supported versions:
/// 2004 (AC1018), 2010 (AC1024), 2013 (AC1027) and 2018 (AC1032); other versions throw
/// <see cref="NotSupportedException"/>.
/// </summary>
public static class DwgReader
{
    /// <summary>
    /// Extracts preview data from a DWG file: the SRID kept in the file (0 when none) and up to
    /// maxSamplePoints coordinate pairs of the geometries <see cref="ReadFeatures(byte[], int?)"/> returns.
    /// </summary>
    public static async Task<DxfPreviewResult> GetPreviewAsync(string filePath, int maxSamplePoints = 50)
    {
        var content = await ReadFileAsync(filePath);

        var drawingReader = new DwgDrawingReader(content);
        var detectedSrid = DetectSrid(drawingReader);

        // the SRID only labels the geometries here; sample coordinates are the file's raw values
        var features = ReadFeatures(drawingReader, detectedSrid > 0 ? detectedSrid : SridHelper.GeodeticWGS84);

        return new DxfPreviewResult(detectedSrid, DxfReader.ExtractSamplePoints(features, maxSamplePoints));
    }

    public static async Task<List<Geometry<Point>>> ReadFromFile(string filePath, int? defaultSrid)
    {
        return Read(await ReadFileAsync(filePath), defaultSrid);
    }

    public static List<Geometry<Point>> Read(byte[] dwgContent, int? defaultSrid)
    {
        var features = ReadFeatures(dwgContent, defaultSrid);

        if (features.Count == 0)
            return [Geometry<Point>.Empty];

        return features.Select(f => f.Geometry).ToList();
    }

    public static async Task<List<DxfFeature>> ReadFeaturesFromFile(string filePath, int? defaultSrid)
    {
        return ReadFeatures(await ReadFileAsync(filePath), defaultSrid);
    }

    /// <summary>
    /// Reads DWG content into geometries carrying their CAD context (layer, entity type, resolved
    /// color, annotation flag). The SRID is the caller's when given, else the one kept in the
    /// file, else WGS84.
    /// </summary>
    public static List<DxfFeature> ReadFeatures(byte[] dwgContent, int? defaultSrid)
    {
        if (dwgContent == null || dwgContent.Length == 0)
            return [];

        var drawingReader = new DwgDrawingReader(dwgContent);

        // Use the SRID kept in the file only when the user did not provide one
        if (!defaultSrid.HasValue || defaultSrid == 0)
        {
            var detectedSrid = DetectSrid(drawingReader);

            if (detectedSrid > 0)
                defaultSrid = detectedSrid;
        }

        return ReadFeatures(drawingReader, defaultSrid ?? SridHelper.GeodeticWGS84);
    }

    /// <summary>
    /// True when the file starts with the tag of a DWG version this reader supports.
    /// </summary>
    public static bool IsSupported(byte[] dwgContent)
    {
        return Dwg2004Container.ReadVersionNumber(dwgContent) is 1018 or 1024 or 1027 or 1032;
    }

    private static List<DxfFeature> ReadFeatures(DwgDrawingReader drawingReader, int srid)
    {
        // blocks, annotation, colors and polygons with holes are the same for every CAD format
        return CadFeatureBuilder.Build(drawingReader.Read(srid), srid);
    }

    private static int DetectSrid(DwgDrawingReader drawingReader)
    {
        foreach (var wkt in drawingReader.FindCoordinateSystemTexts())
        {
            try
            {
                var srid = EsriPrjFile.Parse(wkt).Srid;

                if (srid > 0)
                    return srid;
            }
            catch
            {
                // not a coordinate system this library knows; keep looking
            }
        }

        return 0;
    }

    private static async Task<byte[]> ReadFileAsync(string filePath)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException("DWG file not found", filePath);

        return await File.ReadAllBytesAsync(filePath);
    }
}

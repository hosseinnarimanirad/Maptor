using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.GeoParquet;
using IRI.Maptor.Core.Spatial.Primitives;
using Xunit;

namespace IRI.Maptor.Tests.Spatial;

public class GeoParquetCrsTest
{
    // PROJJSON as GDAL and GeoPandas write it (shortened: only the members the reader looks at)
    private const string ProjJsonUtm39N =
        "{\"$schema\":\"https://proj.org/schemas/v0.7/projjson.schema.json\",\"type\":\"ProjectedCRS\"," +
        "\"name\":\"WGS 84 / UTM zone 39N\",\"id\":{\"authority\":\"EPSG\",\"code\":32639}}";

    [Theory]
    [InlineData(null, 4326)]                                    // left out: OGC:CRS84
    [InlineData("null", 4326)]                                  // unknown CRS: the default SRID
    [InlineData("\"EPSG:32639\"", 32639)]
    [InlineData("\"OGC:CRS84\"", 4326)]
    [InlineData(ProjJsonUtm39N, 32639)]
    [InlineData("{\"type\":\"GeographicCRS\",\"ids\":[{\"authority\":\"OGC\",\"code\":\"CRS84\"}]}", 4326)]
    public void GetSridFromMetadata_ReadsEveryCrsForm(string? crsJson, int expectedSrid)
    {
        var column = crsJson is null ? "{\"encoding\":\"WKB\"}" : $"{{\"encoding\":\"WKB\",\"crs\":{crsJson}}}";
        var json = $"{{\"version\":\"1.1.0\",\"primary_column\":\"geometry\",\"columns\":{{\"geometry\":{column}}}}}";

        // used to throw: crs was a string property and a PROJJSON object could not be read into it
        var metadata = JsonSerializer.Deserialize<GeoParquetMetadata>(json)!;

        Assert.Equal(expectedSrid, GeoParquetReader.GetSridFromMetadata(metadata, "geometry", defaultSrid: 4326));
    }

    [Theory]
    [InlineData(4326, null)]
    [InlineData(0, "null")]
    public void Create_WritesCrsBySpecification(int srid, string? expectedCrsJson)
    {
        var json = JsonSerializer.Serialize(GeoParquetMetadata.Create("geometry", srid));

        using var document = JsonDocument.Parse(json);
        var column = document.RootElement.GetProperty("columns").GetProperty("geometry");

        if (expectedCrsJson is null)
            Assert.False(column.TryGetProperty("crs", out _));
        else
            Assert.Equal(expectedCrsJson, column.GetProperty("crs").GetRawText());
    }

    [Theory]
    [InlineData(32639, "ProjectedCRS")]
    [InlineData(3857, "ProjectedCRS")]
    public void Create_WritesProjJsonForOtherSrids(int srid, string expectedType)
    {
        // the specification asks for PROJJSON; it used to be the text "EPSG:n"
        var json = JsonSerializer.Serialize(GeoParquetMetadata.Create("geometry", srid));

        using var document = JsonDocument.Parse(json);
        var crs = document.RootElement.GetProperty("columns").GetProperty("geometry").GetProperty("crs");

        Assert.Equal(JsonValueKind.Object, crs.ValueKind);
        Assert.Equal(expectedType, crs.GetProperty("type").GetString());
        Assert.Equal(srid, crs.GetProperty("id").GetProperty("code").GetInt32());

        // and it reads back as the same SRID
        var metadata = JsonSerializer.Deserialize<GeoParquetMetadata>(json)!;
        Assert.Equal(srid, GeoParquetReader.GetSridFromMetadata(metadata, "geometry", defaultSrid: 4326));
    }

    [Theory]
    [InlineData(4326)]
    [InlineData(32639)]
    public void WriteAndRead_KeepsSrid(int srid)
    {
        var path = Path.Combine(Path.GetTempPath(), $"maptor-geoparquet-{Guid.NewGuid():N}.parquet");

        try
        {
            var geometry = Geometry<Point>.Create(51.4, 35.7, srid);
            var features = new List<Feature<Point>> { new(geometry, new Dictionary<string, object> { ["name"] = "a" }) };

            GeoParquetWriter.WriteFeatures(path, features);
            var read = GeoParquetReader.ReadFeatures(path).ToList();

            Assert.Single(read);
            Assert.Equal(srid, read[0].TheGeometry.Srid);
            Assert.Equal(51.4, read[0].TheGeometry.Points![0].X);
        }
        finally
        {
            File.Delete(path);
        }
    }
}

using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Persistence.Export;
using IRI.Maptor.Core.ShapefileFormat;
using IRI.Maptor.Core.ShapefileFormat.Dbf;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;

namespace IRI.Maptor.Tests.Esri;

/// <summary>An exported shapefile must open again: a dbf field the readers refuse loses every feature.</summary>
public class ShapefileExportReadBackTest
{
    public ShapefileExportReadBackTest()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    [Fact]
    public async Task DateAndEmptyTextColumns_AreReadBack()
    {
        var folder = Directory.CreateTempSubdirectory("maptor_shp_").FullName;

        try
        {
            var date = new DateTime(2026, 5, 4, 10, 30, 0);

            var features = new List<Feature<Point>>
            {
                CreateLine(1, date),
                CreateLine(2, date),
                CreateLine(3, null),
            };

            var fileName = Path.Combine(folder, "lines.shp");

            await FeatureSetExporter.ExportAsync(
                FeatureSet<Point>.Create("lines", features), fileName, DataSourceKind.Shapefile, SrsBases.GeodeticWgs84);

            var fields = DbfFile.GetDbfSchema(Shapefile.GetDbfFileName(fileName), Encoding.ASCII);

            Assert.Equal('D', fields.Single(f => f.Name == "edited").Type);
            Assert.All(fields, f => Assert.True(f.Length > 0));

            var read = Shapefile.ReadAsFeature(fileName);

            Assert.Equal(3, read.Count);
            Assert.Equal(date.Date, read[0].Attributes["edited"]);
            Assert.Null(read[2].Attributes["edited"]);
            Assert.Equal(string.Empty, read[0].Attributes["code"]);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    private static Feature<Point> CreateLine(int id, DateTime? edited)
    {
        var points = new List<Point> { new(10 + id, 50), new(10.5 + id, 50.5) };

        return new Feature<Point>(
            Geometry<Point>.CreatePointOrLineString(points, 4326),
            new Dictionary<string, object> { ["id"] = id, ["code"] = string.Empty, ["edited"] = edited! }) { Id = id };
    }
}

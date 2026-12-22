using System.Globalization;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.IO.OgcSFA;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Tests.TheGeometry;

/// <summary>
/// WKT is written with a point as the decimal separator whatever the machine's language, so it must be read the
/// same way: a thread that runs in German or Persian reads the same numbers as one that runs in English.
/// </summary>
public class Geometry_WktCultureTest
{
    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    [InlineData("fr-FR")]
    [InlineData("fa-IR")]
    public void Wkt_IsReadTheSameInEveryCulture(string cultureName)
    {
        var before = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(cultureName);

            var line = Assert.IsType<Geometry<Point>>(WktReader.Parse("LINESTRING (51.4 35.7, 1234.5 -0.25)", 0));

            Assert.Equal(51.4, line.Points![0].X);
            Assert.Equal(35.7, line.Points[0].Y);
            Assert.Equal(1234.5, line.Points[1].X);
            Assert.Equal(-0.25, line.Points[1].Y);

            var point = Assert.IsType<Geometry<PointZ>>(SqlServerWktReader.Parse("POINT (500000.5 3950000.25 1200.5)", 0));

            Assert.Equal(500000.5, point.Points![0].X);
            Assert.Equal(1200.5, point.Points[0].Z);

            // and written the same, so what is written can be read back
            Assert.Equal("LINESTRING (51.4 35.7, 1234.5 -0.25)", line.AsWkt());
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }
}

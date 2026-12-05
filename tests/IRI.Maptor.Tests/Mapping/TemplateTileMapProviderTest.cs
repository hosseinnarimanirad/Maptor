using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;

using IRI.Maptor.Core.Spatial.Model;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.DataCatalog;
using IRI.Maptor.Presentation.Core.TileServices;
using IRI.Maptor.Presentation.Wpf.Models.DataCatalog;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// Base maps described by a tile address template: the template's rules, the provider made from it in its three
/// access modes, and the data catalog's entries of this kind.
/// </summary>
public class TemplateTileMapProviderTest
{
    // row 2, column 4, zoom 3
    private static readonly TileInfo _tile = new(2, 4, 3);

    [Fact]
    public void Template_FillsInColumnRowZoomAndServer()
    {
        var plain = TileUrlTemplate.Parse(" https://tiles.example.org/{z}/{x}/{y}.png ");

        Assert.Equal("https://tiles.example.org/3/4/2.png", plain.GetUrl(_tile));
        Assert.Equal(string.Empty, plain.Subdomains);

        // row before column, as ArcGIS and NASA GIBS write it
        Assert.Equal("https://tiles.example.org/tile/3/2/4", TileUrlTemplate.Parse("https://tiles.example.org/tile/{z}/{y}/{x}").GetUrl(_tile));

        var servers = TileUrlTemplate.Parse("https://{s}.example.org/{z}/{x}/{y}.png", "abc");
        var url = servers.GetUrl(_tile);

        Assert.Matches(@"^https://[abc]\.example\.org/3/4/2\.png$", url);
        Assert.Equal(url, servers.GetUrl(_tile));                           // the same tile, the same server

        var used = Enumerable.Range(0, 9).Select(i => servers.GetUrl(new TileInfo(0, i, 5))[8]).Distinct().Count();
        Assert.Equal(3, used);                                              // and every server is used
    }

    [Fact]
    public void Template_FillsInTheTileExtent_ForAWmsRequest()
    {
        var wms = TileUrlTemplate.Parse("https://maps.example.org/wms?service=WMS&version=1.1.1&request=GetMap&layers=a&styles=&format=image/png&srs=EPSG:3857&width=256&height=256&bbox={bbox}");

        // zoom 0: the whole Web Mercator square
        Assert.EndsWith("&bbox=-20037508.342789244,-20037508.342789244,20037508.342789244,20037508.342789244", wms.GetUrl(new TileInfo(0, 0, 0)));

        // zoom 1, row 0 (north), column 1 (east): the north-east quarter
        Assert.EndsWith("&bbox=0,0,20037508.342789244,20037508.342789244", wms.GetUrl(new TileInfo(0, 1, 1)));

        // row 2, column 4, zoom 3: 5 009 377 m wide, west edge on the Greenwich meridian
        var parts = wms.GetUrl(_tile).Split("bbox=")[1].Split(',').Select(v => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray();

        Assert.Equal(0, parts[0], 6);
        Assert.Equal(5009377.085697311, parts[1], 3);
        Assert.Equal(5009377.085697311, parts[2], 3);
        Assert.Equal(10018754.171394622, parts[3], 3);

        // the same tile as its neighbours see it: the edges meet exactly
        var east = wms.GetUrl(new TileInfo(2, 5, 3)).Split("bbox=")[1].Split(',');
        Assert.Equal(wms.GetUrl(_tile).Split("bbox=")[1].Split(',')[2], east[0]);

        // {bbox} can stand with the tile numbers, and a provider made from it works like any other
        Assert.Equal("https://maps.example.org/3/4/2?b=0", TileUrlTemplate.Parse("https://maps.example.org/{z}/{x}/{y}?b={bbox}").GetUrl(_tile)[..34]);

        var provider = new TemplateTileMapProvider("Someone", "Depth", wms);
        Assert.Contains("bbox=0,", provider.GetUrl(_tile));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("https://tiles.example.org/{z}/{x}.png", null)]            // no {y}
    [InlineData("https://tiles.example.org/{z}/{x}/{y}?key={apikey}", null)]
    [InlineData("https://{s}.example.org/{z}/{x}/{y}.png", null)]          // {s} without server names
    [InlineData("https://{s}.example.org/{z}/{x}/{y}.png", "a/b")]
    [InlineData("http://tiles.example.org/{z}/{x}/{y}.png", null)]         // not https
    [InlineData("file:///c:/tiles/{z}/{x}/{y}.png", null)]
    [InlineData("tiles/{z}/{x}/{y}.png", null)]
    public void Template_RefusesWhatIsNotATileAddress(string? template, string? subdomains)
    {
        Assert.Throws<FormatException>(() => TileUrlTemplate.Parse(template, subdomains));
        Assert.False(TileUrlTemplate.TryParse(template, subdomains, out var result));
        Assert.Null(result);
    }

    [Fact]
    public void Provider_HasItsOwnNames_AndSafeFolderNames()
    {
        var provider = new TemplateTileMapProvider("NASA", "Blue Marble", TileUrlTemplate.Parse("https://tiles.example.org/{z}/{x}/{y}.png"));

        Assert.Equal(BaseMapType.Custom, provider.Type);
        Assert.Equal("NASA", provider.Provider);
        Assert.Equal("Blue Marble", provider.MapType);
        Assert.Equal("NASA-Blue Marble", provider.Title);
        Assert.Equal("NASA-Blue Marble", provider.FullName);
        Assert.True(provider.Is("nasa-blue marble"));
        Assert.True(provider.AllowCache);

        // names that cannot be folders still give folders
        var odd = new TemplateTileMapProvider("U.S. Survey", @"a/b\c:d", TileUrlTemplate.Parse("https://tiles.example.org/{z}/{x}/{y}.png"));

        Assert.Equal("U.S. Survey", odd.Provider);
        Assert.Equal("U_S_ Survey", odd.ProviderEn);
        Assert.Equal("a_b_c_d", odd.MapTypeEn);

        // two maps are the same map when their names are
        Assert.Equal(provider, new TemplateTileMapProvider("NASA", "Blue Marble", TileUrlTemplate.Parse("https://other.example.org/{z}/{x}/{y}.png")));
        Assert.NotEqual(provider, odd);

        Assert.Throws<ArgumentException>(() => new TemplateTileMapProvider(" ", "Map", provider.Template));
        Assert.Throws<ArgumentException>(() => new TemplateTileMapProvider("Someone", "", provider.Template));
    }

    [Fact]
    public void Provider_GivesTheTileAddress_InEachAccessMode()
    {
        var provider = new TemplateTileMapProvider("NASA", "Blue Marble", TileUrlTemplate.Parse("https://tiles.example.org/{z}/{x}/{y}.png"));

        Assert.Equal(TileMapAccessMode.Internet, provider.Mode);
        Assert.Equal("https://tiles.example.org/3/4/2.png", provider.GetUrl(_tile));

        // the local network folder layout of the built-in base maps
        provider.ChangeMode(TileMapAccessMode.LocalNetwork, "http://maps.local/tiles", null);
        Assert.Equal("http://maps.local/tiles/NASA/Blue Marble/3/2/2_4.png", provider.GetUrl(_tile));

        // and the proxy application's request, with the real address inside
        provider.ChangeMode(TileMapAccessMode.ProxyApp, null, "http://proxy.local");
        Assert.Equal(
            "http://proxy.local/api/tile?url=https%3A%2F%2Ftiles.example.org%2F3%2F4%2F2.png&provider=NASA&mapType=Blue%20Marble&z=3&x=4&y=2",
            provider.GetUrl(_tile));

        provider.ChangeMode(TileMapAccessMode.Internet, null, null);
        Assert.Equal("https://tiles.example.org/3/4/2.png", provider.GetUrl(_tile));
    }

    [Fact]
    public void BuiltInProviders_KeepTheirNames()
    {
        // Provider, MapType and ChangeMode became virtual for the template provider: the built-in ones are unchanged
        var osm = TileMapProviderFactory.GetAll().First(p => p.Type == BaseMapType.OSM_OpenStreetMap);

        Assert.DoesNotContain("#", osm.FullName);
        Assert.EndsWith(".tile.openstreetmap.org/3/4/2.png", osm.GetUrl(_tile));
    }

    [Fact]
    public void BuiltInCatalog_TileEntries_AreWellFormed()
    {
        var entries = DataCatalog.LoadBuiltIn();
        var tiles = entries.Where(e => e.Tiles is not null).ToList();

        Assert.True(tiles.Count >= 5);

        var builtInNames = TileMapProviderFactory.GetAll().Select(p => p.FullName).ToList();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in tiles)
        {
            Assert.Null(entry.BaseMap);
            Assert.False(string.IsNullOrWhiteSpace(entry.Attribution), entry.Id);
            Assert.False(string.IsNullOrWhiteSpace(entry.Licence), entry.Id);

            // no key, token or account in the address
            Assert.DoesNotContain("key", entry.Tiles!.Url, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("token", entry.Tiles.Url, StringComparison.OrdinalIgnoreCase);

            var provider = new TemplateTileMapProvider(entry.Publisher, entry.Title, TileUrlTemplate.Parse(entry.Tiles.Url, entry.Tiles.Subdomains));

            // its own name: not a built-in base map's, not another entry's (the tile cache is keyed by it)
            Assert.DoesNotContain(provider.FullName, builtInNames, StringComparer.OrdinalIgnoreCase);
            Assert.True(names.Add(provider.FullName), entry.Id);

            Assert.True(new DataCatalogItem(entry).CanAddToMap, entry.Id);
        }

        // an entry has tiles or a built-in base map, never both
        Assert.DoesNotContain(entries, e => e.BaseMap is not null && e.Tiles is not null);
    }

    /// <summary>
    /// Asks every tile entry of the built-in catalog for one real tile. Uses the network, so it runs only with
    /// MAPTOR_NETWORK_TEST=1; otherwise it returns at once.
    /// </summary>
    [Fact]
    public async Task BuiltInCatalog_EveryTileEntry_AnswersWithAnImage()
    {
        if (Environment.GetEnvironmentVariable("MAPTOR_NETWORK_TEST") != "1")
            return;

        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("MaptorTests/1.0");

        foreach (var entry in DataCatalog.LoadBuiltIn().Where(e => e.Tiles is not null))
        {
            var provider = new TemplateTileMapProvider(entry.Publisher, entry.Title, TileUrlTemplate.Parse(entry.Tiles!.Url, entry.Tiles.Subdomains));

            using var response = await client.GetAsync(provider.GetUrl(_tile));

            Assert.True(response.IsSuccessStatusCode, $"{entry.Id}: {(int)response.StatusCode}");
            Assert.StartsWith("image/", response.Content.Headers.ContentType?.MediaType ?? string.Empty);
            Assert.True((await response.Content.ReadAsByteArrayAsync()).Length > 500, entry.Id);
        }
    }
}

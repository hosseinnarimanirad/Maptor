using System.Linq;

using IRI.Maptor.Presentation.Core.TileServices;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>The lists of base maps an application offers: each base map once.</summary>
public class TileMapProviderListTest
{
    [Fact]
    public void AllProviders_ListsEachBaseMapOnce()
    {
        var names = TileMapProviderFactory.GetAll().Select(provider => provider.FullName).ToList();

        Assert.NotEmpty(names);
        Assert.Equal(names.Distinct().Count(), names.Count);
    }

    [Fact]
    public void DefaultProviders_ListsEachBaseMapOnce()
    {
        var names = TileMapProviderFactory.GetDefault().Select(provider => provider.FullName).ToList();

        Assert.NotEmpty(names);
        Assert.Equal(names.Distinct().Count(), names.Count);
    }
}

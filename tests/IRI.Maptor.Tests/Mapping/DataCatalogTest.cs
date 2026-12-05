using System.Globalization;
using System.Linq;

using IRI.Maptor.Presentation.Core.DataCatalog;
using IRI.Maptor.Presentation.Core.Localization;
using IRI.Maptor.Presentation.Core.TileServices;
using IRI.Maptor.Presentation.Wpf.Models.DataCatalog;
using IRI.Maptor.Presentation.Wpf.ViewModels.Dialogs;
using IRI.Maptor.Tests.Common;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// The catalog of open data sources (<see cref="DataCatalog"/>, the list shipped with the library) and the rules of
/// its dialog (<see cref="DataCatalogDialogViewModel"/>).
/// </summary>
[Collection(WpfCollection.Name)]
public sealed class DataCatalogTest
{
    private const string TwoEntries = """
        [
          { "id": "streets", "title": "Street map", "publisher": "Someone", "category": "BaseMap", "mode": "Stream",
            "format": "XYZ tiles", "licence": "ODbL 1.0", "attribution": "© Someone", "homePage": "https://example.org/streets",
            "baseMap": "OSM_OpenStreetMap", "description": { "en": "Streets of the world.", "fa": "راه‌های جهان." } },
          { "id": "rivers", "title": "River file", "publisher": "Another", "category": "Reference", "mode": "Download",
            "format": "GeoPackage", "licence": "Public domain", "attribution": "Another", "homePage": "file:///c:/rivers",
            "description": { "en": "Rivers and lakes." } }
        ]
        """;

    [Fact]
    public void BuiltInCatalog_IsComplete()
    {
        var entries = DataCatalog.LoadBuiltIn();

        Assert.True(entries.Count >= 20);
        Assert.Equal(entries.Count, entries.Select(e => e.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());

        foreach (var entry in entries)
        {
            Assert.False(string.IsNullOrWhiteSpace(entry.Publisher), entry.Id);
            Assert.False(string.IsNullOrWhiteSpace(entry.Format), entry.Id);
            Assert.False(string.IsNullOrWhiteSpace(entry.Licence), entry.Id);
            Assert.False(string.IsNullOrWhiteSpace(entry.Attribution), entry.Id);
            Assert.StartsWith("https://", entry.HomePage);
            Assert.False(string.IsNullOrWhiteSpace(entry.Description["en"]), entry.Id);
            Assert.False(string.IsNullOrWhiteSpace(entry.Description["fa"]), entry.Id);
        }
    }

    [Fact]
    public void BuiltInCatalog_BaseMapEntries_AreBuiltInBaseMaps()
    {
        var known = TileMapProviderFactory.GetAll().Select(p => p.Type).ToHashSet();

        var baseMaps = DataCatalog.LoadBuiltIn().Where(e => e.BaseMap is not null).ToList();

        Assert.NotEmpty(baseMaps);
        Assert.All(baseMaps, e => Assert.Contains(e.BaseMap!.Value, known));
        Assert.All(baseMaps, e => Assert.Equal(DataCatalogMode.Stream, e.Mode));

        // base maps whose servers ask for a key or an access token are not offered
        var needKey = new[]
        {
            IRI.Maptor.Presentation.Core.BaseMapType.Mapbox_Comic, IRI.Maptor.Presentation.Core.BaseMapType.Mapbox_Satellite,
            IRI.Maptor.Presentation.Core.BaseMapType.OSM_MapyTourist, IRI.Maptor.Presentation.Core.BaseMapType.OSM_MapyWinter,
            IRI.Maptor.Presentation.Core.BaseMapType.OSM_StamenWatercolor,
        };

        Assert.All(baseMaps, e => Assert.DoesNotContain(e.BaseMap!.Value, needKey));
    }

    [Fact]
    public void Parse_LeavesOutEntriesWithoutIdOrTitle_AndRepeatedIds()
    {
        var entries = DataCatalog.Parse("""
            [
              { "id": "a", "title": "First" },
              { "id": "A", "title": "Same id again" },
              { "id": "", "title": "No id" },
              { "id": "b" },
              // comments and a trailing comma are allowed
              { "id": "c", "title": "Third", "category": "Energy", "mode": "Feed" },
            ]
            """);

        Assert.Equal(new[] { "a", "c" }, entries.Select(e => e.Id));
        Assert.Equal("First", entries[0].Title);
        Assert.Equal(DataCatalogCategory.Energy, entries[1].Category);
        Assert.Equal(DataCatalogMode.Feed, entries[1].Mode);
    }

    [Fact]
    public void Description_FallsBackFromCultureToLanguageToEnglish()
    {
        var entries = DataCatalog.Parse(TwoEntries);

        Assert.Equal("راه‌های جهان.", entries[0].GetDescription(CultureInfo.GetCultureInfo("fa-IR")));
        Assert.Equal("Streets of the world.", entries[0].GetDescription(CultureInfo.GetCultureInfo("fr")));
        Assert.Equal("Rivers and lakes.", entries[1].GetDescription(CultureInfo.GetCultureInfo("fa-IR")));
        Assert.Equal(string.Empty, new DataCatalogEntry().GetDescription(CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Dialog_OffersAddOnlyForBaseMaps_AndWebPageOnlyForHttpAddresses()
    {
        var dialog = new DataCatalogDialogViewModel(DataCatalog.Parse(TwoEntries));

        var streets = dialog.Items.Single(i => i.Entry.Id == "streets");
        var rivers = dialog.Items.Single(i => i.Entry.Id == "rivers");

        dialog.SelectedItem = streets;
        Assert.True(dialog.AddToMapCommand.CanExecute(null));
        Assert.True(dialog.OpenWebPageCommand.CanExecute(null));
        Assert.False(dialog.ShowsNotYetHint);

        // not a base map, and its address is not http(s): nothing is ever started for it
        dialog.SelectedItem = rivers;
        Assert.False(dialog.AddToMapCommand.CanExecute(null));
        Assert.False(dialog.OpenWebPageCommand.CanExecute(null));
        Assert.True(dialog.ShowsNotYetHint);

        dialog.AddToMapCommand.Execute(null);
        Assert.Null(dialog.Result);

        dialog.SelectedItem = streets;
        dialog.AddToMapCommand.Execute(null);
        Assert.Equal("streets", dialog.Result!.Entry.Id);
        Assert.Null(dialog.Result.FilePath);
        Assert.True(dialog.DialogResult);
    }

    [Fact]
    public void Dialog_FiltersBySearchTextAndCategory_AndKeepsTheSelectionListed()
    {
        var dialog = new DataCatalogDialogViewModel(DataCatalog.Parse(TwoEntries));

        // "All" and the two categories that have an entry
        Assert.Equal(3, dialog.Categories.Count);
        Assert.Null(dialog.Categories[0].Category);
        Assert.Equal("streets", dialog.SelectedItem!.Entry.Id);

        dialog.SearchText = "geopackage";
        Assert.Equal(new[] { "rivers" }, dialog.View.Cast<DataCatalogItem>().Select(i => i.Entry.Id));
        Assert.Equal("rivers", dialog.SelectedItem!.Entry.Id);

        dialog.SearchText = "nothing like this";
        Assert.Empty(dialog.View.Cast<DataCatalogItem>());
        Assert.Null(dialog.SelectedItem);
        Assert.False(dialog.AddToMapCommand.CanExecute(null));

        dialog.SearchText = "";
        dialog.SelectedCategory = dialog.Categories.Single(c => c.Category == DataCatalogCategory.BaseMap);
        Assert.Equal(new[] { "streets" }, dialog.View.Cast<DataCatalogItem>().Select(i => i.Entry.Id));

        Assert.Equal(string.Format(LocalizationManager.Instance["dialog_dataCatalog_count"], 1, 2), dialog.StatusText);
    }

    [Fact]
    public void Dialog_HasATextForEveryCategoryAndMode()
    {
        foreach (var category in Enum.GetValues<DataCatalogCategory>())
            Assert.DoesNotContain("dialog_dataCatalog", LocalizationManager.Instance[DataCatalogItem.CategoryKey(category)]);

        foreach (var mode in Enum.GetValues<DataCatalogMode>())
        {
            var item = new DataCatalogItem(new DataCatalogEntry { Id = "x", Title = "x", Mode = mode });

            Assert.False(string.IsNullOrWhiteSpace(item.ModeText));
            Assert.DoesNotContain("dialog_dataCatalog", item.ModeText);
        }
    }

    /// <summary>
    /// The dialog's view loads (every style and converter it names exists) and lays out with the built-in catalog.
    /// With <c>MAPTOR_UI_TEST_SHOTS</c> set to a folder, a picture of it is saved there.
    /// </summary>
    [Fact]
    public void DialogView_LoadsAndLaysOut()
    {
        WpfTestHost.Run(() =>
        {
            // The shared dictionaries are cached per thread-bound instance; a dictionary made on an earlier test's
            // thread cannot be used on this one (as in ImportOptionsDialogViewTest).
            var cache = typeof(IRI.Maptor.Presentation.Wpf.Helpers.SharedResourceDictionary)
                .GetField("_cache", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
                .GetValue(null) as System.Collections.IDictionary;

            lock (cache!)
                cache.Clear();

            WpfTestHost.EnsureMahAppsResources();

            // The window's own Style is looked up before its Resources exist, so it comes from the application,
            // as in the apps.
            var styles = new Uri("pack://application:,,,/IRI.Maptor.Presentation.Wpf;component/Assets/Styles/Controls.All.xaml", UriKind.Absolute);
            System.Windows.Application.Current.Resources.MergedDictionaries.Add(new System.Windows.ResourceDictionary { Source = styles });

            // with a library (an empty folder that is never written to) the download rows are there too
            using var client = new System.Net.Http.HttpClient();

            var dialog = new DataCatalogDialogViewModel(
                DataCatalog.LoadBuiltIn(),
                new LocalDataLibrary(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "maptor-catalog-view-" + Guid.NewGuid().ToString("N"))),
                new FileDownloader(client));

            dialog.SelectedItem = dialog.Items.First(i => i.HasDownloads);

            var view = new IRI.Maptor.Presentation.Wpf.Controls.Dialogs.DataCatalogDialogView { DataContext = dialog };

            var content = (System.Windows.FrameworkElement)view.Content;
            var size = new System.Windows.Size(860, 540);

            content.Measure(size);
            content.Arrange(new System.Windows.Rect(size));
            content.UpdateLayout();

            Assert.True(content.ActualHeight > 0);

            var folder = Environment.GetEnvironmentVariable("MAPTOR_UI_TEST_SHOTS");

            if (string.IsNullOrWhiteSpace(folder))
                return;

            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(860, 540, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            var visual = new System.Windows.Media.DrawingVisual();

            using (var context = visual.RenderOpen())
            {
                context.DrawRectangle(System.Windows.Media.Brushes.White, null, new System.Windows.Rect(size));
                context.DrawRectangle(new System.Windows.Media.VisualBrush(content), null, new System.Windows.Rect(size));
            }

            bitmap.Render(visual);

            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));

            System.IO.Directory.CreateDirectory(folder);

            using var file = System.IO.File.Create(System.IO.Path.Combine(folder, "data-catalog-dialog.png"));
            encoder.Save(file);
        });
    }
}

using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Media;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Persistence.DataSources;
using IRI.Maptor.Core.Spatial.IO.Dxf;
using IRI.Maptor.Core.Spatial.IO.OgcSFA;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;
using IRI.Maptor.Extensions;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Models;
using IRI.Maptor.Presentation.Wpf;
using IRI.Maptor.Presentation.Wpf.Cartography.Symbologies;
using IRI.Maptor.Presentation.Wpf.Controls.Dialogs;
using IRI.Maptor.Presentation.Wpf.Helpers;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Services;
using IRI.Maptor.Presentation.Wpf.ViewModels;
using IRI.Maptor.Presentation.Wpf.ViewModels.Dialogs;
using IRI.Maptor.Tests.Common;

using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>"Export to CAD": layers of the map into one DXF file. Made-up shapes in Germany (UTM zone 33 north).</summary>
[Collection(WpfCollection.Name)]
public sealed class CadExportTest : IDisposable
{
    private const double Scale = 1 / 5000.0;

    // Web Mercator metres
    private const double PixelSize = 1.3;

    private readonly string _file = Path.Combine(Path.GetTempPath(), "maptor-cad-" + Guid.NewGuid().ToString("N") + ".dxf");

    public void Dispose() => File.Delete(_file);

    private static readonly SrsBase _utm = SridHelper.AsSrsBase(SridHelper.GetUtmSrid(33));

    private static Feature<Point> Feature(string wkt, string name)
        => new((Geometry<Point>)WktReader.Parse(wkt, SridHelper.WebMercator), new Dictionary<string, object> { ["name"] = name });

    private static VectorLayer Layer(string name, IEnumerable<ISymbolizer> symbolizers, params Feature<Point>[] features)
        => new(name, new MemoryDataSource(features), symbolizers.ToList(), LayerType.VectorLayer, RenderMode.Default, RasterizationMethod.GdiPlus, ScaleInterval.All);

    private static SimpleSymbolizer Style(Brush? fill, Brush? stroke) => new(new VisualParameters(fill, stroke, 3, 1));

    private static LabelSymbolizer Labels(double maxDenominator = double.PositiveInfinity)
    {
        var parameters = VisualParameters.CreateLabel(ScaleInterval.All, 10, Brushes.Green, new FontFamily("Arial"), g => g.GetCentroidPlusPoint(), isRtl: false);

        return new LabelSymbolizer(parameters, "name") { MaxScaleDenominator = double.IsInfinity(maxDenominator) ? null : maxDenominator };
    }

    private async Task<List<DxfFeature>> Export(params VectorLayer[] layers)
    {
        await MapDxfExporter.WriteAsync(layers, _utm, Scale, PixelSize, _file);

        return DxfReader.ReadFeatures(await File.ReadAllTextAsync(_file), null);
    }

    private const string Square = "POLYGON((1500000 6800000,1500100 6800000,1500100 6800100,1500000 6800100,1500000 6800000))";

    [Fact]
    public async Task EachLayerBecomesACadLayer_InTheColorsOfItsStyle()
    {
        var red = Style(Brushes.Yellow, Brushes.Red);
        red.IsFilterPassed = f => (string)f.Attributes["name"] == "a";

        // the map draws this one only closer than 1:1,000: it is in the file all the same
        var blue = Style(null, Brushes.Blue);
        blue.IsFilterPassed = f => (string)f.Attributes["name"] == "b";
        blue.MaxScaleDenominator = 1000;

        var parcels = Layer("Parcels", [red, blue], Feature(Square, "a"), Feature(Square, "b"), Feature(Square, "no style"));

        // a point symbol is known by its fill
        var wells = Layer("Wells", [Style(Brushes.Lime, Brushes.Black)], Feature("POINT(1500050 6800050)", "w"));

        var result = await Export(parcels, wells);

        Assert.All(result, f => Assert.Equal(_utm.Srid, f.Geometry.Srid));

        var outlines = result.Where(f => f.DxfLayerName == "Parcels" && f.EntityType == "LWPOLYLINE").ToList();
        Assert.Equal(new[] { "#FF0000", "#0000FF" }, outlines.Select(f => f.Color));

        var well = result.Single(f => f.DxfLayerName == "Wells");
        Assert.Equal("#00FF00", well.Color);

        var expected = new Point(1500050, 6800050).Project(SrsBases.WebMercator, _utm);
        Assert.Equal(expected.X, well.Geometry.Points[0].X, 3);
        Assert.Equal(expected.Y, well.Geometry.Points[0].Y, 3);
    }

    [Fact]
    public async Task Labels_AreWhereAndAsLargeAsOnTheMap()
    {
        var parcels = Layer("Parcels", [Style(null, Brushes.Red), Labels()], Feature(Square, "P1"));
        var roads = Layer("Roads", [Style(null, Brushes.Red), Labels()], Feature("LINESTRING(1500000 6800000,1501000 6801000)", "R1"));

        var result = await Export(parcels, roads);

        var parcel = result.Single(f => f.Text == "P1");
        var center = new Point(1500050, 6800050).Project(SrsBases.WebMercator, _utm);

        Assert.Equal("#008000", parcel.Color);
        Assert.InRange(parcel.Geometry.Points[0].X, center.X - 3, center.X + 3);
        Assert.InRange(parcel.Geometry.Points[0].Y, center.Y - 3, center.Y + 3);

        // 10 pixels of 1.3 m of Web Mercator, which stretches the ground by 1 / cos(latitude)
        var latitude = MapProjects.WebMercatorToGeodeticWgs84(new Point(1500050, 6800050)).Y * Math.PI / 180;

        var texts = TextCodes();
        Assert.Equal(2, texts.Count);
        Assert.All(texts, t => Assert.Equal(13 * Math.Cos(latitude), t.Height, 0.05));

        // level, and along a road to the north-east; both turned a little by the zone's own north
        Assert.InRange(texts[0].Angle, -2, 2);
        Assert.InRange(texts[1].Angle, 43, 47);
    }

    // height (40) and rotation (50) of every MTEXT in the file
    private List<(double Height, double Angle)> TextCodes()
    {
        var lines = File.ReadAllLines(_file);
        var result = new List<(double, double)>();

        for (int i = 0; i < lines.Length - 1; i += 2)
        {
            if (lines[i].Trim() != "0" || lines[i + 1] != "MTEXT")
                continue;

            double Code(string code)
            {
                for (int j = i + 2; ; j += 2)
                    if (lines[j].Trim() == code)
                        return double.Parse(lines[j + 1], System.Globalization.CultureInfo.InvariantCulture);
            }

            result.Add((Code("40"), Code("50")));
        }

        return result;
    }

    [Fact]
    public async Task LabelsTheMapDoesNotShowNow_AreLeftOut()
    {
        var parcels = Layer("Parcels", [Style(null, Brushes.Red), Labels(maxDenominator: 1000)], Feature(Square, "P1"));

        var hidden = Layer("Hidden", [Style(null, Brushes.Red), Labels()], Feature(Square, "P2"));
        hidden.IsVisible = false;

        var result = await Export(parcels, hidden);

        Assert.Equal(2, result.Count);
        Assert.All(result, f => Assert.Equal("LWPOLYLINE", f.EntityType));
    }

    private static CadExportDialogViewModel Dialog(out VectorLayer forbidden)
    {
        forbidden = Layer("Forbidden", [Style(null, Brushes.Red)], Feature(Square, "a"));
        forbidden.IsExportAllowed = false;

        var hidden = Layer("Hidden", [Style(null, Brushes.Red)], Feature(Square, "a"));
        hidden.IsVisible = false;

        return new CadExportDialogViewModel([Layer("Shown", [Style(null, Brushes.Red)], Feature(Square, "a")), hidden, forbidden], Scale, new Point(1500000, 6800000));
    }

    [Fact]
    public void Dialog_TicksTheShownLayers_NeverAForbiddenOne()
    {
        WpfTestHost.Run(() =>
        {
            var dialog = Dialog(out var forbidden);

            Assert.Equal(new[] { "Shown" }, dialog.SelectedLayers.Select(l => l.LayerName));
            Assert.Equal(_utm.Srid, dialog.SrsChoice.EffectiveSrid);
            Assert.Contains("5", dialog.HintText);
            Assert.All(new[] { dialog.Title, dialog.HintText, dialog.Items[2].UnavailableReason! }, t => Assert.False(t.StartsWith('#'), t));

            dialog.AreAllSelected = true;
            Assert.Equal(2, dialog.SelectedCount);
            Assert.DoesNotContain(forbidden, dialog.SelectedLayers);

            dialog.AreAllSelected = false;
            Assert.False(dialog.ExportCommand.CanExecute(null));
        });
    }

    [Fact]
    public void DialogView_Builds()
    {
        WpfTestHost.Run(() =>
        {
            WpfTestHost.EnsureMahAppsResources();

            // the window's own Style comes from the application, as in the apps
            var styles = new System.Windows.ResourceDictionary { Source = new Uri("pack://application:,,,/IRI.Maptor.Presentation.Wpf;component/Assets/Styles/Controls.All.xaml", UriKind.Absolute) };
            System.Windows.Application.Current.Resources.MergedDictionaries.Add(styles);

            var view = new CadExportDialogView
            {
                DataContext = Dialog(out _),
                WindowStartupLocation = System.Windows.WindowStartupLocation.Manual,
                Left = -10000,
                Top = -10000,
                ShowActivated = false,
                ShowInTaskbar = false,
            };

            try
            {
                view.Show();
                view.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);

                Assert.True(view.ActualHeight > 0);
            }
            finally
            {
                view.Close();
                System.Windows.Application.Current.Resources.MergedDictionaries.Remove(styles);
            }
        });
    }

    public class ExportDialogs : DispatchProxy
    {
        public string? FileName { get; set; }

        public bool? Answer { get; set; } = true;

        public bool? OfferAnswer { get; set; }

        public List<string> Calls { get; } = new();

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            Calls.Add(targetMethod!.Name);

            return targetMethod.Name switch
            {
                nameof(IDialogService.ShowCadExportDialogAsync) => Task.FromResult(Answer),
                nameof(IDialogService.ShowYesNoDialogAsync) => Task.FromResult(OfferAnswer),
                nameof(IDialogService.ShowSaveFileDialogAsync) => Task.FromResult(FileName),
                _ => Task.CompletedTask,
            };
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(null)]
    public async Task Command_WritesTheFile_UnlessCancelled(bool? answer)
    {
        var service = DispatchProxy.Create<IDialogService, ExportDialogs>();
        var dialogs = (ExportDialogs)(object)service;
        (dialogs.FileName, dialogs.Answer) = (_file, answer);

        var map = Map(service, Layer("Parcels", [Style(null, Brushes.Red)], Feature(Square, "a")));

        await map.ExportToCadAsync(null!);

        Assert.False(map.IsBusy);
        Assert.DoesNotContain(nameof(IDialogService.ShowErrorMessage), dialogs.Calls);
        Assert.Equal(answer == true, File.Exists(_file));
        Assert.Equal(answer == true, dialogs.Calls.Contains(nameof(IDialogService.ShowMessage_DoneSuccessfully)));
    }

    /// <summary>A drawing's file is never written, so its save says so and offers the export; any other layer's is just done.</summary>
    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, false)]
    public async Task SavingADrawing_SaysTheFileIsUnchanged_AndOffersTheExport(bool isDrawing, bool fromLegend, bool accept)
    {
        var service = DispatchProxy.Create<IDialogService, ExportDialogs>();
        var dialogs = (ExportDialogs)(object)service;
        (dialogs.FileName, dialogs.OfferAnswer) = (_file, accept);

        var features = new List<Feature<Point>> { Feature(Square, "a"), Feature(Square, "b") };
        MemoryDataSource source = isDrawing ? DxfDataSource.Create("plan.dxf", features, _utm.Srid) : new MemoryDataSource(features);
        var layer = new VectorLayer("Plan", source, [Style(null, Brushes.Red)], LayerType.VectorLayer, RenderMode.Default, RasterizationMethod.GdiPlus, ScaleInterval.All);

        var map = Map(service, layer);
        source.Remove(features[0]);

        // the legend's save, or the one of Layer Settings
        var save = typeof(MapViewModelBase).GetMethod("HandleRequestSaveChanges", BindingFlags.NonPublic | BindingFlags.Instance)!;
        await (fromLegend ? (Task)save.Invoke(map, [layer])! : map.SaveLayerChangesAsync(layer));

        Assert.False(source.HasPendingChanges);
        Assert.Equal(isDrawing, dialogs.Calls.Contains(nameof(IDialogService.ShowYesNoDialogAsync)));
        Assert.Equal(accept, File.Exists(_file));

        // once: for the other layer's save, or for the export
        Assert.Equal(!isDrawing || accept ? 1 : 0, dialogs.Calls.Count(c => c == nameof(IDialogService.ShowMessage_DoneSuccessfully)));
    }

    private static TestMap Map(IDialogService service, VectorLayer layer) => new()
    {
        DialogService = service,
        RequestMapScale = () => Scale,
        RequestScreenDistanceMapDistance = d => d * PixelSize,
        RequestCurrentExtent = () => new BoundingBox(1500000, 6800000, 1500100, 6800100),
        Layers = [layer],
    };

    private sealed class TestMap : MapViewModelBase { }
}

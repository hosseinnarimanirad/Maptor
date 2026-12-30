using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Exceptions;
using IRI.Maptor.Presentation.Wpf.Services;
using IRI.Maptor.Presentation.Wpf.ViewModels;
using IRI.Maptor.Presentation.Wpf.ViewModels.Dialogs;
using IRI.Maptor.Tests.Common;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// MapViewModelBase.AddDataFromFile, the one "add data from file" command: which files go straight to their reader,
/// which open the import options dialog, and which get a message. Every file is made-up text in a temporary folder.
/// </summary>
[Collection(WpfCollection.Name)]
public sealed class AddDataFromFileTest : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "maptor-add-data-" + Guid.NewGuid().ToString("N"));

    public AddDataFromFileTest() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    private sealed class TestMap : MapViewModelBase
    {
        public int? KmlLimit { get; set; }

        protected override int? GetImportSizeLimit(DataSourceKind kind)
            => kind == DataSourceKind.Kml && KmlLimit.HasValue ? KmlLimit : base.GetImportSizeLimit(kind);
    }

    /// <summary>Records the options dialog calls and the error messages; every other call does nothing.</summary>
    public class DialogRecorder : DispatchProxy
    {
        public List<(DataSourceKind? Kind, string? FilePath)> OptionsDialogs { get; } = new();

        public List<Type> Errors { get; } = new();

        public List<string> ErrorMessages { get; } = new();

        /// <summary>The texts of the plain messages (ShowMessageAsync).</summary>
        public List<string> Messages { get; } = new();

        /// <summary>What the folder dialog returns.</summary>
        public string? FolderResult { get; set; }

        /// <summary>The file geodatabase pickers shown.</summary>
        public List<FileGdbDatasetPickerViewModel> Pickers { get; } = new();

        /// <summary>What the user does in the picker; by default, Add with what it ticked at first.</summary>
        public Action<FileGdbDatasetPickerViewModel> PickerAction { get; set; } = picker => picker.AddCommand.Execute(null);

        public ImportOptionsDialogResult? OptionsResult { get; set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            switch (targetMethod?.Name)
            {
                case nameof(IDialogService.ShowImportOptionsDialogAsync):
                    OptionsDialogs.Add(((DataSourceKind?)args![0], (string?)args[1]));
                    return Task.FromResult(OptionsResult);

                case nameof(IDialogService.ShowErrorMessage):
                    Errors.Add(args![0]!.GetType());
                    ErrorMessages.Add(((Exception)args[0]!).Message);
                    return Task.CompletedTask;

                case nameof(IDialogService.ShowMessageAsync):
                    Messages.Add((string)args![0]!);
                    return Task.CompletedTask;

                case nameof(IDialogService.ShowOpenFolderDialogAsync):
                    return Task.FromResult(FolderResult);

                case nameof(IDialogService.ShowFileGdbDatasetPickerAsync):
                    var picker = (FileGdbDatasetPickerViewModel)args![0]!;
                    Pickers.Add(picker);
                    PickerAction(picker);
                    return Task.FromResult(picker.DialogResult == true ? picker.Result : null);
            }

            var type = targetMethod?.ReturnType;

            if (type == typeof(Task))
                return Task.CompletedTask;

            if (type is { IsGenericType: true } && type.GetGenericTypeDefinition() == typeof(Task<>))
                return typeof(Task).GetMethod(nameof(Task.FromResult))!.MakeGenericMethod(type.GetGenericArguments()[0]).Invoke(null, new object?[] { null });

            return type is { IsValueType: true } && type != typeof(void) ? Activator.CreateInstance(type) : null;
        }
    }

    private string Write(string fileName, string content)
    {
        var path = Path.Combine(_folder, fileName);
        File.WriteAllText(path, content);
        return path;
    }

    private static (DialogRecorder Dialogs, bool IsBusy) Add(string path, Action<TestMap>? setup = null, ImportOptionsDialogResult? optionsResult = null)
    {
        var dialogService = DispatchProxy.Create<IDialogService, DialogRecorder>();
        var recorder = (DialogRecorder)(object)dialogService;
        recorder.OptionsResult = optionsResult;

        bool isBusy = true;

        WpfTestHost.Run(() =>
        {
            var map = new TestMap { DialogService = dialogService };
            setup?.Invoke(map);

            map.AddDataFromFile(path, null!).GetAwaiter().GetResult();

            isBusy = map.IsBusy;
        });

        return (recorder, isBusy);
    }

    [Theory]
    [InlineData("points.csv", "51.3,35.7", DataSourceKind.Csv)]
    [InlineData("points.txt", "51.3\t35.7", DataSourceKind.Tsv)]
    [InlineData("roads.geojson", """{"type":"FeatureCollection","features":[]}""", DataSourceKind.GeoJson)]
    [InlineData("roads.json", """{"type":"Topology","objects":{},"arcs":[]}""", DataSourceKind.TopoJson)]
    [InlineData("roads.json", """{"geometryType":"esriGeometryPoint","features":[]}""", DataSourceKind.EsriJson)]
    [InlineData("drawing.dxf", "0\nEOF\n", DataSourceKind.Dxf)]
    [InlineData("drawing.dwg", "not read: the extension decides", DataSourceKind.Dwg)]
    [InlineData("roads.shp", "not read: only its .prj is looked for", DataSourceKind.Shapefile)]
    [InlineData("dem.asc", "ncols 1\nnrows 1\nxllcorner 0\nyllcorner 0\ncellsize 1\n5\n", DataSourceKind.Grd)]
    [InlineData("wells.gml", """<c xmlns:gml="http://www.opengis.net/gml"><gml:featureMember><w><g><gml:Point><gml:coordinates>1,2</gml:coordinates></gml:Point></g></w></gml:featureMember></c>""", DataSourceKind.GML)]
    public void FormatsWithoutEnoughInformationOpenTheOptionsDialog(string fileName, string content, DataSourceKind kind)
    {
        var path = Write(fileName, content);

        var (dialogs, isBusy) = Add(path);

        var call = Assert.Single(dialogs.OptionsDialogs);
        Assert.Equal(kind, call.Kind);
        Assert.Equal(path, call.FilePath);
        Assert.Empty(dialogs.Errors);
        Assert.False(isBusy);
    }

    [Theory]
    [InlineData("town.dwg", DataSourceKind.Dwg)]
    [InlineData("town.dxf", DataSourceKind.Dxf)]
    public void CadDrawingBecomesLayersThatNeverWriteTheFile(string fileName, DataSourceKind expectedKind)
    {
        var path = Path.Combine(_folder, fileName);
        var file = expectedKind == DataSourceKind.Dwg
            ? IRI.Maptor.Tests.Assets.DwgSamples.Dwg("AC1032")
            : System.Text.Encoding.UTF8.GetBytes(IRI.Maptor.Tests.Assets.DwgSamples.Dxf);
        File.WriteAllBytes(path, file);

        var dialogService = DispatchProxy.Create<IDialogService, DialogRecorder>();
        var sourceKinds = new List<DataSourceKind>();

        WpfTestHost.Run(() =>
        {
            var added = new List<object>();
            var map = new TestMap { DialogService = dialogService, RequestAddLayer = layer => added.Add(layer) };

            // the layers are made on the UI thread after the file is read, so the wait must keep that thread working
            var dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
            System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(dispatcher));

            var frame = new System.Windows.Threading.DispatcherFrame();
            var task = map.AddDxffile(path, null!, 32633);
            task.ContinueWith(_ => frame.Continue = false);
            System.Windows.Threading.Dispatcher.PushFrame(frame);
            task.GetAwaiter().GetResult();

            Assert.Empty(((DialogRecorder)(object)dialogService).ErrorMessages);

            var group = added.OfType<IRI.Maptor.Presentation.Wpf.Layers.GroupLayer>().Single();

            foreach (var layer in group.SubLayers.OfType<IRI.Maptor.Presentation.Wpf.Layers.VectorLayer>())
            {
                var source = Assert.IsAssignableFrom<IRI.Maptor.Core.Persistence.DataSources.MemoryDataSource>(layer.DataSource);

                sourceKinds.Add(source.DataSourceKind);

                var features = source.GetAsFeatureSetAsync(null).GetAwaiter().GetResult().Features;
                int count = features.Count;

                // saving keeps the changes in memory: each layer holds only a part of the drawing
                source.Remove(features[0]);
                Assert.True(source.HasPendingChanges);

                System.Threading.Tasks.Task.Run(source.SaveChangesAsync).GetAwaiter().GetResult();

                Assert.False(source.HasPendingChanges);
                Assert.Equal(count - 1, source.GetAsFeatureSetAsync(null).GetAwaiter().GetResult().Features.Count);
            }
        });

        Assert.Empty(((DialogRecorder)(object)dialogService).Errors);
        Assert.NotEmpty(sourceKinds);
        Assert.All(sourceKinds, kind => Assert.Equal(expectedKind, kind));
        Assert.Equal(file, File.ReadAllBytes(path));
    }

    [Fact]
    public void KmlGoesStraightToItsReader()
    {
        // An empty KML: the reader's own "empty file" message proves it was read without the options dialog.
        var path = Write("places.kml", """<?xml version="1.0" encoding="UTF-8"?><kml xmlns="http://www.opengis.net/kml/2.2"><Document></Document></kml>""");

        var (dialogs, isBusy) = Add(path);

        Assert.Empty(dialogs.OptionsDialogs);
        Assert.Equal(typeof(MaptorEmptyFileException), Assert.Single(dialogs.Errors));
        Assert.False(isBusy);
    }

    [Theory]
    [InlineData("table.xlsx", "x")]
    [InlineData("data.json", """{"name":"not spatial"}""")]
    public void UnsupportedFilesGetAMessage(string fileName, string content)
    {
        var (dialogs, isBusy) = Add(Write(fileName, content));

        Assert.Empty(dialogs.OptionsDialogs);
        Assert.Equal(typeof(MaptorUnsupportedFileFormatException), Assert.Single(dialogs.Errors));
        Assert.False(isBusy);
    }

    [Fact]
    public void MissingFileGetsAMessage()
    {
        var (dialogs, _) = Add(Path.Combine(_folder, "gone.kml"));

        Assert.Equal(typeof(MaptorFileNotFoundException), Assert.Single(dialogs.Errors));
    }

    [Fact]
    public void FileOverTheSizeLimitIsNotRead()
    {
        var path = Write("places.kml", "<kml/>");

        var (dialogs, isBusy) = Add(path, map => map.KmlLimit = 0);

        Assert.Empty(dialogs.OptionsDialogs);
        Assert.Equal(typeof(MaptorFileSizeExceedToOpenException), Assert.Single(dialogs.Errors));
        Assert.False(isBusy);
    }

    [Fact]
    public void CancellingTheOptionsDialogAddsNothing()
    {
        var path = Write("points.csv", "51.3,35.7");

        var (dialogs, isBusy) = Add(path, optionsResult: null);

        Assert.Single(dialogs.OptionsDialogs);
        Assert.Empty(dialogs.Errors);
        Assert.False(isBusy);
    }

    [Fact]
    public void FileDialogFilterListsEveryFormatOnce()
    {
        var filter = IRI.Maptor.Core.Persistence.Import.ImportFormatDetector.GetFileDialogFilter("All supported files");

        var parts = filter.Split('|');

        Assert.Equal(0, parts.Length % 2);
        Assert.Equal("All supported files", parts[0]);

        var all = parts[1].Split(';');

        foreach (var pattern in new[] { "*.shp", "*.kml", "*.kmz", "*.gpx", "*.gpkg", "*.dxf", "*.geojson", "*.topojson", "*.json", "*.csv", "*.tsv", "*.txt" })
            Assert.Contains(pattern, all);

        Assert.Equal(all.Length, all.Distinct(StringComparer.OrdinalIgnoreCase).Count());

        var names = parts.Where((_, i) => i % 2 == 0).ToList();

        Assert.Equal(names.Count, names.Distinct().Count());
    }
}

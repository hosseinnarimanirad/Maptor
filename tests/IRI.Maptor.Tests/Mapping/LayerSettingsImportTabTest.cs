using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Persistence.Abstractions;
using IRI.Maptor.Core.Persistence.DataSources;
using IRI.Maptor.Core.Spatial.Importing;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Wpf;
using IRI.Maptor.Presentation.Wpf.Controls.LayerSettings;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.ViewModels.LayerSettings;
using IRI.Maptor.Tests.Common;

using Xunit;

using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// Layer Settings › Import. First stage: the sources it offers, the source column proposed for each field, what
/// stops every row, and the run. Second stage: the check and the preview of the rows. Third stage: the ticked rows
/// added to the layer as unsaved features, saved or taken out again. Made-up layers.
/// </summary>
[Collection(WpfCollection.Name)]
public class LayerSettingsImportTabTest
{
    private const int WebMercator = SridHelper.WebMercator;

    private static VectorLayer Layer(string name, MemoryDataSource source)
        => new(name, source, VisualParameters.CreateNew(1),
               LayerType.VectorLayer, RenderMode.Default, RasterizationMethod.GdiPlus,
               IRI.Maptor.Presentation.Core.Models.ScaleInterval.All);

    private static Feature<Point> PointRow(double x, double y, params (string Name, object Value)[] values)
    {
        var feature = Geometry<Point>.Create(x, y, WebMercator).AsFeature();

        feature.Attributes = values.ToDictionary(v => v.Name, v => v.Value);

        return feature;
    }

    // the layer the features go to: a key, a required name, a height and a kind with allowed values
    private static VectorLayer Target()
    {
        var source = new MemoryDataSource(new List<Feature<Point>> { PointRow(0, 0, ("Name", "t0"), ("Height", 1.0), ("Kind", "a")) });

        source.Fields = new List<Field>
        {
            new() { Name = "Id", DataType = FieldDataType.Integer, CanWrite = false },
            new() { Name = "Name", Alias = "Tower name", DataType = FieldDataType.Text, Length = 20, IsNullable = false },
            new() { Name = "Height", DataType = FieldDataType.Double, IsNullable = true },
            new() { Name = "Kind", DataType = FieldDataType.Text, IsNullable = true, Domain = FieldDomain.FromValues(new object?[] { "a", "b" }) },
        };

        return Layer("towers", source);
    }

    private static VectorLayer FileLayer(string name = "file", params Feature<Point>[] rows)
        => Layer(name, new MemoryDataSource(rows.Length > 0
            ? rows.ToList()
            : new List<Feature<Point>> { PointRow(1113194.91, 6446275.84, ("NAME", "T1"), ("H", "12.5"), ("KIND", "b"), ("Other", 1)) }));

    private static (LayerSettings_ImportViewModel Tab, List<VectorLayer> Layers, VectorLayer Target) Open(params VectorLayer[] others)
    {
        var target = Target();

        var layers = new List<VectorLayer> { target };

        layers.AddRange(others);

        return (new LayerSettings_ImportViewModel(target, () => layers.ToList()), layers, target);
    }

    private static ImportMappingRow Row(LayerSettings_ImportViewModel tab, string field) => tab.Rows.Single(r => r.Field.Name == field);

    [Fact]
    public void Sources_AreTheMapsOtherVectorLayers_AndNoneIsChosen()
    {
        var file = FileLayer();

        var (tab, _, _) = Open(file);

        Assert.Same(file, Assert.Single(tab.Sources).Layer);
        Assert.Null(tab.SelectedSource);
        Assert.False(tab.ShowsMapping);
        Assert.False(tab.IsReady);
        Assert.Null(tab.ProblemText);
        Assert.Null(tab.CreateRun());
    }

    [Fact]
    public void ChoosingASource_ProposesAColumnForEachField_ByName()
    {
        var (tab, _, _) = Open(FileLayer());

        tab.SelectedSource = tab.Sources[0];

        Assert.Equal(new[] { "Name", "Height", "Kind" }, tab.Rows.Select(r => r.Field.Name).ToArray());

        Assert.Equal("NAME", Row(tab, "Name").SourceName);
        Assert.Null(Row(tab, "Height").SourceName);
        Assert.Equal("KIND", Row(tab, "Kind").SourceName);

        Assert.Equal("Tower name (Name)", Row(tab, "Name").Title);
        Assert.True(Row(tab, "Kind").HasDomain);
        Assert.True(Row(tab, "Kind").UseDomain);
        Assert.False(Row(tab, "Name").HasDomain);

        // "none" first, then the source's columns
        Assert.Null(Row(tab, "Name").SourceOptions[0].Name);
        Assert.Contains(Row(tab, "Name").SourceOptions, o => o.Name == "Other");

        Assert.True(tab.ShowsMapping);
        Assert.True(tab.IsReady);
        Assert.Null(tab.ProblemText);
        Assert.False(string.IsNullOrEmpty(tab.MappedText));
    }

    [Fact]
    public void ARequiredFieldWithoutASourceColumn_StopsTheImport_UntilOneIsChosen()
    {
        var (tab, _, _) = Open(FileLayer("file", PointRow(1, 1, ("Label", "T1"), ("H", 3))));

        tab.SelectedSource = tab.Sources[0];

        var name = Row(tab, "Name");

        Assert.True(name.IsRequired);
        Assert.True(name.IsMissing);
        Assert.False(tab.IsReady);
        Assert.False(string.IsNullOrEmpty(tab.ProblemText));
        Assert.Null(tab.CreateRun());

        name.SelectedSource = name.SourceOptions.Single(o => o.Name == "Label");

        Assert.False(name.IsMissing);
        Assert.True(tab.IsReady);
        Assert.Null(tab.ProblemText);
    }

    [Fact]
    public void ASourceColumnIsUsedOnce_TheRowThatHadItIsLeftWithNone()
    {
        var (tab, _, _) = Open(FileLayer());

        tab.SelectedSource = tab.Sources[0];

        var height = Row(tab, "Height");

        height.SelectedSource = height.SourceOptions.Single(o => o.Name == "KIND");

        Assert.Equal("KIND", height.SourceName);
        Assert.Null(Row(tab, "Kind").SourceName);

        // the proposal again: the user's choices are dropped
        tab.MatchByName();

        Assert.Null(Row(tab, "Height").SourceName);
        Assert.Equal("KIND", Row(tab, "Kind").SourceName);
    }

    [Fact]
    public void ASourceOfAnotherKindOfShape_StopsTheImport()
    {
        var line = Geometry<Point>.Create(new List<Point> { new(0, 0), new(10, 10) }, GeometryType.LineString, WebMercator).AsFeature();

        line.Attributes = new Dictionary<string, object> { ["NAME"] = "l1" };

        var (tab, _, _) = Open(FileLayer("lines", line));

        tab.SelectedSource = tab.Sources[0];

        Assert.False(tab.IsReady);
        Assert.False(string.IsNullOrEmpty(tab.ProblemText));
    }

    [Fact]
    public async Task AddingAFile_TakesTheLayerTheMapAdded_AsTheSource()
    {
        var (tab, layers, _) = Open(FileLayer("first"));

        var added = FileLayer("added");

        tab.RequestAddFileAsync = () =>
        {
            layers.Add(added);

            return Task.CompletedTask;
        };

        Assert.True(tab.AddFileCommand.CanExecute(null));
        Assert.False(tab.AddFolderCommand.CanExecute(null));

        await tab.AddAsync(tab.RequestAddFileAsync);

        Assert.Equal(2, tab.Sources.Count);
        Assert.Same(added, tab.SelectedSource!.Layer);
        Assert.True(tab.ShowsMapping);
    }

    [Fact]
    public void RefreshingTheSources_KeepsTheChoiceWhileItsLayerIsOnTheMap()
    {
        var file = FileLayer();

        var (tab, layers, _) = Open(file);

        tab.SelectedSource = tab.Sources[0];

        var rows = tab.Rows;

        layers.Add(FileLayer("second"));

        tab.RefreshSources();

        Assert.Equal(2, tab.Sources.Count);
        Assert.Same(file, tab.SelectedSource!.Layer);

        layers.Remove(file);

        tab.RefreshSources();

        Assert.Null(tab.SelectedSource);
        Assert.Empty(tab.Rows);
        Assert.NotSame(rows, tab.Rows);
    }

    [Fact]
    public async Task TheRun_TurnsTheSourcesRowsIntoCandidatesOfTheLayer()
    {
        var (tab, _, target) = Open(FileLayer());

        tab.SelectedSource = tab.Sources[0];

        var height = Row(tab, "Height");

        height.SelectedSource = height.SourceOptions.Single(o => o.Name == "H");

        var run = tab.CreateRun();

        Assert.NotNull(run);

        var rows = await tab.SelectedSource!.Layer.GetFeaturesAsync();

        var candidate = Assert.Single(run!.Run(rows!.Features).Candidates);

        Assert.True(candidate.IsAccepted, string.Join("; ", candidate.Result.Issues));

        var feature = candidate.ToFeature();

        Assert.Equal(target.DataSource.Srid, feature.TheGeometry.Srid);
        Assert.Equal(1113194.91, feature.TheGeometry.Points![0].X, 2);
        Assert.Equal("T1", feature.Attributes["Name"]);
        Assert.Equal(12.5, feature.Attributes["Height"]);
        Assert.Equal("b", feature.Attributes["Kind"]);
    }

    // five rows: one that fits, its twin, one on the layer's own feature, one without the required name, one of a kind
    // the layer does not allow
    private static VectorLayer MixedFile() => FileLayer("mixed",
        PointRow(1113194.91, 6446275.84, ("NAME", "T1"), ("KIND", "b")),
        PointRow(1113194.91, 6446275.84, ("NAME", "T2"), ("KIND", "a")),
        PointRow(0, 0, ("NAME", "T3"), ("KIND", "a")),
        PointRow(2226389.82, 6446275.84, ("NAME", ""), ("KIND", "a")),
        PointRow(3339584.72, 6446275.84, ("NAME", "T5"), ("KIND", "zzz")));

    private static async Task<LayerSettings_ImportViewModel> Checked(VectorLayer file)
    {
        var (tab, _, _) = Open(file);

        tab.SelectedSource = tab.Sources[0];

        await tab.CheckAsync();

        Assert.Null(tab.ErrorMessage);
        Assert.NotNull(tab.Preview);

        return tab;
    }

    [Fact]
    public async Task TheCheck_OpensThePreview_WithEveryRowAndWhatWasFoundInIt()
    {
        var tab = await Checked(MixedFile());

        var preview = tab.Preview!;

        Assert.True(tab.HasPreview);
        Assert.False(tab.IsMappingShown);
        Assert.False(tab.ShowsMapping);
        Assert.False(tab.IsBusy);

        Assert.Equal(5, preview.RowCount);
        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, preview.Rows.Select(r => r.RowNumber).ToArray());

        Assert.Equal(new[] { ImportRowState.Ready, ImportRowState.Warning, ImportRowState.Warning, ImportRowState.Blocked, ImportRowState.Blocked },
                     preview.Rows.Select(r => r.State).ToArray());

        Assert.Equal(1, preview.ReadyCount);
        Assert.Equal(2, preview.WarningCount);
        Assert.Equal(2, preview.BlockedCount);

        // the twin points at the first row; the third row at the layer's feature
        Assert.Equal(ImportCheckKind.DuplicateInFile, Assert.Single(preview.Rows[1].Candidate.Checks).Kind);
        Assert.Equal(1, preview.Rows[1].Candidate.Checks[0].OtherRowNumber);
        Assert.Equal(ImportCheckKind.DuplicateInLayer, Assert.Single(preview.Rows[2].Candidate.Checks).Kind);

        Assert.Equal(ImportIssueKind.Required, Assert.Single(preview.Rows[3].Candidate.Result.Issues).Kind);
        Assert.Equal(ImportIssueKind.OutOfDomain, Assert.Single(preview.Rows[4].Candidate.Result.Issues).Kind);

        Assert.All(preview.Rows.Skip(1), r => Assert.False(string.IsNullOrEmpty(r.Notes)));
        Assert.Equal(string.Empty, preview.Rows[0].Notes);

        // the columns: the fields that get a value
        Assert.Equal(new[] { "Name", "Kind" }, preview.Fields.Select(f => f.Name).ToArray());
        Assert.Equal("T1", preview.Rows[0]["Name"]);
    }

    [Fact]
    public async Task TheTicks_AreTheUsers_ButABlockedRowStaysOut()
    {
        var preview = (await Checked(MixedFile())).Preview!;

        // ready and warning rows are ticked to start with
        Assert.Equal(3, preview.AcceptedCount);

        var changed = new List<string?>();

        preview.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        preview.Rows[1].IsAccepted = false;

        Assert.Equal(2, preview.AcceptedCount);
        Assert.Contains(nameof(ImportPreviewViewModel.AcceptedText), changed);

        var blocked = preview.Rows[3];

        Assert.False(blocked.CanAccept);

        blocked.IsAccepted = true;

        Assert.False(blocked.IsAccepted);
        Assert.Equal(2, preview.AcceptedCount);
    }

    [Fact]
    public async Task TheCounts_FilterTheList()
    {
        var preview = (await Checked(MixedFile())).Preview!;

        preview.ShowReady = false;
        preview.ShowWarnings = false;

        Assert.Equal(new[] { 4, 5 }, preview.Rows.Select(r => r.RowNumber).ToArray());
        Assert.False(preview.IsFilterEmpty);

        preview.ShowBlocked = false;

        Assert.Empty(preview.Rows);
        Assert.True(preview.IsFilterEmpty);
        Assert.Equal(5, preview.RowCount);
    }

    [Fact]
    public async Task SelectedRows_AreShownOnTheMap_AndGoingBackClearsThem()
    {
        var (tab, _, target) = Open(MixedFile());

        var one = new List<Feature<Point>>();
        var many = new List<IReadOnlyList<Feature<Point>>>();
        var cleared = 0;

        tab.RequestShowOnMap = f => { one.Add(f); return Task.CompletedTask; };
        tab.RequestShowManyOnMap = f => { many.Add(f); return Task.CompletedTask; };
        tab.RequestClearHighlight = () => cleared++;

        tab.SelectedSource = tab.Sources[0];

        await tab.CheckAsync();

        var preview = tab.Preview!;

        preview.SelectedRows = [preview.Rows[0]];

        // in the layer's coordinate system
        Assert.Equal(target.DataSource.Srid, Assert.Single(one).TheGeometry.Srid);
        Assert.Equal(1113194.91, one[0].TheGeometry.Points![0].X, 2);
        Assert.True(tab.HasHighlight);

        // a row that does not fit is still shown: the file's own shape
        preview.SelectedRows = [preview.Rows[0], preview.Rows[4]];

        Assert.Equal(2, Assert.Single(many).Count);

        tab.Back();

        Assert.Equal(1, cleared);
        Assert.False(tab.HasHighlight);
        Assert.Null(tab.Preview);
        Assert.True(tab.ShowsMapping);
    }

    [Fact]
    public async Task AnotherSource_LeavesThePreview()
    {
        var (tab, _, _) = Open(MixedFile(), FileLayer("other"));

        tab.SelectedSource = tab.Sources[0];

        await tab.CheckAsync();

        Assert.True(tab.HasPreview);

        tab.SelectedSource = tab.Sources[1];

        Assert.False(tab.HasPreview);
        Assert.True(tab.ShowsMapping);
    }

    private static IEditableVectorDataSource Editable(VectorLayer layer) => (IEditableVectorDataSource)layer.DataSource;

    private static async Task<(LayerSettings_ImportViewModel Tab, VectorLayer Target)> CheckedWithTarget()
    {
        var (tab, _, target) = Open(MixedFile());

        tab.SelectedSource = tab.Sources[0];

        await tab.CheckAsync();

        return (tab, target);
    }

    [Fact]
    public async Task AddingToTheLayer_MakesTheTickedRows_NewUnsavedFeatures()
    {
        var (tab, target) = await CheckedWithTarget();

        var source = Editable(target);

        var refreshed = 0;

        tab.RequestRefreshMap = () => refreshed++;

        // the twin is left out by the user
        tab.Preview!.Rows[1].IsAccepted = false;

        Assert.True(tab.AddToLayerCommand.CanExecute(null));
        Assert.False(tab.SaveCommand.CanExecute(null));

        await tab.AddToLayerAsync();

        Assert.Null(tab.ErrorMessage);
        Assert.True(tab.HasAdded);
        Assert.False(tab.IsPreviewShown);
        Assert.False(tab.IsMappingShown);
        Assert.False(string.IsNullOrEmpty(tab.AddedText));
        Assert.Equal(1, refreshed);

        // rows 1 and 3: new, with ids of their own, the layer's coordinate system and the converted values
        Assert.Equal(2, source.NumberOfAddedFeatures);

        var added = source.GetCurrentChanges();

        Assert.Equal(new[] { "T1", "T3" }, added.Select(f => f.Attributes["Name"]).ToArray());
        Assert.All(added, f => Assert.Equal(FeatureStatus.New, f.Status));
        Assert.All(added, f => Assert.Equal(target.DataSource.Srid, f.TheGeometry.Srid));
        Assert.Equal(2, added.Select(f => f.Id).Distinct().Count());

        Assert.Equal(3, (await target.GetFeaturesAsync())!.Features.Count);

        // nothing is added twice
        Assert.False(tab.AddToLayerCommand.CanExecute(null));
        Assert.False(tab.BackCommand.CanExecute(null));
        Assert.True(tab.SaveCommand.CanExecute(null));
        Assert.True(tab.UndoImportCommand.CanExecute(null));
    }

    [Fact]
    public async Task UndoingTheImport_TakesTheFeaturesOut_AndThePreviewIsThereAgain()
    {
        var (tab, target) = await CheckedWithTarget();

        var preview = tab.Preview;

        await tab.AddToLayerAsync();

        tab.UndoImport();

        Assert.False(tab.HasAdded);
        Assert.Equal(0, Editable(target).NumberOfAddedFeatures);
        Assert.Equal(1, (await target.GetFeaturesAsync())!.Features.Count);

        Assert.Same(preview, tab.Preview);
        Assert.True(tab.IsPreviewShown);
        Assert.Equal(3, tab.Preview!.AcceptedCount);
        Assert.True(tab.AddToLayerCommand.CanExecute(null));
    }

    [Fact]
    public async Task Saving_GoesThroughTheLayersOwnSave_AndEndsTheImport()
    {
        var (tab, target) = await CheckedWithTarget();

        var source = Editable(target);

        var saves = 0;

        tab.RequestSaveAsync = async () =>
        {
            saves++;

            await source.SaveChangesAsync();
        };

        await tab.AddToLayerAsync();

        await tab.SaveAsync();

        Assert.Equal(1, saves);
        Assert.Null(tab.ErrorMessage);
        Assert.False(tab.HasAdded);
        Assert.Null(tab.Preview);
        Assert.True(tab.ShowsMapping);
        Assert.False(string.IsNullOrEmpty(tab.StatusMessage));

        Assert.Equal(0, source.NumberOfAddedFeatures);
        Assert.Equal(4, (await target.GetFeaturesAsync())!.Features.Count);
    }

    [Fact]
    public async Task ASaveThatWasRefused_LeavesTheFeaturesWaiting()
    {
        var (tab, target) = await CheckedWithTarget();

        // the user said no to the question of a versioned layer: nothing is saved
        tab.RequestSaveAsync = () => Task.CompletedTask;

        await tab.AddToLayerAsync();

        await tab.SaveAsync();

        Assert.True(tab.HasAdded);
        Assert.Null(tab.StatusMessage);
        Assert.Equal(3, Editable(target).NumberOfAddedFeatures);

        // a save that failed says why and leaves them too
        tab.RequestSaveAsync = () => throw new InvalidOperationException("no server");

        await tab.SaveAsync();

        Assert.True(tab.HasAdded);
        Assert.Contains("no server", tab.ErrorMessage);
    }

    // The tab follows the source on its own thread, so these run on one that has a dispatcher and give it its turn.
    private static void OnUiThread(Action<LayerSettings_ImportViewModel, IEditableVectorDataSource, Action> test)
    {
        WpfTestHost.Run(() =>
        {
            var (tab, target) = CheckedWithTarget().GetAwaiter().GetResult();

            tab.AddToLayerAsync().GetAwaiter().GetResult();

            Assert.True(tab.HasAdded);

            test(tab, Editable(target), () => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle));
        });
    }

    [Fact]
    public void ChangesMadeElsewhere_AreFollowed()
    {
        OnUiThread((tab, source, giveTurn) =>
        {
            // one of them undone under Pending Changes: two wait
            source.UndoChanges(source.GetCurrentChanges()[0]);

            giveTurn();

            Assert.True(tab.HasAdded);
            Assert.Contains("2", tab.AddedText);

            // saved from the attribute table: the import is done
            source.SaveChangesAsync().GetAwaiter().GetResult();

            giveTurn();

            Assert.False(tab.HasAdded);
            Assert.Null(tab.Preview);
            Assert.False(string.IsNullOrEmpty(tab.StatusMessage));
        });
    }

    [Fact]
    public void AllOfThemUndoneElsewhere_BringsThePreviewBack()
    {
        OnUiThread((tab, source, giveTurn) =>
        {
            source.UndoAllChanges();

            giveTurn();

            Assert.False(tab.HasAdded);
            Assert.NotNull(tab.Preview);
            Assert.True(tab.IsPreviewShown);
        });
    }

    [Fact]
    public void ThePreviewView_ListsTheRows_WithAColumnPerField()
    {
        var tab = Checked(MixedFile()).GetAwaiter().GetResult();

        WpfTestHost.Run(() =>
        {
            WpfTestHost.EnsureMahAppsResources();

            Window? window = null;

            try
            {
                var view = new LayerSettings_ImportView { DataContext = tab };

                window = new Window
                {
                    Content = view,
                    Width = 800,
                    Height = 500,
                    WindowStartupLocation = WindowStartupLocation.Manual,
                    Left = -10000,
                    Top = -10000,
                    ShowInTaskbar = false,
                    ShowActivated = false,
                };

                window.Show();

                window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

                var grid = (DataGrid)view.FindName("previewGrid");
                var panel = (FrameworkElement)view.FindName("previewPanel");

                Assert.Equal(Visibility.Visible, panel.Visibility);
                Assert.Equal(Visibility.Collapsed, ((FrameworkElement)view.FindName("mappingGrid")).Visibility);
                Assert.Equal(Visibility.Collapsed, ((FrameworkElement)view.FindName("sourceRow")).Visibility);

                Assert.Equal(5, grid.Items.Count);

                // state, tick, row number, findings, then Name and Kind
                Assert.Equal(6, grid.Columns.Count);
                Assert.Equal("Tower name", grid.Columns[4].Header);

                // a selected row goes to the view model
                grid.SelectedIndex = 1;

                Assert.Same(tab.Preview!.Rows[1], Assert.Single(tab.Preview.SelectedRows));

                // back: the mapping again, the field columns gone
                tab.Back();

                window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

                Assert.Equal(Visibility.Collapsed, panel.Visibility);
                Assert.Equal(Visibility.Visible, ((FrameworkElement)view.FindName("mappingGrid")).Visibility);
                Assert.Equal(4, grid.Columns.Count);
            }
            finally
            {
                window?.Close();
            }
        });
    }

    [Fact]
    public void TheView_ShowsTheMapping_OnceASourceIsChosen()
    {
        WpfTestHost.Run(() =>
        {
            WpfTestHost.EnsureMahAppsResources();

            _ = Dispatcher.CurrentDispatcher;

            var (tab, _, _) = Open(FileLayer());

            Window? window = null;

            try
            {
                var view = new LayerSettings_ImportView { DataContext = tab };

                window = new Window
                {
                    Content = view,
                    Width = 700,
                    Height = 500,
                    WindowStartupLocation = WindowStartupLocation.Manual,
                    Left = -10000,
                    Top = -10000,
                    ShowInTaskbar = false,
                    ShowActivated = false,
                };

                window.Show();

                window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

                var grid = (DataGrid)view.FindName("mappingGrid");
                var combo = (ComboBox)view.FindName("sourceCombo");

                Assert.Equal(Visibility.Collapsed, grid.Visibility);
                Assert.Equal(1, combo.Items.Count);

                combo.SelectedIndex = 0;

                window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

                Assert.Same(tab.Sources[0], tab.SelectedSource);
                Assert.Equal(Visibility.Visible, grid.Visibility);
                Assert.Equal(3, grid.Items.Count);
                Assert.Equal(5, grid.Columns.Count);
            }
            finally
            {
                window?.Close();
            }
        });
    }
}

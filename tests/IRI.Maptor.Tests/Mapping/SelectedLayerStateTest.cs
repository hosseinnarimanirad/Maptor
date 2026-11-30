using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading.Tasks;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Tests.Common;

using Xunit;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// What an attribute-table tab draws on the map and when its buttons are on: a tab that does not show its
/// rows on the map draws no selection, a removed row is not edited, and Save is reachable while a cell is open.
/// </summary>
[Collection(WpfCollection.Name)]
public class SelectedLayerStateTest
{
    private static Feature<Point> CreateFeature(int id)
    {
        var feature = Geometry<Point>.Create(id, id, SridHelper.WebMercator).AsFeature();

        feature.Id = id;

        return feature;
    }

    // any VectorLayer with an editable source serves; a drawing layer is the simplest one to build
    private static SelectedLayer CreateTable(IEnumerable<Feature<Point>> rows, bool showSelectedOnMap)
    {
        var layer = DrawingItemLayer.Create("table", CreateFeature(-1), [])!;

        return new SelectedLayer(null!, layer, new List<Field>())
        {
            ShowSelectedOnMap = showSelectedOnMap,
            Features = new ObservableCollection<Feature<Point>>(rows),
        };
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    public async Task Selection_IsDrawn_OnlyByATabThatShowsItsRowsOnMap(bool showSelectedOnMap, int expectedDraws)
    {
        var table = CreateTable([CreateFeature(1), CreateFeature(2)], showSelectedOnMap);

        var draws = 0;

        table.RequestFeaturesChangedAsync = (_, _) => { draws++; return Task.CompletedTask; };

        await table.RefreshSelectedFeaturesOnMap(table.GetSelectedFeatures(), null);

        Assert.Equal(expectedDraws, draws);

        // the legend's count follows the rows either way
        Assert.Equal(2, table.AssociatedLayer.NumberOfSelectedFeatures);
    }

    [Fact]
    public void EditGeometry_IsOff_ForARemovedRow()
    {
        var row = CreateFeature(1);
        var table = CreateTable([row], showSelectedOnMap: false);

        table.UpdateHighlightedFeatures([row]);

        Assert.True(table.EditCommand.CanExecute(null));

        row.MarkAsRemoved();

        Assert.False(table.EditCommand.CanExecute(null));
    }

    [Fact]
    public void Save_IsReachable_WhileACellIsOpen()
    {
        var table = CreateTable([CreateFeature(1)], showSelectedOnMap: false);

        Assert.False(table.SaveChangesCommand.CanExecute(null));

        table.IsEditingCell = true;

        Assert.True(table.SaveChangesCommand.CanExecute(null));

        table.IsEditingCell = false;

        Assert.False(table.SaveChangesCommand.CanExecute(null));
    }

    [Fact]
    public async Task Save_CommitsTheOpenCell_AndDoesNothingWhenItHeldNoChange()
    {
        var table = CreateTable([CreateFeature(1)], showSelectedOnMap: false);

        var commits = 0;

        table.RequestCommitEdit = () => commits++;

        // no dialog service and no error handler: reaching either would throw
        await table.SaveChangesAsync();

        Assert.Equal(1, commits);
    }

    [Fact]
    public async Task OwnFeatures_AreMatchedById_AndUnknownOnesComeBackAsGiven()
    {
        var first = CreateFeature(10);
        var second = CreateFeature(11);

        var source = new IRI.Maptor.Core.Persistence.DataSources.MemoryDataSource(new[] { first, second }, resetIds: false);

        // what a server search hands over: new objects with the same ids, and one the source has never seen
        var copyOfSecond = CreateFeature(11);
        var unknown = CreateFeature(99);

        var own = await source.GetOwnFeaturesAsync([first, copyOfSecond, unknown]);

        Assert.Same(first, own[0]);
        Assert.Same(second, own[1]);
        Assert.Same(unknown, own[2]);

        Assert.True(source.Holds(second));
        Assert.False(source.Holds(copyOfSecond));
    }

    [Fact]
    public async Task OwnFeatures_NeverMatchAnUnsavedNewFeature_ByItsTemporaryId()
    {
        var existing = CreateFeature(10);

        var source = new IRI.Maptor.Core.Persistence.DataSources.MemoryDataSource(new[] { existing }, resetIds: false);

        var added = CreateFeature(7);

        source.Add(added);

        var fromServer = CreateFeature(7);

        var own = await source.GetOwnFeaturesAsync([fromServer]);

        Assert.Same(fromServer, Assert.Single(own));
    }

    [Fact]
    public void EveryTrackedChange_IsAnnounced()
    {
        var first = CreateFeature(10);
        var second = CreateFeature(11);

        var source = new IRI.Maptor.Core.Persistence.DataSources.MemoryDataSource(new[] { first, second }, resetIds: false);

        var announced = 0;

        source.ChangesChanged += (_, _) => announced++;

        source.Remove(first);
        source.Remove(second);
        source.UndoChanges(first);

        Assert.Equal(3, announced);
    }

    // a tab over a layer whose own source holds the row, so the row's changes are the source's
    private static (SelectedLayer Table, IRI.Maptor.Core.Persistence.DataSources.MemoryDataSource Source, Feature<Point> Row) CreateEditedTable()
    {
        var row = CreateFeature(1);

        var source = new IRI.Maptor.Core.Persistence.DataSources.MemoryDataSource(new[] { row }, resetIds: false);

        var layer = new VectorLayer("table", source, IRI.Maptor.Presentation.Wpf.VisualParameters.CreateNew(1),
                                    IRI.Maptor.Presentation.Core.LayerType.VectorLayer, IRI.Maptor.Presentation.Core.RenderMode.Default,
                                    IRI.Maptor.Presentation.Core.RasterizationMethod.GdiPlus, IRI.Maptor.Presentation.Core.Models.ScaleInterval.All);

        var table = new SelectedLayer(null!, layer, new List<Field>())
        {
            Features = new ObservableCollection<Feature<Point>>([row]),

            // no dialog service here: the "done" message fails and lands here, after the save
            RequestShowErrorMessageAsync = _ => Task.CompletedTask,
        };

        source.Remove(row);

        return (table, source, row);
    }

    [Fact]
    public async Task TableSave_AsksFirst_AndANoKeepsTheChanges()
    {
        var (table, source, _) = CreateEditedTable();

        var asked = 0;

        table.RequestConfirmSaveAsync = () => { asked++; return Task.FromResult(false); };

        await table.SaveChangesAsync();

        Assert.Equal(1, asked);
        Assert.True(source.HasPendingChanges);

        table.RequestConfirmSaveAsync = () => { asked++; return Task.FromResult(true); };

        await table.SaveChangesAsync();

        Assert.Equal(2, asked);
        Assert.False(source.HasPendingChanges);
    }

    [Fact]
    public async Task TableSave_DoesNotAsk_WhenThereIsNothingToSave()
    {
        var (table, source, row) = CreateEditedTable();

        source.UndoChanges(row);

        var asked = 0;

        table.RequestConfirmSaveAsync = () => { asked++; return Task.FromResult(true); };

        await table.SaveChangesAsync();

        Assert.Equal(0, asked);
    }
}

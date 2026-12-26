using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Media;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Persistence.DataSources;
using IRI.Maptor.Core.Spatial.Analysis;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Models;
using IRI.Maptor.Presentation.Wpf;
using IRI.Maptor.Presentation.Wpf.Cartography.Symbologies;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Tests.Common;

using WpfPoint = System.Windows.Point;
using Point = IRI.Maptor.Core.Common.Primitives.Point;
using Resources = IRI.Maptor.Presentation.Core.Properties.Resources;

namespace IRI.Maptor.Tests.MapUi;

/// <summary>
/// "Align neighbours" on the map: the polygons that overlap the chosen one are picked from the start, a click picks
/// or unpicks another, a click across an alley says why nothing happens, a drag still pans, Enter gives the picks
/// back, Esc and a right click leave with none. Runs only when <c>MAPTOR_UI_TEST</c> is 1 (see <see cref="MapUiHost"/>).
/// </summary>
[Collection(WpfCollection.Name)]
public class MapUiAlignTest
{
    // An edited parcel (300..400 across) whose east side was pushed into the east parcel and whose west side was
    // pulled in from the west parcel; below it, across an alley of 20 px, another parcel.
    private static (VectorLayer Layer, Feature<Point> Reference, Feature<Point> East, Feature<Point> West) AddParcels(MapUiHost host)
    {
        Feature<Point> Parcel(int id, params (double X, double Y)[] corners)
            => new(Geometry<Point>.CreatePolygon(corners.Select(c => host.ToMap(new WpfPoint(c.X, c.Y))).ToList(), SridHelper.WebMercator),
                   new Dictionary<string, object> { ["Parcel"] = id.ToString(CultureInfo.InvariantCulture) }) { Id = id };

        var reference = Parcel(1, (300, 200), (400, 200), (430, 250), (400, 300), (300, 300), (330, 250));
        var east = Parcel(2, (400, 200), (500, 200), (500, 300), (400, 300));
        var west = Parcel(3, (200, 200), (300, 200), (300, 300), (200, 300));
        var acrossTheAlley = Parcel(4, (300, 320), (400, 320), (400, 400), (300, 400));

        var layer = new VectorLayer(
            layerName: "Parcels",
            dataSource: new MemoryDataSource(new List<Feature<Point>> { reference, east, west, acrossTheAlley }, resetIds: false),
            parameters: new VisualParameters(fill: Colors.Khaki, stroke: Colors.SaddleBrown, strokeThickness: 1, opacity: 0.6),
            type: LayerType.VectorLayer,
            renderMode: RenderMode.Default,
            rasterizationMethod: RasterizationMethod.DrawingVisual,
            visibleRange: ScaleInterval.All);

        host.ViewModel.AddLayer(layer);

        host.Pump(800);

        return (layer, reference, east, west);
    }

    private static double Area(Geometry<Point>? geometry) => geometry is null ? 0 : PolygonMeasure.Area(geometry, isGeodetic: false);

    [Fact]
    public void Neighbours_ArePickedByClicks_AnAlleyStays_AndEnterGivesThePicks()
    {
        if (!MapUiHost.IsEnabled)
            return;

        MapUiHost.Run(host =>
        {
            var (layer, reference, east, west) = AddParcels(host);

            var picking = host.ViewModel.PickNeighboursToAlignAsync(layer, reference);

            host.WaitFor(() => host.Map.AlignOnMap is not null, "the map did not start taking the clicks");

            var session = host.Map.AlignOnMap!;

            // the parcel that overlaps the reference is picked already: its outline and what it loses
            Assert.Equal(east.Id, Assert.Single(session.Picked).Feature.Id);
            Assert.Equal(2, host.Map.AlignMarksOnMap!.AreaCount);
            Assert.Equal(string.Format(CultureInfo.CurrentCulture, Resources.map_align_note, 1), host.Map.AlignBarOnMap!.Note);

            host.Snapshot("align-start");

            // the pointer over the west parcel: it is outlined before any click (the reference, the pick and it)
            host.MoveTo(new WpfPoint(250, 250));
            host.WaitFor(() => host.Map.AlignLitOnMap is { Click: AlignPick.Picked }, "the parcel under the pointer was not lit");

            Assert.Equal(west.Id, host.Map.AlignLitOnMap!.Value.Feature.Id);
            Assert.Equal(3, host.Map.AlignMarksOnMap.OutlineCount);

            host.Snapshot("align-hover");

            // a click on the west parcel picks it, with the pocket it takes
            host.Click(new WpfPoint(250, 250));
            host.WaitFor(() => session.Picked.Count == 2, "the west parcel was not picked");

            Assert.Equal(west.Id, session.Picked[1].Feature.Id);
            Assert.Single(session.Picked[1].Alignment.Gained);
            Assert.Equal(4, host.Map.AlignMarksOnMap.AreaCount);
            Assert.Equal(string.Format(CultureInfo.CurrentCulture, Resources.map_align_note, 2), host.Map.AlignBarOnMap.Note);

            host.Snapshot("align-picked");

            // across the alley there is nothing to align: a note, no pick
            host.Click(new WpfPoint(350, 360));
            host.WaitFor(() => host.Map.PointerHintOnMap is { IsShown: true }, "no note beside the pointer");

            Assert.Equal(Resources.map_align_nothing, host.Map.PointerHintOnMap!.Text);
            Assert.Equal(2, session.Picked.Count);

            host.Snapshot("align-alley");

            // a second click unpicks, a third picks again
            host.Click(new WpfPoint(250, 250));
            host.WaitFor(() => session.Picked.Count == 1, "the west parcel was not unpicked");

            host.Click(new WpfPoint(250, 250));
            host.WaitFor(() => session.Picked.Count == 2, "the west parcel was not picked again");

            // a drag pans and picks nothing; the marks go with the map
            var before = host.OnMap(reference.TheGeometry.Geometries[0].Points[0]);

            host.Drag(new WpfPoint(450, 250), new WpfPoint(480, 290));
            host.Pump(400);

            var after = host.OnMap(reference.TheGeometry.Geometries[0].Points[0]);

            Assert.True(Math.Abs(after.X - before.X - 30) < 2 && Math.Abs(after.Y - before.Y - 40) < 2, $"the drag did not pan the map: {before} to {after}");
            Assert.Equal(2, session.Picked.Count);
            Assert.Equal(4, host.Map.AlignMarksOnMap.AreaCount);

            host.Snapshot("align-panned");

            // nothing was written while picking
            Assert.Equal(100d * 100d, Area(east.TheGeometry) / (host.MapLength(1) * host.MapLength(1)), 0);

            host.Press(Key.Enter);

            var picks = host.Await(picking, "Enter did not end the picking");

            Assert.Same(session, picks);
            Assert.Equal(2, picks!.Picked.Count);
            Assert.Null(host.Map.AlignOnMap);
            Assert.Null(host.Map.AlignBarOnMap);
            Assert.Equal(0, host.Map.AlignMarksOnMap.AreaCount);
            Assert.Equal(0, host.Map.AlignMarksOnMap.OutlineCount);
        });
    }

    [Fact]
    public void TheBarsButtons_CancelAndApply_AndApplyNeedsAPick()
    {
        if (!MapUiHost.IsEnabled)
            return;

        MapUiHost.Run(host =>
        {
            WpfPoint Centre(System.Windows.FrameworkElement element)
                => element.TranslatePoint(new WpfPoint(element.ActualWidth / 2, element.ActualHeight / 2), host.Map);

            var (layer, reference, east, _) = AddParcels(host);

            var picking = host.ViewModel.PickNeighboursToAlignAsync(layer, reference);

            host.WaitFor(() => host.Map.AlignBarOnMap is { IsLoaded: true }, "the bar is not on the map");

            var bar = host.Map.AlignBarOnMap!;

            // one parcel is picked from the start, so there is something to apply
            Assert.True(bar.CanApply);

            host.Snapshot("align-bar");

            host.Click(Centre(bar.CancelButton));

            Assert.Null(host.Await(picking, "Cancel did not end the picking"));
            Assert.Null(host.Map.AlignBarOnMap);

            picking = host.ViewModel.PickNeighboursToAlignAsync(layer, reference);

            host.WaitFor(() => host.Map.AlignBarOnMap is { IsLoaded: true }, "the bar is not on the map again");

            bar = host.Map.AlignBarOnMap!;

            var session = host.Map.AlignOnMap!;

            // with the only pick unpicked there is nothing to apply: a click on Apply changes nothing
            host.Click(new WpfPoint(450, 250));
            host.WaitFor(() => session.Picked.Count == 0, "the east parcel was not unpicked");

            Assert.False(bar.CanApply);

            host.Click(Centre(bar.ApplyButton));
            host.Pump(200);

            Assert.Same(session, host.Map.AlignOnMap);
            Assert.Empty(session.Picked);

            host.Click(new WpfPoint(450, 250));
            host.WaitFor(() => session.Picked.Count == 1, "the east parcel was not picked again");

            Assert.True(bar.CanApply);

            host.Click(Centre(bar.ApplyButton));

            var picks = host.Await(picking, "Apply did not end the picking");

            Assert.Equal(east.Id, Assert.Single(picks!.Picked).Feature.Id);
            Assert.Null(host.Map.AlignBarOnMap);
        });
    }

    [Fact]
    public void EscAndARightClick_LeaveWithNoPicks()
    {
        if (!MapUiHost.IsEnabled)
            return;

        MapUiHost.Run(host =>
        {
            var (layer, reference, _, _) = AddParcels(host);

            var picking = host.ViewModel.PickNeighboursToAlignAsync(layer, reference);

            host.WaitFor(() => host.Map.AlignOnMap is not null, "the map did not start taking the clicks");

            host.Press(Key.Escape);

            Assert.Null(host.Await(picking, "Esc did not end the picking"));
            Assert.Null(host.Map.AlignOnMap);

            picking = host.ViewModel.PickNeighboursToAlignAsync(layer, reference);

            host.WaitFor(() => host.Map.AlignOnMap is not null, "the map did not start taking the clicks again");

            host.MoveTo(new WpfPoint(250, 250));
            host.RightClick();

            Assert.Null(host.Await(picking, "a right click did not end the picking"));
            Assert.Null(host.Map.AlignBarOnMap);

            // a click now picks nothing: the map is at rest
            host.Click(new WpfPoint(250, 250));
            host.Pump(200);

            Assert.Null(host.Map.AlignOnMap);
        });
    }
}

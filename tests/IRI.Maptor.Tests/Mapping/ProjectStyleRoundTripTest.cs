using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Helpers;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Extensions;
using IRI.Maptor.Presentation.Core.Models.Project;
using IRI.Maptor.Presentation.Wpf;
using IRI.Maptor.Presentation.Wpf.Cartography.Symbologies;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Models.Legend;
using IRI.Maptor.Presentation.Wpf.Services.Project;
using IRI.Maptor.Tests.Common;

using Path = System.IO.Path;
using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// What a .mtproj project keeps of a style: a drawing saved with its label off used to come back with the
/// label on, a see-through symbol came back solid, a right-to-left label came back left to right and a
/// fill lost one step of its transparency. Also that saving never damages the project that was there.
/// </summary>
[Collection(WpfCollection.Name)]
public sealed class ProjectStyleRoundTripTest : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "maptor-project-style-" + Guid.NewGuid().ToString("N"));

    public ProjectStyleRoundTripTest() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    private static Geometry<Point> Square()
        => Geometry<Point>.Create(
            new List<Point> { new(5_711_000, 4_260_000), new(5_712_000, 4_260_000), new(5_712_000, 4_261_000), new(5_711_000, 4_261_000) },
            GeometryType.Polygon, SridHelper.WebMercator);

    // the drawings get the label toggle the applications give them
    private static PasteDataTest.TestMap NewMap()
    {
        var map = new PasteDataTest.TestMap();

        map.DrawingItemCommands = [layer => LegendToggleCommand.CreateToggleLayerLabelCommand(map, layer)];

        return map;
    }

    /// <summary>Saves the map's project to a file and opens that file in a new map, as Save and Open do.</summary>
    private PasteDataTest.TestMap SaveAndReopen(PasteDataTest.TestMap map)
    {
        var projectFile = Path.Combine(_folder, "style.mtproj");

        MapProjectFile.Save(projectFile, new MapProjectService(map).BuildProject(projectFile));

        var reopened = NewMap();

        MapProjectLoadResult result = null!;

        PasteDataTest.Pump(async () => result = await new MapProjectService(reopened).ApplyAsync(MapProjectFile.Load(projectFile)!, projectFile));

        Assert.Empty(result.SkippedLayers);

        return reopened;
    }

    private static LegendToggleCommand LabelToggle(DrawingItemLayer drawing)
        => drawing.Commands.OfType<LegendToggleCommand>().Single();

    [Fact]
    public void ADrawingSavedWithItsLabelOff_ComesBackWithItsLabelOff() => WpfTestHost.Run(() =>
    {
        var map = NewMap();

        map.AddDrawingItem(Square(), "off");

        Assert.False(map.DrawingItems.Single().GetDefaultLabelParams()!.IsSelected);

        var drawing = SaveAndReopen(map).DrawingItems.Single();

        Assert.False(drawing.GetDefaultLabelParams()!.IsSelected);
        Assert.False(LabelToggle(drawing).IsSelected);
    });

    [Fact]
    public void ADrawingSavedWithItsLabelOn_ComesBackWithItsLabelOn() => WpfTestHost.Run(() =>
    {
        var map = NewMap();

        map.AddDrawingItem(Square(), "on");

        LabelToggle(map.DrawingItems.Single()).IsSelected = true;

        var drawing = SaveAndReopen(map).DrawingItems.Single();

        Assert.True(drawing.GetDefaultLabelParams()!.IsSelected);
        Assert.True(LabelToggle(drawing).IsSelected);
    });

    /// <summary>The label switch is in the style, so a drawing saved to its own file keeps it too.</summary>
    [Fact]
    public void ADrawingSavedToItsOwnFile_KeepsItsLabelSwitchAndDirection() => WpfTestHost.Run(() =>
    {
        var map = NewMap();

        map.AddDrawingItem(Square(), "file");

        var label = map.DrawingItems.Single().GetDefaultLabelParams()!;

        Assert.True(label.IsRtl); // a drawing's label starts right to left

        var read = DrawingItemLayer.Deserialize("file", map.DrawingItems.Single().Serialize())!.GetDefaultLabelParams()!;

        Assert.False(read.IsSelected);
        Assert.True(read.IsRtl);
    });

    /// <summary>A label that is on and left to right is written as before: nothing a reader elsewhere has to know.</summary>
    [Fact]
    public void ALabelThatIsOnAndLeftToRight_WritesNoOptionOfItsOwn() => WpfTestHost.Run(() =>
    {
        var label = VisualParameters.GetDefaultForDrawingItemLabels(Brushes.Black);

        label.IsSelected = true;
        label.IsRtl = false; // a drawing's label starts right to left

        var written = new ISymbolizer[] { new LabelSymbolizer(label, "name") }.ParseToSld(SpatialModelMode.Polygon);

        var xml = XmlHelper.Parse(written);

        Assert.DoesNotContain(SldExtensions.VendorLabelVisible, xml);
        Assert.DoesNotContain(SldExtensions.VendorRightToLeft, xml);

        var read = written.ParseToSymbolizers().OfType<LabelSymbolizer>().Single().Param!;

        Assert.True(read.IsSelected);
        Assert.False(read.IsRtl);
    });

    /// <summary>
    /// SLD has no opacity of a whole symbol: it is written into the fill's and the stroke's, so the symbol
    /// looks the same when it is read back (opacity 1, more transparent colours).
    /// </summary>
    [Fact]
    public void ASeeThroughSymbol_LooksTheSameAfterAProject() => WpfTestHost.Run(() =>
    {
        var map = NewMap();

        var fill = new SolidColorBrush(Color.FromArgb(200, 10, 20, 30));
        var stroke = new SolidColorBrush(Color.FromArgb(255, 40, 50, 60));

        map.AddDrawingItem(Square(), "band", new VisualParameters(fill, stroke, 2, opacity: 0.6));

        var read = SaveAndReopen(map).DrawingItems.Single().GetMainOrDefaultSymbology();

        Assert.Equal(1, read.Opacity);

        // 200 * 0.6 = 120 and 255 * 0.6 = 153
        Assert.Equal(Color.FromArgb(120, 10, 20, 30), ((SolidColorBrush)read.Fill).Color);
        Assert.Equal(Color.FromArgb(153, 40, 50, 60), ((SolidColorBrush)read.Stroke).Color);
    });

    /// <summary>Every alpha comes back as it was; with two decimals 80 came back as 79.</summary>
    [Fact]
    public void EveryFillAlpha_ComesBackAsItWas() => WpfTestHost.Run(() =>
    {
        for (int alpha = 1; alpha <= 255; alpha++)
        {
            var fill = new SolidColorBrush(Color.FromArgb((byte)alpha, 10, 20, 30));

            var sld = new ISymbolizer[] { new SimpleSymbolizer(new VisualParameters(fill, Brushes.Black, 1, opacity: 1)) }.ParseToSld(SpatialModelMode.Polygon);

            var read = sld.ParseToSymbolizers().OfType<SimpleSymbolizer>().Single().Param!;

            Assert.Equal(alpha, ((SolidColorBrush)read.Fill).Color.A);
        }
    });

    [Fact]
    public void Save_ReplacesTheProjectThatWasThere_AndLeavesNothingBeside()
    {
        var projectFile = Path.Combine(_folder, "safe.mtproj");

        MapProjectFile.Save(projectFile, new MapProject { Name = "first" });
        MapProjectFile.Save(projectFile, new MapProject { Name = "second" });

        Assert.Equal("second", MapProjectFile.Load(projectFile)!.Name);
        Assert.Equal(new[] { projectFile }, Directory.GetFiles(_folder));
    }

    /// <summary>A save that cannot finish leaves the project that was there as it was.</summary>
    [Fact]
    public void ASaveThatFails_LeavesTheProjectThatWasThere()
    {
        var projectFile = Path.Combine(_folder, "kept.mtproj");

        MapProjectFile.Save(projectFile, new MapProject { Name = "kept" });

        // the project is open elsewhere: it cannot be replaced
        using (new FileStream(projectFile, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.ThrowsAny<Exception>(() => MapProjectFile.Save(projectFile, new MapProject { Name = "new" }));
        }

        Assert.Equal("kept", MapProjectFile.Load(projectFile)!.Name);
        Assert.Equal(new[] { projectFile }, Directory.GetFiles(_folder));
    }
}

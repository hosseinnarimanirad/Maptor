using System.Collections.Generic;
using System.Linq;

using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Core.Data;
using IRI.Maptor.Presentation.Core.Models;
using IRI.Maptor.Presentation.Wpf.ViewModels;
using IRI.Maptor.Presentation.Wpf.ViewModels.Map;
using IRI.Maptor.Tests.Common;

using Xunit;

using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// The coordinate panel's choice of coordinate system: one choice per panel, remembered between
/// runs, and never showing the numbers of another position.
/// </summary>
[Collection(WpfCollection.Name)]
public class CoordinatePanelViewModelTest
{
    /// <summary>Longitude, latitude. UTM zone 31.</summary>
    private static readonly Point Paris = new Point(2.2945, 48.8584);

    /// <summary>Longitude, latitude. UTM zone 18.</summary>
    private static readonly Point NewYork = new Point(-74.0445, 40.6892);

    private sealed class TestMap : MapViewModelBase
    {
        public TestMap(IGeneralSettings? settings = null, bool addWebMercatorFirst = false)
        {
            if (addWebMercatorFirst)
                CoordinatePanel.SpatialReferences.Add(SpatialReferenceItems.WebMercator);

            InitializeSettings(null, null, null, settings);

            // What the applications do: their extra systems are added after the settings are read.
            if (!addWebMercatorFirst)
                CoordinatePanel.SpatialReferences.Add(SpatialReferenceItems.WebMercator);
        }
    }

    private static SpatialReferenceItem ItemFor(CoordinatePanelViewModel panel, CoordinateDisplayMode mode)
        => panel.SpatialReferences.Single(item => item.CoordinateDisplayMode == mode);

    [Fact]
    public void ANewPanel_ShowsDecimalDegrees()
    {
        var panel = new CoordinatePanelViewModel();

        Assert.NotNull(panel.SelectedItem);
        Assert.Equal(CoordinateDisplayMode.GeodeticDecimal, panel.SelectedItem!.CoordinateDisplayMode);
        Assert.Single(panel.SpatialReferences, item => item.IsSelected);
    }

    /// <summary>
    /// The items used to be shared statics: the second panel found the first item already selected,
    /// was never told, and stayed without a system (an empty panel).
    /// </summary>
    [Fact]
    public void ASecondPanel_HasItsOwnSelection()
    {
        var first = new CoordinatePanelViewModel();
        var second = new CoordinatePanelViewModel();

        Assert.NotNull(second.SelectedItem);
        Assert.NotSame(first.SelectedItem, second.SelectedItem);

        second.SelectedItem = ItemFor(second, CoordinateDisplayMode.UTM);

        Assert.Equal(CoordinateDisplayMode.GeodeticDecimal, first.SelectedItem!.CoordinateDisplayMode);
        Assert.Equal(CoordinateDisplayMode.UTM, second.SelectedItem!.CoordinateDisplayMode);
    }

    [Fact]
    public void TwoPanels_DoNotShowEachOthersPosition()
    {
        var first = new CoordinatePanelViewModel();
        var second = new CoordinatePanelViewModel();

        first.SetPosition(Paris);

        var parisX = first.SelectedItem!.XValue;

        second.SetPosition(NewYork);

        Assert.Equal(parisX, first.SelectedItem.XValue);
        Assert.NotEqual(parisX, second.SelectedItem!.XValue);
    }

    /// <summary>What the list's radio button does: it writes the item's flag.</summary>
    [Fact]
    public void CheckingAnItem_MakesItTheSystemInUse()
    {
        var panel = new CoordinatePanelViewModel();

        var raised = new List<string?>();

        panel.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        var utm = ItemFor(panel, CoordinateDisplayMode.UTM);

        utm.IsSelected = true;

        Assert.Same(utm, panel.SelectedItem);
        Assert.Equal(CoordinateDisplayMode.UTM, panel.PreferredMode);
        Assert.Single(panel.SpatialReferences, item => item.IsSelected);
        Assert.Contains(nameof(CoordinatePanelViewModel.SelectedItem), raised);
    }

    /// <summary>
    /// Only the system in use is filled on a mouse move, so the one switched to used to show
    /// nothing, or the place the mouse was at when it was last in use.
    /// </summary>
    [Fact]
    public void SwitchingSystem_ShowsTheCurrentPositionAtOnce()
    {
        var panel = new CoordinatePanelViewModel();

        var utm = ItemFor(panel, CoordinateDisplayMode.UTM);

        panel.SelectedItem = utm;
        panel.SetPosition(Paris);

        var parisEasting = utm.XValue;

        panel.SelectedItem = ItemFor(panel, CoordinateDisplayMode.GeodeticDecimal);
        panel.SetPosition(NewYork);

        panel.SelectedItem = utm;

        Assert.False(string.IsNullOrEmpty(utm.XValue));
        Assert.NotEqual(parisEasting, utm.XValue);
    }

    [Fact]
    public void SwitchingSystem_BeforeAnyPosition_LeavesTheFieldsEmpty()
    {
        var panel = new CoordinatePanelViewModel();

        panel.SelectedItem = ItemFor(panel, CoordinateDisplayMode.UTM);

        Assert.True(string.IsNullOrEmpty(panel.SelectedItem!.XValue));
    }

    [Fact]
    public void AnItemOfAnotherPanel_IsNotAccepted()
    {
        var panel = new CoordinatePanelViewModel();
        var other = new CoordinatePanelViewModel();

        panel.SelectedItem = ItemFor(other, CoordinateDisplayMode.UTM);

        Assert.Equal(CoordinateDisplayMode.GeodeticDecimal, panel.SelectedItem!.CoordinateDisplayMode);
    }

    /// <summary>
    /// The stored system may not be offered yet when the settings are read. The panel waits for it,
    /// and falling back in the meantime is not a choice: it must not be reported for saving.
    /// </summary>
    [Fact]
    public void APreferredSystemAddedLater_IsSelectedWhenItArrives()
    {
        var panel = new CoordinatePanelViewModel();

        var reported = new List<CoordinateDisplayMode>();

        panel.PreferredModeChanged += reported.Add;

        panel.PreferredMode = CoordinateDisplayMode.WebMercator;

        Assert.Equal(CoordinateDisplayMode.GeodeticDecimal, panel.SelectedItem!.CoordinateDisplayMode);

        panel.SpatialReferences.Add(SpatialReferenceItems.WebMercator);

        Assert.Equal(CoordinateDisplayMode.WebMercator, panel.SelectedItem!.CoordinateDisplayMode);
        Assert.Equal(new[] { CoordinateDisplayMode.WebMercator }, reported);
    }

    [Fact]
    public void RemovingTheSystemInUse_FallsBackWithoutChangingThePreference()
    {
        var panel = new CoordinatePanelViewModel();

        var utm = ItemFor(panel, CoordinateDisplayMode.UTM);

        panel.SelectedItem = utm;

        panel.SpatialReferences.Remove(utm);

        Assert.NotNull(panel.SelectedItem);
        Assert.NotSame(utm, panel.SelectedItem);
        Assert.Equal(CoordinateDisplayMode.UTM, panel.PreferredMode);
    }

    [Fact]
    public void GeneralSettings_DisplayMode_DefaultsToDecimalDegrees()
    {
        Assert.Equal(CoordinateDisplayMode.GeodeticDecimal, GeneralSettings.Default.CoordinatePanel_DisplayMode);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheMap_RestoresTheStoredSystem(bool addWebMercatorFirst)
    {
        WpfTestHost.Run(() =>
        {
            var settings = GeneralSettings.Default;

            settings.CoordinatePanel_DisplayMode = CoordinateDisplayMode.WebMercator;

            var map = new TestMap(settings, addWebMercatorFirst);

            Assert.Equal(CoordinateDisplayMode.WebMercator, map.CoordinatePanel.SelectedItem!.CoordinateDisplayMode);
            Assert.Equal(CoordinateDisplayMode.WebMercator, settings.CoordinatePanel_DisplayMode);
        });
    }

    /// <summary>The host saves off the settings' PropertyChanged, so this is the whole save path.</summary>
    [Fact]
    public void TheMap_WritesTheUsersChoiceToTheSettings()
    {
        WpfTestHost.Run(() =>
        {
            var map = new TestMap();

            var changes = 0;

            map.GeneralSettings.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(IGeneralSettings.CoordinatePanel_DisplayMode))
                    changes++;
            };

            ItemFor(map.CoordinatePanel, CoordinateDisplayMode.UTM).IsSelected = true;

            Assert.Equal(CoordinateDisplayMode.UTM, map.GeneralSettings.CoordinatePanel_DisplayMode);
            Assert.Equal(1, changes);
        });
    }

    /// <summary>A stored system the host does not offer leaves the panel on its first one, and the stored value alone.</summary>
    [Fact]
    public void TheMap_KeepsAStoredSystemItDoesNotOffer()
    {
        WpfTestHost.Run(() =>
        {
            var settings = GeneralSettings.Default;

            settings.CoordinatePanel_DisplayMode = CoordinateDisplayMode.TM;

            var map = new TestMap(settings);

            Assert.Equal(CoordinateDisplayMode.GeodeticDecimal, map.CoordinatePanel.SelectedItem!.CoordinateDisplayMode);
            Assert.Equal(CoordinateDisplayMode.TM, settings.CoordinatePanel_DisplayMode);
        });
    }
}

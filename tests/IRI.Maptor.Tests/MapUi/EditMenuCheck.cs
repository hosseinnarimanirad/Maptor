using System.Linq;

using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Presentation.Wpf.Snapping;

using WpfPoint = System.Windows.Point;

namespace IRI.Maptor.Tests.MapUi;

/// <summary>What the mouse checks ask of the right-click menu of an edit (the ring), while it is on the map.</summary>
internal static class EditMenuCheck
{
    public static RingMenuView Ring(MapUiHost host)
    {
        var ring = host.Map.RingMenuOnMap;

        Assert.NotNull(ring);

        return ring!;
    }

    /// <summary>The names of the actions of the menu, in order (not those a group holds).</summary>
    public static string[] Texts(MapUiHost host) => Ring(host).Menu.Items.Select(i => i.Text).ToArray();

    /// <summary>An action of the menu, or of one of its groups.</summary>
    public static EditMenuItem Item(MapUiHost host, string text)
    {
        var menu = Ring(host).Menu;

        var item = menu.Items.Concat(menu.Items.SelectMany(i => i.Children)).FirstOrDefault(i => i.Text == text);

        Assert.True(item is not null, $"the menu has no action \"{text}\"");

        return item!;
    }

    /// <summary>Does what a click on the button does, without the mouse (for an action of a group: as if it were shown).</summary>
    public static void Run(MapUiHost host, string text) => Ring(host).Choose(Item(host, text));

    /// <summary>Clicks the button with the real mouse.</summary>
    public static void Click(MapUiHost host, string text) => host.Click(CentreOf(host, text));

    /// <summary>The middle of the button, on the map; the button must be shown and in the window.</summary>
    public static WpfPoint CentreOf(MapUiHost host, string text)
    {
        var ring = Ring(host);

        // the buttons fly out to their places when the ring or a group opens
        host.WaitFor(() => !ring.IsAnimating, "the buttons of the ring did not settle");

        var button = ring.ButtonOf(Item(host, text));

        Assert.True(button is not null, $"the button \"{text}\" is not shown");
        Assert.True(System.Windows.PresentationSource.FromVisual(button!) is not null, $"the button \"{text}\" is not in the window");

        return button!.TranslatePoint(new WpfPoint(button.ActualWidth / 2, button.ActualHeight / 2), host.Map);
    }

    /// <summary>The middle of the ring (the place it is for), on the map.</summary>
    public static WpfPoint Centre(MapUiHost host) => Ring(host).TranslatePoint(new WpfPoint(0, 0), host.Map);
}

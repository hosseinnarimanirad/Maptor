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

    /// <summary>The names of the buttons of the ring, from left to right (not those a group holds), "More" last when it is shown.</summary>
    public static string[] Texts(MapUiHost host)
    {
        var ring = Ring(host);

        var texts = ring.Arrangement.Places.Select(p => p.Item.Text);

        return (ring.Arrangement.MoreSlot is null ? texts : texts.Append(ring.Menu.MoreText)).ToArray();
    }

    /// <summary>The names of the lines of the menu that "More" opens (not those a line holds).</summary>
    public static string[] UnderMore(MapUiHost host) => Ring(host).Arrangement.Overflow.Select(i => i.Text).ToArray();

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

    /// <summary>
    /// Clicks the button with the real mouse; "More" by its name. An action that is not shown yet is shown first
    /// (<see cref="Reveal"/>).
    /// </summary>
    public static void Click(MapUiHost host, string text)
    {
        if (text == Ring(host).Menu.MoreText)
            host.Click(CentreOf(host, text));
        else
            Click(host, Item(host, text));
    }

    /// <summary>Clicks the button or the line of the action with the real mouse, showing it first when it is not shown.</summary>
    public static void Click(MapUiHost host, EditMenuItem item)
    {
        Reveal(host, item);

        host.Click(CentreOf(host, item));
    }

    /// <summary>
    /// Brings the action in reach of the mouse, as a user would: for an action of a group of the ring, rests on the
    /// group until it opens; for an action in the menu of "More", clicks "More", and for one a line of that menu
    /// holds, goes onto the line so its lines open.
    /// </summary>
    public static void Reveal(MapUiHost host, EditMenuItem item)
    {
        var ring = Ring(host);

        if (ring.Arrangement.Places.Select(p => p.Item).FirstOrDefault(g => g.Children.Contains(item)) is { } group)
        {
            if (!ReferenceEquals(ring.OpenGroup, group))
            {
                host.MoveTo(CentreOf(host, group));

                host.WaitFor(() => ReferenceEquals(ring.OpenGroup, group), $"the group \"{group.Text}\" did not open");
            }

            return;
        }

        if (ring.Arrangement.Overflow.FirstOrDefault(i => ReferenceEquals(i, item) || i.Children.Contains(item)) is not { } line)
            return;

        if (ring.MoreList is null)
        {
            host.Click(CentreOf(host, ring.Menu.MoreText));

            host.WaitFor(() => ring.MoreList is not null, "the menu of More did not open");

            host.Pump(150);
        }

        if (!ReferenceEquals(line, item))
        {
            host.MoveTo(CentreOf(host, line));

            host.WaitFor(() => ring.MoreList!.RowOf(item) is not null, $"the lines of \"{line.Text}\" did not open");

            host.Pump(150);
        }
    }

    /// <summary>The middle of the button, on the map; the button must be shown and in the window. "More" by its name.</summary>
    public static WpfPoint CentreOf(MapUiHost host, string text)
        => CentreOf(host, text == Ring(host).Menu.MoreText ? null : Item(host, text));

    /// <summary>The middle of the button of the action, or of its line in the menu of "More"; of "More" itself for null.</summary>
    public static WpfPoint CentreOf(MapUiHost host, EditMenuItem? item)
    {
        var ring = Ring(host);

        var text = item?.Text ?? ring.Menu.MoreText;

        // the buttons fly out to their places when the ring or a group opens
        host.WaitFor(() => !ring.IsAnimating, "the buttons of the ring did not settle");

        // "More" is a button of the ring itself; an action with no button has a line in the menu it opens
        var button = item is null ? ring.MoreButton : ring.ButtonOf(item) ?? ring.MoreList?.RowOf(item);

        Assert.True(button is not null, $"the button \"{text}\" is not shown");
        Assert.True(System.Windows.PresentationSource.FromVisual(button!) is not null, $"the button \"{text}\" is not in the window");

        return button!.TranslatePoint(new WpfPoint(button.ActualWidth / 2, button.ActualHeight / 2), host.Map);
    }

    /// <summary>The middle of the ring (the place it is for), on the map.</summary>
    public static WpfPoint Centre(MapUiHost host) => Ring(host).TranslatePoint(new WpfPoint(0, 0), host.Map);
}

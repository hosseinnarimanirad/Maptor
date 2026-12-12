using System.Linq;

using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Presentation.Wpf.Snapping;

using WpfPoint = System.Windows.Point;

namespace IRI.Maptor.Tests.MapUi;

/// <summary>What the mouse checks ask of the right-click menu of an edit, while it is on the map.</summary>
internal static class EditMenuCheck
{
    public static EditMenuView Menu(MapUiHost host)
    {
        var menu = host.Map.EditMenuOnMap;

        Assert.NotNull(menu);

        return menu!;
    }

    /// <summary>The names of the lines of the menu, in order (not those a line opens).</summary>
    public static string[] Texts(MapUiHost host) => Menu(host).Menu.Items.Select(i => i.Text).ToArray();

    // a line of the menu, or of the line that is open
    private static EditMenuItem Item(EditMenuView menu, string text)
    {
        var item = menu.Menu.Items.Concat(menu.Menu.Items.SelectMany(i => i.Children)).FirstOrDefault(i => i.Text == text);

        Assert.True(item is not null, $"the menu has no line \"{text}\"");

        return item!;
    }

    /// <summary>Does what a click on the line does, without the mouse.</summary>
    public static void Run(MapUiHost host, string text)
    {
        var menu = Menu(host);

        menu.Choose(Item(menu, text));
    }

    /// <summary>Clicks the line with the real mouse.</summary>
    public static void Click(MapUiHost host, string text) => host.Click(CentreOf(host, text));

    /// <summary>The middle of the line, on the map; the line must be shown and in the window.</summary>
    public static WpfPoint CentreOf(MapUiHost host, string text)
    {
        var menu = Menu(host);

        var row = menu.RowOf(Item(menu, text));

        Assert.True(row is not null, $"the line \"{text}\" is not shown");
        Assert.True(System.Windows.PresentationSource.FromVisual(row!) is not null, $"the line \"{text}\" is not in the window");

        return row!.TranslatePoint(new WpfPoint(row.ActualWidth / 2, row.ActualHeight / 2), host.Map);
    }
}

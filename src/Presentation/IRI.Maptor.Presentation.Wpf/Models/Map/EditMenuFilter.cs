using System.Collections.Generic;

namespace IRI.Maptor.Presentation.Wpf.Models;

/// <summary>
/// Takes the advanced actions (<see cref="EditMenuItem.IsAdvanced"/>) out of the actions of an edit menu, for where
/// the advanced edit tools are not offered. A group keeps its other actions, and goes when none is left.
/// </summary>
public static class EditMenuFilter
{
    public static List<EditMenuItem> WithoutAdvanced(IEnumerable<EditMenuItem> items)
    {
        var result = new List<EditMenuItem>();

        foreach (var item in items)
        {
            if (item.IsAdvanced)
                continue;

            if (!item.HasChildren)
            {
                result.Add(item);

                continue;
            }

            var children = WithoutAdvanced(item.Children);

            if (children.Count == 0)
                continue;

            result.Add(children.Count == item.Children.Count ? item : item.WithChildren(children));
        }

        return result;
    }
}

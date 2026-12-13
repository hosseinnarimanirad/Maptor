using System.Collections.Generic;
using System.Linq;

namespace IRI.Maptor.Presentation.Wpf.Models;

/// <summary>
/// The default action of each group of the edit menu: the one used last while the application runs, else the first
/// one given. Never an action that removes something. Nothing is saved: each start begins from the first ones.
/// </summary>
public sealed class EditMenuDefaults
{
    /// <summary>The defaults of this run of the application, shared by every map.</summary>
    public static EditMenuDefaults Session { get; } = new();

    // group id -> id of the action used last
    private readonly Dictionary<string, string> _last = new();

    /// <summary>What a click on the group runs; null when every action of it removes something (or it has none).</summary>
    public EditMenuItem? DefaultOf(EditMenuItem group)
    {
        if (!group.HasChildren || group.OpensOnClick)
            return null;

        if (_last.TryGetValue(group.Id, out var id) && group.Children.FirstOrDefault(c => c.Id == id && CanBeDefault(c)) is { } used)
            return used;

        return group.Children.FirstOrDefault(CanBeDefault);
    }

    /// <summary><paramref name="action"/> of <paramref name="group"/> was used: it is the group's default from now on.</summary>
    public void Used(EditMenuItem group, EditMenuItem action)
    {
        if (CanBeDefault(action) && group.Children.Contains(action))
            _last[group.Id] = action.Id;
    }

    /// <summary>Back to the first actions of every group.</summary>
    public void Clear() => _last.Clear();

    private static bool CanBeDefault(EditMenuItem action) => !action.IsDanger && !action.HasChildren && action.Run is not null;
}

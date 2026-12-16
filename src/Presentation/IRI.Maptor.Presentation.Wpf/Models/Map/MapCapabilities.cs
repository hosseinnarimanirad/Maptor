using System;
using System.ComponentModel;

namespace IRI.Maptor.Presentation.Wpf.Models;

/// <summary>
/// Answers "is this capability allowed now?" for the map's own user interface. The map knows nothing about users,
/// roles or permissions: the application gives one rule (<see cref="SetRule"/>) that maps a
/// <see cref="MapCapability"/> to its own user management, and calls <see cref="Refresh"/> when the answer may have
/// changed (sign-in, sign-out). With no rule everything is allowed.
/// <para>
/// The user's own choice comes on top: in the simple interface (<c>IMapSettings.IsSimpleMode</c>) the capabilities
/// marked advanced (<see cref="IsAdvanced"/>) are not offered, whatever the rule says. So a capability is offered
/// when the rule allows it and the interface shows it.
/// </para>
/// </summary>
/// <remarks>
/// Views bind <c>{Binding Capabilities[GeometryDetails]}</c> (the member's name); code asks <see cref="Has"/>. An
/// unknown name answers false, so a typo in XAML hides the control rather than showing it. This decides only what the
/// user interface offers: a server must check again whatever matters.
/// </remarks>
public sealed class MapCapabilities : INotifyPropertyChanged
{
    private readonly Func<bool>? _isSimpleMode;

    private Func<MapCapability, bool>? _rule;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <param name="isSimpleMode">
    /// Whether the user chose the simple interface, asked every time; null is the advanced interface. The owner
    /// calls <see cref="Refresh"/> when the answer changes.
    /// </param>
    public MapCapabilities(Func<bool>? isSimpleMode = null)
    {
        _isSimpleMode = isSimpleMode;
    }

    /// <summary>
    /// Whether the simple interface leaves this capability out. Snapping and the drawing guides are not
    /// capabilities at all: they are offered to everyone.
    /// </summary>
    public static bool IsAdvanced(MapCapability capability) => capability switch
    {
        MapCapability.GeometryDetails => true,
        MapCapability.AdvancedEditTools => true,
        MapCapability.Trace => true,
        _ => false,
    };

    /// <summary>By <see cref="MapCapability"/> member name, e.g. "GeometryDetails".</summary>
    public bool this[string name]
        => Enum.TryParse<MapCapability>(name, out var capability) && Enum.IsDefined(capability) && Has(capability);

    public bool Has(MapCapability capability)
    {
        if (IsAdvanced(capability) && _isSimpleMode?.Invoke() == true)
            return false;

        return _rule?.Invoke(capability) ?? true;
    }

    /// <summary>The application's rule; null allows everything again. Call it on the UI thread.</summary>
    public void SetRule(Func<MapCapability, bool>? rule)
    {
        _rule = rule;

        Refresh();
    }

    /// <summary>Re-reads every indexer binding ("Item[]"). Call it on the UI thread.</summary>
    public void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
}

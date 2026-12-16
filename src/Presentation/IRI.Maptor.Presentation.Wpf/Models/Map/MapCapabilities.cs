using System;
using System.ComponentModel;

namespace IRI.Maptor.Presentation.Wpf.Models;

/// <summary>
/// Answers "is this capability allowed now?" for the map's own user interface. The map knows nothing about users,
/// roles or permissions: the application gives one rule (<see cref="SetRule"/>) that maps a
/// <see cref="MapCapability"/> to its own user management, and calls <see cref="Refresh"/> when the answer may have
/// changed (sign-in, sign-out). With no rule everything is allowed.
/// </summary>
/// <remarks>
/// Views bind <c>{Binding Capabilities[GeometryDetails]}</c> (the member's name); code asks <see cref="Has"/>. An
/// unknown name answers false, so a typo in XAML hides the control rather than showing it. This decides only what the
/// user interface offers: a server must check again whatever matters.
/// </remarks>
public sealed class MapCapabilities : INotifyPropertyChanged
{
    private Func<MapCapability, bool>? _rule;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>By <see cref="MapCapability"/> member name, e.g. "GeometryDetails".</summary>
    public bool this[string name]
        => Enum.TryParse<MapCapability>(name, out var capability) && Enum.IsDefined(capability) && Has(capability);

    public bool Has(MapCapability capability) => _rule?.Invoke(capability) ?? true;

    /// <summary>The application's rule; null allows everything again. Call it on the UI thread.</summary>
    public void SetRule(Func<MapCapability, bool>? rule)
    {
        _rule = rule;

        Refresh();
    }

    /// <summary>Re-reads every indexer binding ("Item[]"). Call it on the UI thread.</summary>
    public void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
}

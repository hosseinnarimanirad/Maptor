using System;
using System.Collections.Generic;
using System.Threading.Tasks;

using IRI.Maptor.Core.Versioning;

namespace IRI.Maptor.Presentation.Wpf.ViewModels.LayerSettingsAdmin;

/// <summary>
/// The server's registry of versioned layers as the layer-settings admin window needs it. The application supplies
/// the calls (typically VersioningWebApi over its signed-in client); each throws on failure, with a message that can
/// be shown to the user. An application without versioning gives the window none, and the switch is not shown.
/// </summary>
public class LayerVersioningFunctions
{
    /// <summary>Every registered layer with its switch; empty when the server has no versioning.</summary>
    public required Func<Task<List<VersionedLayerInfoDto>>> LoadLayersAsync { get; init; }

    /// <summary>Switches one layer (by its key). Null when the user may only see the switches.</summary>
    public Func<Guid, bool, Task<VersionedLayerInfoDto>>? SetLayerVersioningAsync { get; init; }
}

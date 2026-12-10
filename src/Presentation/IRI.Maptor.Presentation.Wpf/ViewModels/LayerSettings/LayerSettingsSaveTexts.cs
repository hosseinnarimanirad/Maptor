using System;

using IRI.Maptor.Core.Common.Exceptions;
using IRI.Maptor.Presentation.Core.Localization;

namespace IRI.Maptor.Presentation.Wpf.ViewModels.LayerSettings;

/// <summary>The text of a failed save, for the Layer Settings tabs that save a layer's edits.</summary>
public static class LayerSettingsSaveTexts
{
    /// <summary>
    /// Why the save failed, in the user's language when the failure is a known one (no save address, a
    /// versioning rule). A plain <see cref="DomainException"/> or an unknown error has a general text only:
    /// its own message says more.
    /// </summary>
    public static string FailureReason(Exception exception)
    {
        return exception is DomainException { MessageResourceKey: var key } &&
               key is not ("message_error_domainException" or "message_error_unknown")
            ? LocalizationManager.Instance[key]
            : exception.Message;
    }
}

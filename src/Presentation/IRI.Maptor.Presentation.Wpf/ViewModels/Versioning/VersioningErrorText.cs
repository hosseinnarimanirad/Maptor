using System;
using System.Linq;

using IRI.Maptor.Core.Common.Services;
using IRI.Maptor.Core.Versioning;
using IRI.Maptor.Presentation.Core.Localization;

namespace IRI.Maptor.Presentation.Wpf.ViewModels.Versioning;

/// <summary>Words a failed /Versioning call in the current language.</summary>
public static class VersioningErrorText
{
    /// <summary>
    /// The error's detail is a resource key, with the values of its placeholders beside it. A versioning key this
    /// client has no text for is shown as the general message with its code.
    /// </summary>
    /// <param name="error">What the server answered.</param>
    /// <param name="fallback">Shown when the error says nothing at all.</param>
    public static string Describe(ProblemDetails? error, string fallback)
    {
        var key = error?.Detail;

        // a route the server does not know: it is older than this client
        if (error?.Status == 404 && (string.IsNullOrWhiteSpace(key) || key.Contains(' ')))
            return LocalizationManager.Instance["versioning_error_serverOutdated"];

        if (string.IsNullOrWhiteSpace(key) || key.Contains(' '))
            return error?.Detail ?? error?.Title ?? fallback;

        var text = LocalizationManager.Instance[key];

        if (string.IsNullOrWhiteSpace(text) || text.StartsWith("#", StringComparison.Ordinal))
        {
            return key.StartsWith(VersioningException.ResourceKeyPrefix, StringComparison.Ordinal)
                ? $"{LocalizationManager.Instance["message_error_domainException"]} ({key.Substring(VersioningException.ResourceKeyPrefix.Length)})"
                : key;
        }

        if (error?.Parameters is not { Length: > 0 } parameters)
            return text;

        try
        {
            return string.Format(text, parameters.Select(p => p?.ToString()).ToArray<object?>());
        }
        catch (FormatException)
        {
            return text;
        }
    }
}

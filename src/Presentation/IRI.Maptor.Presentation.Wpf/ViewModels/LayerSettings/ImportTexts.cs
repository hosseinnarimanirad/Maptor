using System;
using System.Linq;

using IRI.Maptor.Core.Spatial.Importing;
using IRI.Maptor.Presentation.Core.Localization;

namespace IRI.Maptor.Presentation.Wpf.ViewModels.LayerSettings;

/// <summary>
/// Localized texts for what an import finds in a row (<see cref="ImportIssue"/>, <see cref="ImportCheck"/>). Keys:
/// <c>importIssue_kind_*</c> (one per <see cref="ImportIssueKind"/>, camelCase; {0} the field, {1} the value) and
/// <c>importCheck_kind_*</c> (one per <see cref="ImportCheckKind"/>). A shape's problems are named by
/// <see cref="GeometryIssueTexts"/>.
/// </summary>
public static class ImportTexts
{
    private static string L(string key) => LocalizationManager.Instance[key];

    private static string Key(string prefix, Enum kind)
    {
        var name = kind.ToString();

        return $"{prefix}{char.ToLowerInvariant(name[0])}{name.Substring(1)}";
    }

    /// <summary>Why the row does not fit the layer's fields, e.g. "Name: a value is required".</summary>
    public static string IssueText(ImportIssue issue) => string.Format(L(Key("importIssue_kind_", issue.Kind)), issue.Field, issue.Value);

    /// <summary>What a check found, e.g. "Same shape as row 12".</summary>
    public static string CheckText(ImportCheck check) => check.Kind switch
    {
        ImportCheckKind.DuplicateInFile => string.Format(L(Key("importCheck_kind_", check.Kind)), check.OtherRowNumber),
        ImportCheckKind.DuplicateInLayer => string.Format(L(Key("importCheck_kind_", check.Kind)), check.LayerFeatureId),
        _ => string.Format(L(Key("importCheck_kind_", check.Kind)), string.Join(", ", check.GeometryIssues.Select(GeometryIssueTexts.KindTitle))),
    };

    /// <summary>Everything found in one row, one finding per line; empty for a row with nothing to say.</summary>
    public static string CandidateText(ImportCandidate candidate)
        => string.Join(Environment.NewLine, candidate.Result.Issues.Select(IssueText).Concat(candidate.Checks.Select(CheckText)));
}

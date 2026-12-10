using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Documents;

namespace IRI.Maptor.Presentation.Wpf.Controls;

/// <summary>One part of a guide page: a main heading and the blocks up to the next one.</summary>
/// <param name="Title">The heading's text, shown in the guide's contents list.</param>
/// <param name="Heading">The heading paragraph; null for none (a page without headings is one section).</param>
public sealed record GuideSection(string Title, Paragraph? Heading);

/// <summary>
/// Splits a guide page into its sections at the paragraphs styled <see cref="HeadingStyleKey"/>, for the contents
/// list of <see cref="GuideWindow"/>. Subheadings stay inside their section.
/// </summary>
/// <remarks>
/// The blocks before the first heading (the title and the lead) open the first section, so the first page still
/// starts with what the tool is for.
/// </remarks>
public static class GuideSections
{
    /// <summary>The style key of a main heading in Assets/Styles/Guide.xaml.</summary>
    public const string HeadingStyleKey = "IRI.Maptor.Styles.Guide.Heading";

    /// <summary>The sections of <paramref name="document"/>, in reading order, without changing it.</summary>
    public static IReadOnlyList<GuideSection> Find(FlowDocument document)
    {
        var headingStyle = document.TryFindResource(HeadingStyleKey) as Style;

        var headings = headingStyle is null
            ? new List<Paragraph>()
            : document.Blocks.OfType<Paragraph>().Where(p => ReferenceEquals(p.Style, headingStyle)).ToList();

        if (headings.Count == 0)
            return new[] { new GuideSection(string.Empty, null) };

        return headings.Select(h => new GuideSection(TextOf(h), h)).ToList();
    }

    /// <summary>
    /// The index of the section whose heading is named <paramref name="key"/> (the paragraph's <c>Name</c>, the same
    /// in every language of a guide; case is ignored), or -1. A lamp beside a part of a tool opens its section by it.
    /// </summary>
    public static int IndexOf(IReadOnlyList<GuideSection> sections, string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
            return -1;

        for (int i = 0; i < sections.Count; i++)
        {
            if (string.Equals(sections[i].Heading?.Name, key, System.StringComparison.OrdinalIgnoreCase))
                return i;
        }

        return -1;
    }

    /// <summary>
    /// As <see cref="IndexOf(IReadOnlyList{GuideSection}, string?)"/>, but <paramref name="key"/> may also name any
    /// other block of <paramref name="document"/> (a subheading, say): then it is the index of the section that holds
    /// that block. <paramref name="sections"/> must be <see cref="Find"/> of <paramref name="document"/>. -1 for none.
    /// </summary>
    public static int IndexOf(FlowDocument document, IReadOnlyList<GuideSection> sections, string? key)
    {
        var index = IndexOf(sections, key);

        if (index >= 0)
            return index;

        var block = FindBlock(document, key);

        if (block is null)
            return -1;

        var all = document.Blocks.ToList();

        var at = all.IndexOf(block);

        // the last section whose heading comes before the block; blocks before the first heading open section 0
        for (int i = sections.Count - 1; i > 0; i--)
        {
            var heading = sections[i].Heading;

            if (heading is not null && all.IndexOf(heading) < at)
                return i;
        }

        return 0;
    }

    /// <summary>
    /// The top-level block of <paramref name="document"/> named <paramref name="key"/> (its <c>Name</c>; case is
    /// ignored), or null. What a lamp names to open the guide on a subheading rather than on a whole section.
    /// </summary>
    public static Block? FindBlock(FlowDocument document, string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
            return null;

        return document.Blocks.FirstOrDefault(b => string.Equals(b.Name, key, System.StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Moves the blocks of section <paramref name="index"/> (as found by <see cref="Find"/>) out of
    /// <paramref name="document"/> into a new page that shares its resources. The source document is consumed:
    /// split a fresh copy for each section.
    /// </summary>
    public static FlowDocument TakeSection(FlowDocument document, int index)
    {
        var sections = Find(document);

        var all = document.Blocks.ToList();

        int start = index == 0 || sections[index].Heading is null ? 0 : all.IndexOf(sections[index].Heading!);

        int end = index + 1 < sections.Count ? all.IndexOf(sections[index + 1].Heading!) : all.Count;

        var page = new FlowDocument();

        page.Resources.MergedDictionaries.Add(document.Resources);

        foreach (var block in all.GetRange(start, end - start))
        {
            document.Blocks.Remove(block);

            page.Blocks.Add(block);
        }

        return page;
    }

    private static string TextOf(Paragraph paragraph)
        => new TextRange(paragraph.ContentStart, paragraph.ContentEnd).Text.Trim();
}

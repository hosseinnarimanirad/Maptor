using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

using IRI.Maptor.Core.Spatial.Model;

namespace IRI.Maptor.Presentation.Core.TileServices;

/// <summary>
/// The address of a tile service written as a template, as tile services publish it:
/// <c>https://{s}.example.org/tiles/{z}/{x}/{y}.png</c>. <c>{z}</c> is the zoom level, <c>{x}</c> the column and
/// <c>{y}</c> the row (counted from the top, as in Google/OSM tiles); <c>{s}</c> is one of the server names in
/// <see cref="Subdomains"/>. It only checks the template and fills it in for a tile.
/// </summary>
public sealed class TileUrlTemplate
{
    private static readonly Regex _placeholder = new(@"\{([^{}]*)\}", RegexOptions.Compiled);

    private TileUrlTemplate(string template, string subdomains)
    {
        Template = template;
        Subdomains = subdomains;
    }

    public string Template { get; }

    /// <summary>The server names <c>{s}</c> stands for, one character each ("abc"); empty when the template has no <c>{s}</c>.</summary>
    public string Subdomains { get; }

    /// <summary>
    /// Checks and takes a template. It must be an https address with <c>{z}</c>, <c>{x}</c> and <c>{y}</c> and no
    /// placeholder other than those and <c>{s}</c>; <c>{s}</c> needs <paramref name="subdomains"/>.
    /// </summary>
    /// <exception cref="FormatException">The template breaks one of these rules; the message says which.</exception>
    public static TileUrlTemplate Parse(string? template, string? subdomains = null)
    {
        template = template?.Trim();
        subdomains = subdomains?.Trim() ?? string.Empty;

        if (string.IsNullOrEmpty(template))
            throw new FormatException("The tile address is empty.");

        var names = _placeholder.Matches(template).Select(m => m.Groups[1].Value).ToList();

        foreach (var name in names)
        {
            if (name is not ("x" or "y" or "z" or "s"))
                throw new FormatException($"The tile address has an unknown placeholder: {{{name}}}.");
        }

        foreach (var needed in new[] { "z", "x", "y" })
        {
            if (!names.Contains(needed))
                throw new FormatException($"The tile address has no {{{needed}}}.");
        }

        if (names.Contains("s") && subdomains.Length == 0)
            throw new FormatException("The tile address has {s} but no server names were given.");

        if (!subdomains.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9')))
            throw new FormatException("Server names can only be lower-case letters and digits.");

        // checked on a filled-in address, because { and } are not valid in an address
        var sample = Fill(template, subdomains, 0, 0, 0);

        if (!Uri.TryCreate(sample, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            throw new FormatException("The tile address must be an https address.");

        return new TileUrlTemplate(template, names.Contains("s") ? subdomains : string.Empty);
    }

    public static bool TryParse(string? template, string? subdomains, out TileUrlTemplate? result)
    {
        try
        {
            result = Parse(template, subdomains);

            return true;
        }
        catch (FormatException)
        {
            result = null;

            return false;
        }
    }

    /// <summary>The address of one tile. The same tile always gets the same server name, so caches keep working.</summary>
    public string GetUrl(TileInfo tile) => Fill(Template, Subdomains, tile.ColumnNumber, tile.RowNumber, tile.ZoomLevel);

    private static string Fill(string template, string subdomains, int x, int y, int z)
    {
        var server = subdomains.Length == 0 ? string.Empty : subdomains[Math.Abs(x + y) % subdomains.Length].ToString();

        return template
            .Replace("{x}", x.ToString(CultureInfo.InvariantCulture))
            .Replace("{y}", y.ToString(CultureInfo.InvariantCulture))
            .Replace("{z}", z.ToString(CultureInfo.InvariantCulture))
            .Replace("{s}", server);
    }

    public override string ToString() => Template;
}

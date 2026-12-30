using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace IRI.Maptor.Core.Spatial.IO.Dxf;

/// <summary>
/// Text outside ASCII in a DXF file: \U+XXXX, which every CAD program reads whatever encoding the
/// file has. Its one job is to turn text into that form and back.
/// </summary>
internal static class DxfEncoding
{
    private static readonly Regex Escape = new(@"\\U\+([0-9A-Fa-f]{4})", RegexOptions.Compiled);

    public static string Encode(string text)
    {
        var result = new StringBuilder(text.Length);

        foreach (char c in text)
        {
            if (c < 0x80)
                result.Append(c);
            else
                result.Append(@"\U+").Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
        }

        return result.ToString();
    }

    public static string Decode(string text)
    {
        if (text.IndexOf(@"\U+", StringComparison.Ordinal) < 0)
            return text;

        return Escape.Replace(text, match =>
        {
            char c = (char)int.Parse(match.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);

            // a control character would break the line structure of the file
            return char.IsControl(c) ? match.Value : c.ToString();
        });
    }
}

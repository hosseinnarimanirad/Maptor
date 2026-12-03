using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Media;

using Drawing = System.Drawing;

namespace IRI.Maptor.Presentation.Wpf.Cartography;

/// <summary>
/// Makes the GDI+ font for a WPF font family. Nothing else.
/// </summary>
/// <remarks>
/// GDI+ finds a font by name among the fonts installed on the machine. A font packaged with the
/// application (a pack URI, like the Persian fonts in Assets/Fonts) is not installed, so asking
/// for it by name silently gave the system's default font: the map's labels were never written
/// in the font the layer asked for. A packaged font's file is loaded here once into a private
/// GDI+ collection and used from there.
/// </remarks>
internal static class GdiFontFactory
{
    // GDI+ objects are not thread safe and the map renders on thread pool threads: every use of
    // the shared collection and of the families taken from it happens under this lock
    private static readonly object _lock = new object();

    private static readonly Drawing.Text.PrivateFontCollection _packaged = new Drawing.Text.PrivateFontCollection();

    // font files already loaded, by their URI
    private static readonly HashSet<string> _loadedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    // WPF family (base URI + source) -> its GDI+ family in the private collection; null when it could not be loaded
    private static readonly Dictionary<string, Drawing.FontFamily?> _families = new Dictionary<string, Drawing.FontFamily?>();

    /// <summary>
    /// The font for <paramref name="family"/> at <paramref name="size"/>; the caller disposes it.
    /// A style the font does not have is replaced by one it has.
    /// </summary>
    public static Drawing.Font Create(FontFamily? family, float size, Drawing.FontStyle style, string? fallbackFamily = null)
    {
        var name = family?.FamilyNames?.Values?.FirstOrDefault() ?? fallbackFamily ?? Drawing.SystemFonts.DefaultFont.Name;

        // an installed font: by name, as GDI+ expects
        if (family?.BaseUri is null)
            return new Drawing.Font(name, size, style);

        lock (_lock)
        {
            var packaged = GetPackagedFamily(family);

            if (packaged is null)
                return new Drawing.Font(name, size, style);

            return new Drawing.Font(packaged, size, GetAvailableStyle(packaged, style));
        }
    }

    private static Drawing.FontFamily? GetPackagedFamily(FontFamily family)
    {
        var key = family.BaseUri + "|" + family.Source;

        if (_families.TryGetValue(key, out var known))
            return known;

        Drawing.FontFamily? result = null;

        try
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var typeface in family.GetTypefaces())
            {
                if (!typeface.TryGetGlyphTypeface(out var glyphTypeface))
                    continue;

                foreach (var familyName in glyphTypeface.Win32FamilyNames.Values.Concat(glyphTypeface.FamilyNames.Values))
                    names.Add(familyName);

                if (glyphTypeface.FontUri is { } uri && _loadedFiles.Add(uri.ToString()))
                    Load(glyphTypeface);
            }

            result = _packaged.Families.FirstOrDefault(f => names.Contains(f.Name));
        }
        catch (Exception)
        {
            // a font that cannot be read is looked up by name, as before
        }

        _families[key] = result;

        return result;
    }

    private static void Load(GlyphTypeface glyphTypeface)
    {
        using var stream = glyphTypeface.GetFontStream();

        using var buffer = new MemoryStream();

        stream.CopyTo(buffer);

        var bytes = buffer.ToArray();

        // GDI+ keeps reading this memory for as long as the collection lives (the process), so it is never freed
        var memory = Marshal.AllocCoTaskMem(bytes.Length);

        Marshal.Copy(bytes, 0, memory, bytes.Length);

        _packaged.AddMemoryFont(memory, bytes.Length);
    }

    private static Drawing.FontStyle GetAvailableStyle(Drawing.FontFamily family, Drawing.FontStyle style)
    {
        if (family.IsStyleAvailable(style))
            return style;

        foreach (var candidate in new[] { Drawing.FontStyle.Regular, Drawing.FontStyle.Bold, Drawing.FontStyle.Italic, Drawing.FontStyle.Bold | Drawing.FontStyle.Italic })
        {
            if (family.IsStyleAvailable(candidate))
                return candidate;
        }

        return style;
    }
}

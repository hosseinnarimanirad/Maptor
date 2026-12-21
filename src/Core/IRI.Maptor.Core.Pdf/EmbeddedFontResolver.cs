using System.Runtime.InteropServices;
using PdfSharp.Fonts;

namespace IRI.Maptor.Core.Pdf;

/// <summary>
/// Resolves the decoration-label font from caller-supplied TTF bytes and leaves every other family to
/// PDFsharp's platform resolver (the Windows fonts on Windows). GlobalFontSettings.FontResolver is
/// process-global, so registration happens once and later font bytes are ignored.
/// </summary>
internal sealed class EmbeddedFontResolver : IFontResolver
{
    public const string FamilyName = "MaptorPdfLabelFont";

    private const string FaceName = "MaptorPdfLabelFont#Regular";

    private static readonly object _registrationLock = new();

    private static volatile bool _registered;

    private static bool _platformFontsSet;

    private static byte[]? _fontBytes;

    /// <summary>
    /// Registers the resolver globally (first call wins) and returns the family name to
    /// use for label fonts: <see cref="FamilyName"/> when the bytes were accepted,
    /// otherwise <paramref name="fallbackFamily"/>. Also lets PDFsharp use the Windows fonts,
    /// which it does not by default.
    /// </summary>
    public static string Register(byte[]? fontBytes, string fallbackFamily)
    {
        lock (_registrationLock)
        {
            UsePlatformFonts();

            if (fontBytes == null || fontBytes.Length == 0)
                return _registered ? FamilyName : fallbackFamily;

            if (!_registered)
            {
                try
                {
                    _fontBytes = fontBytes;
                    GlobalFontSettings.FontResolver = new EmbeddedFontResolver();
                    _registered = true;
                }
                catch
                {
                    // Another resolver was already locked in by PDFsharp; keep the platform fonts.
                    _fontBytes = null;
                }
            }
        }

        return _registered ? FamilyName : fallbackFamily;
    }

    private static void UsePlatformFonts()
    {
        if (_platformFontsSet)
            return;

        _platformFontsSet = true;

        try
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                GlobalFontSettings.UseWindowsFontsUnderWindows = true;
        }
        catch
        {
            // PDFsharp refuses once fonts are in use; whatever was set before stays.
        }
    }

    public FontResolverInfo? ResolveTypeface(string familyName, bool isBold, bool isItalic)
    {
        if (_fontBytes != null && string.Equals(familyName, FamilyName, StringComparison.OrdinalIgnoreCase))
            return new FontResolverInfo(FaceName);

        // PDFsharp loads a platform font itself; GetFont is not called for it.
        return PlatformFontResolver.ResolveTypeface(familyName, isBold, isItalic);
    }

    public byte[]? GetFont(string faceName)
    {
        if (_fontBytes != null && string.Equals(faceName, FaceName, StringComparison.Ordinal))
            return _fontBytes;

        return null;
    }
}

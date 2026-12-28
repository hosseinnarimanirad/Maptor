namespace IRI.Maptor.Core.Common.Helpers;

/// <summary>Reads what a PNG or JPEG file says about itself in its header, without decoding the picture.</summary>
public static class ImageHeader
{
    private static readonly byte[] PngSignature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    public static bool IsPng(byte[]? bytes) => bytes is { Length: >= 8 } && bytes.AsSpan(0, 8).SequenceEqual(PngSignature);

    public static bool IsJpeg(byte[]? bytes) => bytes is { Length: >= 2 } && bytes[0] == 0xFF && bytes[1] == 0xD8;

    /// <summary>The picture's size in pixels; false when the bytes are neither a PNG nor a JPEG, or give no size.</summary>
    public static bool TryReadSize(byte[]? bytes, out int width, out int height)
    {
        (width, height) = bytes is not { Length: >= 24 } ? (0, 0)
            : IsPng(bytes) ? PngSize(bytes)
            : IsJpeg(bytes) ? JpegSize(bytes)
            : (0, 0);

        return width > 0 && height > 0;
    }

    /// <summary>IHDR is always the first chunk: length (4), "IHDR" (4), width (4), height (4), big-endian.</summary>
    private static (int, int) PngSize(byte[] png) => (ReadInt32(png, 16), ReadInt32(png, 20));

    /// <summary>The size in the first start-of-frame segment (SOF0–SOF15 but DHT, JPG and DAC).</summary>
    private static (int, int) JpegSize(byte[] jpeg)
    {
        int i = 2;

        while (i + 9 < jpeg.Length)
        {
            if (jpeg[i] != 0xFF)
            {
                i++;
                continue;
            }

            byte marker = jpeg[i + 1];

            if (marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC)
                return (ReadInt16(jpeg, i + 7), ReadInt16(jpeg, i + 5));

            // standalone markers have no length
            if (marker is 0xD8 or 0x01 or (>= 0xD0 and <= 0xD7) or 0xFF)
            {
                i += marker == 0xFF ? 1 : 2;
                continue;
            }

            i += 2 + ReadInt16(jpeg, i + 2);
        }

        return (0, 0);
    }

    private static int ReadInt32(byte[] bytes, int offset) =>
        (bytes[offset] << 24) | (bytes[offset + 1] << 16) | (bytes[offset + 2] << 8) | bytes[offset + 3];

    private static int ReadInt16(byte[] bytes, int offset) => (bytes[offset] << 8) | bytes[offset + 1];
}

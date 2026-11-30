using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace IRI.Maptor.Infrastructure.GdiPlus.Helpers;

/// <summary>PNG bytes from raw 32-bit pixels (blue, green, red, alpha; top row first), transparency kept.</summary>
public static class BgraPng
{
    public static byte[] Encode(int width, int height, byte[] bgra)
    {
        if (bgra is null || bgra.Length != width * height * 4)
            throw new ArgumentException("The pixel buffer does not match the size.", nameof(bgra));

        using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);

        var data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);

        try
        {
            // a bitmap row may be padded: copy row by row
            for (int row = 0; row < height; row++)
                Marshal.Copy(bgra, row * width * 4, data.Scan0 + row * data.Stride, width * 4);
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        using var stream = new MemoryStream();

        bitmap.Save(stream, ImageFormat.Png);

        return stream.ToArray();
    }
}

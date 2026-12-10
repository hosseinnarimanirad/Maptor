namespace IRI.Maptor.Core.Spatial.IO.Dwg;

/// <summary>
/// The page compression of DWG 2004 and later: an LZ77 variant. The stream is a first run of
/// literal bytes, then sets of "copy N bytes from M bytes back, then L literal bytes", ended by
/// the byte 0x11.
/// </summary>
internal static class Dwg2004Decompressor
{
    /// <summary>
    /// Decompresses into <paramref name="destination"/>, stopping at the end marker, at the end of
    /// the input or when the destination is full.
    /// </summary>
    public static void Decompress(byte[] source, int sourceOffset, int sourceLength, byte[] destination)
    {
        int s = sourceOffset;
        int end = Math.Min(source.Length, sourceOffset + sourceLength);
        int d = 0;

        int opcode = -1;
        int literalCount = ReadLiteralLength(source, ref s, end, ref opcode);

        while (true)
        {
            for (int i = 0; i < literalCount && s < end && d < destination.Length; i++)
                destination[d++] = source[s++];

            if (opcode < 0)
            {
                if (s >= end)
                    return;

                opcode = source[s++];
            }

            if (opcode == 0x11 || d >= destination.Length)
                return;

            int compressedBytes, compressedOffset;

            if (opcode >= 0x40)
            {
                if (s >= end)
                    return;

                compressedBytes = (opcode >> 4) - 1;
                compressedOffset = ((source[s++] << 2) | ((opcode >> 2) & 3)) + 1;
                literalCount = opcode & 3;
            }
            else if (opcode >= 0x20)
            {
                compressedBytes = opcode & 0x1F;

                if (compressedBytes == 0)
                    compressedBytes = 0x1F + ReadLongLength(source, ref s, end);

                compressedBytes += 2;

                if (s + 2 > end)
                    return;

                int first = source[s++];
                compressedOffset = ((first >> 2) | (source[s++] << 6)) + 1;
                literalCount = first & 3;
            }
            else if (opcode >= 0x10)
            {
                // 0001 H LLL: H is the high bit of the distance, LLL the length
                compressedBytes = opcode & 7;

                if (compressedBytes == 0)
                    compressedBytes = 7 + ReadLongLength(source, ref s, end);

                compressedBytes += 2;

                if (s + 2 > end)
                    return;

                int first = source[s++];
                compressedOffset = ((opcode & 8) << 11) + ((first >> 2) | (source[s++] << 6)) + 0x4000;
                literalCount = first & 3;
            }
            else
            {
                throw new InvalidDataException("Damaged DWG compressed data.");
            }

            if (compressedOffset > d)
                throw new InvalidDataException("Damaged DWG compressed data.");

            // byte by byte: the copy may overlap its own output
            for (int i = 0; i < compressedBytes && d < destination.Length; i++, d++)
                destination[d] = destination[d - compressedOffset];

            opcode = -1;

            if (literalCount == 0)
                literalCount = ReadLiteralLength(source, ref s, end, ref opcode);
        }
    }

    /// <summary>
    /// 0x01-0x0E: that value + 3. 0x00: 0x0F, plus 0xFF for every following 0x00, plus the first
    /// non-zero byte, + 3. A byte with any high-nibble bit set is not a length at all: the length
    /// is 0 and the byte is the next opcode.
    /// </summary>
    private static int ReadLiteralLength(byte[] source, ref int s, int end, ref int opcode)
    {
        if (s >= end)
            return 0;

        int value = source[s++];

        if ((value & 0xF0) != 0)
        {
            opcode = value;
            return 0;
        }

        if (value != 0)
            return value + 3;

        int total = 0x0F;

        while (s < end)
        {
            value = source[s++];

            if (value != 0)
                break;

            total += 0xFF;
        }

        return total + value + 3;
    }

    /// <summary>
    /// A non-zero byte is the value; 0x00 starts at 0xFF and adds 0xFF for every following 0x00,
    /// then the first non-zero byte.
    /// </summary>
    private static int ReadLongLength(byte[] source, ref int s, int end)
    {
        if (s >= end)
            return 0;

        int value = source[s++];

        if (value != 0)
            return value;

        int total = 0xFF;

        while (s < end)
        {
            value = source[s++];

            if (value != 0)
                break;

            total += 0xFF;
        }

        return total + value;
    }
}

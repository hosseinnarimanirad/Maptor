namespace IRI.Maptor.Core.Spatial.IO.Dwg;

/// <summary>
/// The page compression of DWG 2007: an LZ77 variant like that of 2004
/// (<see cref="Dwg2004Decompressor"/>), with other opcodes and with the literal bytes stored out
/// of order.
/// </summary>
internal static class Dwg2007Decompressor
{
    /// <summary>
    /// How a run of literal bytes is cut into pieces, by the length of the run (32 is repeated for
    /// longer runs). The pieces are listed in the order they are written; they are taken from the
    /// end of the run backwards, each piece itself being in order.
    /// </summary>
    private static readonly int[][] LiteralPieces =
    {
        new int[0],
        new[] { 1 },
        new[] { 1, 1 },
        new[] { 1, 1, 1 },
        new[] { 4 },
        new[] { 1, 4 },
        new[] { 1, 4, 1 },
        new[] { 1, 1, 4, 1 },
        new[] { 8 },
        new[] { 1, 8 },
        new[] { 1, 8, 1 },
        new[] { 1, 1, 8, 1 },
        new[] { 4, 8 },
        new[] { 1, 4, 8 },
        new[] { 1, 4, 8, 1 },
        new[] { 1, 1, 4, 8, 1 },
        new[] { 8, 8 },
        new[] { 8, 1, 8 },
        new[] { 1, 8, 8, 1 },
        new[] { 1, 1, 1, 8, 8 },
        new[] { 4, 8, 8 },
        new[] { 1, 4, 8, 8 },
        new[] { 1, 1, 4, 8, 8 },
        new[] { 1, 1, 1, 4, 8, 8 },
        new[] { 8, 8, 8 },
        new[] { 8, 1, 8, 8 },
        new[] { 1, 8, 1, 8, 8 },
        new[] { 1, 1, 8, 1, 8, 8 },
        new[] { 4, 8, 8, 8 },
        new[] { 1, 4, 8, 8, 8 },
        new[] { 1, 1, 4, 8, 8, 8 },
        new[] { 1, 4, 8, 8, 8, 1, 1 },
        new[] { 8, 8, 8, 8 },
    };

    /// <summary>
    /// Decompresses into <paramref name="destination"/>. Data that does not fit it, or that ends in
    /// the middle of an instruction, throws <see cref="InvalidDataException"/>.
    /// </summary>
    public static void Decompress(byte[] source, int sourceOffset, int sourceLength, byte[] destination)
    {
        int s = sourceOffset;
        int end = Math.Min(source.Length, sourceOffset + sourceLength);
        int d = 0;

        int Next() => s < end ? source[s++] : throw Damaged();

        if (s >= end)
            return;

        int opcode = Next();
        int literalCount = 0;

        // the first run of literals may have its length in the fourth byte
        if (opcode >> 4 == 2)
        {
            Next();
            Next();
            literalCount = Next() & 7;
        }

        while (s < end)
        {
            if (literalCount == 0)
                literalCount = ReadLiteralLength(opcode, Next);

            if (literalCount > end - s || literalCount > destination.Length - d)
                throw Damaged();

            CopyLiterals(source, s, destination, d, literalCount);
            s += literalCount;
            d += literalCount;
            literalCount = 0;

            if (s >= end)
                return;

            opcode = Next();

            // copies follow each other until one brings literals, or an opcode is a literal length
            while (true)
            {
                var (length, distance) = ReadCopy(ref opcode, Next);

                if (distance > d || length > destination.Length - d)
                    throw Damaged();

                // byte by byte: the copy may overlap its own output
                for (int i = 0; i < length; i++, d++)
                    destination[d] = destination[d - distance];

                literalCount = opcode & 7;

                if (literalCount != 0 || s >= end)
                    break;

                opcode = Next();

                if (opcode >> 4 == 0)
                    break;

                if (opcode >> 4 == 15)
                    opcode &= 15;
            }
        }
    }

    private static InvalidDataException Damaged() => new("Damaged DWG compressed data.");

    /// <summary>
    /// The opcode + 8; when that is 0x17 a byte is added, and when that byte is 0xFF, shorts up to
    /// and including the first that is not 0xFFFF.
    /// </summary>
    private static int ReadLiteralLength(int opcode, Func<int> next)
    {
        int length = opcode + 8;

        if (length != 0x17)
            return length;

        int value = next();
        length += value;

        if (value != 0xFF)
            return length;

        do
        {
            value = next() | (next() << 8);
            length = checked(length + value);
        }
        while (value == 0xFFFF);

        return length;
    }

    /// <summary>
    /// Reads one "copy length bytes from distance bytes back". The opcode is left at the last byte
    /// read, whose low three bits are the number of literals that follow the copy.
    /// </summary>
    private static (int Length, int Distance) ReadCopy(ref int opcode, Func<int> next)
    {
        int first = opcode, low = first & 0x0F;
        int distance;

        switch (first >> 4)
        {
            case 0:
                distance = next();
                opcode = next();
                return (low + 0x13 + ((opcode >> 3) & 0x10), distance + ((opcode & 0x78) << 5) + 1);

            case 1:
                distance = next();
                opcode = next();
                return (low + 3, distance + ((opcode & 0xF8) << 5) + 1);

            case 2:
                distance = next() | (next() << 8);

                if ((first & 8) == 0)
                {
                    opcode = next();
                    return ((first & 7) + (opcode & 0xF8), distance);
                }

                int middle = next() << 3;
                opcode = next();
                return ((first & 7) + middle + ((opcode & 0xF8) << 8) + 0x100, distance + 1);

            default:
                opcode = next();
                return (first >> 4, low + ((opcode & 0xF8) << 1) + 1);
        }
    }

    private static void CopyLiterals(byte[] source, int s, byte[] destination, int d, int length)
    {
        while (length > 0)
        {
            int run = Math.Min(length, 32);
            int from = s + run;

            foreach (var piece in LiteralPieces[run])
            {
                from -= piece;
                Buffer.BlockCopy(source, from, destination, d, piece);
                d += piece;
            }

            s += run;
            length -= run;
        }
    }
}

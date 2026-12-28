using System;
using System.Linq;
using System.Text;

namespace IRI.Maptor.Core.Common.Helpers;

/// <summary>
/// Makes QR codes (ISO/IEC 18004): any text as UTF-8 bytes, error correction level M, the smallest version that holds it.
/// </summary>
public static class QrCode
{
    /// <summary>By version, level M: error correction bytes of each block, and the number of blocks.</summary>
    private static readonly int[] EccPerBlock = { 10, 16, 26, 18, 24, 16, 18, 22, 22, 26, 30, 22, 22, 24, 24, 28, 28, 26, 26, 26, 26, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28 };

    private static readonly int[] BlockCount = { 1, 1, 1, 2, 2, 4, 4, 4, 5, 5, 5, 8, 9, 9, 10, 10, 11, 13, 14, 16, 17, 17, 18, 20, 21, 23, 25, 26, 28, 29, 31, 33, 35, 37, 38, 40, 43, 45, 47, 49 };

    /// <summary>The modules, [row, column], dark is true; without the light margin a reader needs around them (4 modules).</summary>
    /// <exception cref="ArgumentException">The text is longer than a QR code holds.</exception>
    public static bool[,] Encode(string text)
    {
        var data = Encoding.UTF8.GetBytes(text ?? string.Empty);

        int version = 1;

        while (version <= 40 && 4 + CountBits(version) + 8 * data.Length > 8 * DataLength(version))
            version++;

        if (version > 40)
            throw new ArgumentException("The text is too long for a QR code.", nameof(text));

        var drawing = new Drawing(version);

        drawing.DrawPatterns();
        drawing.DrawBytes(WithErrorCorrection(Segment(data, version), version));

        return drawing.WithBestMask();
    }

    #region Bytes

    private static int CountBits(int version) => version < 10 ? 8 : 16;

    /// <summary>Data and error correction bytes together.</summary>
    private static int TotalLength(int version)
    {
        if (version > 40)
            return int.MaxValue / 8;

        int modules = (16 * version + 128) * version + 64;

        if (version >= 2)
        {
            int alignments = version / 7 + 2;

            modules -= (25 * alignments - 10) * alignments - 55;

            if (version >= 7)
                modules -= 36;
        }

        return modules / 8;
    }

    private static int DataLength(int version) => TotalLength(version) - EccPerBlock[version - 1] * BlockCount[version - 1];

    /// <summary>Mode, length and data, filled up to the version's length.</summary>
    private static byte[] Segment(byte[] data, int version)
    {
        var result = new byte[DataLength(version)];
        int position = 0;

        void append(int value, int bits)
        {
            for (int i = bits - 1; i >= 0; i--, position++)
            {
                if (((value >> i) & 1) != 0)
                    result[position >> 3] |= (byte)(0x80 >> (position & 7));
            }
        }

        append(0b0100, 4);
        append(data.Length, CountBits(version));

        foreach (byte b in data)
            append(b, 8);

        // up to four zero bits, then to a whole byte: both are already zero
        position = (Math.Min(position + 4, result.Length * 8) + 7) / 8 * 8;

        for (int pad = 0xEC; position < result.Length * 8; pad ^= 0xEC ^ 0x11)
            append(pad, 8);

        return result;
    }

    /// <summary>The blocks with their error correction, interleaved.</summary>
    private static byte[] WithErrorCorrection(byte[] data, int version)
    {
        int blocks = BlockCount[version - 1], ecc = EccPerBlock[version - 1], total = TotalLength(version);
        int shortBlocks = blocks - total % blocks, shortData = total / blocks - ecc;

        var generator = Generator(ecc);
        var parts = new byte[blocks][];
        var checks = new byte[blocks][];

        for (int i = 0, start = 0; i < blocks; i++)
        {
            int length = shortData + (i < shortBlocks ? 0 : 1);

            parts[i] = data.AsSpan(start, length).ToArray();
            checks[i] = Remainder(parts[i], generator);
            start += length;
        }

        var bytes = Enumerable.Range(0, shortData + 1).SelectMany(i => parts.Where(p => i < p.Length).Select(p => p[i]));

        return bytes.Concat(Enumerable.Range(0, ecc).SelectMany(i => checks.Select(c => c[i]))).ToArray();
    }

    /// <summary>The Reed-Solomon generator polynomial, highest power first, its leading 1 left out.</summary>
    private static byte[] Generator(int degree)
    {
        var result = new byte[degree];
        result[degree - 1] = 1;

        int root = 1;

        for (int i = 0; i < degree; i++)
        {
            for (int j = 0; j < degree; j++)
            {
                result[j] = Multiply(result[j], root);

                if (j + 1 < degree)
                    result[j] ^= result[j + 1];
            }

            root = Multiply(root, 2);
        }

        return result;
    }

    private static byte[] Remainder(byte[] data, byte[] generator)
    {
        var result = new byte[generator.Length];

        foreach (byte b in data)
        {
            int factor = b ^ result[0];

            Array.Copy(result, 1, result, 0, result.Length - 1);
            result[^1] = 0;

            for (int i = 0; i < result.Length; i++)
                result[i] ^= Multiply(generator[i], factor);
        }

        return result;
    }

    /// <summary>In the field of 256 elements with the polynomial 0x11D.</summary>
    private static byte Multiply(int x, int y)
    {
        int z = 0;

        for (int i = 7; i >= 0; i--)
        {
            z = (z << 1) ^ ((z >> 7) * 0x11D);
            z ^= ((y >> i) & 1) * x;
        }

        return (byte)z;
    }

    #endregion

    /// <summary>The square of modules while it is being drawn.</summary>
    private sealed class Drawing
    {
        private readonly int _version, _size;
        private readonly bool[,] _dark, _fixed;

        internal Drawing(int version)
        {
            _version = version;
            _size = 17 + 4 * version;
            _dark = new bool[_size, _size];
            _fixed = new bool[_size, _size];
        }

        internal void DrawPatterns()
        {
            for (int i = 0; i < _size; i++)
            {
                Fix(6, i, i % 2 == 0);
                Fix(i, 6, i % 2 == 0);
            }

            DrawFinder(3, 3);
            DrawFinder(3, _size - 4);
            DrawFinder(_size - 4, 3);

            var places = AlignmentPlaces();

            for (int i = 0; i < places.Length; i++)
            {
                for (int j = 0; j < places.Length; j++)
                {
                    // not over the three finders
                    if ((i == 0 && j == 0) || (i == 0 && j == places.Length - 1) || (i == places.Length - 1 && j == 0))
                        continue;

                    for (int y = -2; y <= 2; y++)
                    {
                        for (int x = -2; x <= 2; x++)
                            Fix(places[i] + y, places[j] + x, Math.Max(Math.Abs(x), Math.Abs(y)) != 1);
                    }
                }
            }

            // keeps the place free; the mask is known later
            DrawFormat(0);
            DrawVersion();
        }

        private int[] AlignmentPlaces()
        {
            if (_version == 1)
                return Array.Empty<int>();

            int count = _version / 7 + 2;
            int step = _version == 32 ? 26 : (_version * 4 + count * 2 + 1) / (count * 2 - 2) * 2;

            return Enumerable.Range(0, count).Select(i => i == 0 ? 6 : _size - 7 - (count - 1 - i) * step).ToArray();
        }

        private void DrawFinder(int row, int column)
        {
            for (int y = -4; y <= 4; y++)
            {
                for (int x = -4; x <= 4; x++)
                {
                    int ring = Math.Max(Math.Abs(x), Math.Abs(y));

                    if (row + y >= 0 && row + y < _size && column + x >= 0 && column + x < _size)
                        Fix(row + y, column + x, ring != 2 && ring != 4);
                }
            }
        }

        private void DrawFormat(int mask)
        {
            // level M is 00
            int remainder = mask;

            for (int i = 0; i < 10; i++)
                remainder = (remainder << 1) ^ ((remainder >> 9) * 0x537);

            int bits = ((mask << 10) | remainder) ^ 0x5412;

            bool bit(int i) => ((bits >> i) & 1) != 0;

            for (int i = 0; i <= 5; i++)
                Fix(i, 8, bit(i));

            Fix(7, 8, bit(6));
            Fix(8, 8, bit(7));
            Fix(8, 7, bit(8));

            for (int i = 9; i < 15; i++)
                Fix(8, 14 - i, bit(i));

            for (int i = 0; i < 8; i++)
                Fix(8, _size - 1 - i, bit(i));

            for (int i = 8; i < 15; i++)
                Fix(_size - 15 + i, 8, bit(i));

            Fix(_size - 8, 8, true);
        }

        private void DrawVersion()
        {
            if (_version < 7)
                return;

            int remainder = _version;

            for (int i = 0; i < 12; i++)
                remainder = (remainder << 1) ^ ((remainder >> 11) * 0x1F25);

            int bits = (_version << 12) | remainder;

            for (int i = 0; i < 18; i++)
            {
                bool dark = ((bits >> i) & 1) != 0;
                int a = _size - 11 + i % 3, b = i / 3;

                Fix(b, a, dark);
                Fix(a, b, dark);
            }
        }

        private void Fix(int row, int column, bool dark)
        {
            _dark[row, column] = dark;
            _fixed[row, column] = true;
        }

        /// <summary>In pairs of columns from the right, up and down in turn, skipping what is fixed.</summary>
        internal void DrawBytes(byte[] bytes)
        {
            int i = 0;

            for (int right = _size - 1; right >= 1; right -= 2)
            {
                if (right == 6)
                    right = 5;

                bool up = ((right + 1) & 2) == 0;

                for (int step = 0; step < _size; step++)
                {
                    int row = up ? _size - 1 - step : step;

                    for (int column = right; column > right - 2; column--)
                    {
                        if (_fixed[row, column] || i >= bytes.Length * 8)
                            continue;

                        _dark[row, column] = ((bytes[i >> 3] >> (7 - (i & 7))) & 1) != 0;
                        i++;
                    }
                }
            }
        }

        /// <summary>The mask with the lowest penalty makes the code easiest to read.</summary>
        internal bool[,] WithBestMask()
        {
            int best = 0, lowest = int.MaxValue;

            for (int mask = 0; mask < 8; mask++)
            {
                ApplyMask(mask);
                DrawFormat(mask);

                int penalty = Penalty();

                if (penalty < lowest)
                    (best, lowest) = (mask, penalty);

                // a second time takes it off
                ApplyMask(mask);
            }

            ApplyMask(best);
            DrawFormat(best);

            return _dark;
        }

        private void ApplyMask(int mask)
        {
            for (int y = 0; y < _size; y++)
            {
                for (int x = 0; x < _size; x++)
                {
                    bool turn = mask switch
                    {
                        0 => (x + y) % 2 == 0,
                        1 => y % 2 == 0,
                        2 => x % 3 == 0,
                        3 => (x + y) % 3 == 0,
                        4 => (x / 3 + y / 2) % 2 == 0,
                        5 => x * y % 2 + x * y % 3 == 0,
                        6 => (x * y % 2 + x * y % 3) % 2 == 0,
                        _ => ((x + y) % 2 + x * y % 3) % 2 == 0,
                    };

                    if (turn && !_fixed[y, x])
                        _dark[y, x] = !_dark[y, x];
                }
            }
        }

        private int Penalty()
        {
            int penalty = 0, dark = 0;

            for (int i = 0; i < _size; i++)
            {
                penalty += LinePenalty(j => _dark[i, j]) + LinePenalty(j => _dark[j, i]);

                for (int j = 0; j < _size; j++)
                {
                    if (_dark[i, j])
                        dark++;

                    // squares of one colour
                    if (i > 0 && j > 0 && _dark[i, j] == _dark[i - 1, j] && _dark[i, j] == _dark[i, j - 1] && _dark[i, j] == _dark[i - 1, j - 1])
                        penalty += 3;
                }
            }

            // how far from half dark, in steps of 5%
            int total = _size * _size;

            return penalty + ((Math.Abs(dark * 20 - total * 10) + total - 1) / total - 1) * 10;
        }

        /// <summary>Long runs of one colour, and what looks like a finder with its light margin.</summary>
        private int LinePenalty(Func<int, bool> isDark)
        {
            int penalty = 0, run = 0;

            for (int i = 0; i < _size; i++)
            {
                run = i > 0 && isDark(i) == isDark(i - 1) ? run + 1 : 1;

                if (run == 5)
                    penalty += 3;
                else if (run > 5)
                    penalty++;
            }

            // outside the code is light
            bool at(int i) => i >= 0 && i < _size && isDark(i);

            for (int i = 0; i + 7 <= _size; i++)
            {
                bool finder = at(i) && !at(i + 1) && at(i + 2) && at(i + 3) && at(i + 4) && !at(i + 5) && at(i + 6);

                if (!finder)
                    continue;

                if (!at(i - 1) && !at(i - 2) && !at(i - 3) && !at(i - 4))
                    penalty += 40;

                if (!at(i + 7) && !at(i + 8) && !at(i + 9) && !at(i + 10))
                    penalty += 40;
            }

            return penalty;
        }
    }
}

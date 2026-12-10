using System.Text;

namespace IRI.Maptor.Core.Spatial.IO.Dwg;

/// <summary>
/// Reads the bit-packed values of DWG object data: bits are taken most significant first, and
/// the common values (0, 1.0, 256, ...) are stored in two bits. The type letters in the comments
/// (B, BS, BL, BD, RC, ...) are those of the Open Design Specification for .dwg files.
/// Reading past the end of the data throws <see cref="IndexOutOfRangeException"/>.
/// </summary>
internal sealed class DwgBitReader
{
    private readonly byte[] _data;

    /// <summary>
    /// Position in bits from the start of the data.
    /// </summary>
    public long Position;

    public DwgBitReader(byte[] data, long bitPosition)
    {
        _data = data;
        Position = bitPosition;
    }

    /// <summary>
    /// Another reader over the same data, at another position.
    /// </summary>
    public DwgBitReader At(long bitPosition) => new DwgBitReader(_data, bitPosition);

    /// <summary>B: one bit.</summary>
    public bool ReadBit()
    {
        long position = Position++;
        return ((_data[position >> 3] >> (7 - (int)(position & 7))) & 1) != 0;
    }

    /// <summary>BB and other fixed bit counts, most significant bit first.</summary>
    public int ReadBits(int count)
    {
        int value = 0;

        for (int i = 0; i < count; i++)
            value = (value << 1) | (ReadBit() ? 1 : 0);

        return value;
    }

    /// <summary>3B: one to three bits; reading stops at the first zero bit.</summary>
    public int Read3Bits()
    {
        int value = 0;

        for (int i = 0; i < 3; i++)
        {
            bool bit = ReadBit();
            value = (value << 1) | (bit ? 1 : 0);

            if (!bit)
                break;
        }

        return value;
    }

    /// <summary>RC: a byte, wherever the bit position is.</summary>
    public byte ReadByte()
    {
        int shift = (int)(Position & 7);
        long index = Position >> 3;
        Position += 8;

        if (shift == 0)
            return _data[index];

        return (byte)((_data[index] << shift) | (_data[index + 1] >> (8 - shift)));
    }

    public byte[] ReadBytes(int count)
    {
        var result = new byte[count];

        for (int i = 0; i < count; i++)
            result[i] = ReadByte();

        return result;
    }

    public void SkipBytes(long count) => Position += count * 8;

    /// <summary>RS: a little-endian 16-bit value.</summary>
    public short ReadRawShort()
    {
        int low = ReadByte();
        return (short)(low | (ReadByte() << 8));
    }

    /// <summary>RL: a little-endian 32-bit value.</summary>
    public int ReadRawLong()
    {
        int b0 = ReadByte(), b1 = ReadByte(), b2 = ReadByte(), b3 = ReadByte();
        return b0 | (b1 << 8) | (b2 << 16) | (b3 << 24);
    }

    /// <summary>RD: an IEEE double.</summary>
    public double ReadRawDouble()
    {
        long bits = 0;

        for (int i = 0; i < 8; i++)
            bits |= (long)ReadByte() << (8 * i);

        return BitConverter.Int64BitsToDouble(bits);
    }

    /// <summary>BS: 00 a short follows, 01 an unsigned byte follows, 10 is 0, 11 is 256.</summary>
    public int ReadBitShort()
    {
        switch (ReadBits(2))
        {
            case 0: return ReadRawShort();
            case 1: return ReadByte();
            case 2: return 0;
            default: return 256;
        }
    }

    /// <summary>BL: 00 a long follows, 01 an unsigned byte follows, 10 is 0.</summary>
    public int ReadBitLong()
    {
        switch (ReadBits(2))
        {
            case 0: return ReadRawLong();
            case 1: return ReadByte();
            default: return 0;
        }
    }

    /// <summary>BLL: a 3B length, then that many bytes, least significant first.</summary>
    public long ReadBitLongLong()
    {
        int length = Read3Bits();
        long value = 0;

        for (int i = 0; i < length; i++)
            value |= (long)ReadByte() << (8 * i);

        return value;
    }

    /// <summary>BD: 00 a double follows, 01 is 1.0, 10 is 0.0.</summary>
    public double ReadBitDouble()
    {
        switch (ReadBits(2))
        {
            case 0: return ReadRawDouble();
            case 1: return 1.0;
            default: return 0.0;
        }
    }

    /// <summary>
    /// DD: 00 the default; 01 four bytes replace the low four of the default; 10 six bytes, the
    /// first two replacing bytes 5 and 6 and the other four the low four; 11 a full double.
    /// </summary>
    public double ReadBitDoubleWithDefault(double defaultValue)
    {
        switch (ReadBits(2))
        {
            case 0:
                return defaultValue;

            case 1:
                {
                    var bytes = BitConverter.GetBytes(defaultValue);
                    for (int i = 0; i < 4; i++)
                        bytes[i] = ReadByte();
                    return BitConverter.ToDouble(bytes, 0);
                }

            case 2:
                {
                    var bytes = BitConverter.GetBytes(defaultValue);
                    bytes[4] = ReadByte();
                    bytes[5] = ReadByte();
                    for (int i = 0; i < 4; i++)
                        bytes[i] = ReadByte();
                    return BitConverter.ToDouble(bytes, 0);
                }

            default:
                return ReadRawDouble();
        }
    }

    /// <summary>BT: a bit that says "0.0", else a BD. The value is not used by the reader.</summary>
    public void SkipBitThickness()
    {
        if (!ReadBit())
            ReadBitDouble();
    }

    /// <summary>
    /// BE: a bit that says "(0,0,1)", else three BD. Returns true when the direction is (0,0,-1):
    /// the plane whose X values are mirrored.
    /// </summary>
    public bool ReadBitExtrusionIsMirrored()
    {
        if (ReadBit())
            return false;

        return Read3BitDoubleIsMirrored();
    }

    /// <summary>
    /// 3BD read as an extrusion direction; true when it is (0,0,-1).
    /// </summary>
    public bool Read3BitDoubleIsMirrored()
    {
        double x = ReadBitDouble(), y = ReadBitDouble(), z = ReadBitDouble();
        return z < 0 && Math.Abs(x) < 1e-10 && Math.Abs(y) < 1e-10;
    }

    /// <summary>
    /// MC without a sign: seven bits per byte, least significant group first, while the high bit is set.
    /// </summary>
    public long ReadModularCharUnsigned()
    {
        long value = 0;

        for (int shift = 0; shift < 63; shift += 7)
        {
            int b = ReadByte();
            value |= (long)(b & 0x7F) << shift;

            if ((b & 0x80) == 0)
                break;
        }

        return value;
    }

    /// <summary>
    /// MC with a sign: as the unsigned form, but in the last byte bit 0x40 means "negative" and
    /// only six bits are value.
    /// </summary>
    public long ReadModularChar()
    {
        long value = 0;

        for (int shift = 0; shift < 63; shift += 7)
        {
            int b = ReadByte();

            if ((b & 0x80) != 0)
            {
                value |= (long)(b & 0x7F) << shift;
                continue;
            }

            value |= (long)(b & 0x3F) << shift;
            return (b & 0x40) != 0 ? -value : value;
        }

        return value;
    }

    /// <summary>MS: fifteen bits per short, least significant group first, while the high bit is set.</summary>
    public int ReadModularShort()
    {
        int value = 0;

        for (int shift = 0; shift < 31; shift += 15)
        {
            int word = (ushort)ReadRawShort();
            value |= (word & 0x7FFF) << shift;

            if ((word & 0x8000) == 0)
                break;
        }

        return value;
    }

    /// <summary>OT: a BS up to 2007; from 2010 a bit pair that selects one byte, one byte + 0x1F0 or a short.</summary>
    public int ReadObjectType(DwgVersion version)
    {
        if (version < DwgVersion.R2010)
            return ReadBitShort();

        switch (ReadBits(2))
        {
            case 0: return ReadByte();
            case 1: return ReadByte() + 0x1F0;
            default: return (ushort)ReadRawShort();
        }
    }

    /// <summary>
    /// H: four bits of code, four bits of byte count, then the handle bytes, most significant first.
    /// </summary>
    public ulong ReadHandle(out int code)
    {
        code = ReadBits(4);
        int count = ReadBits(4);
        ulong value = 0;

        for (int i = 0; i < count; i++)
            value = (value << 8) | ReadByte();

        return value;
    }

    /// <summary>
    /// A handle that refers to another object. Codes 2-5 hold the handle itself; 6 and 8 mean the
    /// referring object's handle + 1 and - 1; 0xA and 0xC add or subtract the stored value.
    /// </summary>
    public ulong ReadHandleReference(ulong referringHandle)
    {
        ulong value = ReadHandle(out int code);

        switch (code)
        {
            case 0x6: return referringHandle + 1;
            case 0x8: return referringHandle - 1;
            case 0xA: return referringHandle + value;
            case 0xC: return referringHandle - value;
            default: return value;
        }
    }

    /// <summary>T: a BS byte count, then the text in the drawing's code page (2004 and earlier).</summary>
    public string ReadText(Encoding encoding)
    {
        int length = ReadBitShort();

        if (length <= 0)
            return string.Empty;

        return encoding.GetString(ReadBytes(length)).TrimEnd('\0');
    }

    /// <summary>TU: a BS character count, then UTF-16 characters (2007 and later).</summary>
    public string ReadTextUnicode()
    {
        int length = ReadBitShort();

        if (length <= 0)
            return string.Empty;

        return Encoding.Unicode.GetString(ReadBytes(length * 2)).TrimEnd('\0');
    }
}

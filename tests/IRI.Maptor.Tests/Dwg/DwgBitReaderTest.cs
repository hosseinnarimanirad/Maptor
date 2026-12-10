using System;
using System.Linq;
using IRI.Maptor.Core.Spatial.IO.Dwg;
using Xunit;

namespace IRI.Maptor.Tests.Dwg;

/// <summary>
/// The bit codes of the DWG format: values that take a different number of bits depending on what they hold.
/// </summary>
public class DwgBitReaderTest
{
    [Theory]
    [InlineData("00 00000001 00000001", 257)]   // a full short, low byte first
    [InlineData("01 00001111", 15)]             // one byte
    [InlineData("10", 0)]
    [InlineData("11", 256)]
    public void ReadBitShort(string bits, int expected)
    {
        Assert.Equal(expected, Reader(bits).ReadBitShort());
    }

    [Theory]
    [InlineData("00 00000001 00000000 00000001 00000000", 65537)]
    [InlineData("01 11111111", 255)]
    [InlineData("10", 0)]
    public void ReadBitLong(string bits, int expected)
    {
        Assert.Equal(expected, Reader(bits).ReadBitLong());
    }

    [Fact]
    public void ReadBitDouble()
    {
        Assert.Equal(1.0, Reader("01").ReadBitDouble());
        Assert.Equal(0.0, Reader("10").ReadBitDouble());

        var full = "00 " + string.Join(" ", BitConverter.GetBytes(12.5).Select(b => Convert.ToString(b, 2).PadLeft(8, '0')));

        Assert.Equal(12.5, Reader(full).ReadBitDouble());
    }

    [Fact]
    public void ReadModularChar()
    {
        // 7 bits per byte, low part first; the high bit says another byte follows
        Assert.Equal(0x7F, Reader("01111111").ReadModularCharUnsigned());
        Assert.Equal(0x82, Reader("10000010 00000001").ReadModularCharUnsigned());

        // in the signed form the 0x40 bit of the last byte is the sign
        Assert.Equal(5, Reader("00000101").ReadModularChar());
        Assert.Equal(-5, Reader("01000101").ReadModularChar());
    }

    [Fact]
    public void ReadHandleReference()
    {
        // code 4, one byte: the handle itself
        Assert.Equal(0x1FUL, Reader("0100 0001 00011111").ReadHandleReference(0x50));

        // codes 6 and 8: the handles next to the referring one
        Assert.Equal(0x51UL, Reader("0110 0000").ReadHandleReference(0x50));
        Assert.Equal(0x4FUL, Reader("1000 0000").ReadHandleReference(0x50));

        // codes 10 and 12: an offset from the referring handle
        Assert.Equal(0x53UL, Reader("1010 0001 00000011").ReadHandleReference(0x50));
        Assert.Equal(0x4DUL, Reader("1100 0001 00000011").ReadHandleReference(0x50));
    }

    [Fact]
    public void ValuesNeedNotStartOnAByte()
    {
        var reader = Reader("1 01 00000111 10 11");

        Assert.True(reader.ReadBit());
        Assert.Equal(7, reader.ReadBitShort());
        Assert.Equal(0, reader.ReadBitShort());
        Assert.Equal(256, reader.ReadBitShort());
    }

    private static DwgBitReader Reader(string bits)
    {
        bits = bits.Replace(" ", string.Empty);
        bits = bits.PadRight((bits.Length + 7) / 8 * 8 + 64, '0'); // spare bytes after the value

        var data = new byte[bits.Length / 8];

        for (int i = 0; i < bits.Length; i++)
        {
            if (bits[i] == '1')
                data[i / 8] |= (byte)(0x80 >> (i % 8));
        }

        return new DwgBitReader(data, 0);
    }
}

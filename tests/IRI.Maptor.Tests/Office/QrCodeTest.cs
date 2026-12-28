using System;
using System.Linq;

using IRI.Maptor.Core.Common.Helpers;

namespace IRI.Maptor.Tests.Office;

public class QrCodeTest
{
    /// <summary>Version 1, level M, made with segno (Python); # is dark.</summary>
    private const string Text = "/6=DKRY`gnu\")0";

    private static readonly string[] Expected =
        "#######.#.#...#######|#.....#.##.##.#.....#|#.###.#.##.#..#.###.#|#.###.#....#..#.###.#|#.###.#.#####.#.###.#|#.....#..####.#.....#|#######.#.#.#.#######|.........#..#........|#..########.##..#.###|....##.#.#.#..#..###.|###...#######.#..#..#|####.#.#....##.######|#.#.###.#.##.#.#.....|........###...##.#.#.|#######.###.#.#.####.|#.....#.#....##..##..|#.###.#.#####..#.###.|#.###.#.##.#.####.#..|#.###.#..#.###..#####|#.....#...###.#######|#######.##.##.##..#..".Split('|');

    [Fact]
    public void ACode_IsTheOneOfAnotherProgram()
    {
        Assert.Equal(Expected, Rows(QrCode.Encode(Text)));
    }

    [Theory]
    [InlineData(14, 21)]
    [InlineData(15, 25)]
    [InlineData(504, 85)]
    [InlineData(505, 89)]
    [InlineData(2331, 177)]
    public void TheCode_IsTheSmallestThatHoldsTheText(int length, int size)
    {
        var code = QrCode.Encode(new string('a', length));

        Assert.Equal((size, size), (code.GetLength(0), code.GetLength(1)));
    }

    [Fact]
    public void ATextTooLongForACode_IsRefused()
    {
        Assert.ThrowsAny<ArgumentException>(() => QrCode.Encode(new string('a', 2332)));

        // counted in bytes, as they are stored
        Assert.ThrowsAny<ArgumentException>(() => QrCode.Encode(new string('é', 1200)));
    }

    private static string[] Rows(bool[,] code)
        => Enumerable.Range(0, code.GetLength(0)).Select(r => string.Concat(Enumerable.Range(0, code.GetLength(1)).Select(c => code[r, c] ? '#' : '.'))).ToArray();
}

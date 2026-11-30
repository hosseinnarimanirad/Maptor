using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using IRI.Maptor.Core.Common.Abstractions;

namespace IRI.Maptor.Core.Ogc.GML;

/// <summary>
/// The text of GML coordinate elements, in both spellings:
/// GML 3 <c>pos</c>/<c>posList</c> (one space-separated list) and GML 2 <c>coordinates</c>
/// (a comma joins the values of a position, a space separates positions).
/// </summary>
internal static class GmlCoordinateText
{
    private static readonly char[] Whitespace = { ' ', '\t', '\r', '\n' };

    /// <summary>Positions of a <c>posList</c> element. <paramref name="dimension"/> is 2 or 3.</summary>
    public static List<double[]> ParsePositionList(string text, int dimension)
    {
        var values = text.Split(Whitespace, StringSplitOptions.RemoveEmptyEntries).Select(ParseNumber).ToList();

        if (dimension < 2 || values.Count % dimension != 0)
            throw new FormatException($"A position list of {values.Count} numbers does not divide into positions of {dimension}.");

        var result = new List<double[]>(values.Count / dimension);

        for (int i = 0; i < values.Count; i += dimension)
            result.Add(values.GetRange(i, dimension).ToArray());

        return result;
    }

    /// <summary>The values of one <c>pos</c> element (or one <c>X</c>/<c>Y</c>/<c>Z</c> element): a single position.</summary>
    public static double[] ParsePosition(string text)
        => text.Split(Whitespace, StringSplitOptions.RemoveEmptyEntries).Select(ParseNumber).ToArray();

    /// <summary>Positions of a GML 2 <c>coordinates</c> element, honouring its <c>cs</c>, <c>ts</c> and <c>decimal</c> attributes.</summary>
    public static List<double[]> ParseCoordinates(XElement coordinates)
    {
        var valueSeparator = (string?)coordinates.Attribute("cs") ?? ",";
        var tupleSeparator = (string?)coordinates.Attribute("ts") ?? " ";
        var decimalMark = (string?)coordinates.Attribute("decimal") ?? ".";

        // white space always separates positions when the tuple separator is a space (the default)
        var tuples = tupleSeparator.Trim().Length == 0
            ? coordinates.Value.Split(Whitespace, StringSplitOptions.RemoveEmptyEntries)
            : coordinates.Value.Split(new[] { tupleSeparator }, StringSplitOptions.RemoveEmptyEntries);

        var result = new List<double[]>(tuples.Length);

        foreach (var tuple in tuples)
        {
            var parts = tuple.Trim().Split(new[] { valueSeparator }, StringSplitOptions.RemoveEmptyEntries);

            if (parts.Length < 2)
                throw new FormatException($"'{tuple.Trim()}' is not a coordinate pair.");

            result.Add(parts.Select(p => ParseNumber(decimalMark == "." ? p : p.Replace(decimalMark, "."))).ToArray());
        }

        return result;
    }

    /// <summary>"x y" or "x y z" for each point, space separated: the content of <c>pos</c> and <c>posList</c>.</summary>
    public static string FormatPositionList<T>(IEnumerable<T> points, bool withZ) where T : IPoint
        => string.Join(" ", points.Select(p => Format(p, withZ, " ")));

    /// <summary>"x,y" or "x,y,z" for each point, space separated: the content of <c>coordinates</c>.</summary>
    public static string FormatCoordinates<T>(IEnumerable<T> points, bool withZ) where T : IPoint
        => string.Join(" ", points.Select(p => Format(p, withZ, ",")));

    private static string Format<T>(T point, bool withZ, string separator) where T : IPoint
    {
        var xy = FormatNumber(point.X) + separator + FormatNumber(point.Y);

        return withZ && point is IHasZ z ? xy + separator + FormatNumber(z.Z) : xy;
    }

    private static string FormatNumber(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    private static double ParseNumber(string text) => double.Parse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture);
}

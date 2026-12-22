using System.Globalization;
using IRI.Maptor.Core.Common.Abstractions;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Core.Spatial.IO.OgcSFA;

/// <summary>
/// Reads the curve types of WKT: CIRCULARSTRING, COMPOUNDCURVE, CURVEPOLYGON, MULTICURVE and MULTISURFACE, in the
/// OGC form (CIRCULARSTRING Z (...)) and in SQL Server's (no suffix, the dimension told by the number of values).
/// Its one job is that text; the result is straight geometry (<see cref="CurveReading.ToStraight"/>), as every
/// reader returns.
/// </summary>
internal static class CurveWktParser
{
    private static readonly string[] CurveKeywords = ["CIRCULARSTRING", "COMPOUNDCURVE", "CURVEPOLYGON", "MULTICURVE", "MULTISURFACE"];

    /// <summary>True when the text starts with the name of a curve type.</summary>
    public static bool IsCurveText(string wkt)
    {
        var text = wkt.AsSpan().TrimStart();

        foreach (var keyword in CurveKeywords)
        {
            if (text.StartsWith(keyword, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    public static IGeometry Parse(string wkt, int srid)
    {
        return DetectDimension(wkt) switch
        {
            CoordinateDimension.Z => Parse<PointZ>(wkt, srid),
            CoordinateDimension.M => Parse<PointM>(wkt, srid),
            CoordinateDimension.ZM => Parse<PointZM>(wkt, srid),
            _ => Parse<Point>(wkt, srid),
        };
    }

    private static Geometry<T> Parse<T>(string wkt, int srid) where T : IPoint, new()
    {
        var cursor = new Cursor(wkt);

        var curve = ReadGeometry<T>(ref cursor, defaultType: null, srid);

        if (cursor.Peek() != Token.End)
            throw cursor.Error("text after the end of the geometry");

        return CurveReading.ToStraight(curve);
    }

    // The suffix after the first type name decides; without one (SQL Server), the number of values of the first point.
    private static CoordinateDimension DetectDimension(string wkt)
    {
        var cursor = new Cursor(wkt);

        cursor.Next();

        if (cursor.Peek() == Token.Word)
        {
            switch (cursor.Next().ToUpperInvariant())
            {
                case "Z": return CoordinateDimension.Z;
                case "M": return CoordinateDimension.M;
                case "ZM": return CoordinateDimension.ZM;
            }
        }

        int values = 0;

        for (var token = cursor.Peek(); token != Token.End; token = cursor.Peek())
        {
            if (token == Token.Number)
                values++;
            else if (values > 0)
                break;

            cursor.Next();
        }

        return values switch { 3 => CoordinateDimension.Z, 4 => CoordinateDimension.ZM, _ => CoordinateDimension.TwoD };
    }

    // One geometry: its type name (or the type a part has when it is written without one), then its content.
    private static Geometry<T> ReadGeometry<T>(ref Cursor cursor, string? defaultType, int srid) where T : IPoint, new()
    {
        string type = defaultType ?? string.Empty;

        if (cursor.Peek() == Token.Word)
        {
            type = cursor.Next().ToUpperInvariant();

            // the suffix is repeated on the parts in the OGC form; the first one has already decided
            if (cursor.Peek() == Token.Word && cursor.PeekWord() is "Z" or "M" or "ZM")
                cursor.Next();
        }

        if (type.Length == 0)
            throw cursor.Error("the name of a geometry type was expected");

        bool isEmpty = cursor.Peek() == Token.Word && cursor.PeekWord() == "EMPTY";

        if (isEmpty)
            cursor.Next();

        switch (type)
        {
            case "LINESTRING":
                return Geometry<T>.Create(isEmpty ? new List<T>() : ReadPoints<T>(ref cursor), GeometryType.LineString, srid);

            case "CIRCULARSTRING":
                return Geometry<T>.CreateCircularString(isEmpty ? new List<T>() : CurveReading.MendFullCircles(ReadPoints<T>(ref cursor)), srid);

            case "POLYGON":
                return Geometry<T>.Create(isEmpty ? new List<Geometry<T>>() : ReadPolygonRings<T>(ref cursor, srid), GeometryType.Polygon, srid);

            case "COMPOUNDCURVE":
                return Geometry<T>.CreateCompoundCurve(isEmpty ? new List<Geometry<T>>() : ReadParts<T>(ref cursor, "LINESTRING", srid), srid);

            case "CURVEPOLYGON":
                return Geometry<T>.CreateCurvePolygon(isEmpty ? new List<Geometry<T>>() : ReadParts<T>(ref cursor, "LINESTRING", srid), srid);

            case "MULTICURVE":
                return Geometry<T>.CreateMultiCurve(isEmpty ? new List<Geometry<T>>() : ReadParts<T>(ref cursor, "LINESTRING", srid), srid);

            case "MULTISURFACE":
                return Geometry<T>.CreateMultiSurface(isEmpty ? new List<Geometry<T>>() : ReadParts<T>(ref cursor, "POLYGON", srid), srid);

            default:
                throw cursor.Error($"'{type}' cannot be part of a curve geometry");
        }
    }

    private static List<Geometry<T>> ReadParts<T>(ref Cursor cursor, string defaultType, int srid) where T : IPoint, new()
    {
        var result = new List<Geometry<T>>();

        cursor.Expect(Token.Open);

        do
        {
            result.Add(ReadGeometry<T>(ref cursor, defaultType, srid));
        }
        while (cursor.TryTake(Token.Comma));

        cursor.Expect(Token.Close);

        return result;
    }

    // the rings of a plain polygon inside a multi surface: as everywhere in Maptor, without their closing point
    private static List<Geometry<T>> ReadPolygonRings<T>(ref Cursor cursor, int srid) where T : IPoint, new()
    {
        var result = new List<Geometry<T>>();

        cursor.Expect(Token.Open);

        do
        {
            var ring = ReadPoints<T>(ref cursor);

            if (ring.Count > 1 && ring[0].X == ring[^1].X && ring[0].Y == ring[^1].Y)
                ring.RemoveAt(ring.Count - 1);

            result.Add(Geometry<T>.Create(ring, GeometryType.LineString, srid));
        }
        while (cursor.TryTake(Token.Comma));

        cursor.Expect(Token.Close);

        return result;
    }

    private static List<T> ReadPoints<T>(ref Cursor cursor) where T : IPoint, new()
    {
        var result = new List<T>();
        Span<double> values = stackalloc double[4];

        cursor.Expect(Token.Open);

        do
        {
            int count = 0;

            while (cursor.Peek() == Token.Number)
            {
                if (count == 4)
                    throw cursor.Error("a point has at most four values");

                values[count++] = cursor.NextNumber();
            }

            if (count < 2)
                throw cursor.Error("a point needs an x and a y");

            var point = new T { X = values[0], Y = values[1] };

            if (point is PointZ pointZ && count > 2) pointZ.Z = values[2];
            else if (point is PointM pointM && count > 2) pointM.M = values[2];
            else if (point is PointZM pointZM && count > 3) { pointZM.Z = values[2]; pointZM.M = values[3]; }

            result.Add(point);
        }
        while (cursor.TryTake(Token.Comma));

        cursor.Expect(Token.Close);

        return result;
    }

    private enum Token { End, Open, Close, Comma, Word, Number }

    // walks the text one token at a time
    private ref struct Cursor
    {
        private readonly ReadOnlySpan<char> _text;
        private int _position;

        public Cursor(string text)
        {
            _text = text.AsSpan();
            _position = 0;
        }

        public Token Peek()
        {
            while (_position < _text.Length && char.IsWhiteSpace(_text[_position]))
                _position++;

            if (_position >= _text.Length)
                return Token.End;

            char c = _text[_position];

            return c switch
            {
                '(' => Token.Open,
                ')' => Token.Close,
                ',' => Token.Comma,
                _ => char.IsLetter(c) && !IsNumberAhead() ? Token.Word : Token.Number,
            };
        }

        // "NaN" and "Infinity" are letters, yet numbers; nothing else that starts with a letter is
        private bool IsNumberAhead()
        {
            var rest = _text.Slice(_position);

            return rest.StartsWith("NaN", StringComparison.OrdinalIgnoreCase) || rest.StartsWith("Inf", StringComparison.OrdinalIgnoreCase);
        }

        private ReadOnlySpan<char> Take()
        {
            var token = Peek();
            int start = _position;

            if (token is Token.Open or Token.Close or Token.Comma)
            {
                _position++;
            }
            else
            {
                while (_position < _text.Length && !char.IsWhiteSpace(_text[_position]) && _text[_position] is not ('(' or ')' or ','))
                    _position++;
            }

            return _text.Slice(start, _position - start);
        }

        public string Next() => Take().ToString();

        public string PeekWord()
        {
            int start = _position;
            var word = Take().ToString().ToUpperInvariant();

            _position = start;

            return word;
        }

        public double NextNumber()
        {
            var text = Take();

            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
                ? value
                : throw Error($"'{text.ToString()}' is not a number");
        }

        public bool TryTake(Token token)
        {
            if (Peek() != token)
                return false;

            Take();

            return true;
        }

        public void Expect(Token token)
        {
            if (!TryTake(token))
                throw Error($"{(token == Token.Open ? "'('" : token == Token.Close ? "')'" : token.ToString())} was expected");
        }

        public FormatException Error(string what) => new FormatException($"Curve WKT, at character {_position + 1}: {what}.");
    }
}

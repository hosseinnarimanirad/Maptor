"""
Writes tests/IRI.Maptor.Tests/Spatial/CurveReferenceData.cs: the length of made-up circular arcs, and the area
between each arc and its chord, as SQL Server computes them (geometry type, STLength and STArea). CircularArcTest
checks Maptor's arc maths against them, so it is held to an independent implementation rather than to numbers
of its own. It also writes the length, the area and the distance to a point of whole curve geometries
(SHAPES), which Geometry_CurveMeasureTest builds again in code under the same names.

Usage:  python tools/CurveReference/make_curve_reference.py [--server "(localdb)\\MSSQLLocalDB"]
Needs:  sqlcmd on the PATH and a SQL Server it can reach with Windows sign-in (LocalDB is enough). No database
        is created or changed: every query works on values only.
"""

import argparse
import os
import subprocess
import sys
from decimal import Decimal

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "..", "..", "tests", "IRI.Maptor.Tests", "Spatial", "CurveReferenceData.cs")

# name, start, middle, end. Made-up points; the two "projected" cases only have the size of projected coordinates.
ARCS = [
    ("half circle, clockwise", (0.0, 0.0), (1.0, 1.0), (2.0, 0.0)),
    ("half circle, counter-clockwise", (2.0, 0.0), (1.0, 1.0), (0.0, 0.0)),
    ("quarter circle", (1.0, 0.0), (0.7071067811865476, 0.7071067811865476), (0.0, 1.0)),
    ("three quarters", (1.0, 0.0), (-1.0, 0.0), (0.0, -1.0)),
    ("almost a full circle", (1.0, 0.0), (-1.0, 0.0), (0.99, -0.14106735979665885)),
    ("middle point near the start", (0.0, 0.0), (0.2, 0.9), (3.0, 1.0)),
    ("flat", (0.0, 0.0), (5.0, 0.01), (10.0, 0.0)),
    ("nearly straight", (0.0, 0.0), (5.0, 0.000001), (10.0, 0.0)),
    ("tiny", (0.0, 0.0), (0.0005, 0.0005), (0.001, 0.0)),
    ("negative coordinates", (-3.0, -4.0), (2.5, 6.0), (-7.25, 1.5)),
    ("projected, radius 25", (500000.0, 3900000.0), (500025.0, 3900025.0), (500050.0, 3900000.0)),
    ("projected, large", (431250.5, 3954120.25), (433780.75, 3956010.5), (437012.125, 3955480.0)),
    ("on one line", (0.0, 0.0), (5.0, 0.0), (10.0, 0.0)),
    ("on one line, middle outside", (0.0, 0.0), (15.0, 0.0), (10.0, 0.0)),
]


# name, WKT, a point outside the shape to measure the distance from. Made-up shapes.
SHAPES = [
    ("two arcs in a row", "CIRCULARSTRING(0 0, 1 1, 2 0, 3 -1, 4 0)", (2.5, 3.0)),
    ("lines and an arc", "COMPOUNDCURVE((-3 0, 0 0), CIRCULARSTRING(0 0, 1 1, 2 0), (2 0, 5 0))", (1.0, 4.0)),
    ("half disc", "CURVEPOLYGON(COMPOUNDCURVE(CIRCULARSTRING(0 0, 1 1, 2 0), (2 0, 0 0)))", (1.0, -2.0)),
    ("circle of two arcs", "CURVEPOLYGON(CIRCULARSTRING(0 0, 4 4, 8 0, 4 -4, 0 0))", (10.0, 7.0)),
    ("circle of two arcs, clockwise", "CURVEPOLYGON(CIRCULARSTRING(0 0, 4 -4, 8 0, 4 4, 0 0))", (10.0, 7.0)),
    ("disc with a square hole", "CURVEPOLYGON(CIRCULARSTRING(0 0, 4 4, 8 0, 4 -4, 0 0), (3 -1, 5 -1, 5 1, 3 1, 3 -1))", (-3.0, -4.0)),
    ("disc with a round hole", "CURVEPOLYGON(CIRCULARSTRING(0 0, 4 4, 8 0, 4 -4, 0 0), CIRCULARSTRING(3 0, 4 1, 5 0, 4 -1, 3 0))", (4.0, 9.0)),
    ("straight ring only", "CURVEPOLYGON((0 0, 4 0, 4 4, 0 4, 0 0))", (6.0, 2.0)),
    ("rounded rectangle, projected",
     "CURVEPOLYGON(COMPOUNDCURVE((500010 3900000, 500090 3900000), "
     "CIRCULARSTRING(500090 3900000, 500097.0710678118655 3900002.9289321881345, 500100 3900010), "
     "(500100 3900010, 500100 3900050), "
     "CIRCULARSTRING(500100 3900050, 500097.0710678118655 3900057.0710678118655, 500090 3900060), "
     "(500090 3900060, 500010 3900060), "
     "CIRCULARSTRING(500010 3900060, 500002.9289321881345 3900057.0710678118655, 500000 3900050), "
     "(500000 3900050, 500000 3900010), "
     "CIRCULARSTRING(500000 3900010, 500002.9289321881345 3900002.9289321881345, 500010 3900000)))",
     (499990.0, 3899985.0)),
]


# name, WKT (with Z where the name says so). SQL Server gives each back as text and as WKB, with its length and area.
TEXTS = [(name, wkt) for name, wkt, _ in SHAPES] + [
    ("one arc", "CIRCULARSTRING(0 0, 1 1, 2 0)"),
    ("arc with z", "CIRCULARSTRING(0 0 5, 1 1 5, 2 0 5)"),
    ("half disc with z", "CURVEPOLYGON(COMPOUNDCURVE(CIRCULARSTRING(0 0 7, 1 1 7, 2 0 7), (2 0 7, 0 0 7)))"),
]


# name, WKT, True for the geography type. SQL Server gives each as the bytes it stores (its native binary,
# version 2 when the value holds an arc), with its length and area.
NATIVES = [(name, wkt, False) for name, wkt in TEXTS] + [
    ("lines of several points and two arcs", "COMPOUNDCURVE((0 0, 1 0, 2 0), CIRCULARSTRING(2 0, 3 1, 4 0, 5 -1, 6 0), (6 0, 7 0))", False),
    ("compound curve that starts with an arc", "COMPOUNDCURVE(CIRCULARSTRING(0 0, 1 1, 2 0), (2 0, 5 0), CIRCULARSTRING(5 0, 6 1, 7 0))", False),
    ("collection with an arc", "GEOMETRYCOLLECTION(POLYGON((0 0, 4 0, 4 4, 0 4, 0 0)), CIRCULARSTRING(0 0, 1 1, 2 0), POINT(7 7))", False),
    ("empty arc string", "CIRCULARSTRING EMPTY", False),
    ("empty compound curve", "COMPOUNDCURVE EMPTY", False),
    ("empty curve polygon", "CURVEPOLYGON EMPTY", False),
    ("arc on the globe", "CIRCULARSTRING(10 50, 10.5 50.5, 11 50)", True),
]


def number(value):
    """A coordinate as plain decimals: WKT has no exponent form."""
    return format(Decimal(repr(value)), "f")


def point(p):
    return number(p[0]) + " " + number(p[1])


def ask(server, query):
    done = subprocess.run(["sqlcmd", "-S", server, "-h", "-1", "-W", "-b", "-Q", "set nocount on; " + query],
                          capture_output=True, text=True)
    if done.returncode != 0:
        raise RuntimeError(done.stdout.strip() or done.stderr.strip())
    return done.stdout.strip().splitlines()[0].strip()


def ask_long(server, query):
    """As ask, for one value longer than the 256 characters sqlcmd shows by default."""
    done = subprocess.run(["sqlcmd", "-S", server, "-y", "0", "-b", "-Q", "set nocount on; " + query],
                          capture_output=True, text=True)
    if done.returncode != 0:
        raise RuntimeError(done.stdout.strip() or done.stderr.strip())
    return "".join(done.stdout.split("\n")).strip()


def length(server, start, middle, end):
    wkt = f"CIRCULARSTRING({point(start)}, {point(middle)}, {point(end)})"
    return float(ask(server, f"select convert(varchar(40), geometry::STGeomFromText('{wkt}', 0).STLength(), 3);"))


def segment_area(server, start, middle, end):
    """The area closed by the arc and its chord; None when SQL Server does not take that shape as valid."""
    wkt = (f"CURVEPOLYGON(COMPOUNDCURVE(CIRCULARSTRING({point(start)}, {point(middle)}, {point(end)}), "
           f"({point(end)}, {point(start)})))")
    answer = ask(server, f"declare @p geometry = geometry::STGeomFromText('{wkt}', 0); "
                         "if @p.STIsValid() = 1 select convert(varchar(40), @p.STArea(), 3) else select 'invalid';")
    return None if answer == "invalid" else float(answer)


def shape(server, wkt, probe):
    """Length, area and the distance to the probe point of one curve geometry."""
    answer = ask(server, f"declare @g geometry = geometry::STGeomFromText('{wkt}', 0); "
                         "if @g.STIsValid() = 0 select 'invalid' else "
                         "select convert(varchar(40), @g.STLength(), 3) + ';' + convert(varchar(40), @g.STArea(), 3) + ';' + "
                         f"convert(varchar(40), @g.STDistance(geometry::STGeomFromText('POINT({point(probe)})', 0)), 3);")
    if answer == "invalid":
        raise RuntimeError("SQL Server does not take this shape as valid: " + wkt)
    return [float(v) for v in answer.split(";")]


def text(server, wkt):
    """SQL Server's own text, its WKB as hex (with Z when there is one), length and area of one curve geometry."""
    declare = f"declare @g geometry = geometry::STGeomFromText('{wkt}', 0); "
    sql_text = ask_long(server, declare + "select @g.AsTextZM();")
    wkb = ask_long(server, declare + "select convert(varchar(max), @g.AsBinaryZM(), 2);")
    measures = ask(server, declare + "select convert(varchar(40), @g.STLength(), 3) + ';' + convert(varchar(40), @g.STArea(), 3);")
    curve_length, area = measures.split(";")
    return sql_text, wkb, float(curve_length), float(area)


def native(server, wkt, is_geography):
    """The bytes SQL Server stores for the value, as hex, with its length and area."""
    declare = (f"declare @g geography = geography::STGeomFromText('{wkt}', 4326); " if is_geography
               else f"declare @g geometry = geometry::STGeomFromText('{wkt}', 32639); ")
    stored = ask_long(server, declare + "select convert(varchar(max), convert(varbinary(max), @g), 2);")
    measures = ask(server, declare + "select convert(varchar(40), @g.STLength(), 3) + ';' + convert(varchar(40), @g.STArea(), 3);")
    curve_length, area = measures.split(";")
    return stored, float(curve_length), float(area)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--server", default="(localdb)\\MSSQLLocalDB")
    server = parser.parse_args().server

    version = ask(server, "select convert(varchar(40), serverproperty('ProductVersion'));")

    rows = []
    for name, start, middle, end in ARCS:
        rows.append((name, start, middle, end, length(server, start, middle, end), segment_area(server, start, middle, end)))

    lines = []
    w = lines.append
    w("// <auto-generated>")
    w("// Written by tools/CurveReference/make_curve_reference.py from SQL Server " + version
      + ". Do not edit by hand; run the script again.")
    w("// </auto-generated>")
    w("")
    w("namespace IRI.Maptor.Tests.Spatial;")
    w("")
    w("/// <summary>Reference values from SQL Server for made-up circular arcs (see the generator script).</summary>")
    w("public static class CurveReferenceData")
    w("{")
    w("    /// <summary>")
    w("    /// name, start x, start y, middle x, middle y, end x, end y, length, area between arc and chord")
    w("    /// (never negative; NaN where SQL Server does not take arc plus chord as a valid polygon).")
    w("    /// </summary>")
    w("    public static readonly object[][] Arcs =")
    w("    [")
    for name, start, middle, end, arc_length, area in rows:
        values = [repr(v) for v in (*start, *middle, *end, arc_length)]
        values.append("double.NaN" if area is None else repr(area))
        w(f'        ["{name}", ' + ", ".join(values) + "],")
    w("    ];")
    w("")
    w("    /// <summary>")
    w("    /// name, length, area, x and y of a point outside the shape, distance from that point. The shapes are")
    w("    /// written as WKT in the generator script and built again in code by the test, under the same name.")
    w("    /// </summary>")
    w("    public static readonly object[][] Shapes =")
    w("    [")
    for name, wkt, probe in SHAPES:
        values = [repr(v) for v in (*shape(server, wkt, probe), *probe)]
        values = values[:2] + values[3:] + values[2:3]
        w(f'        ["{name}", ' + ", ".join(values) + "],")
    w("    ];")
    w("")
    w("    /// <summary>")
    w("    /// name, the WKT given to SQL Server, the WKT it gives back (AsTextZM), its WKB as hex (AsBinaryZM),")
    w("    /// length, area.")
    w("    /// </summary>")
    w("    public static readonly object[][] Texts =")
    w("    [")
    for name, wkt in TEXTS:
        sql_text, wkb, curve_length, area = text(server, wkt)
        w(f'        ["{name}", "{wkt}", "{sql_text}", "{wkb}", {curve_length!r}, {area!r}],')
    w("    ];")
    w("")
    w("    /// <summary>")
    w("    /// name, the WKT given to SQL Server, whether as geography (SRID 4326) or geometry (SRID 32639), the bytes")
    w("    /// it stores as hex, length (metres on the globe), area.")
    w("    /// </summary>")
    w("    public static readonly object[][] Natives =")
    w("    [")
    for name, wkt, is_geography in NATIVES:
        stored, curve_length, area = native(server, wkt, is_geography)
        w(f'        ["{name}", "{wkt}", {"true" if is_geography else "false"}, "{stored}", {curve_length!r}, {area!r}],')
    w("    ];")
    w("}")
    w("")

    with open(OUT, "w", encoding="utf-8", newline="\r\n") as fh:
        fh.write("\n".join(lines))

    print(f"wrote {len(rows)} arcs and {len(SHAPES)} shapes from SQL Server {version} to {os.path.normpath(OUT)}")


if __name__ == "__main__":
    sys.exit(main())

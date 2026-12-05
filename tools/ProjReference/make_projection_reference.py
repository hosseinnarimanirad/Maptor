"""
Writes tests/IRI.Maptor.Tests/CoordinateSystems/ProjReferenceData.cs: reference coordinates computed by
PROJ (through pyproj) for a grid of synthetic points, so the Maptor projections can be checked against
an independent, widely used implementation.

PROJ's tmerc/utm use the Poder/Engsager extended transverse Mercator (Krueger series to high order),
accurate to well under a millimetre within thousands of kilometres of the central meridian.

Usage:  python tools/ProjReference/make_projection_reference.py
Needs:  pyproj (tested with pyproj 3.8.0 / PROJ 9.8.1)
"""

import os
import sys

import pyproj
from pyproj import CRS, Transformer

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "..", "..", "tests", "IRI.Maptor.Tests", "CoordinateSystems", "ProjReferenceData.cs")


def utm_rows():
    """(zone, isNorth, lon, lat, easting, northing) on WGS84, from EPSG 326xx / 327xx."""
    zones = [1, 18, 31, 33, 39, 56, 60]
    latitudes = [-80.0, -62.5, -45.0, -33.3, -10.0, -0.5, 0.0, 0.5, 10.0, 29.7, 45.0, 61.2, 72.0, 84.0]
    offsets = [0.0, 0.7, -1.3, 2.5, -2.9, 3.0, -3.0]
    rows = []
    for zone in zones:
        cm = 6 * zone - 183
        for lat in latitudes:
            north = lat >= 0
            epsg = (32600 if north else 32700) + zone
            t = Transformer.from_crs(CRS.from_epsg(4326), CRS.from_epsg(epsg), always_xy=True)
            for off in offsets:
                lon = cm + off
                e, n = t.transform(lon, lat)
                rows.append((zone, north, lon, lat, e, n))
    return rows


def tm_rows():
    """Wide transverse Mercator (k0 = 1, no false origin) on WGS84, far outside a UTM zone."""
    rows = []
    t = Transformer.from_crs(
        CRS.from_proj4("+proj=longlat +ellps=WGS84 +no_defs"),
        CRS.from_proj4("+proj=tmerc +lat_0=0 +lon_0=0 +k=1 +x_0=0 +y_0=0 +ellps=WGS84 +units=m +no_defs"),
        always_xy=True)
    for lat in [-70.0, -40.0, -5.0, 0.0, 15.0, 35.0, 55.0, 75.0]:
        for dlon in [4.0, 7.5, 12.0, 20.0, 30.0]:
            e, n = t.transform(dlon, lat)
            rows.append((dlon, lat, e, n))
    return rows


def bng_rows():
    """British National Grid parameters on Airy 1830 (no datum shift): a latitude of origin of 49 N."""
    rows = []
    t = Transformer.from_crs(
        CRS.from_proj4("+proj=longlat +ellps=airy +no_defs"),
        CRS.from_proj4("+proj=tmerc +lat_0=49 +lon_0=-2 +k=0.9996012717 +x_0=400000 +y_0=-100000 +ellps=airy +units=m +no_defs"),
        always_xy=True)
    for lon, lat in [(0.5, 50.5), (-5.5, 58.2), (1.7, 52.6), (-3.0, 49.0), (-7.9, 55.1), (1.75, 60.7)]:
        e, n = t.transform(lon, lat)
        rows.append((lon, lat, e, n))
    return rows


ALBERS_CASES = {
    # name: (proj parameters, points)
    "Conus": ("+proj=aea +lat_1=29.5 +lat_2=45.5 +lat_0=23 +lon_0=-96 +x_0=0 +y_0=0 +ellps=GRS80",
              [(-124.0, 48.5), (-96.0, 23.0), (-75.0, 35.0), (-80.2, 25.8), (-68.0, 47.0), (-110.0, 31.3), (-150.0, 61.2), (-96.0, 89.0)]),
    "Australia": ("+proj=aea +lat_1=-18 +lat_2=-36 +lat_0=0 +lon_0=132 +x_0=0 +y_0=0 +ellps=GRS80",
                  [(115.9, -31.9), (151.2, -33.9), (147.3, -42.9), (130.8, -12.5), (132.0, 0.0), (153.6, -28.2), (113.0, -22.0), (132.0, -89.0)]),
    "OneParallel": ("+proj=aea +lat_1=40 +lat_2=40 +lat_0=40 +lon_0=10 +x_0=500000 +y_0=300000 +ellps=WGS84",
                    [(10.0, 40.0), (2.3, 48.9), (23.7, 38.0), (-9.1, 38.7), (30.0, 60.0)]),
}


LAEA_CASES = {
    "Europe": ("+proj=laea +lat_0=52 +lon_0=10 +x_0=4321000 +y_0=3210000 +ellps=GRS80",
               [(10.0, 52.0), (-9.1, 38.7), (2.3, 48.9), (24.9, 60.2), (-21.9, 64.1), (33.0, 35.0), (-30.0, 30.0), (60.0, 70.0), (10.0, -30.0)]),
    "NorthPole": ("+proj=laea +lat_0=90 +lon_0=10 +x_0=0 +y_0=0 +ellps=WGS84",
                  [(10.0, 89.9), (-150.0, 70.0), (100.0, 60.0), (10.0, 0.0), (-80.0, 45.0), (179.0, -40.0)]),
    "SouthPole": ("+proj=laea +lat_0=-90 +lon_0=0 +x_0=0 +y_0=0 +ellps=WGS84",
                  [(0.0, -89.9), (120.0, -70.0), (-60.0, -65.0), (166.7, -77.8), (45.0, 20.0)]),
    "Equatorial": ("+proj=laea +lat_0=0 +lon_0=-60 +x_0=0 +y_0=0 +ellps=WGS84",
                   [(-60.0, 0.0), (-47.9, -15.8), (-74.0, 4.6), (-60.0, 80.0), (20.0, 10.0)]),
}


POLAR_STEREOGRAPHIC_CASES = {
    "Epsg3413": ("EPSG:3413", [(-45.0, 90.0), (-45.0, 70.0), (120.0, 60.0), (10.0, 85.0), (-170.0, 45.0), (100.0, 10.0)]),
    "Epsg3031": ("EPSG:3031", [(0.0, -90.0), (166.7, -77.8), (-60.0, -65.0), (77.0, -69.5), (-120.0, -50.0), (30.0, -10.0)]),
    "Epsg32661": ("EPSG:32661", [(0.0, 90.0), (45.0, 84.0), (-120.0, 86.5), (179.9, 88.0), (-90.0, 60.0)]),
    "Epsg32761": ("EPSG:32761", [(0.0, -90.0), (45.0, -80.0), (-120.0, -86.5), (179.9, -88.0), (90.0, -60.0)]),
    "SouthVariantA": ("+proj=stere +lat_0=-90 +lon_0=30 +k=0.97 +x_0=100000 +y_0=200000 +ellps=GRS80",
                      [(30.0, -90.0), (100.0, -75.0), (-150.0, -60.0), (0.0, -40.0)]),
}

OBLIQUE_STEREOGRAPHIC_CASES = {
    "Epsg28992": ("EPSG:28992", [(5.38763888888889, 52.15616055555555), (4.9, 52.37), (6.57, 53.22), (3.6, 51.4),
                                 (5.7, 50.85), (7.2, 53.5), (12.0, 48.0), (-10.0, 60.0)]),
    "South": ("+proj=sterea +lat_0=-30 +lon_0=25 +k=0.9999 +x_0=1000 +y_0=2000 +ellps=WGS84",
              [(25.0, -30.0), (20.0, -25.0), (35.0, -40.0), (60.0, 10.0), (-20.0, -70.0)]),
    "Equator": ("+proj=sterea +lat_0=0 +lon_0=0 +k=1 +x_0=0 +y_0=0 +ellps=GRS80",
                [(0.0, 0.0), (10.0, 10.0), (-30.0, -20.0), (50.0, 60.0)]),
}

HOTINE_OBLIQUE_MERCATOR_CASES = {
    "Epsg2056": ("EPSG:2056", [(7.439583333333333, 46.95240555555556), (8.54, 47.37), (6.14, 46.2), (9.8, 46.5), (10.4, 47.6), (0.0, 50.0)]),
    "Epsg21781": ("EPSG:21781", [(7.439583333333333, 46.95240555555556), (8.54, 47.37), (6.14, 46.2)]),
    "Epsg3375": ("EPSG:3375", [(102.25, 4.0), (101.7, 3.1), (100.3, 5.4), (103.8, 1.5), (104.0, 6.2)]),
    "Epsg3376": ("EPSG:3376", [(115.0, 4.0), (110.3, 1.55), (118.1, 5.9), (116.1, 6.0)]),
    "Epsg26931": ("EPSG:26931", [(-133.66666666666666, 57.0), (-135.3, 58.3), (-131.6, 55.3), (-140.0, 60.0)]),
    "SouthVariantB": ("+proj=omerc +lat_0=-20 +lonc=140 +alpha=30 +gamma=25 +k=0.9996 +x_0=1000 +y_0=2000 +ellps=WGS84",
                      [(140.0, -20.0), (145.0, -15.0), (135.0, -28.0), (150.0, -10.0)]),
    "SouthVariantA": ("+proj=omerc +no_uoff +lat_0=-20 +lonc=140 +alpha=30 +gamma=25 +k=0.9996 +x_0=1000 +y_0=2000 +ellps=WGS84",
                      [(140.0, -20.0), (145.0, -15.0), (135.0, -28.0), (150.0, -10.0)]),
}


def transformer_for(params):
    """From longitude/latitude to the projection, on the projection's own ellipsoid: no datum shift."""
    if params.startswith("EPSG:"):
        crs = CRS.from_user_input(params)
        return Transformer.from_crs(crs.geodetic_crs, crs, always_xy=True)
    ellps = params.split("+ellps=")[1].split()[0]
    return Transformer.from_crs(
        CRS.from_proj4(f"+proj=longlat +ellps={ellps} +no_defs"),
        CRS.from_proj4(params + " +units=m +no_defs"),
        always_xy=True)


def case_rows(cases):
    """name, lon, lat, x, y for one of the case tables above."""
    rows = []
    for name, (params, points) in cases.items():
        t = transformer_for(params)
        for lon, lat in points:
            x, y = t.transform(lon, lat)
            rows.append((name, lon, lat, x, y))
    return rows


def f(v):
    return repr(float(v))


def main():
    utm = utm_rows()
    tm = tm_rows()
    bng = bng_rows()
    albers = case_rows(ALBERS_CASES)
    laea = case_rows(LAEA_CASES)
    more = [("PolarStereographic", "Polar stereographic", case_rows(POLAR_STEREOGRAPHIC_CASES)),
            ("ObliqueStereographic", "Oblique (double) stereographic", case_rows(OBLIQUE_STEREOGRAPHIC_CASES)),
            ("HotineObliqueMercator", "Hotine oblique Mercator", case_rows(HOTINE_OBLIQUE_MERCATOR_CASES))]

    lines = []
    w = lines.append
    w("// <auto-generated>")
    w("// Written by tools/ProjReference/make_projection_reference.py from PROJ " + pyproj.proj_version_str
      + " (pyproj " + pyproj.__version__ + "). Do not edit by hand; run the script again.")
    w("// </auto-generated>")
    w("")
    w("namespace IRI.Maptor.Tests.CoordinateSystems;")
    w("")
    w("/// <summary>Reference coordinates from PROJ for synthetic points (see the generator script).</summary>")
    w("public static class ProjReferenceData")
    w("{")
    w("    /// <summary>zone, isNorth, longitude, latitude, easting, northing (WGS84, EPSG 326xx / 327xx).</summary>")
    w("    public static readonly object[][] Utm =")
    w("    [")
    for zone, north, lon, lat, e, n in utm:
        w(f"        [{zone}, {'true' if north else 'false'}, {f(lon)}, {f(lat)}, {f(e)}, {f(n)}],")
    w("    ];")
    w("")
    w("    /// <summary>longitude, latitude, x, y: transverse Mercator, WGS84, central meridian 0, k0 = 1.</summary>")
    w("    public static readonly object[][] WideTransverseMercator =")
    w("    [")
    for lon, lat, e, n in tm:
        w(f"        [{f(lon)}, {f(lat)}, {f(e)}, {f(n)}],")
    w("    ];")
    w("")
    w("    /// <summary>longitude, latitude, easting, northing: British National Grid parameters on Airy 1830.</summary>")
    w("    public static readonly object[][] BritishNationalGrid =")
    w("    [")
    for lon, lat, e, n in bng:
        w(f"        [{f(lon)}, {f(lat)}, {f(e)}, {f(n)}],")
    w("    ];")
    w("")
    w("    /// <summary>case, longitude, latitude, x, y: Albers equal-area conic, cases in the generator script.</summary>")
    w("    public static readonly object[][] Albers =")
    w("    [")
    for name, lon, lat, x, y in albers:
        w(f'        ["{name}", {f(lon)}, {f(lat)}, {f(x)}, {f(y)}],')
    w("    ];")
    w("")
    w("    /// <summary>case, longitude, latitude, x, y: Lambert azimuthal equal-area, cases in the generator script.</summary>")
    w("    public static readonly object[][] LambertAzimuthalEqualArea =")
    w("    [")
    for name, lon, lat, x, y in laea:
        w(f'        ["{name}", {f(lon)}, {f(lat)}, {f(x)}, {f(y)}],')
    w("    ];")
    for field, title, rows in more:
        w("")
        w(f"    /// <summary>case, longitude, latitude, x, y: {title}, cases in the generator script.</summary>")
        w(f"    public static readonly object[][] {field} =")
        w("    [")
        for name, lon, lat, x, y in rows:
            w(f'        ["{name}", {f(lon)}, {f(lat)}, {f(x)}, {f(y)}],')
        w("    ];")
    w("}")
    w("")

    with open(OUT, "w", encoding="utf-8", newline="\r\n") as fh:
        fh.write("\n".join(lines))

    print(f"wrote {len(utm)} UTM, {len(tm)} TM, {len(bng)} BNG, {len(albers)} Albers and {len(laea)} LAEA rows, then {", ".join(f"{len(r)} {n}" for n, _, r in more)} to {os.path.normpath(OUT)}")


if __name__ == "__main__":
    sys.exit(main())

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;

namespace IRI.Maptor.Core.Spatial.IO;

/// <summary>
/// An elevation grid (<see cref="GRDFileFormat"/>) as a picture for the map: a colour ramp from the lowest to
/// the highest value (green, tan, brown, white) shaded by a hillshade (light from the north-west, 45° high),
/// with NoData cells transparent. The picture is resampled into Web Mercator, the map's own CRS, so it lies
/// right whatever the grid's CRS. Pixels are BGRA, top row first (the layout of a 32-bit ARGB bitmap).
/// </summary>
public sealed class ElevationGridPicture
{
    public int Width { get; }

    public int Height { get; }

    /// <summary>Blue, green, red, alpha per pixel, row by row from the top.</summary>
    public byte[] Bgra { get; }

    public BoundingBox WebMercatorExtent { get; }

    private ElevationGridPicture(int width, int height, byte[] bgra, BoundingBox webMercatorExtent)
    {
        Width = width;
        Height = height;
        Bgra = bgra;
        WebMercatorExtent = webMercatorExtent;
    }

    // lowest to highest
    private static readonly (double At, byte R, byte G, byte B)[] Ramp =
    {
        (0.00, 38, 115, 0),
        (0.25, 130, 180, 60),
        (0.50, 230, 210, 140),
        (0.75, 160, 110, 60),
        (1.00, 250, 250, 250),
    };

    // the source CRS is projected for every LatticeStep-th pixel only; pixels in between are interpolated
    private const int LatticeStep = 16;

    /// <param name="grid">The grid, its values already read.</param>
    /// <param name="sourceSrs">The grid's CRS (an Esri ASCII grid does not name one).</param>
    /// <param name="maxSize">The longest side of the picture in pixels.</param>
    public static ElevationGridPicture Create(GRDFileFormat grid, SrsBase sourceSrs, int maxSize = 1024)
    {
        if (grid is null)
            throw new ArgumentNullException(nameof(grid));

        if (sourceSrs is null)
            throw new ArgumentNullException(nameof(sourceSrs));

        var rows = grid.NumberOfRows;
        var columns = grid.NumberOfColumns;

        var cellColors = ShadeCells(grid, sourceSrs);

        var sourceExtent = new BoundingBox(grid.LowerLeftX, grid.LowerLeftY,
                                           grid.LowerLeftX + columns * grid.CellSize,
                                           grid.LowerLeftY + rows * grid.CellSize);

        Point ToWebMercator(Point p) => MapProjects.GeodeticWgs84ToWebMercator(sourceSrs.ToWgs84Geodetic(p));
        Point FromWebMercator(Point p) => sourceSrs.FromWgs84Geodetic(MapProjects.WebMercatorToGeodeticWgs84(p));

        var extent = ProjectExtent(sourceExtent, ToWebMercator);

        var longSide = Math.Min(maxSize, Math.Max(columns, rows));
        var aspect = extent.Width / extent.Height;
        var width = Math.Max(1, (int)Math.Round(aspect >= 1 ? longSide : longSide * aspect));
        var height = Math.Max(1, (int)Math.Round(aspect >= 1 ? longSide / aspect : longSide));

        var bgra = new byte[width * height * 4];

        // source coordinates of the lattice points (pixel corners every LatticeStep pixels)
        var latticeColumns = width / LatticeStep + 2;
        var latticeRows = height / LatticeStep + 2;
        var lattice = new Point[latticeRows, latticeColumns];

        for (int i = 0; i < latticeRows; i++)
        {
            for (int j = 0; j < latticeColumns; j++)
            {
                var x = extent.XMin + Math.Min(j * LatticeStep, width) * extent.Width / width;
                var y = extent.YMax - Math.Min(i * LatticeStep, height) * extent.Height / height;

                lattice[i, j] = FromWebMercator(new Point(x, y));
            }
        }

        // the last lattice cell may be shorter than LatticeStep: fractions are taken over the real span
        static double Fraction(double pixelCentre, int node, int size)
        {
            var start = Math.Min(node * LatticeStep, size);
            var end = Math.Min((node + 1) * LatticeStep, size);

            return (pixelCentre - start) / (end - start);
        }

        for (int row = 0; row < height; row++)
        {
            var li = row / LatticeStep;
            var fy = Fraction(row + 0.5, li, height);

            for (int column = 0; column < width; column++)
            {
                var lj = column / LatticeStep;
                var fx = Fraction(column + 0.5, lj, width);

                var p00 = lattice[li, lj];
                var p01 = lattice[li, lj + 1];
                var p10 = lattice[li + 1, lj];
                var p11 = lattice[li + 1, lj + 1];

                var sx = (1 - fy) * ((1 - fx) * p00.X + fx * p01.X) + fy * ((1 - fx) * p10.X + fx * p11.X);
                var sy = (1 - fy) * ((1 - fx) * p00.Y + fx * p01.Y) + fy * ((1 - fx) * p10.Y + fx * p11.Y);

                var cellColumn = (int)Math.Floor((sx - grid.LowerLeftX) / grid.CellSize);
                var cellRow = rows - 1 - (int)Math.Floor((sy - grid.LowerLeftY) / grid.CellSize);

                if (cellColumn < 0 || cellColumn >= columns || cellRow < 0 || cellRow >= rows)
                    continue;

                var color = cellColors[cellRow * columns + cellColumn];

                var k = (row * width + column) * 4;

                bgra[k] = (byte)color;
                bgra[k + 1] = (byte)(color >> 8);
                bgra[k + 2] = (byte)(color >> 16);
                bgra[k + 3] = (byte)(color >> 24);
            }
        }

        return new ElevationGridPicture(width, height, bgra, extent);
    }

    /// <summary>ARGB per cell (row-major, top row first); 0 (transparent) for NoData.</summary>
    private static uint[] ShadeCells(GRDFileFormat grid, SrsBase sourceSrs)
    {
        var rows = grid.NumberOfRows;
        var columns = grid.NumberOfColumns;
        var values = grid.Values;

        double min = double.MaxValue, max = double.MinValue;

        for (int i = 0; i < rows; i++)
        {
            for (int j = 0; j < columns; j++)
            {
                var v = values[i, j];

                if (double.IsNaN(v))
                    continue;

                if (v < min) min = v;
                if (v > max) max = v;
            }
        }

        var range = max > min ? max - min : 1;

        // cell size in metres, for slopes; a geographic grid has degrees
        var isGeographic = sourceSrs.Type is SpatialReferenceType.None or SpatialReferenceType.Geodetic;
        var middleLatitude = (grid.LowerLeftY + rows * grid.CellSize / 2) * Math.PI / 180;
        var cellX = isGeographic ? grid.CellSize * 111_320 * Math.Cos(middleLatitude) : grid.CellSize;
        var cellY = isGeographic ? grid.CellSize * 110_574 : grid.CellSize;

        // light from the north-west (azimuth 315°), 45° above the horizon
        const double zenith = Math.PI / 4;
        const double azimuth = 135 * Math.PI / 180; // 360 - 315 + 90, the mathematical angle

        double Value(int i, int j, double fallback)
        {
            if (i < 0 || i >= rows || j < 0 || j >= columns)
                return fallback;

            var v = values[i, j];
            return double.IsNaN(v) ? fallback : v;
        }

        var result = new uint[rows * columns];

        for (int i = 0; i < rows; i++)
        {
            for (int j = 0; j < columns; j++)
            {
                var z = values[i, j];

                if (double.IsNaN(z))
                    continue;

                // Horn's method; row i grows southwards
                var a = Value(i - 1, j - 1, z); var b = Value(i - 1, j, z); var c = Value(i - 1, j + 1, z);
                var d = Value(i, j - 1, z); var f = Value(i, j + 1, z);
                var g = Value(i + 1, j - 1, z); var h = Value(i + 1, j, z); var k = Value(i + 1, j + 1, z);

                var dzdx = ((c + 2 * f + k) - (a + 2 * d + g)) / (8 * cellX);
                var dzdy = ((g + 2 * h + k) - (a + 2 * b + c)) / (8 * cellY);

                var slope = Math.Atan(Math.Sqrt(dzdx * dzdx + dzdy * dzdy));
                var aspect = Math.Atan2(dzdy, -dzdx);

                var shade = Math.Cos(zenith) * Math.Cos(slope) + Math.Sin(zenith) * Math.Sin(slope) * Math.Cos(azimuth - aspect);
                shade = Math.Max(0, Math.Min(1, shade));

                var (r, gg, bb) = RampColor((z - min) / range);

                var light = 0.4 + 0.6 * shade;

                result[i * columns + j] = 0xFF000000u
                    | (uint)(byte)Math.Round(r * light) << 16
                    | (uint)(byte)Math.Round(gg * light) << 8
                    | (byte)Math.Round(bb * light);
            }
        }

        return result;
    }

    private static (double R, double G, double B) RampColor(double t)
    {
        t = Math.Max(0, Math.Min(1, t));

        for (int i = 1; i < Ramp.Length; i++)
        {
            if (t > Ramp[i].At)
                continue;

            var low = Ramp[i - 1];
            var high = Ramp[i];
            var f = (t - low.At) / (high.At - low.At);

            return (low.R + f * (high.R - low.R), low.G + f * (high.G - low.G), low.B + f * (high.B - low.B));
        }

        var last = Ramp[Ramp.Length - 1];
        return (last.R, last.G, last.B);
    }

    /// <summary>The extent of a projected box, from points along its edges (a projection bends straight edges).</summary>
    private static BoundingBox ProjectExtent(BoundingBox extent, Func<Point, Point> project)
    {
        const int steps = 16;

        double xMin = double.MaxValue, yMin = double.MaxValue, xMax = double.MinValue, yMax = double.MinValue;

        for (int s = 0; s <= steps; s++)
        {
            var t = (double)s / steps;
            var x = extent.XMin + t * extent.Width;
            var y = extent.YMin + t * extent.Height;

            foreach (var p in new[] { new Point(x, extent.YMin), new Point(x, extent.YMax), new Point(extent.XMin, y), new Point(extent.XMax, y) })
            {
                var q = project(p);

                xMin = Math.Min(xMin, q.X); yMin = Math.Min(yMin, q.Y);
                xMax = Math.Max(xMax, q.X); yMax = Math.Max(yMax, q.Y);
            }
        }

        return new BoundingBox(xMin, yMin, xMax, yMax);
    }
}

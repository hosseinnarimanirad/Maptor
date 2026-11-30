using System.Globalization;

namespace IRI.Maptor.Core.Spatial.IO;

public class GRDFileFormat
{
    public int NumberOfColumns;

    public int NumberOfRows;

    public double NoDataValue;

    public double LowerLeftX;

    public double LowerLeftY;

    public double CellSize;

    public string Path;

    public IRI.Maptor.Core.Common.Mathematics.Matrix Values;

    /// <summary>The number of header lines before the values (5 without <c>NODATA_value</c>, 6 with it).</summary>
    private int _headerLineCount;

    private static readonly char[] Separators = { ' ', '\t' };

    public GRDFileFormat(string path) : this(path, readValues: true)
    {
    }

    private GRDFileFormat(string path, bool readValues)
    {
        if (!File.Exists(path))
            throw new Exception("File does not exists!");

        Path = path;

        try
        {
            ReadHeader();

            if (readValues)
                ReadToMatrix();
        }
        catch (Exception ex)
        {
            // the reason is part of the message: the map shows only the outer message
            throw new Exception($"Error while opening grd file: {ex.Message}", ex);
        }
    }

    /// <summary>The header (size, corner, cell size, NoData) without the values; <see cref="Values"/> stays null.</summary>
    public static GRDFileFormat ReadHeaderOnly(string path) => new(path, readValues: false);

    /// <summary>
    /// The Esri ASCII grid header: keyword/value lines in any order until the first line of values.
    /// <c>NODATA_value</c> is optional (default -9999); <c>xllcenter</c>/<c>yllcenter</c> are turned into the
    /// corner; <c>dx</c>/<c>dy</c> are taken as the cell size when they are equal. Numbers are read with the
    /// invariant culture.
    /// </summary>
    private void ReadHeader()
    {
        int? columns = null, rows = null;
        double? x = null, y = null, cellSize = null, dx = null, dy = null;
        bool xIsCenter = false, yIsCenter = false;

        NoDataValue = -9999;
        _headerLineCount = 0;

        using var reader = new StreamReader(Path);

        string? line;

        while ((line = reader.ReadLine()) is not null)
        {
            var parts = line.Split(Separators, StringSplitOptions.RemoveEmptyEntries);

            if (parts.Length == 0)
            {
                _headerLineCount++;
                continue;
            }

            // the first line of values ends the header
            if (!char.IsLetter(parts[0][0]))
                break;

            if (parts.Length < 2)
                throw new FormatException($"GRD header line has no value: {line}");

            var value = parts[1];

            switch (parts[0].ToLowerInvariant())
            {
                case "ncols": columns = int.Parse(value, CultureInfo.InvariantCulture); break;
                case "nrows": rows = int.Parse(value, CultureInfo.InvariantCulture); break;
                case "xllcorner": x = Number(value); break;
                case "yllcorner": y = Number(value); break;
                case "xllcenter": x = Number(value); xIsCenter = true; break;
                case "yllcenter": y = Number(value); yIsCenter = true; break;
                case "cellsize": cellSize = Number(value); break;
                case "dx": dx = Number(value); break;
                case "dy": dy = Number(value); break;
                case "nodata_value": NoDataValue = Number(value); break;
                default: throw new FormatException($"Unknown GRD header keyword: {parts[0]}");
            }

            _headerLineCount++;
        }

        if (cellSize is null && dx is not null && dy is not null)
        {
            if (Math.Abs(dx.Value - dy.Value) > 1e-12 * Math.Max(1, Math.Abs(dx.Value)))
                throw new NotSupportedException("GRD cells that are not square (dx ≠ dy) are not supported.");

            cellSize = dx;
        }

        if (columns is null || rows is null || x is null || y is null || cellSize is null)
            throw new FormatException("GRD header is incomplete (ncols, nrows, xllcorner, yllcorner and cellsize are needed).");

        NumberOfColumns = columns.Value;
        NumberOfRows = rows.Value;
        CellSize = cellSize.Value;
        LowerLeftX = xIsCenter ? x.Value - CellSize / 2 : x.Value;
        LowerLeftY = yIsCenter ? y.Value - CellSize / 2 : y.Value;
    }

    private static double Number(string text) => double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);

    /// <summary>
    /// The values row by row, top row first, wherever the line breaks fall (a row may span several lines).
    /// NoData cells are NaN.
    /// </summary>
    private IEnumerable<double> ReadValues()
    {
        using var reader = new StreamReader(Path);

        for (int i = 0; i < _headerLineCount; i++)
            reader.ReadLine();

        long expected = (long)NumberOfRows * NumberOfColumns;
        long count = 0;

        string? line;

        while (count < expected && (line = reader.ReadLine()) is not null)
        {
            foreach (var part in line.Split(Separators, StringSplitOptions.RemoveEmptyEntries))
            {
                if (count == expected)
                    break;

                var value = Number(part);

                yield return value == NoDataValue ? double.NaN : value;

                count++;
            }
        }

        if (count < expected)
            throw new Exception("File was corrupted");
    }

    private void ReadToMatrix()
    {
        Values = new IRI.Maptor.Core.Common.Mathematics.Matrix(NumberOfRows, NumberOfColumns);

        int index = 0;

        foreach (var value in ReadValues())
        {
            Values[index / NumberOfColumns, index % NumberOfColumns] = value;

            index++;
        }
    }

    public double[] ReadToDouble()
    {
        return ReadValues().ToArray();
    }

    public IRI.Maptor.Core.Common.Mathematics.Matrix ReadQuarter(QuarterPart part)
    {
        int midRow = NumberOfRows % 2 == 0 ? NumberOfRows / 2 - 1 : NumberOfRows / 2;

        int midColumn = NumberOfColumns % 2 == 0 ? NumberOfColumns / 2 - 1 : NumberOfColumns / 2;

        switch (part)
        {
            case QuarterPart.UpperLeft:
                return ReadRegion(0, 0, midRow, midColumn);

            case QuarterPart.UpperRight:
                return ReadRegion(0, midColumn + 1, midRow, NumberOfColumns - 1);

            case QuarterPart.LowerLeft:
                return ReadRegion(midRow + 1, 0, NumberOfRows - 1, midColumn);

            case QuarterPart.LowerRight:
                return ReadRegion(midRow + 1, midColumn + 1, NumberOfRows - 1, NumberOfColumns - 1);

            default:
                return null;
        }
    }

    public IRI.Maptor.Core.Common.Mathematics.Matrix ReadRegion(int startRow, int startColumn, int endRow, int endColumn)
    {
        return Values.SubMatrix(startRow, startColumn, endRow, endColumn);
    }

    public void SaveQuarter(string fileName, QuarterPart part)
    {
        int midRow = NumberOfRows % 2 == 0 ? NumberOfRows / 2 - 1 : NumberOfRows / 2;

        int midColumn = NumberOfColumns % 2 == 0 ? NumberOfColumns / 2 - 1 : NumberOfColumns / 2;

        IRI.Maptor.Core.Common.Mathematics.Matrix values;

        switch (part)
        {
            case QuarterPart.UpperLeft:

                values = ReadRegion(0, 0, midRow, midColumn);

                SaveAsGRD(fileName,
                            values,
                            0 + LowerLeftX,
                            (NumberOfRows - values.NumberOfRows) * CellSize + LowerLeftY,
                            CellSize,
                            NoDataValue);
                break;

            case QuarterPart.UpperRight:

                values = ReadRegion(0, midColumn + 1, midRow, NumberOfColumns - 1);

                SaveAsGRD(fileName,
                            values,
                            (NumberOfColumns - values.NumberOfColumns) * CellSize + LowerLeftX,
                            (NumberOfRows - values.NumberOfRows) * CellSize + LowerLeftY,
                            CellSize,
                            NoDataValue);

                break;

            case QuarterPart.LowerLeft:

                values = ReadRegion(midRow + 1, 0, NumberOfRows - 1, midColumn);


                SaveAsGRD(fileName,
                            values,
                            0 + LowerLeftX,
                            0 + LowerLeftY,
                            CellSize,
                            NoDataValue);

                break;

            case QuarterPart.LowerRight:

                values = ReadRegion(midRow + 1, midColumn + 1, NumberOfRows - 1, NumberOfColumns - 1);

                SaveAsGRD(fileName,
                            values,
                            (NumberOfColumns - values.NumberOfColumns) * CellSize + LowerLeftX,
                            0 + LowerLeftY,
                            CellSize,
                            NoDataValue);

                break;

            default:
                throw new NotImplementedException();
        }
    }

    public void SaveAsGRD(string path, double[,] values, double lowerLeftX, double lowerLeftY, double cellSize, double noDataValue)
    {
        StreamWriter writer = new StreamWriter(path);

        int numberOfColumns = values.GetLength(1);

        int numberOfRows = values.GetLength(0);

        writer.WriteLine(string.Format(CultureInfo.InvariantCulture, "ncols         {0}", numberOfColumns));

        writer.WriteLine(string.Format(CultureInfo.InvariantCulture, "nrows         {0}", numberOfRows));

        writer.WriteLine(string.Format(CultureInfo.InvariantCulture, "xllcorner     {0}", lowerLeftX));

        writer.WriteLine(string.Format(CultureInfo.InvariantCulture, "yllcorner     {0}", lowerLeftY));

        writer.WriteLine(string.Format(CultureInfo.InvariantCulture, "cellsize      {0}", cellSize));

        writer.WriteLine(string.Format(CultureInfo.InvariantCulture, "NODATA_value {0}", noDataValue));

        for (int i = 0; i < numberOfRows; i++)
        {
            for (int j = 0; j < numberOfColumns; j++)
            {
                writer.Write(string.Format(CultureInfo.InvariantCulture, "{0} ", values[i, j]));
            }

            writer.WriteLine();
        }

        writer.Close();
    }

    public void SaveAsGRD(string path, IRI.Maptor.Core.Common.Mathematics.Matrix values, double lowerLeftX, double lowerLeftY, double cellSize, double noDataValue)
    {
        StreamWriter writer = new StreamWriter(path);

        int numberOfColumns = values.NumberOfColumns;

        int numberOfRows = values.NumberOfRows;

        writer.WriteLine(string.Format(CultureInfo.InvariantCulture, "ncols         {0}", numberOfColumns));

        writer.WriteLine(string.Format(CultureInfo.InvariantCulture, "nrows         {0}", numberOfRows));

        writer.WriteLine(string.Format(CultureInfo.InvariantCulture, "xllcorner     {0}", lowerLeftX));

        writer.WriteLine(string.Format(CultureInfo.InvariantCulture, "yllcorner     {0}", lowerLeftY));

        writer.WriteLine(string.Format(CultureInfo.InvariantCulture, "cellsize      {0}", cellSize));

        writer.WriteLine(string.Format(CultureInfo.InvariantCulture, "NODATA_value {0}", noDataValue));

        for (int i = 0; i < numberOfRows; i++)
        {
            for (int j = 0; j < numberOfColumns; j++)
            {
                writer.Write(string.Format(CultureInfo.InvariantCulture, "{0} ", values[i, j]));
            }

            writer.WriteLine();
        }

        writer.Close();
    }

}
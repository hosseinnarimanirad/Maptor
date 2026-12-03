using System;
using System.Collections.Generic;

using IRI.Maptor.Core.Common.Primitives;

namespace IRI.Maptor.Core.Spatial.Labeling;

/// <summary>
/// Remembers the screen rectangles already taken by labels and answers whether another one is
/// free. Nothing else: it does not choose positions (see <see cref="LabelPlacer"/>).
/// </summary>
/// <remarks>
/// A uniform grid of cells over the picture, each listing the rectangles that reach into it, so a
/// question costs the few rectangles near the asked one and not all of them. The test itself is
/// exact: two rectangles that only share a cell do not collide. Rectangles are in pixels, Y
/// downwards (XMin,YMin is the top-left corner); rectangles that only touch do not overlap.
/// A rectangle outside the picture is kept in the cells along its edge, so it is still found.
/// </remarks>
public sealed class LabelCollisionIndex
{
    private readonly double _cellSize;

    private readonly int _columns;

    private readonly int _rows;

    private readonly List<BoundingBox>?[] _cells;

    /// <param name="width">The picture's width in pixels: what the grid is laid over.</param>
    /// <param name="height">The picture's height in pixels.</param>
    /// <param name="cellSize">The side of a cell; about the size of a label works best.</param>
    public LabelCollisionIndex(double width, double height, double cellSize = 64)
    {
        if (!(cellSize > 0))
            throw new ArgumentOutOfRangeException(nameof(cellSize));

        if (!(width > 0) || !(height > 0) || double.IsInfinity(width) || double.IsInfinity(height))
            throw new ArgumentOutOfRangeException(nameof(width));

        _cellSize = cellSize;

        // one more cell on every side, for what lies outside the picture
        _columns = (int)Math.Ceiling(width / cellSize) + 2;
        _rows = (int)Math.Ceiling(height / cellSize) + 2;

        _cells = new List<BoundingBox>?[_columns * _rows];
    }

    /// <summary>The number of rectangles added.</summary>
    public int Count { get; private set; }

    public bool IsFree(BoundingBox box)
    {
        if (Count == 0)
            return true;

        GetCellRange(box, out var firstColumn, out var lastColumn, out var firstRow, out var lastRow);

        for (var row = firstRow; row <= lastRow; row++)
        {
            for (var column = firstColumn; column <= lastColumn; column++)
            {
                var taken = _cells[row * _columns + column];

                if (taken is null)
                    continue;

                for (var i = 0; i < taken.Count; i++)
                {
                    var other = taken[i];

                    if (box.XMin < other.XMax && other.XMin < box.XMax && box.YMin < other.YMax && other.YMin < box.YMax)
                        return false;
                }
            }
        }

        return true;
    }

    public void Add(BoundingBox box)
    {
        GetCellRange(box, out var firstColumn, out var lastColumn, out var firstRow, out var lastRow);

        for (var row = firstRow; row <= lastRow; row++)
        {
            for (var column = firstColumn; column <= lastColumn; column++)
                (_cells[row * _columns + column] ??= new List<BoundingBox>(4)).Add(box);
        }

        Count++;
    }

    private void GetCellRange(BoundingBox box, out int firstColumn, out int lastColumn, out int firstRow, out int lastRow)
    {
        firstColumn = Cell(box.XMin, _columns);
        lastColumn = Cell(box.XMax, _columns);
        firstRow = Cell(box.YMin, _rows);
        lastRow = Cell(box.YMax, _rows);
    }

    // cell 0 and the last one are the outside; NaN (a damaged coordinate) goes to cell 0
    private int Cell(double value, int count)
    {
        var cell = Math.Floor(value / _cellSize) + 1;

        if (!(cell > 0))
            return 0;

        return cell >= count ? count - 1 : (int)cell;
    }
}

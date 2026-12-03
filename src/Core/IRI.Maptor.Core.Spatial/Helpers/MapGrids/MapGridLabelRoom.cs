using System;
using System.Collections.Generic;

using IRI.Maptor.Core.Common.Primitives;

namespace IRI.Maptor.Core.Spatial.Helpers.MapGrids;

/// <summary>
/// The room along the edges of a view that values have already been written in.
/// </summary>
/// <remarks>
/// One job: say whether a value fits where it is asked for, and remember it when it does. Grids
/// built together share one room, which is what lets them all write in the same band: a value is
/// left out where another grid's already is, whichever grid that was. First come, first served, so
/// the order the grids are built in is their order of precedence.
/// </remarks>
internal sealed class MapGridLabelRoom
{
    /// <summary>Without a collar: every value already written, in geodetic degrees.</summary>
    private readonly List<Point> _placed = new List<Point>();

    /// <summary>With a collar: what each band already holds — where along the edge, and how much room it takes.</summary>
    private readonly List<(MapGridSide Side, double Along, double Half)> _placedInBands = new List<(MapGridSide, double, double)>();

    /// <summary>
    /// Takes the room around a position when no value is already written near it.
    /// </summary>
    /// <remarks>
    /// Both axes have to be close for it to count: two values far apart along an edge do not
    /// overlap however near they are to the same latitude.
    /// </remarks>
    internal bool TryTakeAround(Point geodetic, double minSeparationX, double minSeparationY)
    {
        foreach (var placed in _placed)
        {
            if (Math.Abs(placed.X - geodetic.X) < minSeparationX
                && Math.Abs(placed.Y - geodetic.Y) < minSeparationY)
            {
                return false;
            }
        }

        _placed.Add(geodetic);

        return true;
    }

    /// <summary>
    /// Takes a stretch of one side's band when it is free.
    /// </summary>
    /// <remarks>
    /// In a band the values of one side sit in a row, so only the distance along that row matters.
    /// </remarks>
    /// <param name="side">The band.</param>
    /// <param name="along">The middle of the value, along the band.</param>
    /// <param name="half">Half the room the value takes along the band.</param>
    /// <param name="gap">The clear space kept between two values.</param>
    internal bool TryTakeInBand(MapGridSide side, double along, double half, double gap)
    {
        foreach (var placed in _placedInBands)
        {
            if (placed.Side == side && Math.Abs(placed.Along - along) < placed.Half + half + gap)
                return false;
        }

        _placedInBands.Add((side, along, half));

        return true;
    }

    /// <summary>The values in a band that a text of this length, here, would run into; the value itself left out.</summary>
    internal List<(double Along, double Half)> GetNeighboursInTheWay(MapGridSide side, double along, double half, double gap)
    {
        var result = new List<(double, double)>();

        foreach (var placed in _placedInBands)
        {
            if (placed.Side == side && placed.Along != along && Math.Abs(placed.Along - along) < placed.Half + half + gap)
                result.Add((placed.Along, placed.Half));
        }

        return result;
    }

    /// <summary>Gives back the room of a value that is not written after all.</summary>
    internal void Release(MapGridSide side, double along, double half)
    {
        var index = _placedInBands.FindIndex(placed => placed.Side == side && placed.Along == along && placed.Half == half);

        if (index >= 0)
            _placedInBands.RemoveAt(index);
    }

    /// <summary>
    /// Gives a value already in a band a different length, when its text changes. False, and
    /// nothing changed, when the longer text would run into a neighbour.
    /// </summary>
    internal bool TryResizeInBand(MapGridSide side, double along, double oldHalf, double newHalf, double gap)
    {
        var index = _placedInBands.FindIndex(placed => placed.Side == side && placed.Along == along && placed.Half == oldHalf);

        if (index < 0)
            return false;

        for (var i = 0; i < _placedInBands.Count; i++)
        {
            var placed = _placedInBands[i];

            if (i != index && placed.Side == side && Math.Abs(placed.Along - along) < placed.Half + newHalf + gap)
                return false;
        }

        _placedInBands[index] = (side, along, newHalf);

        return true;
    }
}

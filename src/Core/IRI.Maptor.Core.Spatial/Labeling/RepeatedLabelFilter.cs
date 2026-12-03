using System.Collections.Generic;

namespace IRI.Maptor.Core.Spatial.Labeling;

/// <summary>
/// Remembers where each text was written, so the same text is not written again close by: a line
/// stored as many short features (a road in segments, a power line span by span) gets one label
/// for a stretch, not one per piece. Nothing else.
/// </summary>
public sealed class RepeatedLabelFilter
{
    private readonly double _distanceSquared;

    private readonly Dictionary<string, List<(double X, double Y)>> _written = new Dictionary<string, List<(double X, double Y)>>();

    /// <param name="distance">How far apart, in pixels, two labels with the same text must be.</param>
    public RepeatedLabelFilter(double distance)
    {
        _distanceSquared = distance * distance;
    }

    /// <summary>True when the same text was written less than the distance from (x, y).</summary>
    public bool IsRepeated(string text, double x, double y)
    {
        if (!_written.TryGetValue(text, out var places))
            return false;

        foreach (var place in places)
        {
            var dx = place.X - x;
            var dy = place.Y - y;

            if (dx * dx + dy * dy < _distanceSquared)
                return true;
        }

        return false;
    }

    public void Add(string text, double x, double y)
    {
        if (!_written.TryGetValue(text, out var places))
            _written[text] = places = new List<(double X, double Y)>(2);

        places.Add((x, y));
    }
}

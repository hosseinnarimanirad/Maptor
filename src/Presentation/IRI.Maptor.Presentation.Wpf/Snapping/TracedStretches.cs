using System.Collections.Generic;

namespace IRI.Maptor.Presentation.Wpf.Snapping;

/// <summary>
/// Which runs of points of a sketch were placed by one traced click, so Backspace takes such a run away whole. Each
/// is kept as the number of points before and after it; a run counts only while the sketch still ends with it.
/// </summary>
public sealed class TracedStretches
{
    private readonly List<(int Before, int After)> _stretches = new();

    /// <summary>A traced click took the sketch from <paramref name="before"/> points to <paramref name="after"/>.</summary>
    public void Add(int before, int after)
    {
        if (after > before)
            _stretches.Add((before, after));
    }

    /// <summary>
    /// When the sketch of <paramref name="count"/> points ends with a traced run: the number of points before it
    /// (the run is forgotten); otherwise null. Runs past <paramref name="count"/> (points taken away since) are
    /// forgotten first.
    /// </summary>
    public int? TakeBack(int count)
    {
        Forget(count);

        if (_stretches.Count == 0 || _stretches[_stretches.Count - 1].After != count)
            return null;

        var before = _stretches[_stretches.Count - 1].Before;

        _stretches.RemoveAt(_stretches.Count - 1);

        return before;
    }

    /// <summary>Forgets the runs that ended past <paramref name="count"/> points: those points are gone.</summary>
    public void Forget(int count)
    {
        while (_stretches.Count > 0 && _stretches[_stretches.Count - 1].After > count)
            _stretches.RemoveAt(_stretches.Count - 1);
    }

    public void Clear() => _stretches.Clear();
}

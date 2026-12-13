using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Input;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Spatial.Analysis;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Presentation.Wpf.ViewModels;

using Geometry = IRI.Maptor.Core.Spatial.Primitives.Geometry<IRI.Maptor.Core.Common.Primitives.Point>;
using Point = IRI.Maptor.Core.Common.Primitives.Point;
using Texts = IRI.Maptor.Presentation.Core.Properties.Resources;

namespace IRI.Maptor.Presentation.Wpf.Layers;

// Parts of the edited line joined back into one: the opposite of a cut into parts. Two parts are joined where an end
// of one is at exactly the place of an end of the other and no third end is there (LineMerge decides how the points
// follow on). Offered where a cut is (CanSplitLines). Each join is one step of undo. A part that was a feature of its
// own goes back to the feature of the part it is joined to, towards the feature that keeps the ID.
public partial class EditableFeatureLayer
{
    // a line edited as one line goes back to one line when its parts are joined into one; a multi-line stays one
    private bool _startedAsOneLine;

    /// <summary>
    /// The part ends at each place, by exact coordinates: (part, is its first point). Only of lines with two
    /// points or more.
    /// </summary>
    private Dictionary<(double, double), List<(int Part, bool IsFirst)>> PartEnds()
    {
        var ends = new Dictionary<(double, double), List<(int, bool)>>();

        for (int p = 0; p < _parts.Count; p++)
        {
            if (_parts[p].Geometry.Points is not { Count: >= 2 } points)
                continue;

            Add(points[0], p, true);
            Add(points[points.Count - 1], p, false);
        }

        return ends;

        void Add(Point point, int part, bool isFirst)
        {
            var key = (point.X + 0.0, point.Y + 0.0);

            if (!ends.TryGetValue(key, out var list))
                ends[key] = list = new List<(int, bool)>(2);

            list.Add((part, isFirst));
        }
    }

    /// <summary>
    /// The two parts that meet at <paramref name="vertex"/>, in the order of the parts; null when the vertex is not
    /// an end of its part, or not exactly two ends of two parts are at its place.
    /// </summary>
    private (int First, int Second)? PartsMeetingAt(Locateable vertex)
    {
        if (!CanSplitLines || _parts.Count < 2 || vertex is null || LineEndOf(vertex) is not { } end)
            return null;

        var point = _parts[end.Part].Geometry.Points[end.IsFirst ? 0 : _parts[end.Part].Geometry.Points.Count - 1];

        if (!PartEnds().TryGetValue((point.X + 0.0, point.Y + 0.0), out var here) || here.Count != 2 || here[0].Part == here[1].Part)
            return null;

        return (System.Math.Min(here[0].Part, here[1].Part), System.Math.Max(here[0].Part, here[1].Part));
    }

    /// <summary>True when <paramref name="vertex"/> is where two parts of the line meet, end to end, and they can be joined there.</summary>
    public bool CanJoinAt(Locateable vertex) => PartsMeetingAt(vertex) is not null;

    /// <summary>Joins the two parts that meet at <paramref name="vertex"/> into one (one step of undo) and selects the vertex.</summary>
    public bool TryJoinAt(Locateable vertex)
    {
        if (PartsMeetingAt(vertex) is not { } parts)
            return false;

        var at = new Point(vertex.X, vertex.Y);

        if (!JoinParts(new[] { parts.First, parts.Second }))
            return false;

        // the place of the join is an ordinary vertex now
        if (_parts.Count > parts.First
            && _parts[parts.First].Vertices.FirstOrDefault(v => v.X == at.X && v.Y == at.Y) is { } joined)
        {
            _primaryVerticesLayer.SelectLocatable(joined);
        }

        return true;
    }

    /// <summary>The number of lines the parts would make with every pair of touching ends joined; the number of parts when nothing can be joined.</summary>
    private int PartsAfterJoin()
    {
        if (!CanSplitLines || _parts.Count < 2)
            return _parts.Count;

        // only the ends matter: a line of each part's two ends stands for it
        var ends = _parts
            .Select(p => p.Geometry.Points is { Count: >= 2 } points
                ? (IReadOnlyList<Point>)new[] { points[0], points[points.Count - 1] }
                : new Point[0])
            .ToList();

        var result = LineMerge.Join<Point>(ends);

        // parts without two points are in no line of the result
        return result is null ? _parts.Count : result.Lines.Count + ends.Count(e => e.Count < 2);
    }

    /// <summary>True when two parts of the line or more meet end to end, so that "join touching parts" has something to do.</summary>
    public bool CanJoinTouchingParts => PartsAfterJoin() < _parts.Count;

    /// <summary>What "join touching parts" gives, as "5 parts → 2"; empty when there is nothing to join.</summary>
    public string JoinOutcome
        => CanJoinTouchingParts
            ? string.Format(CultureInfo.CurrentCulture, Texts.mapPanel_currentPart_joinOutcome, _parts.Count, PartsAfterJoin())
            : string.Empty;

    /// <summary>Joins every pair of parts whose ends meet (one step of undo).</summary>
    public bool TryJoinTouchingParts()
        => CanJoinTouchingParts && JoinParts(Enumerable.Range(0, _parts.Count).ToList());

    private RelayCommand? _joinTouchingPartsCommand;

    public RelayCommand JoinTouchingPartsCommand
        => _joinTouchingPartsCommand ??= new RelayCommand(param => TryJoinTouchingParts(), param => CanJoinTouchingParts);

    // Joins what can be joined among the parts given (by index); the others stay as they are. Each line of the
    // result takes the place of the first part it is made of.
    private bool JoinParts(IReadOnlyList<int> partIndexes)
    {
        if (!CanSplitLines || partIndexes.Count < 2)
            return false;

        var result = LineMerge.Join<Point>(partIndexes.Select(i => (IReadOnlyList<Point>)_parts[i].Geometry.Points).ToList());

        if (result is null || result.Lines.Count >= partIndexes.Count)
            return false;

        var srid = _webMercatorGeometry.Srid;

        // the lines as they are now, by part
        var lines = _parts.Select(p => p.Geometry).ToList();

        SyncFeatures();

        var features = _partFeatures.ToList();

        // what each part becomes: the joined line in the place of its first part, nothing in the place of the others
        var replaced = new Dictionary<int, Geometry>();
        var removed = new HashSet<int>();

        for (int r = 0; r < result.Lines.Count; r++)
        {
            var sources = result.Sources[r].Select(s => partIndexes[s]).ToList();

            if (sources.Count < 2)
                continue;

            var first = sources.Min();

            replaced[first] = Geometry.Create(result.Lines[r].ToList(), GeometryType.LineString, srid);

            features[first] = FeatureOfJoined(sources);

            foreach (var other in sources.Where(s => s != first))
                removed.Add(other);
        }

        var kept = new List<Geometry>();
        var keptFeatures = new List<int>();

        for (int p = 0; p < lines.Count; p++)
        {
            if (removed.Contains(p))
                continue;

            kept.Add(replaced.TryGetValue(p, out var line) ? line : lines[p]);
            keptFeatures.Add(features[p]);
        }

        RecordUndoPoint();

        _webMercatorGeometry = kept.Count == 1 && _startedAsOneLine
            ? kept[0]
            : Geometry.Create(kept, GeometryType.MultiLineString, srid);

        _partFeatures.Clear();
        _partFeatures.AddRange(keptFeatures);

        // a feature none of the parts is in any more cannot keep the ID
        if (_keeperFeature != 0 && !_partFeatures.Contains(_keeperFeature))
            _keeperFeature = 0;

        MakePathGeometry();

        ReconstructLocateables();

        RequestRefresh?.Invoke(this);

        return true;
    }

    // the feature of a line joined from parts: that of the feature that keeps the ID when one of them is in it, else
    // that of the first part
    private int FeatureOfJoined(IReadOnlyList<int> parts)
    {
        foreach (var part in parts)
        {
            if (part < _partFeatures.Count && FeatureOf(part) == _keeperFeature)
                return _partFeatures[part];
        }

        var first = parts.Min();

        return first < _partFeatures.Count ? _partFeatures[first] : 0;
    }

    private void RaiseJoinChanged()
    {
        RaisePropertyChanged(nameof(CanJoinTouchingParts));
        RaisePropertyChanged(nameof(JoinOutcome));
    }
}

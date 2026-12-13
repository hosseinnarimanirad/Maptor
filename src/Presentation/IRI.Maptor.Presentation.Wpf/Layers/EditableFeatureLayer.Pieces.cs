using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Presentation.Core.Localization;
using IRI.Maptor.Presentation.Core.Models;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Presentation.Wpf.Snapping;
using IRI.Maptor.Presentation.Wpf.ViewModels;
using IRI.Maptor.Presentation.Wpf.Controls.MapOptions;

using Geometry = IRI.Maptor.Core.Spatial.Primitives.Geometry<IRI.Maptor.Core.Common.Primitives.Point>;
using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Presentation.Wpf.Layers;

// Which feature each part of the edited line belongs to when the edit is accepted.
//
// A line is cut in one of two ways: into parts (it stays one feature and gains a part) or into features (its two
// sides become two features). So every part has a feature, and while the line is to become more than one feature
// that is shown before the edit is accepted: each feature in a colour of its own with a tag beside it ("keeps ID
// 57", "new"). A click on a "new" tag makes that feature the one that keeps the ID. A line that stays one feature,
// however many parts it has, shows nothing of this.
//
// The parts no cut into features has touched belong to the feature that keeps the ID, whichever it is. What is
// decided here is left in the options (EditableFeatureLayerOptions.PartFeatures) for whoever started the edit.
//
// A polygon is cut the same way (EditableFeatureLayer.Shapes.cs). Its parts are its rings, so all the rings of one
// polygon are always in one feature: whatever is done to a part here is done to every ring of its polygon.
public partial class EditableFeatureLayer
{
    private static readonly string[] PieceBrushKeys =
    [
        "IRI.Maptor.Brushes.OnMap.Piece1", "IRI.Maptor.Brushes.OnMap.Piece2", "IRI.Maptor.Brushes.OnMap.Piece3",
        "IRI.Maptor.Brushes.OnMap.Piece4", "IRI.Maptor.Brushes.OnMap.Piece5", "IRI.Maptor.Brushes.OnMap.Piece6",
    ];

    /// <summary>The resource key of the colour of a feature of the line: six colours, used in turn.</summary>
    public static string PieceBrushKey(int index) => PieceBrushKeys[((index % PieceBrushKeys.Length) + PieceBrushKeys.Length) % PieceBrushKeys.Length];

    /// <summary>
    /// The ID of the feature being edited, for the tag of the piece that keeps it; null or empty for a geometry
    /// with no ID (a drawing), whose tag says "kept". Set by the map from what started the edit.
    /// </summary>
    public string? PieceOwnerId { get; set; }

    // the feature of each part, in step with _parts: 0 for a part no cut into features has touched (it goes with
    // the feature that keeps the ID), else the number the feature got when it was made
    private readonly List<int> _partFeatures = new();

    // the feature that keeps the ID; 0 while there is none but the untouched parts
    private int _keeperFeature;

    private int _nextFeature = 1;

    // the points of the parts as they were when the features were last worked out: when parts come or go by another
    // way than a cut (a part is deleted), each part takes the feature of the old part it lies on
    private List<List<Point>> _featureShapes = new();

    /// <summary>The features as they were with a geometry kept for undo: put back with it.</summary>
    private sealed record PieceState(int[] PartFeatures, int Keeper);

    private readonly ConditionalWeakTable<Geometry, PieceState> _pieceStates = new();

    private SpecialPointLayer? _pieceTagLayer;

    /// <summary>What one part of the edited line becomes when the edit is accepted.</summary>
    /// <param name="Part">The index of the part.</param>
    /// <param name="Feature">Which of the features it belongs to: 0 for the one that keeps the ID, then 1, 2, ...</param>
    /// <param name="BrushKey">The resource key of its colour on the map.</param>
    /// <param name="Text">"keeps ID 57", "kept" or "new".</param>
    /// <param name="IsKept">It stays (part of) the feature that was edited.</param>
    public sealed record PieceInfo(int Part, int Feature, string BrushKey, string Text, bool IsKept);

    /// <summary>What every part becomes; empty while the line stays one feature.</summary>
    public IReadOnlyList<PieceInfo> Pieces { get; private set; } = [];

    /// <summary>Raised when <see cref="Pieces"/> changed.</summary>
    public event Action? PiecesChanged;

    /// <summary>The tag of a feature, with the part it stands on.</summary>
    private sealed class PieceTagItem : Locateable
    {
        public PieceTagItem() : base(AnchorFunctionHandlers.BottomCenter)
        {
        }

        public int Part;

        public string Text = string.Empty;

        public bool IsKeeper;
    }

    /// <summary>The tags of the features: empty while the line stays one feature.</summary>
    public SpecialPointLayer GetPieceTags()
        => _pieceTagLayer ??= new SpecialPointLayer("#piece tags", new List<Locateable>(), 1, ScaleInterval.All, _edgeLabelLayer.Type) { AlwaysTop = true, IsMovable = false };

    // true in an edit that may give more than one feature back
    private bool CanHavePieces => _canSplit && !Options.IsMeasureMode && _webMercatorGeometry is { Type: GeometryType.MultiLineString or GeometryType.MultiPolygon };

    // the parts that go together: every ring of the polygon of a part, or the part alone (a line)
    private IReadOnlyList<int> PartsWith(int part)
    {
        if (_webMercatorGeometry is not { Type: GeometryType.MultiPolygon or GeometryType.Polygon })
            return new[] { part };

        var (polygon, _) = RingOf(part);

        return Enumerable.Range(0, _parts.Count).Where(p => RingOf(p).Polygon == polygon).ToList();
    }

    // how many things can be a feature: polygons, or the parts of a line
    private int UnitCount => _webMercatorGeometry is { Type: GeometryType.MultiPolygon, Geometries: { } polygons } ? polygons.Count : _parts.Count;

    // the feature a part belongs to: an untouched part goes with the one that keeps the ID
    private int FeatureOf(int part) => _partFeatures[part] == 0 ? _keeperFeature : _partFeatures[part];

    /// <summary>The part that carries the tag of the feature that keeps the ID (its longest); -1 while the line stays one feature.</summary>
    public int KeeperPartIndex
        => Pieces.Where(p => p.IsKept).OrderByDescending(p => LengthOf(_parts[p.Part].Geometry.Points)).Select(p => p.Part).DefaultIfEmpty(-1).First();

    // ---------------------------------------------------------------- what the user does

    /// <summary>
    /// Makes the feature of a part the one that keeps the ID, as a click on its "new" tag does. The untouched
    /// parts go with it. False when the line stays one feature or the part already keeps the ID.
    /// </summary>
    public bool TrySetKeeper(int partIndex)
    {
        if (Pieces.Count == 0 || partIndex < 0 || partIndex >= _parts.Count || FeatureOf(partIndex) == _keeperFeature)
            return false;

        // the feature that kept the ID so far is only the untouched parts (one part was taken out of them): they
        // do not follow the ID then, or the line would be one feature again
        if (_keeperFeature == 0 || !_partFeatures.Contains(_keeperFeature))
        {
            var rest = _nextFeature++;

            for (int i = 0; i < _partFeatures.Count; i++)
            {
                if (_partFeatures[i] == 0)
                    _partFeatures[i] = rest;
            }
        }

        _keeperFeature = _partFeatures[partIndex];

        ShowPieces();

        return true;
    }

    /// <summary>
    /// Takes one part out of its feature: it becomes a feature of its own and the other parts stay together.
    /// False when the edit gives one geometry back, or the part is the only one of its feature.
    /// </summary>
    public bool TryMakeFeature(int partIndex)
    {
        if (!CanHavePieces || partIndex < 0 || partIndex >= _parts.Count)
            return false;

        SyncFeatures();

        var feature = FeatureOf(partIndex);

        var together = PartsWith(partIndex);

        if (Enumerable.Range(0, _parts.Count).Count(i => FeatureOf(i) == feature) <= together.Count)
            return false;

        var fresh = _nextFeature++;

        foreach (var part in together)
            _partFeatures[part] = fresh;

        ShowPieces();

        return true;
    }

    /// <summary>Puts a part that is (in) a new feature back into the feature that keeps the ID.</summary>
    public bool TryRejoin(int partIndex)
    {
        if (Pieces.Count == 0 || partIndex < 0 || partIndex >= _parts.Count || FeatureOf(partIndex) == _keeperFeature)
            return false;

        foreach (var part in PartsWith(partIndex))
            _partFeatures[part] = 0;

        ShowPieces();

        return true;
    }

    /// <summary>True when the parts of the line are not each a feature of its own yet, in an edit that may give several features back.</summary>
    public bool CanSeparateAllParts
        => CanHavePieces && UnitCount >= 2 && Pieces.Select(p => p.Feature).Distinct().Count() < UnitCount;

    /// <summary>
    /// Makes every part of the line a feature of its own, with no cut: the longest keeps the ID (or the part that
    /// carries the ID's tag now).
    /// </summary>
    public bool TrySeparateAllParts()
    {
        if (!CanSeparateAllParts)
            return false;

        SyncFeatures();

        var keeper = KeeperPartIndex >= 0
            ? KeeperPartIndex
            : Enumerable.Range(0, _parts.Count).OrderByDescending(i => LengthOf(_parts[i].Geometry.Points)).First();

        var featureOfUnit = new Dictionary<int, int>();

        for (int i = 0; i < _partFeatures.Count; i++)
        {
            var unit = PartsWith(i)[0];

            if (!featureOfUnit.TryGetValue(unit, out var feature))
                featureOfUnit[unit] = feature = _nextFeature++;

            _partFeatures[i] = feature;
        }

        _keeperFeature = _partFeatures[keeper];

        ShowPieces();

        return true;
    }

    /// <summary>Takes back every feature made in the edit: the line is one feature of its parts again. The cuts stay.</summary>
    public bool TryJoinAllParts()
    {
        if (Pieces.Count == 0)
            return false;

        for (int i = 0; i < _partFeatures.Count; i++)
            _partFeatures[i] = 0;

        _keeperFeature = 0;

        ShowPieces();

        return true;
    }

    private RelayCommand? _separateAllPartsCommand;

    public RelayCommand SeparateAllPartsCommand
        => _separateAllPartsCommand ??= new RelayCommand(param => TrySeparateAllParts(), param => CanSeparateAllParts);

    private RelayCommand? _joinAllPartsCommand;

    public RelayCommand JoinAllPartsCommand
        => _joinAllPartsCommand ??= new RelayCommand(param => TryJoinAllParts(), param => Pieces.Count > 0);

    /// <summary>True while the line is to become more than one feature.</summary>
    public bool HasPieces => Pieces.Count > 0;

    private void ShowPieces()
    {
        UpdatePieces();

        RequestRefresh?.Invoke(this);
    }

    // ---------------------------------------------------------------- kept in step with the geometry

    // a part was cut in two (the second half follows the first in the parts): both halves are in its feature, or,
    // cut into features, the shorter half is a new one
    private void FeaturesAfterCut(int partIndex, bool intoFeatures, bool firstIsLonger)
    {
        SyncFeatures(_parts.Count);

        if (partIndex < 0 || partIndex >= _partFeatures.Count)
            return;

        var feature = _partFeatures[partIndex];

        _partFeatures.Insert(partIndex + 1, feature);

        if (!intoFeatures)
            return;

        // the longer half stays what the part was; an untouched part was with the feature that keeps the ID
        if (feature == 0)
        {
            if (_keeperFeature == 0)
                _keeperFeature = _nextFeature++;

            feature = _keeperFeature;
        }

        var fresh = _nextFeature++;

        _partFeatures[partIndex] = firstIsLonger ? feature : fresh;
        _partFeatures[partIndex + 1] = firstIsLonger ? fresh : feature;
    }

    // with a geometry kept for undo: its features are put back with it
    private void RememberPieces(Geometry snapshot)
    {
        if (_partFeatures.Any(f => f != 0))
            _pieceStates.AddOrUpdate(snapshot, new PieceState(_partFeatures.ToArray(), _keeperFeature));
    }

    private void RecallPieces(Geometry restored)
    {
        _partFeatures.Clear();

        _keeperFeature = 0;

        if (_pieceStates.TryGetValue(restored, out var state))
        {
            _partFeatures.AddRange(state.PartFeatures);

            _keeperFeature = state.Keeper;
        }

        // not matched by place: these are the features of this geometry, or it has none
        _featureShapes = new();
    }

    // a feature for every part: by index while the parts are the same, else by where the parts lie
    private void SyncFeatures() => SyncFeatures(_parts.Count);

    private void SyncFeatures(int count)
    {
        if (_partFeatures.Count == count)
            return;

        var old = _partFeatures.ToList();

        _partFeatures.Clear();

        for (int i = 0; i < count; i++)
        {
            var feature = 0;

            if (old.Count == _featureShapes.Count && old.Count > 0 && i < _parts.Count && MiddleOf(_parts[i].Geometry.Points) is { } middle)
            {
                feature = old[Enumerable.Range(0, old.Count).OrderBy(o => DistanceTo(_featureShapes[o], middle)).First()];
            }

            _partFeatures.Add(feature);
        }
    }

    // called wherever the parts change (ReconstructLocateables), and when the edit learns that it may split
    private void UpdatePieces()
    {
        SyncFeatures();

        var features = CanHavePieces ? Enumerable.Range(0, _parts.Count).Select(FeatureOf).ToList() : [];

        // the feature that kept the ID is gone (its parts were deleted): the one with the longest part keeps it
        if (features.Count > 0 && !features.Contains(_keeperFeature))
        {
            _keeperFeature = features[Enumerable.Range(0, _parts.Count).OrderByDescending(i => LengthOf(_parts[i].Geometry.Points)).First()];
        }

        if (features.Distinct().Count() < 2)
        {
            // one feature: nothing to tell apart
            for (int i = 0; i < _partFeatures.Count; i++)
                _partFeatures[i] = 0;

            _keeperFeature = 0;

            _featureShapes = new();

            Pieces = [];
        }
        else
        {
            _featureShapes = _parts.Select(p => p.Geometry.Points.Select(point => new Point(point.X, point.Y)).ToList()).ToList();

            Pieces = MakePieces(features);
        }

        // in the order of the parts of the geometry the edit gives back (for a polygon, its rings as GetLastGeometry
        // puts them: the polygons by size)
        var order = Pieces.Count == 0 ? [] : PartsInResultOrder();

        Options.PartFeatures = order.Select(i => Pieces[i].Feature).ToList();

        // the colour each part has on the map, for a caller that gives the new features that colour
        Options.PartColors = order
            .Select(i => (System.Windows.Application.Current?.TryFindResource(Pieces[i].BrushKey) as SolidColorBrush)?.Color)
            .ToList();

        RebuildPieceTags();

        RaisePropertyChanged(nameof(PiecesOutcome));
        RaisePropertyChanged(nameof(CanSeparateAllParts));
        RaisePropertyChanged(nameof(HasPieces));

        RaiseJoinChanged();

        CommandManager.InvalidateRequerySuggested();

        PiecesChanged?.Invoke();
    }

    private List<PieceInfo> MakePieces(List<int> features)
    {
        var localization = LocalizationManager.Instance;

        var kept = string.IsNullOrWhiteSpace(PieceOwnerId)
            ? localization["mapPanel_edit_pieceKept"]
            : string.Format(CultureInfo.InvariantCulture, localization["mapPanel_edit_pieceKeepsId"], PieceOwnerId);

        var fresh = localization["mapPanel_edit_pieceNew"];

        // for the caller: 0 for the feature that keeps the ID, the others 1, 2, ... in the order of the line
        var numbers = new Dictionary<int, int> { [_keeperFeature] = 0 };

        var result = new List<PieceInfo>(features.Count);

        for (int i = 0; i < features.Count; i++)
        {
            if (!numbers.TryGetValue(features[i], out var number))
                numbers[features[i]] = number = numbers.Count;

            var isKept = features[i] == _keeperFeature;

            // a feature keeps its colour when another is made the one that keeps the ID
            result.Add(new PieceInfo(i, number, PieceBrushKey(features[i]), isKept ? kept : fresh, isKept));
        }

        return result;
    }

    /// <summary>What accepting the edit will give, for the multi-part tab: "1 kept, 2 new"; empty while the line stays one feature.</summary>
    public string PiecesOutcome
        => Pieces.Count == 0
            ? string.Empty
            : string.Format(CultureInfo.InvariantCulture, LocalizationManager.Instance["mapPanel_edit_piecesOutcomeSeparate"], Pieces.Select(p => p.Feature).Distinct().Count() - 1);

    // ---------------------------------------------------------------- on the map

    /// <summary>
    /// A coloured line over each part, in the colour of its feature; none while the line stays one feature. They
    /// share the figures of the edit's own path, so a dragged vertex moves them too; the map asks for them again
    /// whenever it puts the edit on the map.
    /// </summary>
    public IReadOnlyList<Path> GetPiecePaths()
    {
        if (Pieces.Count == 0 || _feature is null)
            return [];

        var paths = new List<Path>(Pieces.Count);

        // a polygon is tinted inside too: all its rings in one figure set, so a hole stays clear
        if (HasArea)
        {
            foreach (var polygon in Pieces.GroupBy(p => RingOf(p.Part).Polygon))
            {
                var figures = polygon
                    .Where(p => p.Part < _parts.Count && _parts[p.Part].Figure is var figure && figure >= 0 && figure < _pathGeometry.Figures.Count)
                    .Select(p => _pathGeometry.Figures[_parts[p.Part].Figure])
                    .ToList();

                if (figures.Count == 0)
                    continue;

                var fill = new Path { Data = new PathGeometry(figures) { FillRule = FillRule.EvenOdd }, Opacity = .18, IsHitTestVisible = false };

                fill.SetResourceReference(Shape.FillProperty, polygon.First().BrushKey);

                paths.Add(fill);
            }
        }

        foreach (var piece in Pieces)
        {
            if (piece.Part >= _parts.Count)
                continue;

            var figure = _parts[piece.Part].Figure;

            if (figure < 0 || figure >= _pathGeometry.Figures.Count)
                continue;

            var path = new Path
            {
                Data = new PathGeometry(new[] { _pathGeometry.Figures[figure] }),
                StrokeThickness = _feature.StrokeThickness,
                StrokeLineJoin = PenLineJoin.Round,

                // the edit's own path under it takes the clicks
                IsHitTestVisible = false,
            };

            path.SetResourceReference(Shape.StrokeProperty, piece.BrushKey);

            paths.Add(path);
        }

        return paths;
    }

    // one tag for each feature, on its longest part
    private void RebuildPieceTags()
    {
        var layer = GetPieceTags();

        layer.Items.Clear();

        foreach (var feature in Pieces.GroupBy(p => p.Feature))
        {
            var piece = feature.OrderByDescending(p => LengthOf(_parts[p.Part].Geometry.Points)).First();

            if (TagPlaceOf(piece.Part) is not { } middle)
                continue;

            // the parts of a line; the polygons (not their rings) of a polygon
            var count = HasArea ? feature.Select(p => RingOf(p.Part).Polygon).Distinct().Count() : feature.Count();

            var text = count > 1
                ? $"{piece.Text} · {string.Format(CultureInfo.InvariantCulture, LocalizationManager.Instance["mapPanel_edit_pieceParts"], count)}"
                : piece.Text;

            var item = new PieceTagItem { X = middle.X, Y = middle.Y, Part = piece.Part, Text = text, IsKeeper = piece.IsKept };

            var part = piece.Part;

            // made when the tag goes on the map; a "new" tag can be clicked: that feature keeps the ID instead
            item.CreateElement = () => new PieceTag(text, piece.BrushKey, piece.IsKept, canClick: !piece.IsKept) { Clicked = () => TrySetKeeper(part) };

            layer.Items.Add(item);
        }
    }

    // a vertex was dragged: the tags stay on the middle of their parts
    private void MovePieceTags()
    {
        if (_pieceTagLayer is null)
            return;

        foreach (var item in _pieceTagLayer.Items.OfType<PieceTagItem>())
        {
            if (item.Part < _parts.Count && TagPlaceOf(item.Part) is { } middle)
            {
                item.X = middle.X;
                item.Y = middle.Y;
            }
        }
    }

    #region For tests

    /// <summary>The tags as they are now: the part each stands on, its text, and whether it is the one that keeps the ID.</summary>
    public IReadOnlyList<(int Part, string Text, bool IsKeeper)> PieceTagTexts
        => GetPieceTags().Items.OfType<PieceTagItem>().OrderBy(i => i.Part).Select(i => (i.Part, i.Text, i.IsKeeper)).ToList();

    #endregion

    // the parts in the order of the geometry the edit gives back: the same for lines; for a multipolygon, its rings
    // as GetLastGeometry groups them again (the same ring objects, the polygons by size)
    private List<int> PartsInResultOrder()
    {
        var identity = Enumerable.Range(0, _parts.Count).ToList();

        if (_webMercatorGeometry?.Type != GeometryType.MultiPolygon || GetLastGeometry() is not { Geometries: { } polygons })
            return identity;

        var rings = polygons.SelectMany(p => p.Geometries ?? new List<Geometry>()).ToList();

        var order = rings.Select(ring => _parts.FindIndex(part => ReferenceEquals(part.Geometry, ring))).ToList();

        // anything not matched: as the parts are
        return order.Count == _parts.Count && order.All(i => i >= 0) && order.Distinct().Count() == order.Count ? order : identity;
    }

    // ---------------------------------------------------------------- the maths of a part

    // where the tag of a part goes: half way along a line; inside a ring, at its centre when that is inside
    private Point? TagPlaceOf(int part)
    {
        var points = _parts[part].Geometry.Points;

        if (!HasArea || points is not { Count: >= 3 })
            return MiddleOf(points);

        double area = 0, x = 0, y = 0;

        for (int i = 0; i < points.Count; i++)
        {
            var p = points[i];
            var q = points[(i + 1) % points.Count];

            var cross = p.X * q.Y - q.X * p.Y;

            area += cross;
            x += (p.X + q.X) * cross;
            y += (p.Y + q.Y) * cross;
        }

        if (area == 0)
            return MiddleOf(points);

        var centre = new Point(x / (3 * area), y / (3 * area));

        return IsInsideRing(points, centre) ? centre : MiddleOf(points);
    }

    private static bool IsInsideRing(IReadOnlyList<Point> ring, Point point)
    {
        var inside = false;

        for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
        {
            if ((ring[i].Y > point.Y) != (ring[j].Y > point.Y) &&
                point.X < (ring[j].X - ring[i].X) * (point.Y - ring[i].Y) / (ring[j].Y - ring[i].Y) + ring[i].X)
            {
                inside = !inside;
            }
        }

        return inside;
    }

    private static double LengthOf(IReadOnlyList<Point>? points)
    {
        double length = 0;

        for (int i = 1; points is not null && i < points.Count; i++)
            length += Math.Sqrt(Math.Pow(points[i].X - points[i - 1].X, 2) + Math.Pow(points[i].Y - points[i - 1].Y, 2));

        return length;
    }

    /// <summary>The point half way along a line; null for a line with no points.</summary>
    private static Point? MiddleOf(IReadOnlyList<Point>? points)
    {
        if (points is null || points.Count == 0)
            return null;

        var half = LengthOf(points) / 2;

        for (int i = 1; i < points.Count; i++)
        {
            var segment = Math.Sqrt(Math.Pow(points[i].X - points[i - 1].X, 2) + Math.Pow(points[i].Y - points[i - 1].Y, 2));

            if (segment > 0 && half <= segment)
            {
                var t = half / segment;

                return new Point(points[i - 1].X + (points[i].X - points[i - 1].X) * t, points[i - 1].Y + (points[i].Y - points[i - 1].Y) * t);
            }

            half -= segment;
        }

        return new Point(points[0].X, points[0].Y);
    }

    private static double DistanceTo(IReadOnlyList<Point>? points, Point from)
    {
        if (points is null || points.Count == 0)
            return double.PositiveInfinity;

        var nearest = Math.Sqrt(Math.Pow(points[0].X - from.X, 2) + Math.Pow(points[0].Y - from.Y, 2));

        for (int i = 1; i < points.Count; i++)
        {
            double ax = points[i - 1].X, ay = points[i - 1].Y, dx = points[i].X - ax, dy = points[i].Y - ay;

            var squared = dx * dx + dy * dy;

            var t = squared > 0 ? Math.Clamp(((from.X - ax) * dx + (from.Y - ay) * dy) / squared, 0, 1) : 0;

            nearest = Math.Min(nearest, Math.Sqrt(Math.Pow(ax + dx * t - from.X, 2) + Math.Pow(ay + dy * t - from.Y, 2)));
        }

        return nearest;
    }
}

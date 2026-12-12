using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows.Media;
using System.Windows.Shapes;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Presentation.Core.Localization;
using IRI.Maptor.Presentation.Core.Models;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Presentation.Wpf.Snapping;

using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Presentation.Wpf.Layers;

// What the pieces of an edited line become when the edit is accepted, shown before it is: while the line has two
// or more parts, in an edit whose caller takes the pieces (CanSplit), every piece is drawn in a colour of its own
// with a tag beside it ("keeps ID 57", "new"), or the whole line gets one colour and one tag when the pieces stay
// one feature (EditableFeatureLayerOptions.SeparatePieces). A click on a "new" tag makes that piece the one that
// keeps the ID; in a line that stays one feature, single parts can be taken out as features of their own.
// The choice, the piece that keeps the ID and the parts taken out are left in the options for whoever started the
// edit. They are not steps of the undo history: they are changed back the way they were made.
public partial class EditableFeatureLayer
{
    private static readonly string[] PieceBrushKeys =
    [
        "IRI.Maptor.Brushes.OnMap.Piece1", "IRI.Maptor.Brushes.OnMap.Piece2", "IRI.Maptor.Brushes.OnMap.Piece3",
        "IRI.Maptor.Brushes.OnMap.Piece4", "IRI.Maptor.Brushes.OnMap.Piece5", "IRI.Maptor.Brushes.OnMap.Piece6",
    ];

    /// <summary>The resource key of the colour of a piece: six colours, used in turn.</summary>
    public static string PieceBrushKey(int partIndex) => PieceBrushKeys[((partIndex % PieceBrushKeys.Length) + PieceBrushKeys.Length) % PieceBrushKeys.Length];

    /// <summary>
    /// The ID of the feature being edited, for the tag of the piece that keeps it; null or empty for a geometry
    /// with no ID (a drawing), whose tag says "kept". Set by the map from what started the edit.
    /// </summary>
    public string? PieceOwnerId { get; set; }

    // a point on the piece the user chose to keep the ID; null while the choice is the default (the longest piece).
    // A point and not an index: after another cut, an undo or a moved vertex, the piece nearest to it is the one.
    private Point? _keeperAnchor;

    // a point on each part taken out of a line that stays one feature ("Make a feature"); points for the same reason
    private readonly List<Point> _detachedAnchors = new();

    private SpecialPointLayer? _pieceTagLayer;

    /// <summary>What one part of the edited line becomes when the edit is accepted.</summary>
    /// <param name="Part">The index of the part.</param>
    /// <param name="BrushKey">The resource key of its colour on the map.</param>
    /// <param name="Text">"keeps ID 57", "kept" or "new".</param>
    /// <param name="IsKept">It stays (part of) the feature that was edited.</param>
    public sealed record PieceInfo(int Part, string BrushKey, string Text, bool IsKept);

    /// <summary>What every part becomes; empty while there is no choice (one piece, or pieces not taken).</summary>
    public IReadOnlyList<PieceInfo> Pieces { get; private set; } = [];

    /// <summary>Raised when <see cref="Pieces"/> changed.</summary>
    public event Action? PiecesChanged;

    private bool _isWatchingOptions;

    /// <summary>The tag of a piece, with the part it stands for.</summary>
    private sealed class PieceTagItem : Locateable
    {
        public PieceTagItem() : base(AnchorFunctionHandlers.BottomCenter)
        {
        }

        public int Part;

        public string Text = string.Empty;

        public bool IsKeeper;
    }

    /// <summary>The tags of the pieces: empty while the line is one piece or the edit's caller does not take pieces.</summary>
    public SpecialPointLayer GetPieceTags()
        => _pieceTagLayer ??= new SpecialPointLayer("#piece tags", new List<Locateable>(), 1, ScaleInterval.All, _edgeLabelLayer.Type) { AlwaysTop = true, IsMovable = false };

    /// <summary>
    /// The index of the part that stays the feature when the pieces become separate features: the one the user
    /// chose with a click on its tag, else the longest (of equal ones, the first). -1 when there are no parts.
    /// </summary>
    public int KeeperPartIndex
    {
        get
        {
            if (_parts.Count == 0)
                return -1;

            // a part taken out as a feature of its own is not the one that stays
            var candidates = Enumerable.Range(0, _parts.Count).Except(Options.SeparatePieces ? [] : DetachedParts()).ToList();

            if (candidates.Count == 0)
                candidates = Enumerable.Range(0, _parts.Count).ToList();

            if (_keeperAnchor is { } anchor)
                return candidates.OrderBy(i => DistanceTo(_parts[i].Geometry.Points, anchor)).First();

            return candidates.OrderByDescending(i => LengthOf(_parts[i].Geometry.Points)).First();
        }
    }

    private int NearestPart(Point anchor)
        => _parts.Count == 0 ? -1 : Enumerable.Range(0, _parts.Count).OrderBy(i => DistanceTo(_parts[i].Geometry.Points, anchor)).First();

    // the parts taken out of the line, by where they were when they were taken out; at least one part stays
    private List<int> DetachedParts()
    {
        var result = _detachedAnchors.Select(NearestPart).Where(i => i >= 0).Distinct().OrderBy(i => i).ToList();

        return result.Count < _parts.Count ? result : [];
    }

    /// <summary>
    /// Takes one part out of a line that stays one feature: it becomes a feature of its own and the other parts
    /// stay together. False when the pieces all become features anyway, the part is already out, or it is the
    /// last one left.
    /// </summary>
    public bool TryMakeFeature(int partIndex)
    {
        if (!Options.HasPiecesChoice || Options.SeparatePieces || partIndex < 0 || partIndex >= _parts.Count)
            return false;

        var detached = DetachedParts();

        if (detached.Contains(partIndex) || detached.Count >= _parts.Count - 1 || MiddleOf(_parts[partIndex].Geometry.Points) is not { } middle)
            return false;

        _detachedAnchors.Add(middle);

        UpdatePieces();

        RequestRefresh?.Invoke(this);

        return true;
    }

    /// <summary>Puts a part taken out with <see cref="TryMakeFeature"/> back into the feature.</summary>
    public bool TryRejoin(int partIndex)
    {
        if (!Options.HasPiecesChoice || Options.SeparatePieces || !DetachedParts().Contains(partIndex))
            return false;

        _detachedAnchors.RemoveAll(anchor => NearestPart(anchor) == partIndex);

        UpdatePieces();

        RequestRefresh?.Invoke(this);

        return true;
    }

    /// <summary>
    /// Makes a piece the one that keeps the ID, as a click on its "new" tag does. False when the pieces are not
    /// being shown as separate features or the index is none of them.
    /// </summary>
    public bool TrySetKeeper(int partIndex)
    {
        if (!Options.HasPiecesChoice || !Options.SeparatePieces || partIndex < 0 || partIndex >= _parts.Count)
            return false;

        if (MiddleOf(_parts[partIndex].Geometry.Points) is not { } middle)
            return false;

        _keeperAnchor = middle;

        UpdatePieces();

        RequestRefresh?.Invoke(this);

        return true;
    }

    /// <summary>What accepting the edit will give, for the multi-part tab: "1 kept, 2 new" or "One feature, 3 parts"; empty while there is no choice.</summary>
    public string PiecesOutcome
    {
        get
        {
            if (!Options.HasPiecesChoice)
                return string.Empty;

            var localization = LocalizationManager.Instance;

            if (Options.SeparatePieces)
                return string.Format(CultureInfo.InvariantCulture, localization["mapPanel_edit_piecesOutcomeSeparate"], _parts.Count - 1);

            var detached = DetachedParts().Count;

            var together = string.Format(CultureInfo.InvariantCulture, localization["mapPanel_edit_piecesOutcomeOne"], _parts.Count - detached);

            // the parts that stay, then how many are taken out: "One feature, 2 parts + 1 new"
            return detached == 0 ? together : $"{together} + {detached} {localization["mapPanel_edit_pieceNew"]}";
        }
    }

    /// <summary>
    /// A coloured line over each piece, in the colour of what it becomes (the parts that stay one feature share
    /// one colour); none while there is no choice. They share the figures of the edit's own path, so a dragged
    /// vertex moves them too; the map asks for them again whenever it puts the edit on the map.
    /// </summary>
    public IReadOnlyList<Path> GetPiecePaths()
    {
        if (Pieces.Count == 0 || _feature is null)
            return [];

        var paths = new List<Path>(Pieces.Count);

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

    // called wherever the parts change (ReconstructLocateables), and when the edit learns that it may split
    private void UpdatePieces()
    {
        var hasChoice = _canSplit && !Options.IsMeasureMode &&
                        _webMercatorGeometry is { Type: GeometryType.MultiLineString, Geometries.Count: >= 2 };

        if (hasChoice && !_isWatchingOptions)
        {
            Options.PropertyChanged += Options_PiecesChanged;

            _isWatchingOptions = true;
        }

        Options.HasPiecesChoice = hasChoice;

        var keeper = hasChoice ? KeeperPartIndex : -1;

        List<int> detached = hasChoice && !Options.SeparatePieces ? DetachedParts() : [];

        Options.KeeperPartIndex = hasChoice ? keeper : null;

        Options.DetachedPartIndexes = detached;

        Pieces = hasChoice ? MakePieces(keeper, detached) : [];

        RebuildPieceTags(keeper, detached);

        RaisePropertyChanged(nameof(PiecesOutcome));

        PiecesChanged?.Invoke();
    }

    // the user changed the choice on the bar: the colours and the tags follow
    private void Options_PiecesChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(EditableFeatureLayerOptions.SeparatePieces))
            return;

        UpdatePieces();

        RequestRefresh?.Invoke(this);
    }

    private void StopWatchingPieces()
    {
        if (_isWatchingOptions)
            Options.PropertyChanged -= Options_PiecesChanged;

        _isWatchingOptions = false;

        // the choice belongs to this edit; what was chosen stays for whoever started it
        Options.HasPiecesChoice = false;
    }

    private string KeptText()
    {
        var localization = LocalizationManager.Instance;

        return string.IsNullOrWhiteSpace(PieceOwnerId)
            ? localization["mapPanel_edit_pieceKept"]
            : string.Format(CultureInfo.InvariantCulture, localization["mapPanel_edit_pieceKeepsId"], PieceOwnerId);
    }

    private List<PieceInfo> MakePieces(int keeper, List<int> detached)
    {
        var kept = KeptText();

        var fresh = LocalizationManager.Instance["mapPanel_edit_pieceNew"];

        var result = new List<PieceInfo>(_parts.Count);

        for (int i = 0; i < _parts.Count; i++)
        {
            // separate features: one stays, the others are new. One feature: all stay but the ones taken out,
            // and those that stay share the colour of the one that would keep the ID.
            var isKept = Options.SeparatePieces ? i == keeper : !detached.Contains(i);

            var brush = PieceBrushKey(isKept && !Options.SeparatePieces ? keeper : i);

            result.Add(new PieceInfo(i, brush, isKept ? kept : fresh, isKept));
        }

        return result;
    }

    private void RebuildPieceTags(int keeper, List<int> detached)
    {
        var layer = GetPieceTags();

        layer.Items.Clear();

        if (Pieces.Count == 0)
            return;

        var together = _parts.Count - detached.Count;

        foreach (var piece in Pieces)
        {
            if (Options.SeparatePieces)
            {
                // a "new" tag can be clicked: that piece keeps the ID instead
                AddPieceTag(layer, piece, piece.Text, canClick: !piece.IsKept);
            }
            else if (!piece.IsKept)
            {
                AddPieceTag(layer, piece, piece.Text, canClick: false);
            }
            else if (piece.Part == keeper)
            {
                // the parts that stay together: one tag, with how many they are
                var text = together > 1
                    ? $"{piece.Text} \u00b7 {string.Format(CultureInfo.InvariantCulture, LocalizationManager.Instance["mapPanel_edit_pieceParts"], together)}"
                    : piece.Text;

                AddPieceTag(layer, piece, text, canClick: false);
            }
        }
    }

    private void AddPieceTag(SpecialPointLayer layer, PieceInfo piece, string text, bool canClick)
    {
        if (MiddleOf(_parts[piece.Part].Geometry.Points) is not { } middle)
            return;

        var item = new PieceTagItem { X = middle.X, Y = middle.Y, Part = piece.Part, Text = text, IsKeeper = piece.IsKept };

        var part = piece.Part;

        // made when the tag goes on the map
        item.CreateElement = () => new PieceTag(text, piece.BrushKey, piece.IsKept, canClick) { Clicked = () => TrySetKeeper(part) };

        layer.Items.Add(item);
    }

    // a vertex was dragged: the tags stay on the middle of their pieces
    private void MovePieceTags()
    {
        if (_pieceTagLayer is null)
            return;

        foreach (var item in _pieceTagLayer.Items.OfType<PieceTagItem>())
        {
            if (item.Part < _parts.Count && MiddleOf(_parts[item.Part].Geometry.Points) is { } middle)
            {
                item.X = middle.X;
                item.Y = middle.Y;
            }
        }
    }

    #region For tests

    /// <summary>The tags as they are now: the part each stands for, its text, and whether it is the one that keeps the ID.</summary>
    public IReadOnlyList<(int Part, string Text, bool IsKeeper)> PieceTagTexts
        => GetPieceTags().Items.OfType<PieceTagItem>().Select(i => (i.Part, i.Text, i.IsKeeper)).ToList();

    #endregion

    // ---------------------------------------------------------------- the maths of a piece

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

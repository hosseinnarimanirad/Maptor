using IRI.Maptor.Core.Common.Primitives;

namespace IRI.Maptor.Core.Spatial.Labeling;

/// <summary>
/// Decides where one label goes, or that it is left out, for the labels of one picture of the map
/// (one render). It works in screen pixels (Y downwards) and knows nothing about fonts or
/// drawing: the renderer measures the text, asks here, and draws at the answer.
/// </summary>
/// <remarks>
/// First come, first placed: a label takes the first of its positions that is free, and a later
/// label never moves an earlier one. That keeps the cost of a label to a few lookups, whatever
/// the number of features.
/// </remarks>
public sealed class LabelPlacer
{
    // the positions around a point, as SLD anchors, in the order they are tried: the corners
    // first (a label on a corner is not read as belonging to the neighbour on the same row)
    private static readonly double[] _aroundX = { 0, 0, 1, 1, 0, 1, 0.5, 0.5 };

    private static readonly double[] _aroundY = { 0, 1, 0, 1, 0.5, 0.5, 0, 1 };

    // the area the index is laid over when the picture's size is not known
    private const double DefaultExtent = 4096;

    private readonly LabelCollisionIndex _index;

    private readonly BoundingBox? _view;

    /// <summary>A placer with no view: a label is placed wherever its point is.</summary>
    public LabelPlacer()
    {
        _index = new LabelCollisionIndex(DefaultExtent, DefaultExtent);
    }

    /// <summary>
    /// A placer for a picture of this size: a label that would be wholly outside it is left out.
    /// A size that is not positive means the size is not known (no view).
    /// </summary>
    public LabelPlacer(double viewWidth, double viewHeight)
    {
        var hasView = viewWidth > 0 && viewHeight > 0 && !double.IsInfinity(viewWidth) && !double.IsInfinity(viewHeight);

        if (hasView)
            _view = new BoundingBox(0, 0, viewWidth, viewHeight);

        _index = hasView ? new LabelCollisionIndex(viewWidth, viewHeight) : new LabelCollisionIndex(DefaultExtent, DefaultExtent);
    }

    /// <summary>The number of labels that keep others away (labels allowed to overlap are not counted).</summary>
    public int PlacedCount => _index.Count;

    /// <summary>
    /// Places a label of the given size for the label point (x, y). On success
    /// <paramref name="box"/> is where to draw it and the place is taken.
    /// <paramref name="pointDistance"/> is, for a point feature, the gap in pixels between the
    /// point and a label beside it (about half the symbol); null for a line or a polygon.
    /// </summary>
    public bool TryPlace(double x, double y, double width, double height, LabelPlacementOptions options, double? pointDistance, out BoundingBox box)
    {
        var count = GetCandidateCount(options, pointDistance);

        for (var i = 0; i < count; i++)
        {
            box = GetCandidate(i, x, y, width, height, options, pointDistance);

            if (_view is BoundingBox view && !Overlaps(box, view))
                continue;

            if (options.AllowOverlap)
                return true;

            if (!_index.IsFree(Inflate(box, options.Margin)))
                continue;

            _index.Add(box);

            return true;
        }

        box = default;

        return false;
    }

    /// <summary>
    /// A cheap test before the text is read and measured: false means no label at (x, y) can be
    /// placed, however short its text. Pass the smallest size a label can have; true promises
    /// nothing.
    /// </summary>
    public bool CanPlace(double x, double y, double minWidth, double minHeight, LabelPlacementOptions options, double? pointDistance)
    {
        if (options.AllowOverlap || _index.Count == 0)
            return true;

        var count = GetCandidateCount(options, pointDistance);

        // a real label covers the smallest label at the same position, so a position that is
        // taken for the smallest one is taken for every label
        for (var i = 0; i < count; i++)
        {
            if (_index.IsFree(Inflate(GetCandidate(i, x, y, minWidth, minHeight, options, pointDistance), options.Margin)))
                return true;
        }

        return false;
    }

    private static bool IsAround(LabelPlacementOptions options, double? pointDistance)
        => options.AutoPosition && pointDistance.HasValue;

    private static int GetCandidateCount(LabelPlacementOptions options, double? pointDistance)
    {
        if (IsAround(options, pointDistance))
            return _aroundX.Length;

        return !options.AutoPosition && options.TryOtherPositions ? 1 + _aroundX.Length : 1;
    }

    private static BoundingBox GetCandidate(int index, double x, double y, double width, double height, LabelPlacementOptions options, double? pointDistance)
    {
        var distance = pointDistance ?? 0;

        if (IsAround(options, pointDistance))
            return CreateBox(x, y, width, height, _aroundX[index], _aroundY[index], distance);

        if (options.AutoPosition)
            return CreateBox(x, y, width, height, 0.5, 0.5, 0);

        if (index == 0)
        {
            var box = CreateBox(x, y, width, height, options.AnchorX, options.AnchorY, 0);

            // SLD displacement: Y upwards, the screen's Y is downwards
            return new BoundingBox(box.XMin + options.DisplacementX, box.YMin - options.DisplacementY, box.XMax + options.DisplacementX, box.YMax - options.DisplacementY);
        }

        return CreateBox(x, y, width, height, _aroundX[index - 1], _aroundY[index - 1], distance);
    }

    private static BoundingBox CreateBox(double x, double y, double width, double height, double anchorX, double anchorY, double distance)
    {
        var left = x - anchorX * width + GetSide(anchorX) * distance;

        var top = y - (1 - anchorY) * height - GetSide(anchorY) * distance;

        return new BoundingBox(left, top, left + width, top + height);
    }

    // which side of the point the label lies on along one axis: 1 right / above, -1 left / below, 0 across it
    private static int GetSide(double anchor) => anchor < 0.25 ? 1 : anchor > 0.75 ? -1 : 0;

    private static BoundingBox Inflate(BoundingBox box, double margin)
        => margin > 0 ? new BoundingBox(box.XMin - margin, box.YMin - margin, box.XMax + margin, box.YMax + margin) : box;

    private static bool Overlaps(BoundingBox first, BoundingBox second)
        => first.XMin < second.XMax && second.XMin < first.XMax && first.YMin < second.YMax && second.YMin < first.YMax;
}

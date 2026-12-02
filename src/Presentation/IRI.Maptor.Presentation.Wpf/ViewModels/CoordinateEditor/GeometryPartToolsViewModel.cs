using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Analysis;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Models.CoordinateEditor;

namespace IRI.Maptor.Presentation.Wpf.ViewModels.CoordinateEditor;

/// <summary>
/// The tools of the geometry details window that change a whole line, ring or polygon at once: turn it the other way,
/// start a ring at the selected point, remove repeated points, simplify, move and rotate. Each is one step of undo of
/// the edit layer. They act on what is selected in the window's list (<see cref="GeometryEditorViewModel.SelectedPartNode"/>).
/// </summary>
public class GeometryPartToolsViewModel : Notifier
{
    private readonly GeometryEditorViewModel _editor;

    public GeometryPartToolsViewModel(GeometryEditorViewModel editor)
    {
        _editor = editor ?? throw new ArgumentNullException(nameof(editor));

        _editor.PropertyChanged += Editor_PropertyChanged;
    }

    private void Editor_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        // another part shown, or its points changed: what simplifying it would leave
        if (e.PropertyName is nameof(GeometryEditorViewModel.CurrentPart)
                           or nameof(GeometryEditorViewModel.RowsVersion)
                           or nameof(GeometryEditorViewModel.TotalPointCount))
        {
            RaisePropertyChanged(nameof(SimplifiedPointCount));
            RaisePropertyChanged(nameof(CurrentPointCount));
        }
    }

    private EditableFeatureLayer? Layer => _editor.FeatureLayer;

    /// <summary>The line or ring whose points the window shows, as it is now.</summary>
    private Geometry<Point>? CurrentLeaf => _editor.CurrentPart as Geometry<Point>;

    private List<Point>? CurrentLeafPoints => CurrentLeaf?.Points;

    /// <summary>The selected line of the list: a whole polygon (part null), or a ring or part.</summary>
    private (int? Polygon, int? Part)? Selected => _editor.SelectedPartNode is { } node
        ? (node.PolygonIndex, node.Kind == GeometryPartKind.Polygon ? null : node.PartIndex)
        : null;

    private bool CanChange => Layer is not null && !_editor.HasInvalidPoints;


    #region Reverse, first point

    private RelayCommand? _reverseCommand;

    /// <summary>Turns the selected line or ring (every ring of a selected polygon) the other way. The selected point stays selected.</summary>
    public RelayCommand ReverseCommand => _reverseCommand ??= new RelayCommand(param =>
    {
        if (Selected is not { } selected)
            return;

        var index = _editor.CurrentPointIndex;

        var count = _editor.TotalPointCount;

        if (!Layer!.TryReversePart(selected.Polygon, selected.Part))
            return;

        if (index >= 0 && index < count)
            _editor.GoToPointIndex(count - 1 - index);
    }, param => CanChange && Selected is not null && _editor.TotalPointCount > 1);

    private RelayCommand? _setFirstPointCommand;

    /// <summary>Makes the selected point the first of its ring, keeping the order round the ring.</summary>
    public RelayCommand SetFirstPointCommand => _setFirstPointCommand ??= new RelayCommand(param =>
    {
        if (_editor.SelectedPoint is not { } point || !Layer!.TrySetFirstVertex(point))
            return;

        _editor.GoToPointIndex(0);
    }, param => CanChange && _editor.IsRingBase && _editor.SelectedPoint is not null && _editor.CurrentPointIndex > 0);

    #endregion


    #region Repeated points, simplify

    public int CurrentPointCount => CurrentLeafPoints?.Count ?? 0;

    /// <summary>The points of a line or ring without a point that is the same as the one before it (a ring goes round).</summary>
    public static List<Point> WithoutRepeats(IReadOnlyList<Point> points, bool isRing)
    {
        var result = new List<Point>(points.Count);

        foreach (var point in points)
        {
            if (result.Count > 0 && result[^1].X == point.X && result[^1].Y == point.Y)
                continue;

            result.Add(point);
        }

        if (isRing)
            while (result.Count > 1 && result[0].X == result[^1].X && result[0].Y == result[^1].Y)
                result.RemoveAt(result.Count - 1);

        return result;
    }

    private RelayCommand? _removeRepeatedPointsCommand;

    public RelayCommand RemoveRepeatedPointsCommand => _removeRepeatedPointsCommand ??= new RelayCommand(param =>
    {
        if (CurrentLeafPoints is not { } points)
            return;

        Layer!.TryReplacePartPoints(_editor.CurrentPolygonIndex, _editor.CurrentPartIndex, WithoutRepeats(points, _editor.IsRingBase));
    }, param => CanChange && CurrentLeafPoints is { } points && WithoutRepeats(points, _editor.IsRingBase).Count < points.Count);

    private double _simplifyTolerance = 1;

    /// <summary>How far, in metres on the ground, a point may be from the simplified line and still be left out.</summary>
    public double SimplifyTolerance
    {
        get => _simplifyTolerance;
        set
        {
            if (double.IsNaN(value) || value < 0)
                return;

            _simplifyTolerance = value;

            RaisePropertyChanged();
            RaisePropertyChanged(nameof(SimplifiedPointCount));
        }
    }

    /// <summary>
    /// The points of a line or ring simplified by Ramer-Douglas-Peucker with a tolerance in metres on the ground. The
    /// points are Web Mercator, whose metres are longer than the ground's by 1 / cos(latitude): the tolerance is
    /// made as long at the middle of the line.
    /// </summary>
    public static List<Point> Simplified(IReadOnlyList<Point> points, bool isRing, double toleranceInMeters)
    {
        if (points.Count < 3 || toleranceInMeters <= 0)
            return points.ToList();

        var middle = BoundingBox.CalculateBoundingBox(points).Center;

        var latitude = MapProjects.WebMercatorToGeodeticWgs84(middle).Y;

        var threshold = toleranceInMeters / Math.Cos(latitude * Math.PI / 180.0);

        var result = Simplifications.SimplifyByRamerDouglasPeucker(points.ToList(), new SimplificationParameters { DistanceThreshold = threshold, IsRing = isRing });

        // never fewer than the line or ring needs
        return result.Count < (isRing ? 3 : 2) ? points.ToList() : result;
    }

    public int SimplifiedPointCount => CurrentLeafPoints is { } points ? Simplified(points, _editor.IsRingBase, SimplifyTolerance).Count : 0;

    private RelayCommand? _simplifyCommand;

    public RelayCommand SimplifyCommand => _simplifyCommand ??= new RelayCommand(param =>
    {
        if (CurrentLeafPoints is not { } points)
            return;

        var simplified = Simplified(points, _editor.IsRingBase, SimplifyTolerance);

        if (simplified.Count < points.Count)
            Layer!.TryReplacePartPoints(_editor.CurrentPolygonIndex, _editor.CurrentPartIndex, simplified);
    }, param => CanChange && CurrentLeafPoints is { Count: > 2 } && SimplifiedPointCount < CurrentPointCount);

    #endregion


    #region Move, rotate

    private double _moveEast;
    /// <summary>Metres on the ground to the east (negative: west).</summary>
    public double MoveEast
    {
        get => _moveEast;
        set { _moveEast = double.IsFinite(value) ? value : 0; RaisePropertyChanged(); }
    }

    private double _moveNorth;
    /// <summary>Metres on the ground to the north (negative: south).</summary>
    public double MoveNorth
    {
        get => _moveNorth;
        set { _moveNorth = double.IsFinite(value) ? value : 0; RaisePropertyChanged(); }
    }

    private double _rotateDegrees;
    /// <summary>Degrees clockwise, about the middle of what is moved.</summary>
    public double RotateDegrees
    {
        get => _rotateDegrees;
        set { _rotateDegrees = double.IsFinite(value) ? value : 0; RaisePropertyChanged(); }
    }

    /// <summary>
    /// What is moved for the selected line of the list: a polygon is moved whole, and so is the polygon of a selected
    /// outer ring (its holes go with it); a hole or a part alone.
    /// </summary>
    private (int? Polygon, int? Part)? MoveTarget => _editor.SelectedPartNode switch
    {
        { Kind: GeometryPartKind.OuterRing } node => (node.PolygonIndex, null),
        { } => Selected,
        _ => null
    };

    /// <summary>
    /// Rotates by <paramref name="clockwiseDegrees"/> about <paramref name="centre"/>, then moves by metres on the
    /// ground to the east and the north; all in Web Mercator, which keeps angles, so a rotation is the same on the
    /// ground, and whose metres are 1 / cos(latitude) of the ground's at the centre.
    /// </summary>
    public static Func<Point, Point> MoveAndRotate(Point centre, double east, double north, double clockwiseDegrees)
    {
        var scale = 1.0 / Math.Cos(MapProjects.WebMercatorToGeodeticWgs84(centre).Y * Math.PI / 180.0);

        var angle = clockwiseDegrees * Math.PI / 180.0;

        var cos = Math.Cos(angle);
        var sin = Math.Sin(angle);

        return p =>
        {
            var x = p.X - centre.X;
            var y = p.Y - centre.Y;

            return new Point(centre.X + x * cos + y * sin + east * scale, centre.Y - x * sin + y * cos + north * scale);
        };
    }

    private RelayCommand? _moveCommand;

    public RelayCommand MoveCommand => _moveCommand ??= new RelayCommand(param =>
    {
        if (MoveTarget is not { } target)
            return;

        var parts = Layer!.GetPartsAt(target.Polygon, target.Part);

        var all = parts.SelectMany(p => p.Points ?? new List<Point>()).ToList();

        if (all.Count == 0)
            return;

        var centre = BoundingBox.CalculateBoundingBox(all).Center;

        var index = _editor.CurrentPointIndex;

        if (!Layer.TryTransformParts(target.Polygon, target.Part, MoveAndRotate(centre, MoveEast, MoveNorth, RotateDegrees)))
            return;

        if (index >= 0)
            _editor.GoToPointIndex(index);

        MoveEast = 0;
        MoveNorth = 0;
        RotateDegrees = 0;
    }, param => CanChange && MoveTarget is not null && (MoveEast != 0 || MoveNorth != 0 || RotateDegrees % 360 != 0));

    #endregion
}

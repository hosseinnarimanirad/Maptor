using System.Collections.Generic;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Presentation.Core;

namespace IRI.Maptor.Presentation.Wpf.Models.CoordinateEditor;

public enum GeometryPartKind
{
    /// <summary>A polygon of a multipolygon: it holds rings.</summary>
    Polygon,

    /// <summary>The first ring of a polygon.</summary>
    OuterRing,

    /// <summary>Every other ring of a polygon.</summary>
    Hole,

    /// <summary>A line of a multi-line, a point of a multi-point, or a line or a point that is the whole geometry.</summary>
    Part
}

/// <summary>
/// One line of the list of what a geometry is made of (its polygons, rings and parts), as the coordinate editor
/// shows it beside the points: what it is, where it is in the geometry, how many points it has and whether it is valid.
/// </summary>
public class GeometryPartNode : Notifier
{
    public GeometryPartNode(GeometryPartKind kind, int? polygonIndex, int? partIndex, int number, bool isNested)
    {
        Kind = kind;
        PolygonIndex = polygonIndex;
        PartIndex = partIndex;
        Number = number;
        IsNested = isNested;
    }

    public GeometryPartKind Kind { get; }

    /// <summary>The polygon of the multipolygon this is, or is in; null for every other geometry.</summary>
    public int? PolygonIndex { get; }

    /// <summary>The ring of its polygon, or the part of the geometry; null for a polygon of a multipolygon.</summary>
    public int? PartIndex { get; }

    /// <summary>As it is counted for the user: polygon 1, 2, ...; hole 1, 2, ...; part 1, 2, ...</summary>
    public int Number { get; }

    /// <summary>A ring listed under its polygon (shown indented).</summary>
    public bool IsNested { get; }

    private int _pointCount;
    public int PointCount
    {
        get => _pointCount;
        set
        {
            if (_pointCount == value)
                return;

            _pointCount = value;
            RaisePropertyChanged();
        }
    }

    private bool _isValid = true;
    public bool IsValid
    {
        get => _isValid;
        set
        {
            if (_isValid == value)
                return;

            _isValid = value;
            RaisePropertyChanged();
        }
    }

    private string _pieceBrushKey = string.Empty;

    /// <summary>
    /// While the parts of an edited line are shown as pieces: the resource key of the piece's colour on the map;
    /// empty otherwise.
    /// </summary>
    public string PieceBrushKey
    {
        get => _pieceBrushKey;
        set
        {
            if (_pieceBrushKey == value)
                return;

            _pieceBrushKey = value;
            RaisePropertyChanged();
            RaisePropertyChanged(nameof(IsPiece));
        }
    }

    private string _pieceText = string.Empty;

    /// <summary>What the piece becomes when the edit is accepted ("keeps ID 57", "new"); empty when it is no piece.</summary>
    public string PieceText
    {
        get => _pieceText;
        set
        {
            if (_pieceText == value)
                return;

            _pieceText = value;
            RaisePropertyChanged();
        }
    }

    private bool _isPieceKept;

    /// <summary>The piece stays (part of) the feature that was edited.</summary>
    public bool IsPieceKept
    {
        get => _isPieceKept;
        set
        {
            if (_isPieceKept == value)
                return;

            _isPieceKept = value;
            RaisePropertyChanged();
        }
    }

    public bool IsPiece => _pieceBrushKey.Length > 0;

    /// <summary>The same place in a geometry of the same shape (the counts aside).</summary>
    public bool IsSamePlaceAs(GeometryPartNode other)
        => Kind == other.Kind && PolygonIndex == other.PolygonIndex && PartIndex == other.PartIndex;

    /// <summary>
    /// The list for <paramref name="geometry"/>, in the order of its points: the polygons of a multipolygon each
    /// followed by its rings, the rings of a polygon, the parts of a multi-line or multi-point, or the one part a
    /// line or a point is. Empty for no geometry.
    /// </summary>
    public static List<GeometryPartNode> ListOf(Geometry<Point>? geometry)
    {
        var result = new List<GeometryPartNode>();

        if (geometry is null)
            return result;

        switch (geometry.Type)
        {
            case GeometryType.MultiPolygon:

                for (int p = 0; p < (geometry.Geometries?.Count ?? 0); p++)
                {
                    var polygon = geometry.Geometries![p];

                    result.Add(new GeometryPartNode(GeometryPartKind.Polygon, p, null, p + 1, isNested: false)
                    {
                        PointCount = polygon.TotalNumberOfPoints,
                        IsValid = polygon.IsValid()
                    });

                    AddRings(result, polygon, p, isNested: true);
                }

                break;

            case GeometryType.Polygon:

                AddRings(result, geometry, null, isNested: false);

                break;

            default:

                if (geometry.Points is not null)
                {
                    result.Add(new GeometryPartNode(GeometryPartKind.Part, null, 0, 1, isNested: false)
                    {
                        PointCount = geometry.Points.Count,
                        IsValid = geometry.IsValid()
                    });

                    break;
                }

                for (int i = 0; i < (geometry.Geometries?.Count ?? 0); i++)
                {
                    var part = geometry.Geometries![i];

                    result.Add(new GeometryPartNode(GeometryPartKind.Part, null, i, i + 1, isNested: false)
                    {
                        PointCount = part.TotalNumberOfPoints,
                        IsValid = part.IsValid()
                    });
                }

                break;
        }

        return result;
    }

    private static void AddRings(List<GeometryPartNode> result, Geometry<Point> polygon, int? polygonIndex, bool isNested)
    {
        for (int r = 0; r < (polygon.Geometries?.Count ?? 0); r++)
        {
            var count = polygon.Geometries![r].Points?.Count ?? 0;

            // rings do not repeat their first point: three points close a ring
            result.Add(new GeometryPartNode(r == 0 ? GeometryPartKind.OuterRing : GeometryPartKind.Hole, polygonIndex, r, r, isNested)
            {
                PointCount = count,
                IsValid = count >= 3
            });
        }
    }
}

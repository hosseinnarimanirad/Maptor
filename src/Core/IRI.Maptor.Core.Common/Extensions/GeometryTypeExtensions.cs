using IRI.Maptor.Core.Common.Attributes;
using IRI.Maptor.Core.Common.Enums;
using System;
using System.Collections.Generic;
using System.Text;

namespace IRI.Maptor.Extensions;

public static class GeometryTypeExtensions
{
    public static GeometryCategory GetCategory(this GeometryType type)
    {
        return type.GetAttribute<GeometryAttribute>()?.Category ?? GeometryCategory.None;
    }

    public static bool IsMultiPartGeometry(this GeometryType type)
    {
        return type.GetAttribute<GeometryAttribute>()?.IsMultiPart ?? false;
    }

    public static bool IsRingBase(this GeometryType type)
    {
        return type.GetAttribute<GeometryAttribute>()?.IsRingBase ?? false;
    }

    /// <summary>
    /// True for the types that can hold circular arcs. Their points are laid out as the standard writes them
    /// (an arc string is start, middle, end, middle, end, ...; a ring repeats its first point as its last), not as
    /// the points of a line string or of a polygon ring.
    /// </summary>
    public static bool IsCurve(this GeometryType type)
    {
        return type == GeometryType.CircularString ||
               type == GeometryType.CompoundCurve ||
               type == GeometryType.CurvePolygon ||
               type == GeometryType.MultiCurve ||
               type == GeometryType.MultiSurface;
    }
}

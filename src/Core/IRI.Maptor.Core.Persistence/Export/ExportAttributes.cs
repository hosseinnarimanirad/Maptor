using System;
using System.Collections.Generic;
using System.Linq;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Core.Persistence.Export;

/// <summary>
/// Copies of features whose attributes are plain values only, for the formats that write attributes as data:
/// text, true/false, numbers, dates and empty. Anything else (a KML feature's style and region objects, for
/// one) is left out, and a number that is not finite (NaN, infinity) becomes empty. The features given are not
/// changed: they belong to the layer, and KML export and drawing still need what is left out here.
/// </summary>
public static class ExportAttributes
{
    public static FeatureSet<Point> WithPlainValues(FeatureSet<Point> featureSet)
    {
        var features = featureSet.Features.Select(WithPlainValues).ToList();

        var result = FeatureSet<Point>.Create(featureSet.Title, features);

        result.Srid = featureSet.Srid;

        return result;
    }

    public static Feature<Point> WithPlainValues(Feature<Point> feature)
    {
        var attributes = new Dictionary<string, object>();

        foreach (var attribute in feature.Attributes ?? new Dictionary<string, object>())
        {
            if (TryGetPlainValue(attribute.Value, out var value))
                attributes[attribute.Key] = value!;
        }

        // the geometry is shared, not copied: the exporter projects into new geometries
        return new Feature<Point>(feature.TheGeometry, attributes) { Id = feature.Id, LabelAttribute = feature.LabelAttribute, Key = feature.Key };
    }

    /// <summary>False for a value that is left out; a non-finite number gives true and null.</summary>
    public static bool TryGetPlainValue(object? value, out object? plain)
    {
        switch (value)
        {
            case null:
            case string:
            case bool:
            case char:
            case byte or sbyte or short or ushort or int or uint or long or ulong:
            case decimal:
            case DateTime:
            case DateTimeOffset:
                plain = value;
                return true;

            case double d:
                plain = double.IsFinite(d) ? d : null;
                return true;

            case float f:
                plain = float.IsFinite(f) ? f : null;
                return true;

            default:
                plain = null;
                return false;
        }
    }
}

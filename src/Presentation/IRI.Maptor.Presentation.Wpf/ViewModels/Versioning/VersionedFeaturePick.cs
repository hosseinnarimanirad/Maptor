using System;
using System.Linq;
using System.Threading.Tasks;

using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;
using IRI.Maptor.Core.Versioning;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Models;

namespace IRI.Maptor.Presentation.Wpf.ViewModels.Versioning;

/// <summary>
/// Lets the user click a feature of a versioned layer on the map (the map's point pick, then identify at that point)
/// and gives back its layer key and id, for the feature-history page. Only visible layers whose source is a
/// versioned edit target count; a feature drawn and not saved yet (id 0 or less) has no history.
/// </summary>
public static class VersionedFeaturePick
{
    /// <summary>The picked feature; null when the user cancelled or clicked where no versioned feature is.</summary>
    public static async Task<(Guid LayerKey, long FeatureId)?> PickAsync(MapViewModelBase map)
    {
        var picked = await map.GetPoint();

        if (picked is null || !picked.HasNotNullResult())
            return null;

        var options = new IdentifyOptions
        {
            IncludeInvisibleLayers = false,
            IncludeNotInScaleRangeLayers = false,
            SelectionTolerance = map.MapSettings.Identify_SelectionTolerance,
        };

        // the point pick answers in WGS84, identify works in Web Mercator (as the identify tool does)
        var hits = await map.IdentifyFeaturesAsync(MapProjects.GeodeticWgs84ToWebMercator(picked.Result), options);

        foreach (var hit in hits ?? Enumerable.Empty<IRI.Maptor.Core.Spatial.Primitives.FeatureSet<IRI.Maptor.Core.Common.Primitives.Point>>())
        {
            if (map.FindLayer(hit.LayerId) is not VectorLayer { DataSource: IVersionedEditTarget target })
                continue;

            if (hit.Features.FirstOrDefault(f => f.Id > 0) is { } feature)
                return (target.LayerKey, feature.Id);
        }

        return null;
    }
}

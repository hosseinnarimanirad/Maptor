using IRI.Maptor.Core.Spatial.Helpers;
using IRI.Maptor.Core.Spatial.Helpers.MapGrids;

namespace IRI.Maptor.Presentation.Wpf.Layers;

/// <summary>
/// The MGRS grid as a map layer: <strong>one</strong> layer, always visible, which gets finer as the
/// map zooms in.
/// </summary>
/// <remarks>
/// <para>
/// An MGRS grid is one of the map grids now — <see cref="MapGridKind.Mgrs"/> — so it is built by
/// <see cref="MapGridLayers"/> like the others and shares their weights, their collar and their
/// lettering. This class only remains as the short way to ask for it.
/// </para>
/// <para>
/// It is drawn as <em>lines</em>. It used to be drawn as the square polygons themselves, which put
/// every shared edge on the map twice, once for each square, and so twice as dark as an edge at the
/// border of the view. <see cref="MgrsGridHelper"/> still builds the squares as polygons for a
/// caller that needs to know which square a position is in.
/// </para>
/// </remarks>
public static class MgrsGridLayers
{
    /// <summary>What pins the grid to grid zone cells: any interval coarser than a 100 km square.</summary>
    private const double GridZoneInterval = 1_000_000.0;

    /// <summary>
    /// The grid: the grid zone cells, their 100 km squares and finer lines, their names, and the
    /// digits on their lines. Follows the zoom unless <paramref name="level"/> pins it.
    /// </summary>
    public static VectorLayer Create(string? title = null, MgrsGridLevel? level = null)
    {
        var definition = MapGridDefinition.Mgrs(title ?? Localize("layer_mgrsGrid_title"));

        if (level.HasValue)
        {
            definition.MajorInterval = level.Value == MgrsGridLevel.GridZone
                ? GridZoneInterval
                : MgrsGridHelper.GetCellSize(level.Value);
        }

        return MapGridLayers.Create(definition);
    }

    private static string Localize(string key)
        => IRI.Maptor.Presentation.Core.Localization.LocalizationManager.Instance[key];
}

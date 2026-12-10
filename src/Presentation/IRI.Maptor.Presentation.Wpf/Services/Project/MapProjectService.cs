using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;

using IRI.Maptor.Extensions;
using IRI.Maptor.Core.Ogc.SLD;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Helpers;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Persistence.Abstractions;
using IRI.Maptor.Core.Persistence.DataSources;
using IRI.Maptor.Core.Persistence.Model;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Core.Layers;
using IRI.Maptor.Presentation.Core.Models.Project;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.ViewModels;

namespace IRI.Maptor.Presentation.Wpf.Services.Project;

/// <summary>
/// Builds a <see cref="MapProject"/> from the current map state (save) and applies a loaded
/// project back onto the map (open): replays file imports through the no-dialog Add* methods,
/// restores per-layer state/symbology, drawing items, base map and extent.
/// Dialogs and app hooks are the responsibility of <see cref="MapViewModelBase"/>.
/// </summary>
public class MapProjectService
{
    private readonly MapViewModelBase _map;

    public MapProjectService(MapViewModelBase map)
    {
        _map = map ?? throw new ArgumentNullException(nameof(map));
    }

    #region Save

    private readonly List<string> _notSaved = [];

    /// <summary>
    /// The names of what the last <see cref="BuildProject"/> could not put in the project (a drawing, or the
    /// style of a layer): the rest is saved, and the user is told about these.
    /// </summary>
    public IReadOnlyList<string> NotSaved => _notSaved;

    public MapProject BuildProject(string projectFilePath)
    {
        _notSaved.Clear();

        var projectDir = Path.GetDirectoryName(projectFilePath) ?? string.Empty;

        var project = new MapProject
        {
            Name = Path.GetFileNameWithoutExtension(projectFilePath),
            SavedOnUtc = DateTime.UtcNow,
            Extent = ToProjectExtent(_map.CurrentExtent),
            BaseMapFullName = _map.SelectedMapProvider?.FullName,
            BaseMapCatalogId = _map.GetCatalogIdOfBaseMap(_map.SelectedMapProvider),
            BaseMapOpacity = _map.BaseMapSettings.BaseMapOpacity,
            SnapExcludedLayerNames = _map.SketchBar.Snapping.UncheckedLayerNames.ToList(),
            SnapExcludesDrawings = !_map.SketchBar.Snapping.IsDrawingsChecked,
        };

        CollectImportedLayers(project, projectDir);

        CollectDrawingItems(project);

        return project;
    }

    private void CollectImportedLayers(MapProject project, string projectDir)
    {
        // one entry per import of a file. GeoPackage produces two top-level groups (vector + tiles) from one
        // file: they share an entry. The same file added twice is two imports, so it has two entries.
        var fileEntries = new Dictionary<string, List<ImportedLayerEntry>>(StringComparer.OrdinalIgnoreCase);

        foreach (var layer in _map.Layers.ToList())
        {
            if (layer is DrawingItemLayer || !layer.CanUserDelete)
                continue;

            var candidates = _map.GetAllLayers([layer]);

            var groups = FlattenIncludingGroups(layer).Where(l => l.IsGroupLayer).ToList();

            var dataSource = candidates.Select(l => l.DataSource).FirstOrDefault(ds => ds is not null && HasImportSource(ds));

            if (dataSource is null)
                continue;

            ImportedLayerEntry entry;

            if (dataSource.Location is FileLocation fileLocation)
            {
                var key = $"{dataSource.DataSourceKind}|{fileLocation.Path}";

                if (!fileEntries.TryGetValue(key, out var entriesOfFile))
                    fileEntries[key] = entriesOfFile = [];

                // an entry that already has one of these layers is an earlier import of the same file
                var sameImport = entriesOfFile.FirstOrDefault(e => !candidates.Any(c => HasStateOf(e, c)));

                if (sameImport is null)
                {
                    sameImport = new ImportedLayerEntry
                    {
                        Kind = dataSource.DataSourceKind,
                        Location = fileLocation,
                        RelativePath = TryGetRelativePath(projectDir, fileLocation.Path),
                        Options = BuildOptions(dataSource),
                        Feed = _map.GetCatalogFeedOf(dataSource),
                    };

                    entriesOfFile.Add(sameImport);

                    project.ImportedLayers.Add(sameImport);
                }

                entry = sameImport;
            }
            else
            {
                // pasted raw data (CSV/TSV/GeoJSON/TopoJSON): the content itself is embedded
                entry = new ImportedLayerEntry
                {
                    Kind = dataSource.DataSourceKind,
                    Options = BuildOptions(dataSource),
                };

                project.ImportedLayers.Add(entry);
            }

            foreach (var candidate in candidates)
            {
                entry.LayerStates.Add(new LayerStateEntry
                {
                    LayerName = candidate.LayerName,
                    TableName = GetTableName(candidate),
                    TocOrder = candidate.TocOrder,
                    IsVisible = candidate.IsVisible,
                    Opacity = candidate.Opacity,
                    SldXml = GetSldXml(candidate),
                    ActiveStyleName = (candidate as SymbolizableLayer)?.ActiveStyleName,
                });
            }

            // the picker's one CRS for the feature classes without one: any of the group's layers may carry it,
            // not only the first (whose options were built above)
            if (entry.Kind == DataSourceKind.FileGdb && entry.Options is null)
                entry.Options = BuildFileGdbOptions(candidates);

            // group layers carry the order of the import as a whole (and, for a DXF/KML
            // parent, its own visibility); GetAllLayers above deliberately drops them
            foreach (var group in groups)
            {
                entry.GroupStates.Add(new LayerStateEntry
                {
                    LayerName = group.LayerName,
                    TocOrder = group.TocOrder,
                    IsVisible = group.IsVisible,
                    Opacity = group.Opacity,
                });
            }
        }
    }

    /// <summary>
    /// Flattens a layer subtree including the group layers themselves, unlike
    /// <see cref="MapViewModelBase.GetAllLayers"/> which returns leaves only.
    /// </summary>
    private static IEnumerable<ILayer> FlattenIncludingGroups(ILayer layer)
    {
        yield return layer;

        if (layer.SubLayers is null)
            yield break;

        foreach (var child in layer.SubLayers)
        {
            foreach (var descendant in FlattenIncludingGroups(child))
            {
                yield return descendant;
            }
        }
    }

    private static bool HasImportSource(IDataSource dataSource)
    {
        if (dataSource.Location is FileLocation)
            return true;

        return dataSource switch
        {
            TextDataSource text => !string.IsNullOrWhiteSpace(text.RawText),
            GeoJsonDataSource geoJson => !string.IsNullOrWhiteSpace(geoJson.RawJson),
            TopoJsonDataSource topoJson => !string.IsNullOrWhiteSpace(topoJson.RawJson),
            EsriJsonDataSource esriJson => !string.IsNullOrWhiteSpace(esriJson.RawJson),
            KmlDataSource kml => !string.IsNullOrWhiteSpace(kml.RawKml),
            _ => false,
        };
    }

    private static ImportOptions? BuildOptions(IDataSource dataSource) => dataSource switch
    {
        TextDataSource text => new ImportOptions
        {
            SourceSrid = text.OriginalSrid,
            IsLongitudeFirst = text.IsLongitudeFirst,
            UseFirstLineAsHeader = text.UseFirstLineAsHeader,
            GeometryType = text.TargetGeometryType,
            RawText = text.RawText,
        },
        GeoJsonDataSource geoJson => new ImportOptions
        {
            SourceSrid = geoJson.OriginalSrid,
            IsLongitudeFirst = geoJson.IsLongitudeFirst,
            RawText = geoJson.RawJson,
        },
        TopoJsonDataSource topoJson => new ImportOptions
        {
            SourceSrid = topoJson.OriginalSrid,
            RawText = topoJson.RawJson,
        },
        // only when the user chose the CRS (no readable .prj): a shapefile with a .prj needs no options
        ShapefileDataSource { AssumedSrid: int assumedSrid } => new ImportOptions { SourceSrid = assumedSrid },
        // a fallback on replay: the file's own spatial reference wins when it names one
        EsriJsonDataSource esriJson => new ImportOptions { SourceSrid = esriJson.OriginalSrid, RawText = esriJson.RawJson },
        // pasted KML only: a KML file needs no options (always WGS84)
        KmlDataSource { RawKml: not null } kml => new ImportOptions { RawText = kml.RawKml },
        _ when dataSource.DataSourceKind is DataSourceKind.Dxf or DataSourceKind.Dwg =>new ImportOptions { SourceSrid = dataSource.OriginalSrid },
        _ when dataSource.DataSourceKind is DataSourceKind.Worldfile or DataSourceKind.GeoTiff or DataSourceKind.Grd => new ImportOptions { SourceSrid = dataSource.Srid },
        // a fallback on replay: the file's own srsName wins when it names one
        GmlDataSource gml => new ImportOptions { SourceSrid = gml.OriginalSrid },
        _ => null,
    };

    /// <summary>The SRID the user chose for the group's feature classes without a coordinate system; null when none needed one.</summary>
    private static ImportOptions? BuildFileGdbOptions(IEnumerable<ILayer> layers)
    {
        var assumedSrid = layers.Select(l => l.DataSource).OfType<FileGdbDataSource>().Select(d => d.AssumedSrid).FirstOrDefault(s => s is not null);

        return assumedSrid is null ? null : new ImportOptions { SourceSrid = assumedSrid };
    }

    private static string? GetTableName(ILayer layer) => (layer.DataSource?.Location as FileLocation)?.TableName;

    private static bool HasStateOf(ImportedLayerEntry entry, ILayer layer)
    {
        var tableName = GetTableName(layer);

        return entry.LayerStates.Any(s => string.Equals(s.LayerName, layer.LayerName, StringComparison.Ordinal) &&
                                          string.Equals(s.TableName, tableName, StringComparison.OrdinalIgnoreCase));
    }

    private string? GetSldXml(ILayer layer)
    {
        if (layer is not SymbolizableLayer symbolizable)
            return null;

        try
        {
            var sld = symbolizable.SourceSld ?? symbolizable.GetSld();

            return sld is null ? null : XmlHelper.Parse(sld);
        }
        catch
        {
            // the layer is still saved, and comes back with the style its file gives it
            _notSaved.Add(layer.LayerName);

            return null;
        }
    }

    private void CollectDrawingItems(MapProject project)
    {
        foreach (var item in _map.DrawingItems.ToList())
        {
            try
            {
                // geometry and text drawings alike (DrawingItemLayer.Deserialize tells them apart);
                // empty for a drawing with nothing to save, e.g. an empty text label
                var serialized = item.Serialize();

                if (string.IsNullOrEmpty(serialized))
                    continue;

                project.DrawingItems.Add(new DrawingItemEntry
                {
                    Name = item.LayerName,
                    SerializedFeature = serialized,
                    IsVisible = item.IsVisible,
                    Opacity = item.Opacity,
                });
            }
            catch
            {
                // an item that cannot serialize should not fail the whole save
                _notSaved.Add(item.LayerName);
            }
        }
    }

    private static string? TryGetRelativePath(string projectDir, string path)
    {
        if (string.IsNullOrWhiteSpace(projectDir) || string.IsNullOrWhiteSpace(path))
            return null;

        try
        {
            var relative = Path.GetRelativePath(projectDir, path);

            // different root: GetRelativePath returns the absolute path unchanged
            return Path.IsPathRooted(relative) ? null : relative;
        }
        catch
        {
            return null;
        }
    }

    private static MapProjectExtent? ToProjectExtent(BoundingBox extent)
    {
        if (extent.IsNaN())
            return null;

        return new MapProjectExtent
        {
            XMin = extent.XMin,
            YMin = extent.YMin,
            XMax = extent.XMax,
            YMax = extent.YMax,
        };
    }

    #endregion

    #region Load

    public async Task<MapProjectLoadResult> ApplyAsync(MapProject project, string projectFilePath)
    {
        var result = new MapProjectLoadResult();

        var projectDir = Path.GetDirectoryName(projectFilePath) ?? string.Empty;

        ClearProjectContent();

        var replayed = new List<ReplayedImport>();

        foreach (var entry in project.ImportedLayers)
        {
            try
            {
                // group layers must be part of the diff: they carry the TOC order of the
                // import and are what a DXF/KML sub-layer hangs off
                var before = CurrentLayerTree().Select(l => l.LayerId).ToHashSet();

                if (!await ReplayImportAsync(entry, projectDir, result))
                    continue;

                var created = CurrentLayerTree().Where(l => !before.Contains(l.LayerId)).ToList();

                var import = ReplayedImport.Match(entry, created);

                replayed.Add(import);

                ApplyLayerStates(import, result);
            }
            catch (Exception ex)
            {
                result.SkippedLayers.Add($"{Describe(entry)} ({ex.Message})");
            }
        }

        // The map's old content is gone by now, so nothing below may stop the rest: a step that fails is
        // reported, and the others still run. Otherwise the user is left with half a project.

        // ordering runs once all imports exist, so root layers of different imports
        // can be placed relative to each other
        try
        {
            await ApplyLayerOrders(replayed);
        }
        catch (Exception ex)
        {
            result.NotRestored.Add(ex.Message);
        }

        RestoreDrawingItems(project, result);

        TryRestore(result, () => RestoreBaseMap(project));

        TryRestore(result, () => RestoreSnapping(project));

        TryRestore(result, () => RestoreExtent(project));

        result.Succeeded = true;

        return result;
    }

    private static void TryRestore(MapProjectLoadResult result, Action restore)
    {
        try
        {
            restore();
        }
        catch (Exception ex)
        {
            result.NotRestored.Add(ex.Message);
        }
    }

    private void RestoreSnapping(MapProject project)
    {
        // by name, so it also reaches server layers the host application loads after the project
        _map.SketchBar.Snapping.RestoreUncheckedLayerNames(project.SnapExcludedLayerNames);
        _map.SketchBar.Snapping.IsDrawingsChecked = !project.SnapExcludesDrawings;
    }

    private void RestoreExtent(MapProject project)
    {
        if (project.Extent is { } extent)
            _map.ZoomToExtent(new BoundingBox(extent.XMin, extent.YMin, extent.XMax, extent.YMax), isExactExtent: true, isNewExtent: true);
        else
            _map.Refresh(false);
    }

    private void ClearProjectContent()
    {
        _map.RemoveAllDrawingItems();

        _map.Clear(l => l.CanUserDelete && l is not DrawingItemLayer && l.DataSource is not null && HasImportSource(l.DataSource),
                   remove: true,
                   forceRemove: true);
    }

    private async Task<bool> ReplayImportAsync(ImportedLayerEntry entry, string projectDir, MapProjectLoadResult result)
    {
        // a feed of the data catalog comes back as a feed, also when its last copy is not on this computer. When
        // the catalog no longer has it (or it cannot be fetched), it is replayed below as the file it last held.
        if (entry.Feed is { } feed &&
            await _map.AddDataFeedFromCatalog(feed.EntryId, feed.DownloadId, entry.LayerStates.FirstOrDefault()?.LayerName))
        {
            return true;
        }

        string? path = null;

        var hasRawText = !string.IsNullOrWhiteSpace(entry.Options?.RawText);

        if (entry.Location is FileLocation fileLocation)
        {
            // a file geodatabase is a folder; every other import is a file
            path = ResolvePath(fileLocation.Path, entry.RelativePath, projectDir, isFolder: entry.Kind == DataSourceKind.FileGdb);

            if (path is null)
            {
                result.SkippedLayers.Add(Describe(entry));

                return false;
            }
        }
        else if (!hasRawText)
        {
            result.SkippedLayers.Add(Describe(entry));

            return false;
        }

        var options = entry.Options;

        // typed as object so the (string, object) overloads are unambiguous
        object owner = null!;

        switch (entry.Kind)
        {
            case DataSourceKind.Shapefile:
                await _map.AddShapefile(path!, owner, options?.SourceSrid);
                break;

            case DataSourceKind.Kml when path is null:
                await _map.AddKmlText(options!.RawText!);
                break;

            case DataSourceKind.Kml:
                await _map.AddKmlfile(path!, owner);
                break;

            case DataSourceKind.Kmz:
                await _map.AddKmzfile(path!, owner);
                break;

            case DataSourceKind.Gpx:
                await _map.AddGpxfile(path!, owner);
                break;

            case DataSourceKind.Dxf:
            case DataSourceKind.Dwg:
                await _map.AddDxffile(path!, owner, options?.SourceSrid ?? SridHelper.GeodeticWGS84);
                break;

            case DataSourceKind.EsriJson when path is null:
                await _map.AddEsriJsonText(options!.RawText!, options.SourceSrid);
                break;

            case DataSourceKind.EsriJson:
                await _map.AddEsriJson(path!, owner, options?.SourceSrid);
                break;

            case DataSourceKind.Worldfile:
            case DataSourceKind.GeoTiff:
                await _map.AddWorldfile(path!, options?.SourceSrid ?? SridHelper.WebMercator, owner);
                break;

            case DataSourceKind.ZippedImagePyramid:
                await _map.AddZippedImagePyramid(path!);
                break;

            case DataSourceKind.MBTiles:
                await _map.AddMBTiles(path!);
                break;

            case DataSourceKind.PMTiles:
                await _map.AddPmTiles(path!);
                break;

            case DataSourceKind.GeoPackage:
                await _map.AddGeoPackage(path!);
                break;

            case DataSourceKind.FileGdb:
                return await ReplayFileGeodatabaseAsync(entry, path!, result);

            case DataSourceKind.Csv:
            case DataSourceKind.Tsv:
                await _map.AddDelimitedTextFile(
                    path,
                    options?.RawText,
                    entry.Kind == DataSourceKind.Csv,
                    options?.SourceSrid ?? SridHelper.GeodeticWGS84,
                    options?.IsLongitudeFirst ?? true,
                    options?.UseFirstLineAsHeader ?? false,
                    options?.GeometryType ?? GeometryType.Point);
                break;

            case DataSourceKind.GeoJson:
                await _map.AddGeoJson(path, options?.RawText, options?.IsLongitudeFirst ?? true, options?.SourceSrid ?? SridHelper.GeodeticWGS84);
                break;

            case DataSourceKind.TopoJson:
                await _map.AddTopoJson(path, options?.RawText, options?.SourceSrid ?? SridHelper.GeodeticWGS84);
                break;

            case DataSourceKind.GML:
                await _map.AddGmlFile(path!, options?.SourceSrid ?? 0);
                break;

            case DataSourceKind.GeoParquet:
                await _map.AddGeoParquet(path!);
                break;

            case DataSourceKind.Grd:
                await _map.AddElevationGrid(path!, options?.SourceSrid ?? SridHelper.GeodeticWGS84);
                break;

            default:
                result.SkippedLayers.Add(Describe(entry));

                return false;
        }

        return true;
    }

    private static string? ResolvePath(string savedPath, string? relativePath, string projectDir, bool isFolder)
    {
        // relative to the project file first, so a project moved together
        // with its data folder keeps working
        if (!string.IsNullOrWhiteSpace(relativePath) && !string.IsNullOrWhiteSpace(projectDir))
        {
            var candidate = Path.GetFullPath(Path.Combine(projectDir, relativePath));

            if (Exists(candidate, isFolder))
                return candidate;
        }

        if (!string.IsNullOrWhiteSpace(savedPath) && Exists(savedPath, isFolder))
            return savedPath;

        return null;
    }

    /// <summary>
    /// The feature classes the project had, by table name, with the CRS chosen for those without one. A feature class
    /// that is gone or fails is listed in <paramref name="result"/>; the others are still added.
    /// </summary>
    private async Task<bool> ReplayFileGeodatabaseAsync(ImportedLayerEntry entry, string folder, MapProjectLoadResult result)
    {
        var datasetNames = entry.LayerStates.Select(s => s.TableName)
                                            .Where(n => !string.IsNullOrWhiteSpace(n))
                                            .Select(n => n!)
                                            .Distinct(StringComparer.OrdinalIgnoreCase)
                                            .ToList();

        if (datasetNames.Count == 0)
        {
            result.SkippedLayers.Add(Describe(entry));

            return false;
        }

        var skipped = await _map.AddFileGeodatabaseDatasets(folder, datasetNames, entry.Options?.SourceSrid);

        foreach (var (name, reason) in skipped)
            result.SkippedLayers.Add($"{Describe(entry)} ({name}: {reason})");

        return skipped.Count < datasetNames.Count;
    }

    private static bool Exists(string path, bool isFolder) => isFolder ? Directory.Exists(path) : File.Exists(path);

    private IEnumerable<ILayer> CurrentLayerTree() => _map.Layers.SelectMany(FlattenIncludingGroups);

    private static void ApplyLayerStates(ReplayedImport import, MapProjectLoadResult result)
    {
        // groups first: setting IsVisible on a group cascades to every child
        // (BaseLayer.SetIsVisible), so doing it afterwards would overwrite the
        // per-sub-layer visibility restored below
        foreach (var (state, group) in import.Groups)
        {
            group.IsVisible = state.IsVisible;
            group.Opacity = state.Opacity;
        }

        foreach (var (state, layer) in import.Layers)
        {
            layer.IsVisible = state.IsVisible;
            layer.Opacity = state.Opacity;

            if (string.IsNullOrWhiteSpace(state.SldXml) || layer is not SymbolizableLayer symbolizable)
                continue;

            // the layer is there either way, drawn with the style its file gives it
            if (!TryApplySavedStyle(symbolizable, state))
                result.NotRestored.Add(layer.LayerName);
        }
    }

    private static bool TryApplySavedStyle(SymbolizableLayer layer, LayerStateEntry state)
    {
        try
        {
            var sld = SldHelper.Parse(state.SldXml);

            if (sld is null)
                return false;

            layer.ApplySavedSld(sld, state.ActiveStyleName);

            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// Restores the saved <see cref="ILayer.TocOrder"/> of every replayed layer, then has the
    /// map re-derive ZIndex from it and refresh the legend. Without this each import simply
    /// lands on top (LayerManager.ArrangeTocOrder assigns max + 1), losing both the order of
    /// the imports and the order of sub-layers inside a group.
    /// </summary>
    private async Task ApplyLayerOrders(List<ReplayedImport> replayed)
    {
        var saved = replayed.SelectMany(r => r.Groups.Concat(r.Layers)).ToList();

        // project files written before ordering was persisted have TocOrder 0 throughout;
        // applying that would collapse every layer onto the same position
        if (saved.All(s => s.State.TocOrder == 0))
            return;

        foreach (var (state, layer) in saved)
            layer.TocOrder = state.TocOrder;

        // TocOrder is authoritative; ZIndex (render order) is derived from it
        _map.RequestRearrangeLayerOrders?.Invoke();

        if (_map.LegendViewModel.RequestRefreshView is not null)
            await _map.LegendViewModel.RequestRefreshView.Invoke();

        // keeps the chevron up/down buttons correctly enabled after the reshuffle
        _map.UpdateLayerCanMoveUpDown(_map.Layers, _map.LegendViewModel.TocGroup);
    }

    private void RestoreDrawingItems(MapProject project, MapProjectLoadResult result)
    {
        // AddDrawingItem inserts at index 0, so replay in reverse to keep the saved order
        for (int i = project.DrawingItems.Count - 1; i >= 0; i--)
        {
            var entry = project.DrawingItems[i];

            try
            {
                var layer = DrawingItemLayer.Deserialize(entry.Name, entry.SerializedFeature);

                if (layer is null)
                {
                    result.NotRestored.Add(entry.Name);

                    continue;
                }

                layer.IsVisible = entry.IsVisible;
                layer.Opacity = entry.Opacity;

                _map.AddDrawingItem(layer);
            }
            catch (Exception)
            {
                result.NotRestored.Add(entry.Name);
            }
        }
    }

    private void RestoreBaseMap(MapProject project)
    {
        if (!string.IsNullOrWhiteSpace(project.BaseMapFullName))
        {
            // a base map this application does not have leaves the current one
            var provider = _map.MapProviders?.FirstOrDefault(p => p.Is(project.BaseMapFullName));

            if (provider is not null)
                _map.SetTileBaseMap(provider);

            // not among the offered base maps: one that was added from the data catalog
            else
                _map.SelectCatalogBaseMap(project.BaseMapCatalogId);
        }
        else if (_map.SelectedMapProvider is not null)
        {
            // saved with no base map: the one that is showing goes
            _map.SelectedMapProvider = null;
        }

        _map.BaseMapSettings.BaseMapOpacity = project.BaseMapOpacity;
    }

    private static string Describe(ImportedLayerEntry entry)
    {
        var name = entry.Location is FileLocation fileLocation
            ? Path.GetFileName(fileLocation.Path)
            : entry.LayerStates.FirstOrDefault()?.LayerName;

        return string.IsNullOrWhiteSpace(name) ? entry.Kind.ToString() : $"{entry.Kind}: {name}";
    }

    #endregion
}

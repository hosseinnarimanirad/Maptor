using System.Collections.Generic;
using MaptorIconKind = IRI.Maptor.Presentation.Wpf.Controls.MaptorIconKind;
using IRI.Maptor.Samples.Wpf.Gallery.Samples.AttributeTable;
using IRI.Maptor.Samples.Wpf.Gallery.Samples.BasicMap;
using IRI.Maptor.Samples.Wpf.Gallery.Samples.ConvertExport;
using IRI.Maptor.Samples.Wpf.Gallery.Samples.OpenFile;
using IRI.Maptor.Samples.Wpf.Gallery.Samples.Rasters;
using IRI.Maptor.Samples.Wpf.Gallery.Samples.PmTilesBaseMap;
using IRI.Maptor.Samples.Wpf.Gallery.Samples.DatePickers;
using IRI.Maptor.Samples.Wpf.Gallery.Samples.DayNight;
using IRI.Maptor.Samples.Wpf.Gallery.Samples.DelaunayVoronoi;
using IRI.Maptor.Samples.Wpf.Gallery.Samples.DrawingLegend;
using IRI.Maptor.Samples.Wpf.Gallery.Samples.EditGeometry;
using IRI.Maptor.Samples.Wpf.Gallery.Samples.GoTo;
using IRI.Maptor.Samples.Wpf.Gallery.Samples.Identify;
using IRI.Maptor.Samples.Wpf.Gallery.Samples.Labeling;
using IRI.Maptor.Samples.Wpf.Gallery.Samples.Localization;
using IRI.Maptor.Samples.Wpf.Gallery.Samples.MapGrids;
using IRI.Maptor.Samples.Wpf.Gallery.Samples.MapLegend;
using IRI.Maptor.Samples.Wpf.Gallery.Samples.MapMarkers;
using IRI.Maptor.Samples.Wpf.Gallery.Samples.Projections;
using IRI.Maptor.Samples.Wpf.Gallery.Samples.Measurement;
using IRI.Maptor.Samples.Wpf.Gallery.Samples.SatellitePosition;
using IRI.Maptor.Samples.Wpf.Gallery.Samples.Snapping;
using IRI.Maptor.Samples.Wpf.Gallery.Samples.SpatialAnalysis;
using IRI.Maptor.Samples.Wpf.Gallery.Samples.ThemeAndControls;
using IRI.Maptor.Samples.Wpf.Gallery.Samples.Topology;

namespace IRI.Maptor.Samples.Wpf.Gallery.Shell;

/// <summary>
/// The list of samples, in display order. To add a sample: create a folder under <c>Samples/</c>
/// with a UserControl and a README.md, then add one line here.
/// </summary>
public static class SampleCatalog
{
    public static IReadOnlyList<SampleInfo> All { get; } =
    [
        new("Getting started", "Basic map",
            "A MapViewer with a base-map picker, navigation commands, a scale bar and a coordinate panel — the minimum every map app has.",
            "BasicMap", () => new BasicMapSample(), MaptorIconKind.MapDisplay),

        new("Navigation", "Go to",
            "Move the map to a typed position with the Go To dialog, or host the same GoToView inline in your own layout.",
            "GoTo", () => new GoToSample(), MaptorIconKind.GoToCoordinates),

        new("Navigation", "Map grids",
            "Lat/long, UTM, MGRS and Web Mercator grids over the Alps, where two UTM zones meet. Switch them on together: they share the values along the edges of the map instead of writing over each other.",
            "MapGrids", () => new MapGridsSample(), MaptorIconKind.MapGrids),

        new("Navigation", "Projections",
            "Circles of one size on the ground over Europe, drawn as Web Mercator, UTM, LAEA Europe, polar stereographic, RD New or Swiss LV95 would draw them. Click to read a projection's coordinates and its scale and area distortion there.",
            "Projections", () => new ProjectionsSample(), MaptorIconKind.SpatialReference),

        new("Layers and legend", "Map legend",
            "MapLegendView as the table of contents: layer visibility, order, symbology and per-layer commands. Add an in-memory layer, a shapefile or a GeoJSON file.",
            "MapLegend", () => new MapLegendSample(), MaptorIconKind.Layers),

        new("Layers and legend", "Labeling",
            "Cities, rail routes and survey sectors labelled over satellite imagery: beside points, along lines, inside polygons. Turn off overlap avoidance, the best position, priorities or the halo to see what each does.",
            "Labeling", () => new LabelingSample(), MaptorIconKind.LayerLabels),

        new("Layers and legend", "Attribute table",
            "FeatureTabControl shows one tab per selected layer with its features; zoom to a row, edit attributes, remove the tab.",
            "AttributeTable", () => new AttributeTableSample(), MaptorIconKind.AttributeTable),

        new("Layers and legend", "Map markers",
            "SpecialPointLayer places WPF elements (location pins, labels, shapes, your own controls) at geographic positions.",
            "MapMarkers", () => new MapMarkersSample(), MaptorIconKind.ExtractPoints),

        new("Files", "Open a file",
            "The sample town written in every format the map can add (shapefile, GeoJSON, TopoJSON, Esri JSON, KML, KMZ, DXF, GeoParquet, GML, GPX, CSV, an elevation grid), added through the shared Add data command, with what each layer holds.",
            "OpenFile", () => new OpenFileSample(), MaptorIconKind.ImportData),

        new("Files", "Convert and export",
            "Write a layer to any export format, from shapefile to GeoParquet, SVG and EPS, see what the format could not carry, and add the file back beside the original.",
            "ConvertExport", () => new ConvertExportSample(), MaptorIconKind.Export),

        new("Files", "Rasters",
            "An elevation grid drawn as a shaded relief, and your own MBTiles tile sets and images with a world file.",
            "Rasters", () => new RastersSample(), MaptorIconKind.RasterSymbol),

        new("Files", "PMTiles base map",
            "A PMTiles archive as the base map, from a file or from a web server with range requests; replace the server's file and the map reads the new one.",
            "PmTilesBaseMap", () => new PmTilesBaseMapSample(), MaptorIconKind.MapDisplay),

        new("Tools", "Drawing and drawing legend",
            "Draw points, polylines, polygons and text on the map; MapDrawingLegendView lists, styles, reorders and removes them.",
            "DrawingLegend", () => new DrawingLegendSample(), MaptorIconKind.PolylineFeature),

        new("Tools", "Edit geometry",
            "Draw and edit with snapping, guide lines, typed lengths and angles, and length labels you can move, and the geometry details under the map; a made-up scene of roads and parcels is there to snap to.",
            "EditGeometry", () => new EditGeometrySample(), MaptorIconKind.EditGeometry),

        new("Tools", "Snapping",
            "Points jump onto line ends, vertices, intersections, midpoints and edges while you draw, measure or edit; a marker says which. A made-up neighbourhood has a clear spot for each.",
            "Snapping", () => new SnappingSample(), MaptorIconKind.Snapping),

        new("Tools", "Topology",
            "Rules say what right data looks like: valves on mains, pipes that meet, parcels without overlaps or gaps. Check a made-up network, see every issue on the map, and preview a fix before you apply it.",
            "Topology", () => new TopologySample(), MaptorIconKind.CheckTopology),

        new("Tools", "Measurement",
            "Measure lengths and areas interactively; SketchBarView offers finish/undo/cancel while a sketch is in progress.",
            "Measurement", () => new MeasurementSample(), MaptorIconKind.Measurement),

        new("Tools", "Identify",
            "Click a feature to inspect its attributes in the Identify results window.",
            "Identify", () => new IdentifySample(), MaptorIconKind.Information),

        new("Analysis", "Delaunay and Voronoi",
            "Scatter random points over Europe, then draw the Delaunay triangulation and the Voronoi diagram Maptor derives from them. Show either, or both.",
            "DelaunayVoronoi", () => new DelaunayVoronoiSample(), MaptorIconKind.PolygonFeature),

        new("Analysis", "Spatial analysis",
            "Simplify a coastline and a lake by four methods, wrap points in a convex hull, group points into clusters, and interpolate a surface by IDW, each on a made-up scene with one slider.",
            "SpatialAnalysis", () => new SpatialAnalysisSample(), MaptorIconKind.LayerStatistics),

        new("Astronomy", "Day and night",
            "Shade the night side of the Earth, with civil, nautical and astronomical twilight, for any date and time. Follow the clock, or play time forward and watch the terminator sweep west.",
            "DayNight", () => new DayNightSample(), MaptorIconKind.Night),

        new("Astronomy", "Satellite positions",
            "Read TLEs or OMM JSON, propagate them with SGP4 and see where each satellite is right now, updated every few seconds. Choose one for its position, height, speed and how old its elements are.",
            "SatellitePosition", () => new SatellitePositionSample(), MaptorIconKind.Satellite),

        new("UI", "Theme and controls",
            "Every Maptor style token on one page, over a live accent + light/dark switch. Flip Dark and watch the status palette, pills and banners move; the over-map chrome deliberately does not.",
            "ThemeAndControls", () => new ThemeAndControlsSample(), MaptorIconKind.Appearance),

        new("UI", "Date picker and calendar",
            "A date box and a calendar in the calendar of the UI language: Jalali in Persian, Gregorian in the others. Type a date or choose one; the value is a plain DateTime in every language.",
            "DatePickers", () => new DatePickerSample(), MaptorIconKind.History),

        new("UI", "Localization and right-to-left",
            "Switch the UI language at run time; Maptor controls and your own localized bindings follow, including right-to-left flow.",
            "Localization", () => new LocalizationSample(), MaptorIconKind.Language),
    ];
}

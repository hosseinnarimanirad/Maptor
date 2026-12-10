using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Persistence.DataSources;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Data;
using IRI.Maptor.Presentation.Core.Models;
using IRI.Maptor.Presentation.Core.TileServices;
using IRI.Maptor.Presentation.Wpf;
using IRI.Maptor.Presentation.Wpf.Cartography.Symbologies;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Samples.Wpf.Gallery.Shell;
using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Samples.Wpf.Gallery.Samples.Projections;

/// <summary>
/// What a projection does to sizes and shapes, on the normal (Web Mercator) map. Circles of one size on the ground
/// stand on a lattice over Europe: each is drawn twice, as this map draws it (the outline) and as the chosen projection
/// draws it at the map's scale at that place (the fill). A click measures the chosen projection there: its
/// coordinates, its scale north–south and east–west, and how much it enlarges areas. The projections are Maptor's own
/// (<see cref="SrsBases"/>), and the measures are taken from them by small steps, so nothing here is a formula of the
/// projection itself.
/// </summary>
public partial class ProjectionsSample : UserControl
{
    private const string CirclesLayerName = "Circles";

    private const string PlaceLayerName = "Measured place";

    /// <summary>The radius of every circle on the ground, in metres.</summary>
    private const double CircleRadius = 120_000;

    /// <summary>A press that moves further than this is a pan, not a click.</summary>
    private const double ClickTolerance = 4;

    // WGS 84, for the lengths on the ground the measures are taken against
    private const double SemiMajorAxis = 6_378_137;
    private const double EccentricitySquared = 0.006_694_379_990_14;

    /// <summary>Western and central Europe, from Portugal to Finland.</summary>
    private static readonly BoundingBox Europe = Box(-16, 35, 31, 68);

    /// <summary>Where the circles stand: every 10° of longitude, every 10° of latitude.</summary>
    private static readonly double[] Longitudes = { -5, 5, 15, 25 };
    private static readonly double[] Latitudes = { 40, 50, 60 };

    private readonly Dictionary<Button, Choice> _choices = new();

    private Choice? _chosen;

    private Point? _place;

    private GalleryMapViewModel? _presenter;

    private bool _initialized;

    private System.Windows.Point? _mouseDown;

    /// <summary>A projection on offer: its name, one line on what it keeps, and the projection to use at a place.</summary>
    private sealed record Choice(string Title, string Note, Func<Point, SrsBase> At);

    public ProjectionsSample()
    {
        InitializeComponent();

        _choices[webMercatorButton] = new("Web Mercator",
            "Conformal: small shapes stay right, but sizes grow towards the poles, twice as large at 60° N.",
            _ => SrsBases.WebMercator);

        _choices[utmButton] = new("UTM",
            "Transverse Mercator in 6° zones; each place is measured in its own zone. Conformal, and within 0.1% of true scale inside a zone.",
            place => UTM.CreateForZone(ZoneOf(place.X)));

        _choices[laeaButton] = new("LAEA Europe (EPSG:3035)",
            "Equal-area: every area is true. Shapes are squeezed more and more away from its centre at 52° N 10° E.",
            _ => SrsBases.LaeaEuropeEtrs89);

        _choices[polarButton] = new("Polar stereographic (EPSG:3413)",
            "Conformal, centred on the North Pole, true scale at 70° N; sizes grow towards the south.",
            _ => SrsBases.PolarStereographicNsidcNorth);

        _choices[rdButton] = new("RD New (EPSG:28992)",
            "Oblique stereographic of the Netherlands: conformal, near true scale around Amersfoort, larger further away.",
            _ => SrsBases.RdNew);

        _choices[swissButton] = new("Swiss LV95 (EPSG:2056)",
            "Oblique Mercator of Switzerland: conformal, true scale along a line through Bern.",
            _ => SrsBases.SwissLv95);
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_initialized)
            return; // Loaded fires again each time the gallery re-attaches this view

        _initialized = true;

        _presenter = new GalleryMapViewModel();

        _presenter.InitializeSettings(ProxySettings.Default, BaseMapSettings.Default, new MapSettings { InitialExtent = Europe }, GeneralSettings.Default);

        // Connects the MapViewer to the view model and wires the default dialogs to the owner window.
        await MapInitializationHelper.InitializeMapAsync(map, Window.GetWindow(this)!, _presenter);

        DataContext = _presenter;

        _presenter.SelectedMapProvider = TileMapProviderFactory.GoogleRoadMap;

        Choose(laeaButton);
    }

    private void OnProjection(object sender, RoutedEventArgs e) => Choose((Button)sender);

    /// <summary>Draws the circles of the projection behind this button, and measures it at the last place clicked.</summary>
    private void Choose(Button button)
    {
        if (_presenter is null)
            return;

        _chosen = _choices[button];

        foreach (var other in _choices.Keys)
            other.Tag = other == button;

        titleText.Text = _chosen.Title;
        noteText.Text = _chosen.Note;

        _presenter.ClearLayer(CirclesLayerName);
        _presenter.AddLayer(CirclesLayer(_chosen));

        if (_place is Point place)
            Measure(place);
    }

    #region The circles

    /// <summary>
    /// One layer of two kinds of shape: the true circles (outlines) and the projection's circles (filled), told apart
    /// by an attribute so that each kind gets its own symbolizer.
    /// </summary>
    private static VectorLayer CirclesLayer(Choice choice)
    {
        var features = new List<Feature<Point>>();

        foreach (var latitude in Latitudes)
        {
            foreach (var longitude in Longitudes)
            {
                var centre = new Point(longitude, latitude);

                var ring = GroundCircle(centre, CircleRadius);

                features.Add(Shape(ring.Select(MapProjects.GeodeticWgs84ToWebMercator).ToList(), isTrue: true));

                features.Add(Shape(AsProjectionDrawsIt(ring, centre, choice.At(centre)), isTrue: false));
            }
        }

        var projected = new VisualParameters(MadeUpScene.Brush("#552E5236"), MadeUpScene.Brush("#2E5236"), 1.5, 1);
        var truth = new VisualParameters(null, MadeUpScene.Brush("#B15B34"), 2, 1) { DashStyle = System.Windows.Media.DashStyles.Dash };

        var symbolizers = new List<ISymbolizer>
        {
            new SimpleSymbolizer(projected) { IsFilterPassed = f => !IsTrue(f) },
            new SimpleSymbolizer(truth) { IsFilterPassed = IsTrue },
        };

        return new VectorLayer(CirclesLayerName, new MemoryDataSource(features), symbolizers,
            LayerType.VectorLayer, RenderMode.Default, RasterizationMethod.DrawingVisual, ScaleInterval.All);

        static bool IsTrue(Feature<Point> feature) => feature.Attributes.TryGetValue("True", out var value) && value is true;

        static Feature<Point> Shape(List<Point> ring, bool isTrue)
            => new(Geometry<Point>.CreatePolygon(ring, SridHelper.WebMercator), new Dictionary<string, object> { ["True"] = isTrue });
    }

    /// <summary>
    /// The circle as the projection draws it, placed on this map: its offsets from the centre in the projection, made as
    /// large as this map makes ground lengths at the centre, around the centre's place on this map. A projection with no
    /// distortion there draws exactly the true circle.
    /// </summary>
    private static List<Point> AsProjectionDrawsIt(List<Point> ring, Point centre, SrsBase projection)
    {
        var middle = projection.FromWgs84Geodetic(centre);

        var onMap = MapProjects.GeodeticWgs84ToWebMercator(centre);

        // how much this map enlarges ground lengths at the centre: Web Mercator's own scale there
        var mapScale = Scales(SrsBases.WebMercator, centre).K;

        return ring.Select(p =>
        {
            var projected = projection.FromWgs84Geodetic(p);

            return new Point(onMap.X + (projected.X - middle.X) * mapScale, onMap.Y + (projected.Y - middle.Y) * mapScale);
        }).ToList();
    }

    /// <summary>The points at a distance from a centre on a sphere of the Earth's mean radius, every 5°; the ring is not closed.</summary>
    private static List<Point> GroundCircle(Point centre, double radius)
    {
        const double earthRadius = 6_371_008.8;

        var angle = radius / earthRadius;
        var latitude = centre.Y * Math.PI / 180;
        var longitude = centre.X * Math.PI / 180;

        var ring = new List<Point>();

        for (var bearing = 0; bearing < 360; bearing += 5)
        {
            var b = bearing * Math.PI / 180;

            var lat = Math.Asin(Math.Sin(latitude) * Math.Cos(angle) + Math.Cos(latitude) * Math.Sin(angle) * Math.Cos(b));
            var lon = longitude + Math.Atan2(Math.Sin(b) * Math.Sin(angle) * Math.Cos(latitude), Math.Cos(angle) - Math.Sin(latitude) * Math.Sin(lat));

            ring.Add(new Point(lon * 180 / Math.PI, lat * 180 / Math.PI));
        }

        return ring;
    }

    #endregion

    #region Measuring

    /// <summary>
    /// The projection's scales at a place, from two small steps: one north (H, along the meridian) and one east (K,
    /// along the parallel), each compared with its length on the WGS 84 ellipsoid. Area is how much a small area is
    /// enlarged; the angle is how far the meridian and the parallel are from crossing at right angles.
    /// </summary>
    private static (double H, double K, double Area, double Angle) Scales(SrsBase projection, Point place)
    {
        const double step = 1e-4; // degrees

        var phi = place.Y * Math.PI / 180;
        var w = Math.Sqrt(1 - EccentricitySquared * Math.Sin(phi) * Math.Sin(phi));

        var meridianRadius = SemiMajorAxis * (1 - EccentricitySquared) / (w * w * w);
        var parallelRadius = SemiMajorAxis / w * Math.Cos(phi);

        var north = Difference(projection, new Point(place.X, place.Y - step), new Point(place.X, place.Y + step));
        var east = Difference(projection, new Point(place.X - step, place.Y), new Point(place.X + step, place.Y));

        var groundNorth = meridianRadius * 2 * step * Math.PI / 180;
        var groundEast = parallelRadius * 2 * step * Math.PI / 180;

        var h = Math.Sqrt(north.X * north.X + north.Y * north.Y) / groundNorth;
        var k = Math.Sqrt(east.X * east.X + east.Y * east.Y) / groundEast;

        var area = Math.Abs(north.X * east.Y - north.Y * east.X) / (groundNorth * groundEast);

        var cosine = (north.X * east.X + north.Y * east.Y) / (Math.Sqrt(north.X * north.X + north.Y * north.Y) * Math.Sqrt(east.X * east.X + east.Y * east.Y));

        var angle = Math.Abs(90 - Math.Acos(Math.Clamp(cosine, -1, 1)) * 180 / Math.PI);

        return (h, k, area, angle);

        static Point Difference(SrsBase projection, Point from, Point to)
        {
            var a = projection.FromWgs84Geodetic(from);
            var b = projection.FromWgs84Geodetic(to);

            return new Point(b.X - a.X, b.Y - a.Y);
        }
    }

    private void Measure(Point place)
    {
        if (_chosen is null || _presenter is null)
            return;

        _place = place;

        var projection = _chosen.At(place);

        var xy = projection.FromWgs84Geodetic(place);
        var (h, k, area, angle) = Scales(projection, place);

        var culture = CultureInfo.InvariantCulture;

        placeText.Text = string.Format(culture, "At {0:0.00}° {1}, {2:0.00}° {3}", Math.Abs(place.Y), place.Y >= 0 ? "N" : "S", Math.Abs(place.X), place.X >= 0 ? "E" : "W")
            + (_chosen.Title == "UTM" ? string.Format(culture, ", zone {0}", ZoneOf(place.X)) : string.Empty);

        xyText.Text = string.Format(culture, "{0:N0}, {1:N0} m", xy.X, xy.Y);
        hText.Text = Factor(h);
        kText.Text = Factor(k);
        areaText.Text = Factor(area);
        shapeText.Text = angle < 0.01 ? "meridians cross parallels square" : string.Format(culture, "meridians cross parallels {0:0.0}° off square", angle);

        measures.Visibility = Visibility.Visible;

        _presenter.ClearLayer(PlaceLayerName);

        var marker = new VisualParameters(MadeUpScene.Brush("#B15B34"), MadeUpScene.Brush("#FFFFFF"), 2, 1)
        {
            PointSymbol = new SimplePointSymbolizer { SymbolWidth = 12, SymbolHeight = 12 },
        };

        _presenter.AddLayer(MadeUpScene.Layer(PlaceLayerName, new[] { Geometry<Point>.Create(new List<Point> { MapProjects.GeodeticWgs84ToWebMercator(place) }, GeometryType.Point, SridHelper.WebMercator) }, marker));

        static string Factor(double value)
        {
            var change = (value - 1) * 100;

            return Math.Abs(change) < 0.005
                ? string.Format(CultureInfo.InvariantCulture, "{0:0.0000} (true)", value)
                : string.Format(CultureInfo.InvariantCulture, "{0:0.0000} ({1}{2:0.##}%)", value, change > 0 ? "+" : "−", Math.Abs(change));
        }
    }

    private void OnMapMouseDown(object sender, MouseButtonEventArgs e) => _mouseDown = e.GetPosition(map);

    private void OnMapMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_mouseDown is not System.Windows.Point down || (e.GetPosition(map) - down).Length > ClickTolerance)
            return;

        _mouseDown = null;

        // the map's CurrentPoint is the pointer in longitude/latitude, kept up to date as it moves
        var position = map.CurrentPoint;

        if (double.IsNaN(position.X) || double.IsNaN(position.Y) || Math.Abs(position.Y) > 85)
            return;

        Measure(new Point(((position.X + 540) % 360) - 180, position.Y));
    }

    #endregion

    /// <summary>The UTM zone of a longitude (no exceptions for Norway and Svalbard).</summary>
    private static int ZoneOf(double longitude) => Math.Clamp((int)Math.Floor((longitude + 180) / 6) + 1, 1, 60);

    /// <summary>A Web Mercator box from its corners in degrees (west, south, east, north).</summary>
    private static BoundingBox Box(double west, double south, double east, double north)
    {
        var lowerLeft = MapProjects.GeodeticWgs84ToWebMercator(new Point(west, south));
        var upperRight = MapProjects.GeodeticWgs84ToWebMercator(new Point(east, north));

        return new BoundingBox(lowerLeft.X, lowerLeft.Y, upperRight.X, upperRight.Y);
    }
}

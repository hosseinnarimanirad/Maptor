using IRI.Maptor.Presentation.Blazor.Rendering;
using IRI.Maptor.Core.Common.Primitives;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace IRI.Maptor.Presentation.Blazor;

/// <summary>
/// A pannable, zoomable map on a plain HTML canvas: a raster base map with vector layers and a
/// selection highlight drawn over it.
///
/// <para>The split with <c>mapCanvas.js</c>: this class owns the map math (what is visible, where
/// each tile and vertex lands) and sends ready draw lists; the script paints them, caches tile
/// pictures and reads the pointer. A drag is painted by the script alone and reported here through
/// <see cref="OnPanned"/>; see the script's header for how the two stay in step.</para>
/// </summary>
public partial class MapCanvas : ComponentBase, IAsyncDisposable
{
    /// <summary>
    /// How far beyond the edge of the screen tiles and vectors are prepared, in pixels. While the
    /// user drags, the script shifts the last picture and this class catches up a few times per
    /// second; the margin is what is shown at the edge in between.
    /// </summary>
    private const double DrawMarginPixels = 160;

    private readonly MapViewport _viewport = new(centerLongitude: 51.389, centerLatitude: 35.6892, zoomLevel: 5); // Tehran

    private ElementReference _canvasRef;
    private CanvasTileRenderer? _renderer;
    private DotNetObjectReference<MapCanvas>? _selfRef;

    /// <summary>Total drag, in screen pixels, already applied to the viewport. The script keeps the
    /// same total for what the user has actually dragged; the difference is what it shifts by.</summary>
    private double _panX;
    private double _panY;

    [Inject] private IJSRuntime JsRuntime { get; set; } = default!;

    /// <summary>
    /// Raised whenever the zoom level changes, and once on first sizing so a host starts in sync.
    /// Exists for chrome that has to track the scale — the layer TOC greys out layers outside
    /// their zoom band — without that chrome reaching into the viewport itself.
    /// </summary>
    [Parameter] public EventCallback<int> ZoomLevelChanged { get; set; }

    public int ZoomLevel => _viewport.ZoomLevel;

    /// <summary>The raster map under the layers. Null draws OpenStreetMap from its public server.</summary>
    [Parameter] public MapBaseMap? BaseMap { get; set; }

    /// <summary>
    /// Vector layers drawn over the basemap, in DrawOrder. The host owns fetching and mutating
    /// these; call <see cref="RedrawVectorsAsync"/> after changing one in place (a visibility or
    /// opacity toggle does not replace the list, so Blazor cannot detect it as a parameter change).
    /// </summary>
    [Parameter] public IReadOnlyList<MapVectorLayer>? VectorLayers { get; set; }

    /// <summary>Raised when a click lands on a feature. A click on empty map raises it with null.</summary>
    [Parameter] public EventCallback<MapFeatureHit?> FeatureClicked { get; set; }

    /// <summary>
    /// What is currently selected, drawn over every layer. Null clears it. Unlike
    /// <see cref="VectorLayers"/> this is expected to be replaced rather than mutated, so a plain
    /// parameter change is enough to repaint it.
    /// </summary>
    [Parameter] public MapHighlight? Highlight { get; set; }

    /// <summary>Last parameter instances actually drawn, so a re-render that did not replace any of
    /// them can be told apart from one that did.</summary>
    private IReadOnlyList<MapVectorLayer>? _drawnVectorLayers;
    private MapHighlight? _drawnHighlight;
    private MapBaseMap? _drawnBaseMap;

    /// <summary>
    /// Picks up a <em>replaced</em> base map, VectorLayers list or highlight. In-place edits to an
    /// existing list are invisible to Blazor's parameter diffing, which is why
    /// <see cref="RedrawVectorsAsync"/> is public.
    ///
    /// <para>The reference checks are not an optimisation, they are the difference between a
    /// responsive map and a freezing one: the host re-renders for reasons that have nothing to do
    /// with the map — opening the identify card, a loading counter ticking, the TOC collapsing — and
    /// every one of those re-runs OnParametersSetAsync. Redrawing unconditionally meant re-projecting
    /// every vertex of every layer and re-marshalling the whole path set over JS interop each time.</para>
    /// </summary>
    protected override async Task OnParametersSetAsync()
    {
        if (_renderer is null)
            return;

        if (!ReferenceEquals(BaseMap, _drawnBaseMap))
        {
            await RenderAsync();

            return;
        }

        if (ReferenceEquals(VectorLayers, _drawnVectorLayers) && ReferenceEquals(Highlight, _drawnHighlight))
            return;

        await RedrawVectorsAsync();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender) return;

        _selfRef = DotNetObjectReference.Create(this);
        _renderer = new CanvasTileRenderer(JsRuntime);
        await _renderer.InitAsync(_canvasRef, _selfRef);
    }

    [JSInvokable]
    public async Task OnCanvasResized(double width, double height)
    {
        if (_renderer is null) return;

        _viewport.Resize(width, height);
        await _renderer.ResizeAsync(width, height);
        await RenderAsync();

        // First sizing is the earliest point a host can be told the starting zoom.
        await ZoomLevelChanged.InvokeAsync(_viewport.ZoomLevel);
    }

    /// <summary>
    /// The script's report of how far the user has dragged in total. Sent a few times per second
    /// during a drag and once at its end, not per mouse move.
    /// </summary>
    [JSInvokable]
    public async Task OnPanned(double totalPanX, double totalPanY)
    {
        if (CatchUpWithPan(totalPanX, totalPanY))
            await RenderAsync();
    }

    /// <summary>
    /// A wheel step, a double-click or a pinch step: one zoom level in (+1) or out (-1), anchored
    /// at a screen point — the map coordinate under it stays on that exact pixel afterwards.
    /// </summary>
    [JSInvokable]
    public async Task OnZoomGesture(int levelDelta, double screenX, double screenY, double totalPanX, double totalPanY)
    {
        // The screen point means something only against the map as the user sees it, drag included.
        var hasPanned = CatchUpWithPan(totalPanX, totalPanY);

        var levelBefore = _viewport.ZoomLevel;

        _viewport.ZoomAtScreenPoint(Math.Sign(levelDelta), screenX, screenY);

        var hasZoomed = _viewport.ZoomLevel != levelBefore;

        // Clamped at a limit and not dragged: nothing moved, so skip the render and the host
        // notification rather than re-rendering the host's chrome on every wheel tick at full zoom.
        if (!hasZoomed && !hasPanned) return;

        await RenderAsync();

        if (hasZoomed)
            await ZoomLevelChanged.InvokeAsync(_viewport.ZoomLevel);
    }

    /// <summary>A press and release in one place (never the end of a drag, never the second press
    /// of a double-click): ask what is under it.</summary>
    [JSInvokable]
    public async Task OnCanvasClicked(double screenX, double screenY, double totalPanX, double totalPanY)
    {
        if (CatchUpWithPan(totalPanX, totalPanY))
            await RenderAsync();

        if (!FeatureClicked.HasDelegate)
            return;

        var hit = VectorLayers is null
            ? null
            : VectorHitTester.HitTest(VectorLayers, _viewport, screenX, screenY);

        await FeatureClicked.InvokeAsync(hit);
    }

    /// <summary>Moves the viewport by whatever part of the user's drag it has not seen yet.
    /// Returns false when there was none.</summary>
    private bool CatchUpWithPan(double totalPanX, double totalPanY)
    {
        var dx = totalPanX - _panX;
        var dy = totalPanY - _panY;

        if (dx == 0 && dy == 0)
            return false;

        _panX = totalPanX;
        _panY = totalPanY;

        _viewport.PanByPixels(dx, dy);

        return true;
    }

    /// <summary>
    /// Redraws the vector layers without touching the basemap. For state changes that do not move
    /// the map — a TOC visibility or opacity toggle, or features finishing their download — where
    /// re-sending the tile list would be pure waste.
    /// </summary>
    public async Task RedrawVectorsAsync()
    {
        if (_renderer is null) return;

        _drawnVectorLayers = VectorLayers;
        _drawnHighlight = Highlight;

        var commands = VectorLayers is null
            ? []
            : VectorProjector.Project(VectorLayers, _viewport, DrawMarginPixels);

        // Appended last so the selection paints over every layer.
        if (Highlight is { Geometries.Count: > 0 })
            commands.AddRange(VectorProjector.ProjectHighlight(Highlight, _viewport));

        await _renderer.DrawVectorsAsync(commands, _panX, _panY);
    }

    /// <summary>
    /// Frames a Web Mercator extent — what zoom-to-search-result and zoom-to-feature need. No-ops
    /// on an empty extent, and reports the resulting zoom to the host like any other zoom change.
    /// </summary>
    public async Task ZoomToExtentAsync(BoundingBox extentWm)
    {
        if (_renderer is null) return;

        var levelBefore = _viewport.ZoomLevel;

        if (!_viewport.ZoomToExtent(extentWm))
            return;

        await RenderAsync();

        if (_viewport.ZoomLevel != levelBefore)
            await ZoomLevelChanged.InvokeAsync(_viewport.ZoomLevel);
    }

    private async Task RenderAsync()
    {
        if (_renderer is null) return;

        // The basemap is drawn FIRST and is never made conditional on the vector pass. An earlier
        // version projected vectors first, which meant any failure there — including a browser
        // holding a cached mapCanvas.js from before drawVectors existed — left the user with no
        // map at all rather than a map missing its overlays.
        await RenderTilesAsync();

        await RedrawVectorsAsync();
    }

    private async Task RenderTilesAsync()
    {
        if (_renderer is null) return;

        _drawnBaseMap = BaseMap;

        var baseMap = BaseMap ?? MapBaseMap.OpenStreetMap;

        var tiles = _viewport.GetVisibleTiles(DrawMarginPixels);
        var commands = new List<TileDrawCommand>(tiles.Count);

        foreach (var tile in tiles)
        {
            var url = baseMap.MakeUrl(tile);
            if (url is null) continue;

            var rect = _viewport.GetScreenRect(tile);

            // Keyed by base map as well as by tile: the script caches pictures by this key, and the
            // same tile of two base maps is two different pictures.
            commands.Add(new TileDrawCommand($"{baseMap.Key}/{tile.ToShortString()}", url, rect.x, rect.y, rect.width, rect.height));
        }

        await _renderer.DrawAsync(commands, _panX, _panY);
    }

    public async ValueTask DisposeAsync()
    {
        if (_renderer is not null)
        {
            await _renderer.DisposeAsync();
        }

        _selfRef?.Dispose();
    }
}

namespace IRI.Maptor.Core.Spatial.Helpers.MapGrids;

/// <summary>
/// The knobs the grid engine turns. Every default here is a cartographic judgement rather than an
/// arbitrary number; the ones worth re-tuning against a real window are marked.
/// </summary>
public sealed class MapGridOptions
{
    /// <summary>
    /// The fewest major lines the chosen interval must put across the view. Below three the grid
    /// stops reading as a grid. <em>Tune against a real window.</em>
    /// </summary>
    public int MinMajorLines { get; set; } = 3;

    /// <summary>
    /// The most major lines the chosen interval should put across the view before the next coarser
    /// step is preferred. <em>Tune against a real window.</em>
    /// </summary>
    public int MaxMajorLines { get; set; } = 6;

    /// <summary>
    /// How far in from the edge of the view the values sit, as a fraction of the view. Far enough
    /// not to be clipped, close enough to read as a margin. The MGRS overlay uses 0.04 for its
    /// single row.
    /// </summary>
    public double EdgeInset { get; set; } = 0.03;

    /// <summary>
    /// How much further in each successive <see cref="MapGridDefinition.LabelTier"/> sits. With two
    /// grids on the map the second one's numbers land inside the first one's instead of on top of
    /// them.
    /// </summary>
    public double TierInset { get; set; } = 0.045;

    /// <summary>
    /// Vertices per line. A line of constant easting is a curve in Web Mercator and spans the whole
    /// view, so it needs far more than the four samples an MGRS cell edge gets. Meridians and
    /// parallels ignore this — they are straight in Web Mercator and use two.
    /// </summary>
    public int SamplesPerLine { get; set; } = 32;

    /// <summary>Samples along each edge of the view when finding the view's range in a projection's plane.</summary>
    public int SamplesPerViewEdge { get; set; } = 16;

    /// <summary>A hard ceiling on the lines one request may produce, so a pathological extent truncates rather than hangs.</summary>
    public int MaxLines { get; set; } = 400;

    /// <summary>A hard ceiling on the labels one request may produce.</summary>
    public int MaxLabels { get; set; } = 400;

    /// <summary>
    /// How much of the view two values must be apart, horizontally, before both are written.
    /// Roughly the width of a label in a window about a thousand pixels across.
    /// </summary>
    /// <remarks>
    /// A grid crowds its own margin in two places a fixed interval cannot prevent: a UTM zone seam,
    /// where the last easting of one zone, the first of the next and the seam's own caption all land
    /// within a few kilometres of each other, and the corners, where a row of eastings runs into the
    /// column of northings. Both are suppressed by proximity rather than by rule, because both are
    /// accidents of where the view happens to sit. <em>Tune against a real window.</em>
    /// </remarks>
    public double MinLabelSeparationX { get; set; } = 0.05;

    /// <summary>How much of the view two values must be apart vertically. See <see cref="MinLabelSeparationX"/>.</summary>
    public double MinLabelSeparationY { get; set; } = 0.035;

    /// <summary>
    /// Whether the values of a grid on a screen are written in a band of their own: a strip along
    /// each edge that the lines stop at, with a tick where each numbered line meets it. Off by
    /// default: the band covers the map under it, so the lines run to the edge of the view and the
    /// values are written on the map, in the same places. The sizes below lay the values out either
    /// way.
    /// </summary>
    public bool ShowBand { get; set; } = false;

    /// <summary>
    /// Whether the values up the left and right edges are meant to be written turned, reading
    /// upwards along the edge, as the northings of a printed sheet are. They then need a strip
    /// only <see cref="BandDepth"/> wide instead of <see cref="SideBandWidth"/>, and take their
    /// length, not their height, of the edge. The engine only lays them out for it
    /// (<see cref="MapGridLabel.Side"/> says which values to turn); the renderer does the turning.
    /// </summary>
    public bool TurnSideValues { get; set; } = true;

    /// <summary>How wide the strip up each side is, in pixels.</summary>
    public double SideStripWidth => TurnSideValues ? BandDepth : SideBandWidth;

    /// <summary>
    /// The height of the strip along the top and bottom of the view that the values are written
    /// in, in pixels: one row of values, and the tick under it when there is a band. Only used when
    /// the caller says how large a pixel is.
    /// </summary>
    public double BandDepth { get; set; } = 20;

    /// <summary>
    /// The width of the band up each side, in pixels. Wider than <see cref="BandDepth"/> because the
    /// values there are written level: it has to hold <c>36°30′15″N</c> or a spelled-out MGRS value.
    /// </summary>
    public double SideBandWidth { get; set; } = 74;

    /// <summary>How far a numbered line runs into the band, in pixels.</summary>
    public double TickLength { get; set; } = 5;

    /// <summary>Roughly how wide one character of a value is, in pixels. Used to keep values apart, not to draw them.</summary>
    public double LabelCharacterWidth { get; set; } = 7.5;

    /// <summary>Roughly how tall a value is, in pixels.</summary>
    public double LabelHeight { get; set; } = 16;

    /// <summary>The clear space two values in the band keep between them, in pixels.</summary>
    public double LabelGap { get; set; } = 8;

    /// <summary>
    /// The most UTM zones a view may hold and still get grid lines. Past it only the zone seams and
    /// their captions are drawn: a metric grid over a continent is noise, and the line budget would
    /// be spent on the western zones before the eastern ones got any.
    /// </summary>
    public int MaxUtmZonesWithLines { get; set; } = 3;

    /// <summary>
    /// The coarsest pixel, in Web Mercator units, at which an MGRS grid still writes anything.
    /// Past it the view holds a continent, where even the grid zone names run into each other: the
    /// cells are drawn and nothing else, with no collar. About halfway between zoom levels 3 and 4.
    /// </summary>
    public double MgrsMaxLabelPixelSize { get; set; } = 14000;

    /// <summary>How many MGRS squares may cross the view before the grid steps up to a coarser square.</summary>
    public int MgrsMaxCellsAcross { get; set; } = MgrsGridHelper.DefaultMaxCellsAcross;

    /// <summary>Whether the subdivisions between major lines are drawn at all.</summary>
    public bool ShowMinorLines { get; set; } = true;

    /// <summary>
    /// Whether the graticule on a screen marks its subdivisions with ticks along its lines, as an
    /// aeronautical chart does, instead of drawing a finer line for each: a long tick at every
    /// subdivision and, where there is room, a short one at the next finer step. Far less ink on
    /// the map, and minutes can still be read off any line. Without a pixel size there is no
    /// length to give a tick, and the subdivisions are lines.
    /// </summary>
    public bool GraticuleTicks { get; set; } = true;

    /// <summary>
    /// Whether the graticule on a screen also writes its values inside the map, as an aeronautical
    /// chart does: each meridian's beside the parallel nearest the middle of the view, each
    /// parallel's beside the meridian nearest the middle. The middle of a screen is far from every
    /// edge.
    /// </summary>
    public bool ShowInnerValues { get; set; } = true;

    /// <summary>The length of a graticule tick at a subdivision, in pixels, across its line.</summary>
    public double LongTickLength { get; set; } = 9;

    /// <summary>The length of a graticule tick between two subdivisions, in pixels.</summary>
    public double ShortTickLength { get; set; } = 5;

    /// <summary>Ticks closer together than this, in pixels, are not drawn.</summary>
    public double MinTickSpacing { get; set; } = 5;

    /// <summary>
    /// Whether minor lines are numbered too. Off, and deliberately so: a topographic sheet numbers
    /// the principal lines only, and numbering five times as many would crowd the margin into
    /// illegibility.
    /// </summary>
    public bool LabelMinorLines { get; set; } = true;

    /// <summary>Whether a UTM grid draws the meridians where it restarts.</summary>
    public bool ShowZoneSeams { get; set; } = true;

    /// <summary>The defaults, shared. Do not mutate this instance; construct your own to change anything.</summary>
    public static MapGridOptions Default { get; } = new MapGridOptions();

    /// <summary>The inset of a given tier, as a fraction of the view.</summary>
    public double GetInset(int tier) => EdgeInset + TierInset * (tier < 0 ? 0 : tier);
}

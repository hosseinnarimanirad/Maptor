namespace IRI.Maptor.Presentation.Wpf.Controls;

/// <summary>
/// The cases a topology guide can illustrate with <see cref="TopologyCaseFigure"/>: one per issue kind of the
/// standard rule types, and one per fix (drawn as before → after).
/// </summary>
public enum TopologyGuideCase
{
    /// <summary>What the marks mean: a line, a second line, a point, the three severities.</summary>
    Legend,

    // ---- geometry
    GeometryInvalid,
    GeometryClosedRing,
    GeometryRepeatedPoint,
    GeometryTooFewPoints,
    GeometryZeroAreaRing,
    GeometryInvalidCoordinate,
    GeometryOutOfRange,
    GeometryWrongOrientation,
    GeometryRingCrossing,

    // ---- points of one layer
    PointsSamePlace,
    PointsClose,
    PointsChain,

    // ---- points on lines
    PointNearLine,
    PointFarFromLines,
    LineEndNotCovered,
    LineTooFewPoints,
    PointOnSeveralLines,

    // ---- numbers along a line
    SequenceDuplicate,
    SequenceOutOfOrder,
    SequenceGap,
    SequenceMissing,
    SequenceDirectionUndecided,

    // ---- line ends
    EndUnsnapped,
    EndOvershoot,
    EndUndershoot,
    EndFree,
    EndChain,

    // ---- parts of one line
    PartsGap,
    PartsDetached,
    PartsBranch,
    PartsOutOfOrder,
    PartsReversed,

    // ---- lines of one layer
    LinesDuplicate,
    LinesSharedStretch,
    TouchAndReturn,
    LineSelfCross,
    LineSelfOverlap,

    // ---- polygons of one layer
    PolygonsDuplicate,
    PolygonInside,
    PolygonsOverlap,
    PolygonsThinOverlap,
    PolygonsSliver,
    PolygonsEnclosedGap,

    // ---- fixes (before → after)
    FixMoveVertex,
    FixInsertVertex,
    FixSnapEnds,
    FixTrimOvershoot,
    FixExtendAlong,
    FixJoinNearest,
    FixDeleteDuplicatePoint,
    FixDeleteDuplicateLine,

    /// <summary>No picture: only the empty map card (a kind of a rule type the library does not know).</summary>
    None,
}

/// <summary>The chip on a guide card: how the case is reported, or that the card shows a fix or correct data.</summary>
public enum TopologyGuideBadge
{
    None,
    Error,
    Warning,
    Notice,
    Fix,
    Correct,
}

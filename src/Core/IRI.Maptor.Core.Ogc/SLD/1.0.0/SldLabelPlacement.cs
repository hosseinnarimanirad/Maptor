using System;
using System.Linq;
using System.Globalization;
using System.Collections.Generic;

using IRI.Maptor.Core.Spatial.Labeling;

namespace IRI.Maptor.Core.Ogc.SLD;

/// <summary>
/// A TextSymbolizer's placement as <see cref="LabelPlacementOptions"/> and back: PointPlacement,
/// LinePlacement and the vendor options. The one place this is read and written, for every map
/// (desktop, web) and the style editor.
/// </summary>
public static class SldLabelPlacement
{
    /// <summary>GeoServer's option: "false" lets the label overlap others (and be overlapped).</summary>
    public const string VendorConflictResolution = "conflictResolution";

    /// <summary>GeoServer's option: the free space, in pixels, a label keeps around itself.</summary>
    public const string VendorSpaceAround = "spaceAround";

    /// <summary>"true": when the label's position is taken, the positions around the point are tried.</summary>
    public const string VendorOtherPositions = "maptor:otherPositions";

    /// <summary>"false": a line's label is level and centred on the line instead of following it.</summary>
    public const string VendorFollowLine = "maptor:followLine";

    /// <summary>The attribute whose higher values are labelled first.</summary>
    public const string VendorPriority = "maptor:priority";

    /// <summary>How far apart, in pixels, line labels with the same text must be; 0 lets them repeat.</summary>
    public const string VendorLineRepeatDistance = "maptor:repeatDistance";

    /// <summary>The width in pixels past which a label is broken into lines (the name GeoServer uses).</summary>
    public const string VendorAutoWrap = "autoWrap";

    /// <summary>The vendor options this class reads and writes.</summary>
    public static readonly string[] VendorOptions =
    [
        VendorConflictResolution, VendorSpaceAround, VendorOtherPositions, VendorFollowLine, VendorPriority, VendorLineRepeatDistance, VendorAutoWrap,
    ];

    /// <summary>
    /// The placement a TextSymbolizer asks for: PointPlacement's AnchorPoint and Displacement
    /// (a fixed position), LinePlacement (along the line, which is also what an automatic
    /// placement does), and the vendor options above. Null when it says nothing, which leaves
    /// the placement automatic. LinePlacement's PerpendicularOffset and Rotation are not drawn yet.
    /// </summary>
    public static LabelPlacementOptions? Read(TextSymbolizer textSymbolizer)
    {
        var point = textSymbolizer.LabelPlacement?.PointPlacement;
        var line = textSymbolizer.LabelPlacement?.LinePlacement;

        var conflictResolution = GetVendorOption(textSymbolizer, VendorConflictResolution);
        var spaceAround = ReadNumber(GetVendorOption(textSymbolizer, VendorSpaceAround));
        var otherPositions = GetVendorOption(textSymbolizer, VendorOtherPositions);
        var followLine = GetVendorOption(textSymbolizer, VendorFollowLine);
        var priority = GetVendorOption(textSymbolizer, VendorPriority);
        var repeatDistance = ReadNumber(GetVendorOption(textSymbolizer, VendorLineRepeatDistance));

        if (point is null && line is null && conflictResolution is null && spaceAround is null && otherPositions is null &&
            followLine is null && priority is null && repeatDistance is null)
        {
            return null;
        }

        var result = new LabelPlacementOptions();

        if (point is not null)
        {
            result.AutoPosition = false;

            // SLD's default anchor: the middle of the label's left edge
            result.AnchorX = ReadNumber(point.AnchorPoint?.AnchorPointX?.Value) ?? 0;
            result.AnchorY = ReadNumber(point.AnchorPoint?.AnchorPointY?.Value) ?? 0.5;

            result.DisplacementX = ReadNumber(point.Displacement?.DisplacementX?.Value) ?? 0;
            result.DisplacementY = ReadNumber(point.Displacement?.DisplacementY?.Value) ?? 0;
        }

        result.AllowOverlap = string.Equals(conflictResolution, "false", StringComparison.OrdinalIgnoreCase);

        result.TryOtherPositions = string.Equals(otherPositions, "true", StringComparison.OrdinalIgnoreCase);

        if (spaceAround is { } margin)
            result.Margin = margin;

        // a LinePlacement asks for labels along the line whatever the vendor option says
        result.FollowLine = line is not null || !string.Equals(followLine, "false", StringComparison.OrdinalIgnoreCase);

        result.PriorityAttribute = string.IsNullOrWhiteSpace(priority) ? null : priority;

        if (repeatDistance is { } distance)
            result.LineRepeatDistance = Math.Max(0, distance);

        if (ReadNumber(GetVendorOption(textSymbolizer, VendorAutoWrap)) is { } wrapWidth)
            result.WrapWidth = Math.Max(0, wrapWidth);

        return result;
    }

    /// <summary>
    /// Writes a placement into a TextSymbolizer: PointPlacement for a fixed position, and the
    /// vendor options. The one place a placement becomes SLD, for the map's styles and the editor alike.
    /// </summary>
    public static void Write(TextSymbolizer result, LabelPlacementOptions placement)
    {
        result.VendorOptions ??= new List<VendorOption>();

        if (!placement.AutoPosition)
        {
            result.LabelPlacement = new LabelPlacement
            {
                PointPlacement = new PointPlacement
                {
                    AnchorPoint = new AnchorPoint
                    {
                        AnchorPointX = new ParameterValueType { Value = FormatNumber(placement.AnchorX) },
                        AnchorPointY = new ParameterValueType { Value = FormatNumber(placement.AnchorY) },
                    },
                    Displacement = new Displacement
                    {
                        DisplacementX = new ParameterValueType { Value = FormatNumber(placement.DisplacementX) },
                        DisplacementY = new ParameterValueType { Value = FormatNumber(placement.DisplacementY) },
                    },
                }
            };
        }

        if (placement.AllowOverlap)
            result.VendorOptions.Add(new VendorOption { Name = VendorConflictResolution, Value = "false" });

        if (placement.TryOtherPositions)
            result.VendorOptions.Add(new VendorOption { Name = VendorOtherPositions, Value = "true" });

        result.VendorOptions.Add(new VendorOption { Name = VendorSpaceAround, Value = FormatNumber(placement.Margin) });

        if (!placement.FollowLine)
            result.VendorOptions.Add(new VendorOption { Name = VendorFollowLine, Value = "false" });

        if (!string.IsNullOrWhiteSpace(placement.PriorityAttribute))
            result.VendorOptions.Add(new VendorOption { Name = VendorPriority, Value = placement.PriorityAttribute });

        if (placement.LineRepeatDistance != LabelPlacementOptions.DefaultLineRepeatDistance)
            result.VendorOptions.Add(new VendorOption { Name = VendorLineRepeatDistance, Value = FormatNumber(placement.LineRepeatDistance) });

        if (placement.WrapWidth > 0)
            result.VendorOptions.Add(new VendorOption { Name = VendorAutoWrap, Value = FormatNumber(placement.WrapWidth) });
    }

    private static string? GetVendorOption(TextSymbolizer textSymbolizer, string name)
        => textSymbolizer.VendorOptions?.LastOrDefault(o => string.Equals(o.Name, name, StringComparison.OrdinalIgnoreCase))?.Value?.Trim();

    private static double? ReadNumber(string? value)
        => double.TryParse(value?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && !double.IsNaN(number) && !double.IsInfinity(number) ? number : null;

    private static string FormatNumber(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}

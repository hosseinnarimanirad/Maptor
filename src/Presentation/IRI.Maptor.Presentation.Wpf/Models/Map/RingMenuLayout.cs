using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace IRI.Maptor.Presentation.Wpf.Models;

/// <summary>An action and the place of its button on the ring.</summary>
public sealed record RingPlace(EditMenuItem Item, RingSlot Slot);

/// <summary>
/// Which actions have a button on the ring and where, and which have none: those are in the menu that the "More"
/// button opens, at <see cref="MoreSlot"/>.
/// </summary>
public sealed class RingArrangement
{
    public RingArrangement(IReadOnlyList<RingPlace> places, IReadOnlyList<EditMenuItem> overflow, RingSlot? moreSlot)
    {
        Places = places;
        Overflow = overflow;
        MoreSlot = moreSlot;
    }

    public IReadOnlyList<RingPlace> Places { get; }

    /// <summary>The actions with no button, in the order they were given; empty when all have one.</summary>
    public IReadOnlyList<EditMenuItem> Overflow { get; }

    /// <summary>Where "More" stands; null when all actions fit.</summary>
    public RingSlot? MoreSlot { get; }

    public RingSlot? SlotOf(EditMenuItem item) => Places.FirstOrDefault(p => ReferenceEquals(p.Item, item))?.Slot;
}

/// <summary>
/// Where the buttons of the ring stand around the clicked place, in pixels from it: on a full ring, or, near the
/// edge of the map, on an arc that opens away from that edge (a fan), so the clicked place stays where it is.
/// </summary>
public sealed class RingGeometry
{
    private readonly IReadOnlyDictionary<RingSlot, Vector> _offsets;

    public RingGeometry(IReadOnlyDictionary<RingSlot, Vector> offsets, double radius, bool isFan)
    {
        _offsets = offsets;
        Radius = radius;
        IsFan = isFan;
    }

    /// <summary>From the clicked place to the middle of a button.</summary>
    public double Radius { get; }

    public bool IsFan { get; }

    public Vector OffsetOf(RingSlot slot) => _offsets[slot];
}

/// <summary>
/// The rules of the ring menu, without drawing it: which actions get one of its few buttons, where the actions of a
/// group go when it opens, and where the buttons stand on the map.
/// </summary>
public static class RingMenuLayout
{
    /// <summary>The places around the clicked place.</summary>
    public const int SlotCount = 6;

    /// <summary>
    /// How many buttons the menu itself has, "More" among them. One more when that keeps two actions of one priority
    /// together (show and copy coordinates).
    /// </summary>
    public const int ButtonCount = 5;

    /// <summary>From the clicked place to the middle of a button on a full ring.</summary>
    public const double Radius = 56;

    /// <summary>The size of the round buttons of the older ring (<c>IRI.Maptor.Styles.Button.MapOption</c>).</summary>
    public const double ButtonSize = 40;

    // the space kept between the buttons of a fan, and between a button and the edge of the map
    private const double Gap = 4;

    // The places used for so many buttons, from left to right: side by side on an arc over the clicked place, never
    // with an empty place between two buttons. An even number of them stands half a step to the left
    // (AngleOf(slot, buttonCount)), so the buttons are the same on both sides of the top whatever their number.
    private static RingSlot[] WindowFor(int count) => count switch
    {
        <= 1 => [RingSlot.Top],
        2 => [RingSlot.Top, RingSlot.UpperRight],
        3 => [RingSlot.UpperLeft, RingSlot.Top, RingSlot.UpperRight],
        4 => [RingSlot.UpperLeft, RingSlot.Top, RingSlot.UpperRight, RingSlot.Right],
        5 => [RingSlot.Left, RingSlot.UpperLeft, RingSlot.Top, RingSlot.UpperRight, RingSlot.Right],
        _ => [RingSlot.Left, RingSlot.UpperLeft, RingSlot.Top, RingSlot.UpperRight, RingSlot.Right, RingSlot.Bottom],
    };

    /// <summary>The way from the clicked place to a place, in degrees clockwise from the right (the screen's y is down), left to right.</summary>
    public static double AngleOf(RingSlot slot) => slot switch
    {
        RingSlot.Right => 0,
        RingSlot.Bottom => 90,
        RingSlot.Left => 180,
        RingSlot.UpperLeft => 225,
        RingSlot.Top => 270,
        RingSlot.UpperRight => 315,
        _ => throw new ArgumentOutOfRangeException(nameof(slot)),
    };

    /// <summary>
    /// The way to a place in a menu of so many buttons. An even number of buttons stands half a step to the left, so
    /// two or four are the same on both sides of the top, as the older ring of four was; with six the sixth follows
    /// the right one down the arc instead of standing under the clicked place.
    /// </summary>
    public static double AngleOf(RingSlot slot, int buttonCount)
    {
        var angle = slot == RingSlot.Bottom && buttonCount >= SlotCount ? 45 : AngleOf(slot);

        return buttonCount % 2 == 0 ? Normalize(angle - 22.5) : angle;
    }

    /// <summary>
    /// The buttons of the menu itself: all actions when there are no more than <see cref="ButtonCount"/>; else the
    /// ones of highest <see cref="EditMenuItem.Priority"/> and "More" for the rest. The buttons stand side by side
    /// over the clicked place in the order the actions were given, "More" at the right end.
    /// </summary>
    public static RingArrangement Arrange(IReadOnlyList<EditMenuItem> items)
    {
        var kept = Kept(items);

        var shown = items.Where(kept.Contains).ToList();

        var overflow = items.Where(i => !kept.Contains(i)).ToList();

        var window = WindowFor(shown.Count + (overflow.Count > 0 ? 1 : 0));

        RingSlot? more = overflow.Count > 0 ? window[^1] : null;

        return new RingArrangement(shown.Select((item, i) => new RingPlace(item, window[i])).ToList(), overflow, more);
    }

    // the actions that keep a button
    private static HashSet<EditMenuItem> Kept(IReadOnlyList<EditMenuItem> items)
    {
        if (items.Count <= ButtonCount)
            return new HashSet<EditMenuItem>(items);

        var ranked = Ranked(items);

        var count = ButtonCount - 1;

        // two of one priority are not parted: the ring then has a sixth button
        if (ranked[count].Priority == ranked[count - 1].Priority)
            count++;

        return new HashSet<EditMenuItem>(ranked.Take(count));
    }

    /// <summary>
    /// The buttons of an open group: the group keeps its place, its actions take the others, the nearest first
    /// (the upper one at the same distance, the one under the clicked place last); more than five leave four and
    /// "More".
    /// </summary>
    public static RingArrangement ArrangeChildren(EditMenuItem group, RingSlot groupSlot)
    {
        var (shown, overflow) = Split(Ranked(group.Children), SlotCount - 1);

        var from = AngleOf(groupSlot);

        var free = Enum.GetValues<RingSlot>()
            .Where(s => s != groupSlot)
            .OrderBy(s => s == RingSlot.Bottom)
            .ThenBy(s => Math.Min(Normalize(AngleOf(s) - from), Normalize(from - AngleOf(s))))
            .ThenBy(s => Math.Sin(AngleOf(s) * Math.PI / 180))
            .ToList();

        var places = shown.Select((item, i) => new RingPlace(item, free[i])).ToList();

        RingSlot? more = overflow.Count > 0 ? free[shown.Count] : null;

        return new RingArrangement(places, overflow, more);
    }

    /// <summary>
    /// Where the six places stand around <paramref name="centre"/> on a map of <paramref name="mapSize"/>: a full
    /// ring when it fits; near an edge (or a corner) an arc that opens away from it, wide enough that the buttons do
    /// not touch. The places keep their order around the ring either way. <paramref name="buttonCount"/> is the
    /// number of buttons of the menu itself (<see cref="AngleOf(RingSlot, int)"/>).
    /// </summary>
    public static RingGeometry Place(Point centre, Size mapSize, bool isRightToLeft, int buttonCount = ButtonCount)
    {
        double Natural(RingSlot slot)
        {
            var angle = AngleOf(slot, buttonCount);

            return isRightToLeft ? Normalize(180 - angle) : angle;
        }

        var slots = Enum.GetValues<RingSlot>();

        var natural = slots.ToDictionary(s => s, s => Polar(Radius, Natural(s)));

        // which edges of the map a button of the full ring would cross
        var half = ButtonSize / 2 + Gap;

        var dx = 0;
        var dy = 0;

        if (mapSize.Width > 0 && mapSize.Height > 0)
        {
            bool left = natural.Values.Any(o => centre.X + o.X - half < 0);
            bool right = natural.Values.Any(o => centre.X + o.X + half > mapSize.Width);
            bool top = natural.Values.Any(o => centre.Y + o.Y - half < 0);
            bool bottom = natural.Values.Any(o => centre.Y + o.Y + half > mapSize.Height);

            dx = left == right ? 0 : left ? 1 : -1;
            dy = top == bottom ? 0 : top ? 1 : -1;
        }

        if (dx == 0 && dy == 0)
            return new RingGeometry(natural, Radius, isFan: false);

        // the arc is centred on the way into the map; in a corner it has a quarter of the turn
        var towards = Math.Atan2(dy, dx) * 180 / Math.PI;

        var span = dx != 0 && dy != 0 ? 90.0 : 150.0;

        var radius = Math.Max(Radius, (SlotCount - 1) * (ButtonSize + Gap) / (span * Math.PI / 180));

        // the ring is cut opposite the way in and opened out: the place nearest after the cut comes first
        var cut = towards + 180;

        var ordered = slots.OrderBy(s => Normalize(Natural(s) - cut)).ToList();

        var offsets = new Dictionary<RingSlot, Vector>();

        for (var i = 0; i < ordered.Count; i++)
            offsets[ordered[i]] = Polar(radius, towards - span / 2 + span * i / (SlotCount - 1));

        return new RingGeometry(offsets, radius, isFan: true);
    }

    private static List<EditMenuItem> Ranked(IReadOnlyList<EditMenuItem> items)
        => items.Select((item, index) => (item, index))
                .OrderByDescending(x => x.item.Priority)
                .ThenBy(x => x.index)
                .Select(x => x.item)
                .ToList();

    private static (List<EditMenuItem> Shown, List<EditMenuItem> Overflow) Split(List<EditMenuItem> ranked, int capacity)
        => ranked.Count <= capacity
            ? (ranked, [])
            : (ranked.Take(capacity - 1).ToList(), ranked.Skip(capacity - 1).ToList());

    private static Vector Polar(double radius, double degrees)
    {
        var a = degrees * Math.PI / 180;

        return new Vector(radius * Math.Cos(a), radius * Math.Sin(a));
    }

    private static double Normalize(double degrees)
    {
        var d = degrees % 360;

        return d < 0 ? d + 360 : d;
    }
}

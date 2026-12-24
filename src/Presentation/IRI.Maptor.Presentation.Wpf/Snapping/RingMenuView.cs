using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Media.Animation;
using System.Windows.Threading;

using IRI.Maptor.Extensions;
using IRI.Maptor.Presentation.Wpf.Helpers;

using IRI.Maptor.Presentation.Core.Localization;
using IRI.Maptor.Presentation.Wpf.ViewModels;
using IRI.Maptor.Presentation.Wpf.Models;

using MahApps.Metro.IconPacks;

namespace IRI.Maptor.Presentation.Wpf.Snapping;

/// <summary>
/// The right-click menu of an edit as a ring of round buttons around the clicked place, with the map seen between
/// them and in the middle. A click on a group runs its default (<see cref="EditMenuDefaults"/>); resting the pointer
/// on it shows the group's actions in place of the other buttons, until the pointer leaves the ring. The actions
/// that have no button are in the menu of names that "More" opens beside it (<see cref="EditMenuView"/>). The name
/// of the button under the pointer is shown under the ring.
/// <para>
/// The view stands with its origin on the clicked place (the map puts it there) and draws around it. Which actions
/// there are is the edit's business; where the buttons go is <see cref="RingMenuLayout"/>'s.
/// </para>
/// </summary>
public sealed class RingMenuView : Canvas
{
    private const string SurfaceBrush = "IRI.Maptor.Brushes.OnMap.HandleFill";
    private const string TextBrush = "IRI.Maptor.Brushes.OnMap.Text";
    private const string BorderBrushKey = "IRI.Maptor.Brushes.Surface.Border";
    private const string DangerBrush = "IRI.Maptor.Brushes.Invalid";
    private const string AccentBrush = "MahApps.Brushes.Accent";
    private const string OpenBrush = "IRI.Maptor.Brushes.OnMap.HandleFill";

    // the look of the older ring of round buttons (MapThreeOptions, MapFiveOptions, ...)
    private const string ButtonStyleKey = "IRI.Maptor.Styles.Button.MapOption";
    private const string PathStyleKey = "IRI.Maptor.Styles.Path.MapOption";
    private static readonly Uri MapOptionStyles = new("pack://application:,,,/IRI.Maptor.Presentation.Wpf;component/Assets/Styles/MapOptionStyles.xaml");

    private const double ButtonSize = RingMenuLayout.ButtonSize;
    private const double MarkerSize = 12;

    /// <summary>How long the pointer rests on a group before its actions are shown.</summary>
    public static readonly TimeSpan OpenDelay = TimeSpan.FromMilliseconds(500);

    // how far beyond the buttons the pointer may go before an open group closes
    private const double LeaveMargin = 12;

    private readonly Point _centre;
    private readonly Size _mapSize;
    private readonly bool _isRightToLeft;

    private readonly Dictionary<EditMenuItem, Button> _buttons = new();

    // the "More" button and the list it opened, while they are shown
    private Button? _moreButton;
    private EditMenuView? _moreList;

    private readonly Border _pill;
    private readonly TextBlock _pillText;

    private DispatcherTimer? _openTimer;
    private DispatcherTimer? _leaveTimer;

    // the group just closed by Back while the pointer was on it, and where the pointer was: it does not open again
    // by itself until the pointer has moved
    private EditMenuItem? _closedGroup;
    private Vector _closedAt;

    /// <param name="centre">The clicked place, on the map (the view's origin is put there).</param>
    /// <param name="mapSize">The size of the map, so the ring opens out as a fan near its edge.</param>
    public RingMenuView(EditMenu menu, Point centre, Size mapSize, EditMenuDefaults? defaults = null)
    {
        Menu = menu ?? throw new ArgumentNullException(nameof(menu));
        Defaults = defaults ?? EditMenuDefaults.Session;

        _centre = centre;
        _mapSize = mapSize;
        _isRightToLeft = LocalizationManager.Instance.IsRightToLeft;

        // the places are worked out here; the view itself is never mirrored
        FlowDirection = FlowDirection.LeftToRight;

        Arrangement = RingMenuLayout.Arrange(menu.Items);
        Geometry = RingMenuLayout.Place(centre, mapSize, _isRightToLeft, Arrangement.Places.Count + (Arrangement.MoreSlot is null ? 0 : 1));

        _pillText = new TextBlock { FontSize = 12, FlowDirection = _isRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight };
        _pillText.SetResourceReference(TextBlock.ForegroundProperty, TextBrush);

        _pill = new Border
        {
            Child = _pillText,
            Padding = new Thickness(8, 2, 8, 3),
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
        };

        _pill.SetResourceReference(Border.BackgroundProperty, SurfaceBrush);
        _pill.SetResourceReference(Border.BorderBrushProperty, BorderBrushKey);

        Resources.MergedDictionaries.Add(new SharedResourceDictionary { Source = MapOptionStyles });

        Build();

        // shown: the buttons fly out from the clicked place
        Loaded += (s, e) =>
        {
            if (_animation is null)
                Build(from: new Vector());
        };

        // a press on the menu is the menu's: it must not start a pan or reach the vertex under it
        MouseLeftButtonDown += (s, e) => e.Handled = true;

        MouseRightButtonUp += (s, e) =>
        {
            e.Handled = true;

            Back();
        };

        Unloaded += (s, e) => StopTimers();
    }

    public EditMenu Menu { get; }

    public EditMenuDefaults Defaults { get; }

    /// <summary>The menu is done with: an action was chosen. The map takes it away.</summary>
    public Action? Closed;

    /// <summary>Where the places stand around the clicked place: a ring, or a fan near the edge of the map.</summary>
    public RingGeometry Geometry { get; }

    /// <summary>The buttons of the menu itself (not those of an open group).</summary>
    public RingArrangement Arrangement { get; }

    /// <summary>The group whose actions are shown; null when none is.</summary>
    public EditMenuItem? OpenGroup { get; private set; }

    /// <summary>The buttons of the open group; null when none is open.</summary>
    public RingArrangement? GroupArrangement { get; private set; }

    /// <summary>The list "More" opened beside the ring; null while it is closed.</summary>
    public EditMenuView? MoreList => _moreList;

    /// <summary>The clicked place is marked with a thin circle (on an edge; a vertex shows itself).</summary>
    public bool ShowsMarker => Menu.MarksPlace;

    /// <summary>The name under the ring: of the button under the pointer; null when none is shown.</summary>
    public string? PillText => _pill.Visibility == Visibility.Visible ? _pillText.Text : null;

    /// <summary>The button of an action, while it is shown; for tests.</summary>
    public FrameworkElement? ButtonOf(EditMenuItem item) => _buttons.TryGetValue(item, out var b) ? b : null;

    /// <summary>The "More" button, while it is shown.</summary>
    public FrameworkElement? MoreButton => _moreButton;

    /// <summary>What a click on the button of a group runs: its default.</summary>
    public EditMenuItem? DefaultOf(EditMenuItem group) => Defaults.DefaultOf(group);

    /// <summary>
    /// Does what a click on the button of <paramref name="item"/> does: an action runs and the menu closes; a group
    /// runs its default, or shows its actions when it has none. An action of a group is remembered as its default.
    /// </summary>
    public void Choose(EditMenuItem item)
    {
        if (item.HasChildren)
        {
            if (Defaults.DefaultOf(item) is { } fallback)
                Run(item, fallback);
            else
                Open(item);

            return;
        }

        Run(ParentOf(item), item);
    }

    /// <summary>Shows the actions of <paramref name="group"/> in place of the other buttons; the group keeps its place.</summary>
    public void Open(EditMenuItem group)
    {
        if (!group.HasChildren || ReferenceEquals(OpenGroup, group) || Arrangement.SlotOf(group) is not { } slot)
            return;

        CloseMore();

        OpenGroup = group;
        GroupArrangement = RingMenuLayout.ArrangeChildren(group, slot);

        // its actions fly out from it
        Build(from: Geometry.OffsetOf(slot), keep: group);

        StartLeaveWatch();
    }

    /// <summary>Opens the list of what did not fit, beside "More".</summary>
    public void OpenMore()
    {
        var arrangement = GroupArrangement ?? Arrangement;

        if (_moreButton is null || arrangement.MoreSlot is not { } slot || _moreList is not null)
            return;

        var list = new EditMenuView(new EditMenu(arrangement.Overflow));

        list.Closed = () => Closed?.Invoke();

        list.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

        var at = Geometry.OffsetOf(slot);

        // outwards from the ring, level with the button; on the other side where it would leave the map
        var outwards = at.X >= 0;

        var left = outwards ? at.X + ButtonSize / 2 + 4 : at.X - ButtonSize / 2 - 4 - list.DesiredSize.Width;

        if (_mapSize.Width > 0 && (_centre.X + left + list.DesiredSize.Width > _mapSize.Width || _centre.X + left < 0))
            left = outwards ? at.X - ButtonSize / 2 - 4 - list.DesiredSize.Width : at.X + ButtonSize / 2 + 4;

        // a line that holds others opens them beside the list, away from the ring: the list stands where they have
        // room on the map too (they are about as wide as the list)
        var width = list.DesiredSize.Width;

        var holdsLines = _mapSize.Width > 0 && arrangement.Overflow.Any(i => i.HasChildren);

        if (_isRightToLeft)
        {
            // mirrored, the lines open on the left and the list grows that way: its right edge is what stays
            var right = left + width;

            if (holdsLines)
                right = Math.Min(_mapSize.Width - _centre.X, Math.Max(right, 2 * width + 4 - _centre.X));

            left = right - width;

            list.SizeChanged += (s, e) => SetLeft(list, right - e.NewSize.Width);
        }
        else if (holdsLines)
        {
            left = Math.Max(-_centre.X, Math.Min(left, _mapSize.Width - _centre.X - 2 * width - 4));
        }

        var top = at.Y - ButtonSize / 2;

        if (_mapSize.Height > 0)
            top = Math.Max(-_centre.Y, Math.Min(top, _mapSize.Height - _centre.Y - list.DesiredSize.Height));

        SetLeft(list, left);
        SetTop(list, top);

        _moreList = list;

        Children.Add(list);
    }

    /// <summary>One step back: closes the list of "More" or the open group. False when there was nothing to close.</summary>
    public bool Back()
    {
        if (_moreList is not null)
        {
            CloseMore();

            return true;
        }

        if (OpenGroup is null)
            return false;

        // the pointer may still rest on the group (Esc, a right click): it opens again only once the pointer has left it
        // (asked of the pointer's position: a button just built under a still pointer does not know it yet)
        _closedGroup = Arrangement.SlotOf(OpenGroup) is { } slot && IsPointerOn(slot) ? OpenGroup : null;
        _closedAt = IsLoaded ? (Vector)Mouse.GetPosition(this) : default;

        var closed = OpenGroup;

        OpenGroup = null;
        GroupArrangement = null;

        StopTimers();

        // the others fly back out from the group
        Build(from: Arrangement.SlotOf(closed) is { } at ? Geometry.OffsetOf(at) : new Vector(), keep: closed);

        return true;
    }

    // ---------------------------------------------------------------- drawing the buttons

    // Draws the buttons of the menu, or of the open group. When shown, they fly out to their places as the older
    // ring's did: from the middle when the menu opens, from the group's button when a group opens or closes (the
    // button of <paramref name="keep"/> stays where it is).
    private void Build(Vector? from = null, EditMenuItem? keep = null)
    {
        Children.Clear();
        _buttons.Clear();
        _moreButton = null;
        _moreList = null;

        StopAnimation();

        if (Menu.MarksPlace)
            Children.Add(Marker());

        var places = new List<(Button Button, RingSlot Slot, bool Stays)>();

        if (OpenGroup is { } group && GroupArrangement is { } children)
        {
            places.Add((AddButton(group, Arrangement.SlotOf(group)!.Value, isOpen: true), Arrangement.SlotOf(group)!.Value, ReferenceEquals(group, keep)));

            foreach (var place in children.Places)
                places.Add((AddButton(place.Item, place.Slot, isOpen: false), place.Slot, false));

            if (children.MoreSlot is { } more)
                places.Add((AddMore(more), more, false));
        }
        else
        {
            foreach (var place in Arrangement.Places)
                places.Add((AddButton(place.Item, place.Slot, isOpen: false), place.Slot, ReferenceEquals(place.Item, keep)));

            if (Arrangement.MoreSlot is { } more)
                places.Add((AddMore(more), more, false));
        }

        _pill.Visibility = Visibility.Collapsed;

        Children.Add(_pill);

        _lowest = places.Count == 0 ? 0 : places.Max(p => Geometry.OffsetOf(p.Slot).Y);
        _highest = places.Count == 0 ? 0 : places.Min(p => Geometry.OffsetOf(p.Slot).Y);

        if (IsLoaded || from is not null)
            FlyOut(places.Where(p => !p.Stays).Select(p => (p.Button, p.Slot)).ToList(), from ?? new Vector());
    }

    // the lowest and highest middle of a shown button, for the name under the ring
    private double _lowest;
    private double _highest;

    private Storyboard? _animation;

    /// <summary>The buttons are still flying to their places.</summary>
    public bool IsAnimating => _animation is not null;

    private void FlyOut(IReadOnlyList<(Button Button, RingSlot Slot)> buttons, Vector from)
    {
        if (buttons.Count == 0)
            return;

        var storyboard = new Storyboard();

        foreach (var (button, slot) in buttons)
        {
            var to = Geometry.OffsetOf(slot);

            var x = AnimationHelper.CreateElasticAnimation(button, new PropertyPath("(UIElement.RenderTransform).(TranslateTransform.X)"), to.X);
            var y = AnimationHelper.CreateElasticAnimation(button, new PropertyPath("(UIElement.RenderTransform).(TranslateTransform.Y)"), to.Y);

            x.From = from.X;
            y.From = from.Y;

            storyboard.Children.Add(x);
            storyboard.Children.Add(y);
        }

        storyboard.Completed += (s, e) =>
        {
            if (ReferenceEquals(_animation, storyboard))
                _animation = null;
        };

        _animation = storyboard;

        storyboard.Begin();
    }

    private void StopAnimation()
    {
        _animation?.Stop();
        _animation = null;
    }

    private FrameworkElement Marker()
    {
        var marker = new Ellipse { Width = MarkerSize, Height = MarkerSize, StrokeThickness = 1.5, IsHitTestVisible = false };

        marker.SetResourceReference(Shape.StrokeProperty, AccentBrush);

        SetLeft(marker, -MarkerSize / 2);
        SetTop(marker, -MarkerSize / 2);

        return marker;
    }

    // a round button of the older ring (IRI.Maptor.Styles.Button.MapOption): flat, filled, a white rim, a white icon
    // in the middle. Removing actions are red; an open group is white with the icon in the accent colour.
    private Button MakeButton(string? icon, RingSlot slot, bool isDanger, bool isOpen, bool isGroup)
    {
        var content = new Grid();

        var path = new Path { Style = (Style)Resources[PathStyleKey] };

        if (!string.IsNullOrEmpty(icon))
            path.Data = System.Windows.Media.Geometry.Parse(icon);

        if (isOpen)
            path.SetResourceReference(Shape.FillProperty, AccentBrush);

        content.Children.Add(path);

        var at = Geometry.OffsetOf(slot);

        var button = new Button
        {
            Style = (Style)Resources[ButtonStyleKey],
            Content = content,
            Focusable = false,
            RenderTransform = new TranslateTransform(at.X, at.Y),
        };

        if (isDanger)
            button.SetResourceReference(Control.BackgroundProperty, DangerBrush);
        else if (isOpen)
            button.SetResourceReference(Control.BackgroundProperty, OpenBrush);

        // stands on the clicked place and is moved to its own by its transform
        SetLeft(button, -ButtonSize / 2);
        SetTop(button, -ButtonSize / 2);

        Children.Add(button);

        if (isGroup && !isOpen)
            Children.Add(GroupBadge(at, (TranslateTransform)button.RenderTransform));

        return button;
    }

    private const double BadgeSize = 15;

    // The mark of a group, as radial menus show one: a small white disc on the outer rim of the button with a chevron
    // pointing away from the middle, "more this way". It shares the button's transform, so it flies with it.
    private FrameworkElement GroupBadge(Vector at, TranslateTransform transform)
    {
        var angle = at.LengthSquared > 0 ? Math.Atan2(at.Y, at.X) * 180 / Math.PI : 0;

        var chevron = new Path
        {
            Data = System.Windows.Media.Geometry.Parse("M0,0 L3.5,3.5 L0,7"),
            StrokeThickness = 1.8,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(1.5, 0, 0, 0),
            RenderTransformOrigin = new Point(0.3, 0.5),
            RenderTransform = new RotateTransform(angle),
        };

        chevron.SetResourceReference(Shape.StrokeProperty, AccentBrush);

        var disc = new Border
        {
            Width = BadgeSize,
            Height = BadgeSize,
            CornerRadius = new CornerRadius(BadgeSize / 2),
            Background = Brushes.White,
            BorderThickness = new Thickness(1),
            Child = chevron,
            IsHitTestVisible = false,
            RenderTransform = transform,
        };

        disc.SetResourceReference(Border.BorderBrushProperty, AccentBrush);

        // on the rim, on the side away from the middle
        var rim = ButtonSize / 2 - 2;
        var a = angle * Math.PI / 180;

        SetLeft(disc, rim * Math.Cos(a) - BadgeSize / 2);
        SetTop(disc, rim * Math.Sin(a) - BadgeSize / 2);

        return disc;
    }

    private Button AddButton(EditMenuItem item, RingSlot slot, bool isOpen)
    {
        // a group shows the action a click runs
        var shown = item.HasChildren ? Defaults.DefaultOf(item) ?? item : item;

        var button = MakeButton(shown.Icon ?? item.Icon, slot, item.IsDanger, isOpen, item.HasChildren);

        button.MouseEnter += (s, e) =>
        {
            ShowPill(shown.Text);

            if (item.HasChildren && OpenGroup is null && !IsStillAfterClose(item))
                StartOpenTimer(item, button);
        };

        button.MouseLeave += (s, e) =>
        {
            HidePill();

            StopOpenTimer();
        };

        button.Click += (s, e) => Choose(item);

        _buttons[item] = button;

        return button;
    }

    private Button AddMore(RingSlot slot)
    {
        var button = MakeButton(MapOptionsIcon.FromMaterial(PackIconMaterialKind.DotsHorizontal), slot, isDanger: false, isOpen: false, isGroup: false);

        var text = string.IsNullOrEmpty(Menu.MoreText) ? "…" : Menu.MoreText;

        button.MouseEnter += (s, e) => ShowPill(text);

        button.MouseLeave += (s, e) => HidePill();

        button.Click += (s, e) => OpenMore();

        _moreButton = button;

        return button;
    }

    // ---------------------------------------------------------------- the name under the ring

    private void ShowPill(string text)
    {
        _pillText.Text = text;
        _pill.Visibility = Visibility.Visible;

        _pill.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

        var size = _pill.DesiredSize;

        // under the buttons; over them where that would leave the map
        var top = _lowest + ButtonSize / 2 + 6;

        if (_mapSize.Height > 0 && _centre.Y + top + size.Height > _mapSize.Height)
            top = _highest - ButtonSize / 2 - 6 - size.Height;

        var left = -size.Width / 2;

        if (_mapSize.Width > 0)
            left = Math.Max(-_centre.X + 2, Math.Min(left, _mapSize.Width - _centre.X - size.Width - 2));

        SetLeft(_pill, left);
        SetTop(_pill, top);
    }

    private void HidePill() => _pill.Visibility = Visibility.Collapsed;

    // ---------------------------------------------------------------- running an action

    private EditMenuItem? ParentOf(EditMenuItem item)
        => Menu.Items.FirstOrDefault(g => g.Children.Contains(item));

    private void Run(EditMenuItem? group, EditMenuItem action)
    {
        if (group is not null)
            Defaults.Used(group, action);

        StopTimers();

        Closed?.Invoke();

        action.Run?.Invoke();
    }

    private void CloseMore()
    {
        if (_moreList is null)
            return;

        Children.Remove(_moreList);

        _moreList = null;
    }

    // ---------------------------------------------------------------- the timers: rest to open, leave to close

    private void StartOpenTimer(EditMenuItem group, FrameworkElement button)
    {
        StopOpenTimer();

        var timer = new DispatcherTimer { Interval = OpenDelay };

        timer.Tick += (s, e) =>
        {
            timer.Stop();

            if (!ReferenceEquals(_openTimer, timer))
                return;

            _openTimer = null;

            if (button.IsMouseOver)
                Open(group);
        };

        _openTimer = timer;

        timer.Start();
    }

    private void StopOpenTimer()
    {
        _openTimer?.Stop();
        _openTimer = null;
    }

    // while a group is open: when the pointer is well away from the ring (and not on the list of "More") the group
    // closes. The ring has no background, so this is asked of the pointer rather than told by the buttons.
    private void StartLeaveWatch()
    {
        _leaveTimer?.Stop();

        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };

        timer.Tick += (s, e) =>
        {
            if (OpenGroup is null || !IsLoaded)
            {
                timer.Stop();

                return;
            }

            if (_moreList?.IsMouseOver == true)
                return;

            var pointer = (Vector)Mouse.GetPosition(this);

            if (pointer.Length > Geometry.Radius + ButtonSize / 2 + LeaveMargin)
                Back();
        };

        _leaveTimer = timer;

        timer.Start();
    }

    // the pointer has not moved since the group was closed under it
    private bool IsStillAfterClose(EditMenuItem group)
    {
        if (!ReferenceEquals(_closedGroup, group))
            return false;

        if (IsLoaded && ((Vector)Mouse.GetPosition(this) - _closedAt).Length < 1)
            return true;

        _closedGroup = null;

        return false;
    }

    private bool IsPointerOn(RingSlot slot)
        => IsLoaded && ((Vector)Mouse.GetPosition(this) - Geometry.OffsetOf(slot)).Length <= ButtonSize / 2 + 1;

    private void StopTimers()
    {
        StopOpenTimer();

        _leaveTimer?.Stop();
        _leaveTimer = null;
    }
}

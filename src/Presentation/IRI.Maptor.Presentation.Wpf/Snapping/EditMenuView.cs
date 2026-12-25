using System;
using IRI.Maptor.Presentation.Wpf.Controls;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

using IRI.Maptor.Presentation.Core.Localization;
using IRI.Maptor.Presentation.Wpf.Models;

namespace IRI.Maptor.Presentation.Wpf.Snapping;

/// <summary>
/// The right-click menu of an edit as it is shown on the map: Finish and Cancel on top, then a line for each
/// <see cref="EditMenuItem"/> with its icon and name. A line that has others shows an arrow and opens them beside
/// it, under the pointer or on a click. It only shows the menu and calls what a line does; which lines there are is
/// the edit's business, and where the menu stands is the map's.
/// </summary>
public sealed class EditMenuView : StackPanel
{
    private const string SurfaceBrush = "IRI.Maptor.Brushes.OnMap.HandleFill";
    private const string TextBrush = "IRI.Maptor.Brushes.OnMap.Text";
    private const string MutedBrush = "IRI.Maptor.Brushes.Muted";
    private const string BorderBrushKey = "IRI.Maptor.Brushes.Surface.Border";
    private const string HoverBrush = "IRI.Maptor.Brushes.Muted.Fill";
    private const string DangerBrush = "IRI.Maptor.Brushes.Invalid";
    private const string AccentBrush = "MahApps.Brushes.Accent";
    private const string OnAccentBrush = "IRI.Maptor.Brushes.OnAccent.Text";

    private const double RowHeight = 26;

    private readonly Dictionary<EditMenuItem, Border> _rows = new();

    private readonly Border _main;

    // the lines of the line that is open, beside the menu; null while none is
    private Border? _sub;

    private EditMenuItem? _open;

    public EditMenuView(EditMenu menu)
    {
        Menu = menu ?? throw new ArgumentNullException(nameof(menu));

        Orientation = Orientation.Horizontal;

        FlowDirection = LocalizationManager.Instance.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

        var rows = new StackPanel();

        if (menu.Finish is not null || menu.Cancel is not null)
        {
            var top = new Grid { Margin = new Thickness(2, 2, 2, 4) };

            top.ColumnDefinitions.Add(new ColumnDefinition());
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            top.ColumnDefinitions.Add(new ColumnDefinition());

            FinishButton = TopButton(menu.FinishText, isPrimary: true, menu.Finish);
            CancelButton = TopButton(menu.CancelText, isPrimary: false, menu.Cancel);

            Grid.SetColumn(CancelButton, 2);

            top.Children.Add(FinishButton);
            top.Children.Add(CancelButton);

            rows.Children.Add(top);

            if (menu.Items.Count > 0)
                rows.Children.Add(Divider());
        }

        AddRows(rows, menu.Items, isSub: false);

        _main = Panel(rows);

        Children.Add(_main);

        // a press on the menu is the menu's: it must not start a pan or reach the vertex under it
        MouseLeftButtonDown += (s, e) => e.Handled = true;
        MouseRightButtonUp += (s, e) => e.Handled = true;
    }

    public EditMenu Menu { get; }

    /// <summary>The menu is done with: a line was chosen. The map takes it away.</summary>
    public Action? Closed;

    public FrameworkElement? FinishButton { get; }

    public FrameworkElement? CancelButton { get; }

    /// <summary>The line of an item, once it is shown (a line of an item that is not open has none); for tests.</summary>
    public FrameworkElement? RowOf(EditMenuItem item) => _rows.TryGetValue(item, out var row) ? row : null;

    /// <summary>The item whose lines are open beside the menu; null when none is.</summary>
    public EditMenuItem? OpenItem => _open;

    /// <summary>Does what a click on the line of <paramref name="item"/> does: opens its lines, or closes the menu and runs it.</summary>
    public void Choose(EditMenuItem item)
    {
        if (item.HasChildren)
        {
            Open(item);

            return;
        }

        Closed?.Invoke();

        item.Run?.Invoke();
    }

    // ---------------------------------------------------------------- the parts of the menu

    private static Border Panel(UIElement content)
    {
        var panel = new Border
        {
            Child = content,
            Padding = new Thickness(4),
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Top,
            MinWidth = 150,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 10, ShadowDepth = 2, Opacity = .22, Direction = 270 },
        };

        panel.SetResourceReference(Border.BackgroundProperty, SurfaceBrush);
        panel.SetResourceReference(Border.BorderBrushProperty, BorderBrushKey);

        return panel;
    }

    private static FrameworkElement Divider()
    {
        var line = new Border { Height = 1, Margin = new Thickness(2, 3, 2, 3) };

        line.SetResourceReference(Border.BackgroundProperty, BorderBrushKey);

        return line;
    }

    private Border TopButton(string text, bool isPrimary, Action? run)
    {
        var caption = new TextBlock { Text = text, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

        var button = new Border
        {
            Child = caption,
            Height = RowHeight,
            Padding = new Thickness(10, 0, 10, 0),
            CornerRadius = new CornerRadius(4),
            Cursor = Cursors.Hand,
        };

        button.SetResourceReference(Border.BackgroundProperty, isPrimary ? AccentBrush : HoverBrush);
        caption.SetResourceReference(TextBlock.ForegroundProperty, isPrimary ? OnAccentBrush : TextBrush);

        button.MouseLeftButtonUp += (s, e) =>
        {
            e.Handled = true;

            Closed?.Invoke();

            run?.Invoke();
        };

        return button;
    }

    private void AddRows(StackPanel rows, IReadOnlyList<EditMenuItem> items, bool isSub)
    {
        foreach (var item in items)
        {
            if (item.StartsGroup && rows.Children.Count > 0)
                rows.Children.Add(Divider());

            rows.Children.Add(Row(item, isSub));
        }
    }

    private Border Row(EditMenuItem item, bool isSub)
    {
        var ink = item.IsDanger ? DangerBrush : TextBrush;

        var content = new DockPanel { LastChildFill = true };

        if (item.HasChildren)
        {
            // points the way the lines open: mirrored with the menu in a right-to-left language
            var arrow = new MaptorIcon { Kind = MaptorIconKind.OpenSubmenu, Width = 10, Height = 10, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };

            arrow.SetResourceReference(MaptorIcon.ForegroundProperty, MutedBrush);

            DockPanel.SetDock(arrow, Dock.Right);

            content.Children.Add(arrow);
        }

        // the icon keeps its place when a line has none, so the names line up
        FrameworkElement icon = item.IconKind != MaptorIconKind.None
            ? new MaptorIcon { Kind = item.IconKind }
            : new Path { Data = string.IsNullOrEmpty(item.Icon) ? null : Geometry.Parse(item.Icon),
                         Stretch = Stretch.Uniform, FlowDirection = FlowDirection.LeftToRight };

        icon.Width = icon.Height = 14;
        icon.VerticalAlignment = VerticalAlignment.Center;
        icon.Margin = new Thickness(0, 0, 8, 0);
        icon.SetResourceReference(icon is MaptorIcon ? MaptorIcon.ForegroundProperty : Shape.FillProperty, ink);

        DockPanel.SetDock(icon, Dock.Left);

        content.Children.Add(icon);

        var name = new TextBlock { Text = item.Text, VerticalAlignment = VerticalAlignment.Center };

        name.SetResourceReference(TextBlock.ForegroundProperty, ink);

        content.Children.Add(name);

        var row = new Border
        {
            Child = content,
            Height = RowHeight,
            Padding = new Thickness(8, 0, 8, 0),
            CornerRadius = new CornerRadius(4),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
        };

        row.MouseEnter += (s, e) =>
        {
            row.SetResourceReference(Border.BackgroundProperty, HoverBrush);

            // on a line of the menu itself: its lines open, and the lines of another close
            if (!isSub)
                Settle(item, row);
        };

        row.MouseLeave += (s, e) =>
        {
            if (!ReferenceEquals(_open, item))
                row.Background = Brushes.Transparent;
        };

        row.MouseLeftButtonUp += (s, e) =>
        {
            e.Handled = true;

            Choose(item);
        };

        _rows[item] = row;

        return row;
    }

    // How long the pointer may be on another line before the open lines close: the way from a line to the lines it
    // opened is often a slant across the line below.
    private static readonly TimeSpan CrossingTime = TimeSpan.FromMilliseconds(350);

    private System.Windows.Threading.DispatcherTimer? _settle;

    // The pointer came onto a line of the menu itself. With nothing open it takes effect at once; with the lines of
    // another line open, only if the pointer is still on this line a moment later.
    private void Settle(EditMenuItem item, Border row)
    {
        _settle?.Stop();
        _settle = null;

        if (_open is null || ReferenceEquals(_open, item))
        {
            if (item.HasChildren)
                Open(item);

            return;
        }

        var timer = new System.Windows.Threading.DispatcherTimer { Interval = CrossingTime };

        timer.Tick += (s, e) =>
        {
            timer.Stop();

            if (!ReferenceEquals(_settle, timer))
                return;

            _settle = null;

            if (!row.IsMouseOver)
                return;

            if (item.HasChildren)
                Open(item);
            else
                CloseSub();
        };

        _settle = timer;

        timer.Start();
    }

    private void Open(EditMenuItem item)
    {
        if (ReferenceEquals(_open, item) || !_rows.TryGetValue(item, out var row))
            return;

        CloseSub();

        var rows = new StackPanel();

        AddRows(rows, item.Children, isSub: true);

        _sub = Panel(rows);

        // beside the menu, level with the line that opened it
        var top = row.IsLoaded ? row.TranslatePoint(new Point(0, 0), _main).Y - 4 : 0;

        _sub.Margin = new Thickness(2, Math.Max(0, top), 0, 0);

        _open = item;

        row.SetResourceReference(Border.BackgroundProperty, HoverBrush);

        Children.Add(_sub);
    }

    private void CloseSub()
    {
        if (_sub is null)
            return;

        Children.Remove(_sub);

        if (_open is not null)
        {
            foreach (var child in _open.Children)
                _rows.Remove(child);

            if (_rows.TryGetValue(_open, out var row) && !row.IsMouseOver)
                row.Background = Brushes.Transparent;
        }

        _sub = null;

        _open = null;
    }
}

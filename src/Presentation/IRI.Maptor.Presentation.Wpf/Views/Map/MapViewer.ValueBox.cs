using System;
using System.Windows;
using System.Windows.Controls;

using IRI.Maptor.Extensions;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Snapping;

using sb = IRI.Maptor.Core.Common.Primitives;

namespace IRI.Maptor.Presentation.Wpf.Controls;

// Putting a MapValueBox (the distance of an offset, the angle of a turn) on the map and taking it away again. The
// box is above the map and the marks, takes the mouse only on itself, and stays where it is put (or dragged to)
// while the map pans.
public partial class MapViewer
{
    /// <summary>Puts the box beside <paramref name="anchor"/> (Web Mercator), clear of the edge of the edited shape there.</summary>
    private void PutValueBox(MapValueBox box, EditableFeatureLayer layer, sb.Point anchor)
    {
        var screen = MapToScreen(anchor.AsWpfPoint());

        var edge = layer.FindEdge(anchor, double.MaxValue, -1);

        box.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

        var (left, top) = PlaceBeside(screen, box.DesiredSize,
            edge is { } e1 ? MapToScreen(e1.Start.AsWpfPoint()) : screen,
            edge is { } e2 ? MapToScreen(e2.End.AsWpfPoint()) : screen);

        // on whole pixels: the text of the box stays sharp
        Canvas.SetLeft(box, Math.Round(left));
        Canvas.SetTop(box, Math.Round(top));

        box.RenderTransform = box.DragOffset;

        this.menuOverlay.Children.Add(box);
    }

    private void RemoveValueBox(MapValueBox box)
    {
        var hadFocus = box.IsKeyboardFocusWithin;

        this.menuOverlay.Children.Remove(box);

        // the keys go back to the map: with the focus left nowhere, its window would get none (Ctrl+Z, Esc)
        if (hadFocus && !this.Focus())
            Window.GetWindow(this)?.Focus();
    }
}

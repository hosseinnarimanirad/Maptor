using System;
using System.Windows.Threading;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Presentation.Wpf.Controls;
using IRI.Maptor.Presentation.Wpf.ViewModels;

namespace IRI.Maptor.Samples.Wpf.Gallery.Shell;

/// <summary>
/// Keeps a made-up scene in view. A zoom fits the scene to the size the map has at that moment; until the user moves
/// the map or clicks on it, the scene is fitted again whenever that size changes (the window, a side column, a layout
/// that settles late). The exact extent is shown, not the nearest tile level, as there are no tiles to stay sharp for.
/// </summary>
public sealed class SceneFit
{
    private readonly MapViewer _map;
    private readonly MapViewModelBase _presenter;
    private readonly BoundingBox _extent;

    // one fit after a burst of size changes (a window being dragged wider)
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(150) };

    private bool _keepInView = true;

    public SceneFit(MapViewer map, MapViewModelBase presenter, BoundingBox extent)
    {
        _map = map;
        _presenter = presenter;
        _extent = extent;

        _timer.Tick += (_, _) =>
        {
            _timer.Stop();
            Fit();
        };

        map.SizeChanged += (_, _) =>
        {
            if (_keepInView)
            {
                _timer.Stop();
                _timer.Start();
            }
        };

        map.PreviewMouseDown += (_, _) => _keepInView = false;
        map.PreviewMouseWheel += (_, _) => _keepInView = false;

        Fit();
    }

    /// <summary>Back to the whole scene, and kept in view again.</summary>
    public void Reset()
    {
        _keepInView = true;

        Fit();
    }

    private void Fit()
    {
        if (_map.ActualWidth > 0 && _map.ActualHeight > 0)
            _presenter.ZoomToExtent(_extent, isExactExtent: true, isNewExtent: true);
    }
}

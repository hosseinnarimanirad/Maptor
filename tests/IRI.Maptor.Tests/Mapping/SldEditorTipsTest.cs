using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

using IRI.Maptor.Presentation.Wpf.Controls;
using IRI.Maptor.Presentation.Wpf.Controls.Symbology.Sld;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Presentation.Wpf.ViewModels.Symbology;
using IRI.Maptor.Tests.Common;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// The tips of the SLD editor's symbol views: the Line view's Pattern and Ends and corners tips open the guide on their
/// subheadings and the pattern examples fill the box; the geometry property of every symbol view sits in the Advanced
/// fold, closed unless the style names one. Each view is shown off-screen in a small window, never on screen.
/// </summary>
[Collection(WpfCollection.Name)]
public class SldEditorTipsTest
{
    private const string Guide = "/IRI.Maptor.Presentation.Wpf;component/Guides/Symbology";

    private const string MaptorAll = "pack://application:,,,/IRI.Maptor.Presentation.Wpf;component/Assets/Maptor.All.xaml";

    // the view is built on the test's UI thread, then shown and handed to body
    internal static void Show(Func<FrameworkElement> build, Action<FrameworkElement> body)
    {
        WpfTestHost.Run(() =>
        {
            WpfTestHost.EnsureMahAppsResources();

            // every test runs on a thread of its own: shared dictionaries built on an earlier one cannot be used here
            var cache = typeof(IRI.Maptor.Presentation.Wpf.Helpers.SharedResourceDictionary)
                .GetField("_cache", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
                .GetValue(null) as System.Collections.IDictionary;

            lock (cache!)
                cache.Clear();

            // the design tokens and styles, as the applications merge them, built on this thread
            var merged = Application.Current.Resources.MergedDictionaries;

            foreach (var old in merged.Where(d => d.Source?.OriginalString == MaptorAll).ToList())
                merged.Remove(old);

            merged.Add(new ResourceDictionary { Source = new Uri(MaptorAll, UriKind.Absolute) });

            if (!Application.Current.Resources.Contains("iranSans"))
                Application.Current.Resources["iranSans"] = new FontFamily("Segoe UI");

            var view = build();

            var window = new Window
            {
                Content = view,
                Width = 520,
                Height = 700,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -10000,
                Top = -10000,
                ShowInTaskbar = false,
                ShowActivated = false,
            };

            try
            {
                window.Show();

                window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);

                body(view);
            }
            finally
            {
                window.Close();
            }
        });
    }

    internal static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);

            if (child is T match)
                yield return match;

            foreach (var deeper in Descendants<T>(child))
                yield return deeper;
        }
    }

    private static IEnumerable<T> LogicalDescendants<T>(DependencyObject root) where T : DependencyObject
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is T match)
                yield return match;

            foreach (var deeper in LogicalDescendants<T>(child))
                yield return deeper;
        }
    }

    [Fact]
    public void LineView_PatternAndEndsTips_OpenTheirGuideSubheadings_AndExamplesFillThePattern()
    {
        LineSymbolizerViewModel vm = null!;

        Show(() => new LineSymbolizerView { DataContext = vm = new LineSymbolizerViewModel() }, view =>
        {
            var tips = Descendants<InfoTip>(view).ToList();

            Assert.Equal(new[] { "LinePattern", "LineEnds" }, tips.Select(t => t.GuideSection));
            Assert.All(tips, t => Assert.Equal(Guide, t.GuideSource));
            Assert.All(tips, t => Assert.False(string.IsNullOrWhiteSpace(t.Title)));
            Assert.All(tips, t => Assert.False(string.IsNullOrWhiteSpace(t.Text)));

            var examples = tips[0].Examples!.Cast<InfoTipExample>().ToList();

            Assert.Equal(new[] { "8 4", "2 4", "10 4 2 4", "8 4 2 1" }, examples.Select(e => e.Value));
            Assert.All(examples, e => Assert.False(string.IsNullOrWhiteSpace(e.Label)));

            // what a click on an example does
            Assert.Same(vm.SetDashArrayCommand, tips[0].ExampleCommand);

            tips[0].ExampleCommand!.Execute("8 4 2 1");

            Assert.Equal("8 4 2 1", vm.DashArray);

            // every example shows what it looks like; the Ends tip is pictures to look at, not to click
            var ends = tips[1].Examples!.Cast<InfoTipExample>().ToList();

            Assert.Equal(5, ends.Count);
            Assert.Null(tips[1].ExampleCommand);

            var pictures = examples.Concat(ends).Select(e => e.Picture).ToList();

            Assert.All(pictures, p => Assert.NotNull(p));
            Assert.All(ends, e => Assert.False(string.IsNullOrWhiteSpace(e.Label)));

            SavePictures("tip-pattern", examples);
            SavePictures("tip-ends", ends);
        });
    }

    [Fact]
    public void AddASymbolTip_HoldsTheOrderHint_AndThePictureOfALineWithAnEdge()
    {
        static SldEditorViewModel Editor()
        {
            var editor = new SldEditorViewModel { LayerName = "roads" };
            var rule = new RuleViewModel { Title = "Roads" };

            editor.Rules.Add(rule);
            editor.SelectedRule = rule;

            return editor;
        }

        Show(() => new SldEditorView { DataContext = Editor() }, view =>
        {
            var tip = Descendants<InfoTip>(view).Single(t => t.GuideSection == "Idea");

            Assert.Equal(Guide, tip.GuideSource);
            Assert.False(string.IsNullOrWhiteSpace(tip.Footer));

            var example = Assert.Single(tip.Examples!.Cast<InfoTipExample>());

            Assert.NotNull(example.Picture);

            SavePictures("tip-add", new[] { example });
        });
    }

    // with MAPTOR_SYMBOLOGY_FIGURES set (as for SymbologyGuideTest), the tips' pictures are written there too
    private static void SavePictures(string name, IEnumerable<InfoTipExample> examples)
    {
        var folder = Environment.GetEnvironmentVariable("MAPTOR_SYMBOLOGY_FIGURES");

        if (string.IsNullOrWhiteSpace(folder))
            return;

        System.IO.Directory.CreateDirectory(folder);

        int i = 0;

        foreach (var example in examples)
        {
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create((System.Windows.Media.Imaging.BitmapSource)example.Picture!));

            using var stream = System.IO.File.Create(System.IO.Path.Combine(folder, $"{name}-{i++}.png"));
            encoder.Save(stream);
        }
    }

    public static TheoryData<string> SymbolViews => new() { "Line", "Polygon", "Point", "Text" };

    private static FrameworkElement Build(string kind, string? geometryProperty)
    {
        SymbolizerViewModelBase model = kind switch
        {
            "Line" => new LineSymbolizerViewModel(),
            "Polygon" => new PolygonSymbolizerViewModel(),
            "Point" => new PointSymbolizerViewModel(),
            _ => new TextSymbolizerViewModel(),
        };

        model.GeometryPropertyName = geometryProperty!;

        FrameworkElement view = kind switch
        {
            "Line" => new LineSymbolizerView(),
            "Polygon" => new PolygonSymbolizerView(),
            "Point" => new PointSymbolizerView(),
            _ => new TextSymbolizerView(),
        };

        view.DataContext = model;

        return view;
    }

    [Theory]
    [MemberData(nameof(SymbolViews))]
    public void GeometryProperty_IsInTheAdvancedFold_ClosedWhenEmpty(string kind)
    {
        Show(() => Build(kind, null), view =>
        {
            var fold = Assert.Single(Descendants<Expander>(view));

            Assert.False(fold.IsExpanded);
            Assert.False(string.IsNullOrWhiteSpace(fold.Header as string));

            // the geometry box is inside the fold (its content is built only when it opens) and not on screen while closed
            var box = LogicalDescendants<TextBox>(fold).Single(t => t.GetBindingExpression(TextBox.TextProperty)?.ParentBinding.Path.Path == "GeometryPropertyName");

            Assert.False(box.IsVisible);

            fold.IsExpanded = true;
            fold.UpdateLayout();

            Assert.True(box.IsVisible);
        });
    }

    [Theory]
    [MemberData(nameof(SymbolViews))]
    public void GeometryProperty_FoldStartsOpen_WhenTheStyleNamesOne(string kind)
    {
        Show(() => Build(kind, "the_geom"), view => Assert.True(Assert.Single(Descendants<Expander>(view)).IsExpanded));
    }
}

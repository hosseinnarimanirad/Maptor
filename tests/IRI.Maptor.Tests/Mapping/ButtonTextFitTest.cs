using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

using IRI.Maptor.Tests.Common;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// The text of the shared button styles (Controls.Button.xaml) is not cut at the button's fixed height in IRANSans,
/// whose lines are much taller (1.7 em) than those of the Latin font. Laid out off-screen, never shown.
/// </summary>
[Collection(WpfCollection.Name)]
public class ButtonTextFitTest
{
    [Theory]
    [InlineData("IRI.Maptor.Styles.Button.Primary")]
    [InlineData("IRI.Maptor.Styles.Button.Secondary")]
    [InlineData("IRI.Maptor.Styles.Button.Primary.Large")]
    [InlineData("IRI.Maptor.Styles.Button.Secondary.Large")]
    [InlineData("IRI.Maptor.Styles.Button.Primary.Small")]
    [InlineData("IRI.Maptor.Styles.Button.Secondary.Small")]
    [InlineData("IRI.Maptor.Styles.Button.Dialogs.Primary")]
    [InlineData("IRI.Maptor.Styles.Button.Dialogs.Secondary")]
    public void PersianText_IsNotCut(string styleKey)
    {
        WpfTestHost.Run(() =>
        {
            WpfTestHost.EnsureMahAppsResources();

            var styles = Load("Assets/Styles/Controls.All.xaml");
            var font = (FontFamily)Load("Assets/IRI.Maptor.Fonts.xaml")["iranSans"];

            var button = new Button { Style = (Style)styles[styleKey], FontFamily = font, Content = "پیش‌فرض" };

            var host = new Grid { Width = 300, Height = 100 };
            host.Resources.MergedDictionaries.Add(styles);
            host.Children.Add(button);
            host.Measure(new Size(300, 100));
            host.Arrange(new Rect(0, 0, 300, 100));
            host.UpdateLayout();

            int texts = 0;

            foreach (var element in Descendants(button))
            {
                Assert.True(LayoutInformation.GetLayoutClip(element) is null,
                    $"{element.GetType().Name} is cut: button {button.ActualHeight} px, font {button.FontSize}, padding {button.Padding}");

                if (element is TextBlock or AccessText)
                    texts++;
            }

            Assert.True(texts > 0);
        });
    }

    private static ResourceDictionary Load(string path) => new()
    {
        Source = new Uri("pack://application:,,,/IRI.Maptor.Presentation.Wpf;component/" + path, UriKind.Absolute)
    };

    private static IEnumerable<FrameworkElement> Descendants(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);

            if (child is FrameworkElement element)
                yield return element;

            foreach (var inner in Descendants(child))
                yield return inner;
        }
    }
}

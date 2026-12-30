using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

using IRI.Maptor.Core.Common.Services;
using IRI.Maptor.Presentation.Core.Data;
using IRI.Maptor.Presentation.Core.Models.MapText;
using IRI.Maptor.Presentation.Wpf.Helpers;
using IRI.Maptor.Presentation.Wpf.ViewModels;
using IRI.Maptor.Presentation.Wpf.ViewModels.Map;
using IRI.Maptor.Tests.Common;

using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// A new text on the map starts with the style the user last gave any text, and that style is kept in the map
/// settings, so an application that saves them still has it in the next run.
/// </summary>
[Collection(WpfCollection.Name)]
public class LastTextStyleTest
{
    private static readonly string[] Saved = [nameof(IMapSettings.Text_LastStyle)];

    private static void Restyle(TextboxMarkerViewModel text)
    {
        text.Formatting_FontFamilyName = "Arial";
        text.Formatting_FontSize = 24;
        text.Formatting_IsBold = true;
        text.Formatting_FlowDirection = FlowDirection.LeftToRight;
        text.Formatting_Alignment = TextAlignment.Center;
        text.Formatting_TextColor = Colors.White;
        text.SelectedBackgroundChoice = TextboxMarkerViewModel.BackgroundChoices[3];
        text.Formatting_Rotation = 30;
        text.Formatting_TextWidth = 200;
    }

    private static void Wait(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };

        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();

        Dispatcher.PushFrame(frame);
    }

    [Fact]
    public void AChangedStyle_IsCurrentAtOnce_AndSavedOnceAfterAPause()
    {
        WpfTestHost.Run(() =>
        {
            var settings = new Presentation.Wpf.Models.Settings.MapSettingsModel(new MapSettings());
            var saves = 0;
            settings.PropertyChanged += (_, _) => saves++;

            var last = new LastTextStyle(() => settings);
            var text = new TextboxMarkerViewModel();

            last.Watch(text);
            Assert.Null(last.Current);

            Restyle(text);

            Assert.Equal(text.ToStyle(), last.Current);
            Assert.Equal(0, saves);

            Wait(800);

            Assert.Equal(1, saves);
            Assert.Equal(text.ToStyle(), settings.Text_LastStyle);
        });
    }

    [Fact]
    public void Typing_AndTheStyleATextCameWith_AreNotRemembered()
    {
        WpfTestHost.Run(() =>
        {
            var last = new LastTextStyle(() => null);
            var text = new TextboxMarkerViewModel();
            Restyle(text);

            last.Watch(text);

            text.LabelValue = "text";
            text.Formatting_FontSize = text.Formatting_FontSize;

            Assert.Null(last.Current);
        });
    }

    [Fact]
    public void TheLastChangeOfAnyText_Wins()
    {
        WpfTestHost.Run(() =>
        {
            var last = new LastTextStyle(() => null);
            var older = new TextboxMarkerViewModel();
            var newer = new TextboxMarkerViewModel();

            last.Watch(older);
            last.Watch(newer);

            newer.Formatting_FontSize = 48;
            older.Formatting_FontSize = 9;

            Assert.Equal(9, last.Current!.FontSize);
        });
    }

    [Fact]
    public void TheStyle_SurvivesSavingAndReadingTheSettings()
    {
        WpfTestHost.Run(() =>
        {
            var text = new TextboxMarkerViewModel();
            Restyle(text);

            var json = SettingsPersistenceHelper.SerializeFiltered<IMapSettings>(new MapSettings { Text_LastStyle = text.ToStyle() }, Saved);

            var read = new MapSettings();
            SettingsPersistenceHelper.DeserializeAndMerge(json, read, Saved);

            var next = new TextboxMarkerViewModel();
            next.ApplyStyle(read.Text_LastStyle!);

            Assert.Equal(text.ToStyle(), next.ToStyle());

            // settings saved before this one existed
            SettingsPersistenceHelper.DeserializeAndMerge("{}", read, Saved);
            Assert.Null(read.Text_LastStyle);
        });
    }

    private sealed class TestMap : MapViewModelBase
    {
        public Task AddText() => AddTextToMap();
    }

    [Fact]
    public void ANewTextOnTheMap_StartsWithTheSavedStyle_AndThenWithTheLastChange()
    {
        WpfTestHost.Run(() =>
        {
            WpfTestHost.EnsureMahAppsResources();

            var saved = new MapTextStyle { FontFamilyName = "Arial", FontSize = 24, TextColor = "#FFFFFFFF", Rotation = 30 };

            var map = new TestMap();
            map.InitializeSettings(null, null, new MapSettings { Text_LastStyle = saved }, null);
            map.RequestGetPoint = () => Task.FromResult(ResponseFactory.Create(new Point(10, 50)));

            TextboxMarkerViewModel Add()
            {
                Assert.True(map.AddText().IsCompletedSuccessfully);
                return map.DrawingItems[0].GetTextLabels().Single().ViewModel;
            }

            var first = Add();
            Assert.Equal(saved, first.ToStyle());

            first.Formatting_IsBold = true;

            Assert.Equal(saved with { IsBold = true }, Add().ToStyle());
        });
    }
}

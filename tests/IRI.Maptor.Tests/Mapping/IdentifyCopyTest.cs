using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Wpf.Helpers;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.ViewModels.Identify;
using IRI.Maptor.Tests.Common;

using Xunit;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>Copying from the identify window: numbers plain (no separators, Latin digits), and "Copy Id" only for a data feature.</summary>
[Collection(WpfCollection.Name)]
public class IdentifyCopyTest
{
    private static Feature<Point> Feature(Dictionary<string, object> attributes)
    {
        var feature = Geometry<Point>.Create(10, 20, SridHelper.WebMercator).AsFeature();
        feature.Attributes = attributes;
        return feature;
    }

    [Fact]
    public void ANumber_IsCopiedPlain_InEveryCulture()
    {
        var before = Thread.CurrentThread.CurrentCulture;

        try
        {
            foreach (var culture in new[] { "en-US", "fa-IR", "de-DE" })
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo(culture);

                var rows = IdentifyAttributeHelper.BuildRows(Feature(new() { ["code"] = 180123, ["length"] = 1234.5, ["count"] = 7L }), null);

                Assert.Equal("180123", rows.Single(r => r.Name == "code").CopyText);
                Assert.Equal("1234.5", rows.Single(r => r.Name == "length").CopyText);
                Assert.Equal("7", rows.Single(r => r.Name == "count").CopyText);
            }
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = before;
        }
    }

    [Fact]
    public void TextDatesAndNulls_AreCopiedAsShown()
    {
        var date = new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc);
        var rows = IdentifyAttributeHelper.BuildRows(Feature(new() { ["name"] = "BUS 1,2", ["when"] = date, ["empty"] = DBNull.Value }), null);

        Assert.Equal("BUS 1,2", rows.Single(r => r.Name == "name").CopyText);
        Assert.Equal(rows.Single(r => r.Name == "when").DisplayText, rows.Single(r => r.Name == "when").CopyText);
        Assert.Equal(string.Empty, rows.Single(r => r.Name == "empty").CopyText);
    }

    [Fact]
    public void CopyAll_UsesThePlainValues()
    {
        WpfTestHost.Run(() =>
        {
            var layer = DrawingItemLayer.Create("lines", Feature(new() { ["code"] = 180123 }), [])!;
            var viewModel = new IdentifyResultsViewModel();

            viewModel.Update(new Point(10, 20), [(layer, FeatureSet<Point>.Create("lines", [layer.Feature!]))], []);

            Assert.Contains("\t180123", IdentifyResultsViewModel.BuildAttributesText(viewModel.SelectedFeature!));
        });
    }

    [Fact]
    public void CopyId_IsOfferedForADataFeature_NotForADrawingOrALayer()
    {
        WpfTestHost.Run(() =>
        {
            var data = DrawingItemLayer.Create("lines", Feature(new()), [])!;
            var drawing = DrawingItemLayer.Create("sketch", Feature(new()), [])!;
            var viewModel = new IdentifyResultsViewModel();

            viewModel.Update(new Point(10, 20), [(data, FeatureSet<Point>.Create("lines", [data.Feature!]))], [drawing]);

            Assert.Null(viewModel.SelectedFeature!.Drawing);
            Assert.True(viewModel.CopyIdCommand.CanExecute(null));

            viewModel.Layers[1].Features[0].IsSelected = true;
            Assert.NotNull(viewModel.SelectedFeature?.Drawing);
            Assert.False(viewModel.CopyIdCommand.CanExecute(null));

            viewModel.Layers[0].IsSelected = true;
            Assert.False(viewModel.CopyIdCommand.CanExecute(null));
        });
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

using IRI.Maptor.Core.Common.Services;
using IRI.Maptor.Core.Spatial.Dtos;
using IRI.Maptor.Core.Spatial.Importing;
using IRI.Maptor.Core.Versioning;
using IRI.Maptor.Presentation.Core.Localization;
using IRI.Maptor.Presentation.Wpf.Controls.LayerSettingsAdmin;
using IRI.Maptor.Presentation.Wpf.Models.LayerSettingsAdmin;
using IRI.Maptor.Presentation.Wpf.Services;
using IRI.Maptor.Presentation.Wpf.ViewModels.LayerSettingsAdmin;
using IRI.Maptor.Presentation.Wpf.ViewModels.Versioning;
using IRI.Maptor.Tests.Common;

using Xunit;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>The versioning switch of the layer-settings admin window, on made-up layers.</summary>
[Collection(WpfCollection.Name)]
public class ServerLayerSettingsVersioningTest
{
    private const int Roads = 2, Parks = 3, Notes = 4;

    [Fact]
    public async Task Load_GivesTheSwitchToRegisteredLayersOnly()
    {
        var server = new FakeServer();
        var viewModel = await OpenAsync(server);

        Assert.True(Item(viewModel, Roads).HasVersioning);
        Assert.True(Item(viewModel, Roads).IsVersioned);
        Assert.False(Item(viewModel, Parks).IsVersioned);

        Assert.False(Item(viewModel, Notes).HasVersioning);
        Assert.False(viewModel.Items.Single(i => i.IsGroup).HasVersioning);

        Assert.False(viewModel.HasChanges);
    }

    [Fact]
    public async Task Save_SendsTheSwitchAlone_AndItBecomesTheBaseline()
    {
        var server = new FakeServer();
        var viewModel = await OpenAsync(server);
        var parks = Item(viewModel, Parks);

        parks.IsVersioned = true;

        Assert.True(viewModel.CanSave);
        Assert.False(parks.HasValueChanges);

        Assert.True(await viewModel.SaveAsync());

        Assert.Equal(new[] { "versioning Parks True" }, server.Calls);
        Assert.False(viewModel.HasChanges);
        Assert.True(viewModel.HasSavedChanges);
    }

    [Fact]
    public async Task RefusedSwitch_ShowsTheReason_WhileTheOtherChangesAreSaved()
    {
        var server = new FakeServer { SwitchRefusal = "3 waiting" };
        var viewModel = await OpenAsync(server);
        var roads = Item(viewModel, Roads);

        roads.IsVersioned = false;
        roads.Title = "Streets";
        Item(viewModel, Parks).Title = "Gardens";

        Assert.False(await viewModel.SaveAsync());

        Assert.Equal("Streets", server.Rows.Single(r => r.Id == Roads).Title);
        Assert.Equal("Gardens", server.Rows.Single(r => r.Id == Parks).Title);

        Assert.Equal("3 waiting", roads.ServerMessage);
        Assert.False(roads.HasValueChanges);
        Assert.True(roads.IsVersioningChanged);
        Assert.True(viewModel.ResultIsError);
        Assert.True(viewModel.HasSavedChanges);

        // accepted later: the old reason goes away
        server.SwitchRefusal = null;

        Assert.True(await viewModel.SaveAsync());
        Assert.False(roads.HasServerMessage);
        Assert.False(viewModel.HasChanges);
    }

    [Fact]
    public async Task Revert_PutsTheSwitchBack()
    {
        var viewModel = await OpenAsync(new FakeServer());
        var roads = Item(viewModel, Roads);

        roads.IsVersioned = false;
        Assert.True(roads.IsDirty);

        roads.Revert();

        Assert.True(roads.IsVersioned);
        Assert.False(roads.IsDirty);
    }

    [Fact]
    public async Task TwoRowsOfOneTable_FollowOneSwitch()
    {
        var server = new FakeServer();
        server.Rows.Add(Layer(5, "Parks again", "parks"));

        var viewModel = await OpenAsync(server);

        Item(viewModel, Parks).IsVersioned = true;
        Item(viewModel, 5).IsVersioned = true;

        Assert.True(await viewModel.SaveAsync());

        Assert.Single(server.Calls);
        Assert.True(Item(viewModel, 5).IsVersioned);
        Assert.False(viewModel.HasChanges);
    }

    [Fact]
    public async Task UnreadableRegistry_LeavesTheOtherSettingsUsable()
    {
        var server = new FakeServer { RegistryError = "no registry" };
        var viewModel = await OpenAsync(server);

        Assert.True(viewModel.IsLoaded);
        Assert.False(viewModel.HasLoadError);
        Assert.Equal("no registry", viewModel.ResultMessage);
        Assert.DoesNotContain(viewModel.Items, i => i.HasVersioning);
    }

    [Fact]
    public void ErrorText_FillsTheCountIn()
    {
        var text = VersioningErrorText.Describe(
            new ProblemDetails { Status = 409, Detail = VersioningException.ResourceKeyPrefix + "HasWaitingProposals", Parameters = new object[] { 7 } }, "fallback");

        Assert.Contains("7", text);
        Assert.DoesNotContain("{0}", text);

        Assert.Equal("fallback", VersioningErrorText.Describe(null, "fallback"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void View_ShowsTheSwitch_EnabledOnlyForWhoMaySwitch(bool canSwitch)
    {
        WpfTestHost.Run(() =>
        {
            WpfTestHost.EnsureMahAppsResources();

            // the fake answers at once, so nothing is left to await
            var viewModel = OpenAsync(new FakeServer(), canSwitch).GetAwaiter().GetResult();

            var view = new ServerLayerSettingsView { DataContext = viewModel };

            var window = new Window
            {
                Content = view,
                Width = 1000,
                Height = 700,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -10000,
                Top = -10000,
                ShowInTaskbar = false,
                ShowActivated = false,
            };

            var errors = new StringWriter();
            var listener = new TextWriterTraceListener(errors);
            var source = PresentationTraceSources.DataBindingSource;
            var level = source.Switch.Level;

            source.Listeners.Add(listener);
            source.Switch.Level = SourceLevels.Error;

            try
            {
                window.Show();

                viewModel.SelectedItem = Item(viewModel, Roads);
                Settle(window);

                var tabs = Descendants(view).OfType<TabControl>().First();
                tabs.SelectedItem = tabs.Items.OfType<TabItem>().Single(t => Equals(t.Header, LocalizationManager.Instance["serverLayerSettings_tab_loading"]));
                Settle(window);

                var check = (CheckBox)ById(view, "layerIsVersioned");

                Assert.True(ById(view, "layerVersioning").IsVisible);
                Assert.True(check.IsChecked);
                Assert.Equal(canSwitch, check.IsEnabled);

                // a layer that is not in the registry has no switch
                viewModel.SelectedItem = Item(viewModel, Notes);
                Settle(window);
                Assert.False(ById(view, "layerVersioning").IsVisible);

                listener.Flush();
                Assert.DoesNotContain("ersion", errors.ToString().Replace("Version=", string.Empty));
            }
            finally
            {
                source.Listeners.Remove(listener);
                source.Switch.Level = level;
                window.Close();
                viewModel.Detach();
            }
        });
    }

    private static void Settle(Window window) => window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    private static FrameworkElement ById(DependencyObject root, string id)
        => Descendants(root).OfType<FrameworkElement>().Single(e => AutomationProperties.GetAutomationId(e) == id);

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);

            yield return child;

            foreach (var descendant in Descendants(child))
                yield return descendant;
        }
    }

    private static ServerLayerSettingItem Item(ServerLayerSettingsViewModel viewModel, int id) => viewModel.Items.Single(i => i.Id == id);

    private static async Task<ServerLayerSettingsViewModel> OpenAsync(FakeServer server, bool canSwitch = true)
    {
        var viewModel = new ServerLayerSettingsViewModel(server, new LayerVersioningFunctions
        {
            LoadLayersAsync = server.LoadLayersAsync,
            SetLayerVersioningAsync = canSwitch ? server.SetLayerVersioningAsync : null,
        });

        await viewModel.LoadAsync();

        return viewModel;
    }

    private static LayerSettingAdminDto Layer(int id, string title, string table) => new()
    {
        Id = id,
        Title = title,
        TableName = table,
        GroupLayerId = 1,
        TocOrder = id,
        IsActive = true,
        MinLayerZoomLevel = 1,
        MaxLayerZoomLevel = 20,
        MinLabelZoomLevel = 1,
        MaxLabelZoomLevel = 20,
        LabelSize = 12,
        Opacity = 1,
        StrokeThickness = 1,
    };

    /// <summary>The settings and the registry in memory; the calls that change something are written down.</summary>
    private sealed class FakeServer : ILayerSettingsAdminService
    {
        public List<LayerSettingAdminDto> Rows { get; } =
        [
            new() { Id = 1, Title = "Group", IsGroupLayer = true, IsActive = true },
            Layer(Roads, "Roads", "roads"),
            Layer(Parks, "Parks", "PARKS"),
            Layer(Notes, "Notes", "Notes"),
        ];

        private readonly List<VersionedLayerInfoDto> _registry =
        [
            new() { LayerKey = Guid.NewGuid(), EntityName = "Roads", TableName = "Roads", IsVersioningEnabled = true },
            new() { LayerKey = Guid.NewGuid(), EntityName = "Parks", TableName = "Parks" },
        ];

        public List<string> Calls { get; } = [];

        public string? SwitchRefusal { get; set; }

        public string? RegistryError { get; set; }

        private static VersionedLayerInfoDto Copy(VersionedLayerInfoDto l)
            => new() { LayerKey = l.LayerKey, EntityName = l.EntityName, TableName = l.TableName, IsVersioningEnabled = l.IsVersioningEnabled };

        public Task<List<VersionedLayerInfoDto>> LoadLayersAsync()
            => RegistryError is null ? Task.FromResult(_registry.Select(Copy).ToList()) : throw new Exception(RegistryError);

        public Task<VersionedLayerInfoDto> SetLayerVersioningAsync(Guid layerKey, bool isEnabled)
        {
            if (SwitchRefusal is not null)
                throw new Exception(SwitchRefusal);

            var layer = _registry.Single(l => l.LayerKey == layerKey);
            layer.IsVersioningEnabled = isEnabled;
            Calls.Add($"versioning {layer.EntityName} {isEnabled}");

            return Task.FromResult(Copy(layer));
        }

        public Task<LayerSettingsAdminResponse<LayerSettingAdminListDto>> GetAllAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(LayerSettingsAdminResponse<LayerSettingAdminListDto>.Ok(new LayerSettingAdminListDto { Items = Rows, MaxTitleLength = 50 }));

        public Task<LayerSettingsAdminResponse<LayerSettingAdminDto>> UpdateAsync(int id, LayerSettingUpdateDto setting, CancellationToken cancellationToken = default)
        {
            var row = Rows.Single(r => r.Id == id);
            row.Title = setting.Title;
            Calls.Add($"update {id}");

            return Task.FromResult(LayerSettingsAdminResponse<LayerSettingAdminDto>.Ok(row));
        }

        public Task<LayerSettingsAdminResponse<LayerSettingAdminDto>> CreateGroupAsync(LayerGroupCreateDto group, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<LayerSettingsAdminResponse<bool>> DeleteGroupAsync(int id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<LayerSettingsAdminResponse<LayerSettingAdminListDto>> UpdateOrderAsync(LayerSettingOrderDto order, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<LayerSettingsAdminResponse<ImportModelDto>> GetImportModelAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}

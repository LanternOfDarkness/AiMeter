using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AiMeter.Managers;
using AiMeter.Models;
using AiMeter.Services;
using AiMeter.Providers;
using AiMeter.Tests.Fakes;
using AiMeter.ViewModels;
using FluentAssertions;
using Xunit;

namespace AiMeter.Tests;

public sealed class SettingsViewModelTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"aimeter-settings-{Guid.NewGuid():N}.json");

    public void Dispose()
    {
        if (File.Exists(_path)) File.Delete(_path);
    }

    private static IReadOnlyList<UsageMetric> Sample() => new List<UsageMetric>
    {
        new() { Name = "A", TotalQuota = 100, RemainingQuota = 50 },
        new() { Name = "B", TotalQuota = 100, RemainingQuota = 50 },
        new() { Name = "C", TotalQuota = 100, RemainingQuota = 50 },
    };

    private static SettingsViewModel BuildVm(ISettingsManager settings, ProviderManager manager, FakeStartupManager? startup = null)
    {
        startup ??= new FakeStartupManager();
        var updates = new UpdateViewModel(new FakeUpdateManager(), new FakeUiDispatcher(), new FakeProcessLauncher());
        var services = new FakeServiceProvider()
            .With(typeof(IClaudeSession), new FakeClaudeSession())
            .With(typeof(IOpenCodeSession), new FakeOpenCodeSession())
            .With(typeof(IMistralSession), new FakeMistralSession());
        return new SettingsViewModel(settings, manager, startup, services, updates,
            new DeskbandAvailability(new FakeTaskbarEdgeService(), settings));
    }

    [Fact]
    public async Task Ticking_a_metric_updates_config_and_triggers_a_refilter()
    {
        var settings = new SettingsManager(_path);
        settings.Current.SelectedMetrics = new List<string> { "A" };
        var provider = new FakeProvider { Metrics = Sample() };
        var manager = new ProviderManager(new IProvider[] { provider }, settings);
        await manager.RefreshAsync();

        var vm = BuildVm(settings, manager);
        vm.BeginEditSession();
        manager.Metrics.Select(m => m.Name).Should().Equal("A");

        vm.MetricOptions.Single(o => o.Name == "B").IsSelected = true;

        settings.Current.SelectedMetrics.Should().Contain("B");
        manager.Metrics.Select(m => m.Name).Should().Contain("B",
            "ProviderManager re-filters on metric-setting changes without an explicit call");
    }

    [Fact]
    public void RequestClose_without_changes_ends_the_session()
    {
        var settings = new SettingsManager(_path);
        var manager = new ProviderManager(new IProvider[] { new FakeProvider() }, settings);
        var vm = BuildVm(settings, manager);

        vm.BeginEditSession();
        vm.HasChanges.Should().BeFalse();

        vm.RequestCloseCommand.Execute(null);

        settings.IsEditing.Should().BeFalse();
        vm.IsConfirmBarVisible.Should().BeFalse();
    }

    [Fact]
    public void RequestClose_with_changes_shows_the_confirm_bar()
    {
        var settings = new SettingsManager(_path);
        var manager = new ProviderManager(new IProvider[] { new FakeProvider() }, settings);
        var vm = BuildVm(settings, manager);

        vm.BeginEditSession();
        settings.Current.WidgetOpacity = 0.2;
        vm.HasChanges.Should().BeTrue();

        vm.RequestCloseCommand.Execute(null);

        vm.IsConfirmBarVisible.Should().BeTrue();
        settings.IsEditing.Should().BeTrue("the edit session must stay open behind the confirm bar");
    }

    [Fact]
    public void Cancel_restores_a_changed_scalar()
    {
        var settings = new SettingsManager(_path);
        var manager = new ProviderManager(new IProvider[] { new FakeProvider() }, settings);
        var vm = BuildVm(settings, manager);

        vm.BeginEditSession();
        var original = settings.Current.WidgetOpacity;
        settings.Current.WidgetOpacity = 0.2;

        vm.CancelCommand.Execute(null);

        settings.Current.WidgetOpacity.Should().Be(original);
        settings.IsEditing.Should().BeFalse();
        vm.HasChanges.Should().BeFalse();
    }
}

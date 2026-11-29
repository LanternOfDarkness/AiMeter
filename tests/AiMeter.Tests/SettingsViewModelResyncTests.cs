using System.Collections.Generic;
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

public class SettingsViewModelResyncTests
{
    private static IReadOnlyList<UsageMetric> Sample() => new List<UsageMetric>
    {
        new() { Name = "A", TotalQuota = 100, RemainingQuota = 50 },
        new() { Name = "B", TotalQuota = 100, RemainingQuota = 50 },
        new() { Name = "C", TotalQuota = 100, RemainingQuota = 50 },
    };

    private static SettingsViewModel BuildVm(FakeSettingsManager settings, ProviderManager manager)
        => BuildVm(settings, manager, new FakeStartupManager());

    private static SettingsViewModel BuildVm(FakeSettingsManager settings, ProviderManager manager, FakeStartupManager startup,
        UpdateViewModel? updates = null, IDeskbandAvailability? availability = null)
    {
        var session = new FakeClaudeSession();
        var openCodeSession = new FakeOpenCodeSession();
        var mistralSession = new FakeMistralSession();
        var sp = new FakeServiceProvider()
            .With(typeof(IClaudeSession), session)
            .With(typeof(IOpenCodeSession), openCodeSession)
            .With(typeof(IMistralSession), mistralSession);
        updates ??= new UpdateViewModel(new FakeUpdateManager(), new FakeUiDispatcher(), new FakeProcessLauncher());
        return new SettingsViewModel(settings, manager, startup, sp, updates,
            availability ?? new DeskbandAvailability(new FakeTaskbarEdgeService(), settings));
    }

    [Fact]
    public void LaunchOnStartup_is_a_draft_until_save()
    {
        var settings = new FakeSettingsManager();
        var manager = new ProviderManager(new IProvider[] { new FakeProvider() }, settings);
        var startup = new FakeStartupManager();
        var vm = BuildVm(settings, manager, startup);

        vm.LaunchOnStartup.Should().BeFalse();

        vm.LaunchOnStartup = true;
        startup.IsEnabled.Should().BeFalse("the draft is written only on Save");
        vm.LaunchOnStartup.Should().BeTrue();
        vm.HasChanges.Should().BeTrue();

        vm.SaveCommand.Execute(null);
        startup.IsEnabled.Should().BeTrue();
        vm.HasChanges.Should().BeFalse();
    }

    [Fact]
    public async Task BeginEditSession_discards_unsaved_option_edits_and_restores_saved_state()
    {
        var settings = new FakeSettingsManager();
        // Saved state: only "A" is selected.
        settings.Current.SelectedMetrics = new List<string> { "A" };
        var provider = new FakeProvider { Metrics = Sample() };
        var manager = new ProviderManager(new IProvider[] { provider }, settings);

        // Populate KnownMetricNames before building the VM so the constructor lists them.
        await manager.RefreshAsync();

        var vm = BuildVm(settings, manager);
        vm.MetricOptions.Single(o => o.Name == "A").IsSelected.Should().BeTrue();
        vm.MetricOptions.Single(o => o.Name == "B").IsSelected.Should().BeFalse();
        vm.MetricOptions.Single(o => o.Name == "C").IsSelected.Should().BeFalse();

        // Simulate abandoned checkbox edits; the commit-time config is restored on reopen.
        vm.MetricOptions.Single(o => o.Name == "A").IsSelected = false;
        vm.MetricOptions.Single(o => o.Name == "B").IsSelected = true;
        vm.MetricOptions.Single(o => o.Name == "C").IsSelected = true;
        settings.Current.SelectedMetrics = new List<string> { "A" };

        vm.BeginEditSession();

        vm.MetricOptions.Single(o => o.Name == "A").IsSelected.Should().BeTrue();
        vm.MetricOptions.Single(o => o.Name == "B").IsSelected.Should().BeFalse();
        vm.MetricOptions.Single(o => o.Name == "C").IsSelected.Should().BeFalse();
    }

    [Fact]
    public void MarkUnavailable_raises_property_changed_for_availability_and_latch()
    {
        var settings = new FakeSettingsManager();
        var manager = new ProviderManager(new IProvider[] { new FakeProvider() }, settings);
        var availability = new DeskbandAvailability(new FakeTaskbarEdgeService(), settings);
        var vm = BuildVm(settings, manager, new FakeStartupManager(), availability: availability);
        var changed = new List<string?>();
        vm.PropertyChanged += (s, e) => changed.Add(e.PropertyName);
        vm.IsDeskbandEdgeBlocked.Should().BeFalse();

        availability.MarkUnavailable();

        changed.Should().Contain(nameof(SettingsViewModel.IsDeskbandAvailable));
        changed.Should().Contain(nameof(SettingsViewModel.IsDeskbandLatched));
        vm.IsDeskbandEdgeBlocked.Should().BeFalse("a latched deskband shows the attach-failure hint instead");
    }

    [Fact]
    public void Updates_is_the_injected_view_model_and_reflects_the_manager()
    {
        var settings = new FakeSettingsManager();
        var manager = new ProviderManager(new IProvider[] { new FakeProvider() }, settings);
        var updateManager = new FakeUpdateManager
        {
            StatusText = "Update available — v9.9.9",
            LastCheckUtc = null,
        };
        var updates = new UpdateViewModel(updateManager, new FakeUiDispatcher(), new FakeProcessLauncher());

        var vm = BuildVm(settings, manager, new FakeStartupManager(), updates);

        vm.Updates.Should().BeSameAs(updates);
        vm.Updates.StatusText.Should().Be("Update available — v9.9.9");
        vm.Updates.LastCheckedText.Should().Be("Never");
    }
}
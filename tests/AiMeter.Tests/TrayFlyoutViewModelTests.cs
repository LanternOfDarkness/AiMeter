using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AiMeter.Models;
using AiMeter.Services.Updates;
using AiMeter.Tests.Fakes;
using AiMeter.ViewModels;
using FluentAssertions;
using Xunit;

namespace AiMeter.Tests;

public class TrayFlyoutViewModelTests
{
    private static readonly DateTimeOffset NowWithOffset = new(2026, 11, 30, 15, 0, 0, TimeSpan.FromHours(2));

    private static UsageMetric Metric(string name, DateTime? lastUpdatedUtc = null, bool stale = false) => new()
    {
        Name = name,
        DisplayName = name,
        LastUpdatedUtc = lastUpdatedUtc,
        IsStale = stale,
    };

    private static ReleaseInfo Release(AppVersion version) => new(
        version,
        "v" + version,
        $"https://github.com/LanternOfDarkness/AiMeter/releases/tag/v{version}",
        "Release notes",
        new ReleaseAsset(
            "AiMeter.exe",
            new Uri($"https://github.com/LanternOfDarkness/AiMeter/releases/download/v{version}/AiMeter.exe"),
            1024),
        null,
        null);

    private static (TrayFlyoutViewModel Vm, FakeProviderManager Providers, FakeSettingsManager Settings,
        FakeUpdateManager UpdateManager, FakeTimeProvider Time) Create(DateTimeOffset? now = null)
    {
        var providers = new FakeProviderManager();
        var settings = new FakeSettingsManager();
        var time = new FakeTimeProvider(now ?? new DateTimeOffset(2026, 11, 30, 15, 0, 0, TimeSpan.Zero));
        var updateManager = new FakeUpdateManager();
        var updates = new UpdateViewModel(updateManager, new FakeUiDispatcher(), new FakeProcessLauncher());
        var vm = new TrayFlyoutViewModel(providers, settings, updates, time);
        return (vm, providers, settings, updateManager, time);
    }

    [Fact]
    public void FormatUpdatedText_waits_for_the_first_update()
    {
        var (vm, _, _, _, _) = Create();

        vm.FormatUpdatedText(null, false, false, NowWithOffset).Should().Be("Waiting for first update…");
    }

    [Fact]
    public void FormatUpdatedText_reports_a_fresh_update()
    {
        var (vm, _, _, _, _) = Create();
        var newest = NowWithOffset.UtcDateTime.AddSeconds(-20);

        vm.FormatUpdatedText(newest, false, false, NowWithOffset).Should().Be("Updated just now");
    }

    [Fact]
    public void FormatUpdatedText_counts_whole_minutes()
    {
        var (vm, _, _, _, _) = Create();
        var newest = NowWithOffset.UtcDateTime.AddMinutes(-5);

        vm.FormatUpdatedText(newest, false, false, NowWithOffset).Should().Be("Updated 5 min ago");
    }

    [Fact]
    public void FormatUpdatedText_switches_to_minutes_at_the_one_minute_boundary()
    {
        var (vm, _, _, _, _) = Create();

        vm.FormatUpdatedText(NowWithOffset.UtcDateTime.AddSeconds(-59), false, false, NowWithOffset)
            .Should().Be("Updated just now");
        vm.FormatUpdatedText(NowWithOffset.UtcDateTime.AddSeconds(-60), false, false, NowWithOffset)
            .Should().Be("Updated 1 min ago");
    }

    [Fact]
    public void FormatUpdatedText_appends_the_mixed_stale_suffix()
    {
        var (vm, _, _, _, _) = Create();
        var newest = NowWithOffset.UtcDateTime.AddMinutes(-7);

        vm.FormatUpdatedText(newest, false, true, NowWithOffset)
            .Should().Be("Updated 7 min ago · some values stale");
    }

    [Fact]
    public void FormatUpdatedText_reports_fully_stale_data_in_local_time()
    {
        var (vm, _, _, _, _) = Create();

        vm.FormatUpdatedText(new DateTime(2026, 11, 30, 12, 52, 0, DateTimeKind.Utc), true, true, NowWithOffset)
            .Should().Be("Offline · data from 14:52");
    }

    [Fact]
    public void FormatUpdatedText_lets_the_fully_stale_text_win_over_the_mixed_suffix()
    {
        var (vm, _, _, _, _) = Create();
        var newest = NowWithOffset.UtcDateTime.AddMinutes(-7);

        vm.FormatUpdatedText(newest, true, true, NowWithOffset)
            .Should().StartWith("Offline · data from ");
    }

    [Fact]
    public void Empty_state_requires_a_fetch_and_no_sessions()
    {
        var (vm, providers, settings, _, _) = Create();

        providers.HasFetchedOnce = true;
        vm.IsEmptyState.Should().BeTrue();
        vm.ShowRealContent.Should().BeTrue();
        vm.ShowSkeleton.Should().BeFalse();
        vm.HasNoVisibleMetrics.Should().BeFalse();

        settings.Current.HasClaudeSession = true;

        vm.IsEmptyState.Should().BeFalse();
        vm.ShowRealContent.Should().BeFalse();
        vm.ShowSkeleton.Should().BeTrue();
        vm.HasNoVisibleMetrics.Should().BeTrue();
    }

    [Fact]
    public void No_visible_metrics_gives_way_to_real_content_when_a_metric_arrives()
    {
        var (vm, providers, settings, _, _) = Create();
        providers.HasFetchedOnce = true;
        settings.Current.HasClaudeSession = true;

        providers.Metrics.Add(Metric("Claude 5h", DateTime.UtcNow));

        vm.HasNoVisibleMetrics.Should().BeFalse();
        vm.ShowSkeleton.Should().BeFalse();
        vm.ShowRealContent.Should().BeTrue();
    }

    [Fact]
    public void Widget_action_text_follows_the_config_and_the_toggle_raises_an_action()
    {
        var (vm, _, settings, _, _) = Create();
        var actions = new List<TrayFlyoutAction>();
        vm.NavigationRequested += (_, action) => actions.Add(action);

        vm.IsWidgetVisible.Should().BeTrue();
        vm.WidgetActionText.Should().Be("Hide widget");

        settings.Current.WidgetVisible = false;

        vm.IsWidgetVisible.Should().BeFalse();
        vm.WidgetActionText.Should().Be("Show widget");

        vm.ToggleWidgetCommand.Execute(null);
        actions.Should().Equal(TrayFlyoutAction.ToggleWidget);
    }

    [Fact]
    public void Settings_and_update_commands_request_navigation()
    {
        var (vm, _, _, _, _) = Create();
        var actions = new List<TrayFlyoutAction>();
        vm.NavigationRequested += (_, action) => actions.Add(action);

        vm.OpenSettingsCommand.Execute(null);
        vm.OpenUpdateCommand.Execute(null);

        actions.Should().Equal(TrayFlyoutAction.OpenSettings, TrayFlyoutAction.OpenUpdate);
    }

    [Fact]
    public void Update_banner_state_follows_the_shared_update_view_model()
    {
        var (vm, _, _, updateManager, _) = Create();

        vm.Updates.HasAvailableUpdate.Should().BeFalse();

        updateManager.AvailableRelease = Release(new AppVersion(2, 3, 0));
        updateManager.HasAvailableUpdate = true;
        updateManager.RaiseStateChanged();

        vm.Updates.HasAvailableUpdate.Should().BeTrue();
        vm.Updates.NewVersionText.Should().Be("v2.3.0");
    }

    [Fact]
    public async Task Refresh_runs_through_the_provider_manager()
    {
        var (vm, providers, _, _, _) = Create();

        await vm.RefreshCommand.ExecuteAsync(null);

        providers.RefreshCallCount.Should().Be(1);
    }

    [Fact]
    public void Subtitle_tracks_metric_timestamps_and_staleness()
    {
        var (vm, providers, _, _, time) = Create();
        var newest = time.GetUtcNow().UtcDateTime;
        var metric = Metric("Claude 5h", newest);
        providers.Metrics.Add(metric);
        providers.HasFetchedOnce = true;

        vm.UpdatedText.Should().Be("Updated just now");
        vm.IsUpdatedStale.Should().BeFalse();

        time.Advance(TimeSpan.FromMinutes(5));
        vm.Tick();
        vm.UpdatedText.Should().Be("Updated 5 min ago");

        metric.IsStale = true;
        vm.IsUpdatedStale.Should().BeTrue();
        vm.UpdatedText.Should().StartWith("Offline · data from ");
    }

    [Fact]
    public void Tick_refreshes_now_and_raises_the_subtitle_properties()
    {
        var (vm, _, _, _, time) = Create();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        time.Advance(TimeSpan.FromSeconds(30));
        vm.Tick();

        vm.Now.Should().Be(time.GetLocalNow().DateTime);
        changed.Should().Contain(new[]
        {
            nameof(TrayFlyoutViewModel.Now),
            nameof(TrayFlyoutViewModel.UpdatedText),
            nameof(TrayFlyoutViewModel.IsUpdatedStale),
        });
    }

    [Fact]
    public void Fetched_state_and_metric_state_changes_are_relayed()
    {
        var (vm, providers, _, _, _) = Create();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        providers.HasFetchedOnce = true;
        changed.Should().Contain(new[]
        {
            nameof(TrayFlyoutViewModel.HasFetchedOnce),
            nameof(TrayFlyoutViewModel.IsEmptyState),
            nameof(TrayFlyoutViewModel.ShowSkeleton),
            nameof(TrayFlyoutViewModel.ShowRealContent),
            nameof(TrayFlyoutViewModel.UpdatedText),
        });

        changed.Clear();
        var metric = Metric("Claude week", DateTime.UtcNow);
        providers.Metrics.Add(metric);
        changed.Should().Contain(nameof(TrayFlyoutViewModel.ShowSkeleton));
        changed.Should().Contain(nameof(TrayFlyoutViewModel.UpdatedText));

        changed.Clear();
        metric.LastUpdatedUtc = DateTime.UtcNow.AddMinutes(-1);
        changed.Should().Contain(nameof(TrayFlyoutViewModel.UpdatedText));
    }
}

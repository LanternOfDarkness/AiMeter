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

    private static SettingsViewModel BuildVm(ISettingsManager settings, ProviderManager manager,
        FakeStartupManager? startup = null, FakeUninstallService? uninstall = null,
        Func<IReadOnlyList<string>, bool>? confirmUninstall = null, Action? shutdown = null)
    {
        startup ??= new FakeStartupManager();
        var updates = new UpdateViewModel(new FakeUpdateManager(), new FakeUiDispatcher(), new FakeProcessLauncher());
        var services = new FakeServiceProvider()
            .With(typeof(IClaudeSession), new FakeClaudeSession())
            .With(typeof(IOpenCodeSession), new FakeOpenCodeSession())
            .With(typeof(IMistralSession), new FakeMistralSession());
        return new SettingsViewModel(settings, manager, new FakeFontCatalog(), startup, services, updates,
            new DeskbandAvailability(settings), uninstallService: uninstall,
            confirmUninstall: confirmUninstall, shutdown: shutdown);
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

    [Fact]
    public void Uninstall_runs_the_service_and_shuts_down_after_confirmation()
    {
        var settings = new SettingsManager(_path);
        var manager = new ProviderManager(new IProvider[] { new FakeProvider() }, settings);
        var uninstall = new FakeUninstallService
        {
            Plan = new UninstallPlan(UninstallMechanism.Installer,
                new[] { @"C:\Program Files\AiMeter\unins000.exe" }, @"C:\Program Files\AiMeter\AiMeter.exe",
                false, @"%AppData%\AiMeter"),
        };
        IReadOnlyList<string>? shownLines = null;
        var shutdowns = 0;
        var vm = BuildVm(settings, manager, uninstall: uninstall,
            confirmUninstall: lines =>
            {
                shownLines = lines;
                return true;
            },
            shutdown: () => shutdowns++);

        vm.UninstallCommand.Execute(null);

        shownLines.Should().NotBeNull();
        shownLines!.Should().Contain(l => l.Contains("Add/Remove-Programs entry"),
            "an installer run removes the ARP entry");
        uninstall.UninstallCallCount.Should().Be(1);
        shutdowns.Should().Be(1);
        vm.UninstallStatus.Should().BeNull();
        vm.HasUninstallStatus.Should().BeFalse();
    }

    [Fact]
    public void Cancelling_the_uninstall_confirm_changes_nothing()
    {
        var settings = new SettingsManager(_path);
        var manager = new ProviderManager(new IProvider[] { new FakeProvider() }, settings);
        var uninstall = new FakeUninstallService();
        IReadOnlyList<string>? shownLines = null;
        var shutdowns = 0;
        var vm = BuildVm(settings, manager, uninstall: uninstall,
            confirmUninstall: lines =>
            {
                shownLines = lines;
                return false;
            },
            shutdown: () => shutdowns++);

        vm.UninstallCommand.Execute(null);

        shownLines.Should().NotBeNull();
        shownLines!.Should().NotContain(l => l.Contains("Add/Remove-Programs") || l.Contains("shortcut", StringComparison.OrdinalIgnoreCase),
            "a portable copy has no shortcuts or ARP entry to remove");
        uninstall.UninstallCallCount.Should().Be(0);
        shutdowns.Should().Be(0);
        vm.UninstallStatus.Should().BeNull();
        vm.HasUninstallStatus.Should().BeFalse();
    }

    [Fact]
    public void A_failed_uninstall_shows_the_error_and_does_not_shut_down()
    {
        var settings = new SettingsManager(_path);
        var manager = new ProviderManager(new IProvider[] { new FakeProvider() }, settings);
        var uninstall = new FakeUninstallService
        {
            Result = new UninstallResult(false, "Could not write the cleanup script."),
        };
        var shutdowns = 0;
        var vm = BuildVm(settings, manager, uninstall: uninstall,
            confirmUninstall: _ => true,
            shutdown: () => shutdowns++);

        vm.UninstallCommand.Execute(null);

        uninstall.UninstallCallCount.Should().Be(1);
        shutdowns.Should().Be(0);
        vm.UninstallStatus.Should().Be("Could not write the cleanup script.");
        vm.HasUninstallStatus.Should().BeTrue();
    }

    [Fact]
    public void Uninstall_without_a_service_reports_unavailable_and_does_not_shut_down()
    {
        var settings = new SettingsManager(_path);
        var manager = new ProviderManager(new IProvider[] { new FakeProvider() }, settings);
        var shutdowns = 0;
        var vm = BuildVm(settings, manager, confirmUninstall: _ => true, shutdown: () => shutdowns++);

        vm.UninstallCommand.Execute(null);

        shutdowns.Should().Be(0);
        vm.UninstallStatus.Should().Be("Uninstall is not available in this build.");
        vm.HasUninstallStatus.Should().BeTrue();
    }

    [Fact]
    public void A_failing_plan_reports_the_error_and_does_not_confirm_or_shut_down()
    {
        var settings = new SettingsManager(_path);
        var manager = new ProviderManager(new IProvider[] { new FakeProvider() }, settings);
        var uninstall = new FakeUninstallService { PlanException = new InvalidOperationException("HKCU is gone") };
        var confirms = 0;
        var shutdowns = 0;
        var vm = BuildVm(settings, manager, uninstall: uninstall,
            confirmUninstall: _ =>
            {
                confirms++;
                return true;
            },
            shutdown: () => shutdowns++);

        vm.UninstallCommand.Execute(null);

        confirms.Should().Be(0);
        uninstall.UninstallCallCount.Should().Be(0);
        shutdowns.Should().Be(0);
        vm.UninstallStatus.Should().Be("Uninstall could not check what is installed.");
        vm.HasUninstallStatus.Should().BeTrue();
    }

    [Fact]
    public void A_manual_plan_with_a_stale_installer_warns_about_the_leftovers()
    {
        var settings = new SettingsManager(_path);
        var manager = new ProviderManager(new IProvider[] { new FakeProvider() }, settings);
        var uninstall = new FakeUninstallService
        {
            Plan = new UninstallPlan(UninstallMechanism.Manual,
                Array.Empty<string>(), @"C:\Apps\AiMeter.exe", true, @"%AppData%\AiMeter"),
        };
        IReadOnlyList<string>? shownLines = null;
        var vm = BuildVm(settings, manager, uninstall: uninstall,
            confirmUninstall: lines =>
            {
                shownLines = lines;
                return false;
            },
            shutdown: () => { });

        vm.UninstallCommand.Execute(null);

        shownLines.Should().NotBeNull();
        shownLines!.Should().Contain("Note: shortcuts, Add/Remove-Programs entry and program files left by an earlier install will stay behind");
        shownLines!.Last().Should().Be("Note: shortcuts, Add/Remove-Programs entry and program files left by an earlier install will stay behind",
            "the leftover warning is the last line of the list");
    }

    [Fact]
    public void An_installer_plan_with_a_stale_installer_lists_both_the_installer_and_leftovers()
    {
        var settings = new SettingsManager(_path);
        var manager = new ProviderManager(new IProvider[] { new FakeProvider() }, settings);
        var uninstall = new FakeUninstallService
        {
            Plan = new UninstallPlan(UninstallMechanism.Installer,
                new[] { @"C:\Program Files\AiMeter\unins000.exe" }, @"C:\Program Files\AiMeter\AiMeter.exe",
                true, @"%AppData%\AiMeter"),
        };
        IReadOnlyList<string>? shownLines = null;
        var vm = BuildVm(settings, manager, uninstall: uninstall,
            confirmUninstall: lines =>
            {
                shownLines = lines;
                return false;
            },
            shutdown: () => { });

        vm.UninstallCommand.Execute(null);

        shownLines.Should().NotBeNull();
        shownLines!.Should().Contain("The program, its Start-Menu and desktop shortcuts, and its Add/Remove-Programs entry");
        shownLines.Should().Contain("Note: shortcuts, Add/Remove-Programs entry and program files left by an earlier install will stay behind");
        shownLines!.Last().Should().Be("Note: shortcuts, Add/Remove-Programs entry and program files left by an earlier install will stay behind",
            "the leftover warning is the last line of the list");
    }

    [Fact]
    public void A_manual_plan_without_an_exe_path_never_confirms_or_uninstalls()
    {
        var settings = new SettingsManager(_path);
        var manager = new ProviderManager(new IProvider[] { new FakeProvider() }, settings);
        var uninstall = new FakeUninstallService
        {
            Plan = new UninstallPlan(UninstallMechanism.Manual,
                Array.Empty<string>(), string.Empty, false, @"%AppData%\AiMeter"),
        };
        var confirms = 0;
        var shutdowns = 0;
        var vm = BuildVm(settings, manager, uninstall: uninstall,
            confirmUninstall: _ =>
            {
                confirms++;
                return true;
            },
            shutdown: () => shutdowns++);

        vm.UninstallCommand.Execute(null);

        confirms.Should().Be(0, "there is nothing to remove, so no dialog may promise it");
        uninstall.UninstallCallCount.Should().Be(0);
        shutdowns.Should().Be(0);
        vm.UninstallStatus.Should().Be(
            "AiMeter could not locate its own program file, so the uninstall was not started.");
        vm.HasUninstallStatus.Should().BeTrue();
    }
}

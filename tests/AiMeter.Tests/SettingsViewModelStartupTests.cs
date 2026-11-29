using System;
using System.IO;
using AiMeter.Managers;
using AiMeter.Providers;
using AiMeter.Services;
using AiMeter.Tests.Fakes;
using AiMeter.ViewModels;
using FluentAssertions;
using Xunit;

namespace AiMeter.Tests;

public sealed class SettingsViewModelStartupTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"aimeter-settings-{Guid.NewGuid():N}.json");

    public void Dispose()
    {
        if (File.Exists(_path)) File.Delete(_path);
    }

    private SettingsViewModel BuildVm(ISettingsManager settings, FakeStartupManager startup)
    {
        var manager = new ProviderManager(new IProvider[] { new FakeProvider() }, settings);
        var updates = new UpdateViewModel(new FakeUpdateManager(), new FakeUiDispatcher(), new FakeProcessLauncher());
        var services = new FakeServiceProvider()
            .With(typeof(IClaudeSession), new FakeClaudeSession())
            .With(typeof(IOpenCodeSession), new FakeOpenCodeSession())
            .With(typeof(IMistralSession), new FakeMistralSession());
        return new SettingsViewModel(settings, manager, startup, services, updates,
            new DeskbandAvailability(new FakeTaskbarEdgeService(), settings));
    }

    [Fact]
    public void Other_copy_shows_a_checked_box_and_a_warning()
    {
        var startup = new FakeStartupManager
        {
            Registration = StartupRegistration.OtherPath,
            RegisteredPath = @"C:\Old\AiMeter.exe",
        };
        var vm = BuildVm(new SettingsManager(_path), startup);

        vm.LaunchOnStartup.Should().BeTrue();
        vm.IsStartupOtherCopy.Should().BeTrue();
        vm.StartupRegisteredPath.Should().Be(@"C:\Old\AiMeter.exe");
        vm.StartupWarningText.Should().Contain(@"C:\Old\AiMeter.exe");
    }

    [Fact]
    public void UseThisCopy_repoints_to_the_running_exe_and_clears_the_warning()
    {
        var startup = new FakeStartupManager
        {
            Registration = StartupRegistration.OtherPath,
            RegisteredPath = @"C:\Old\AiMeter.exe",
        };
        var vm = BuildVm(new SettingsManager(_path), startup);

        vm.UseThisCopyCommand.Execute(null);

        startup.Registration.Should().Be(StartupRegistration.CurrentExe);
        startup.RegisteredPath.Should().Be(FakeStartupManager.CurrentExePath);
        vm.IsStartupOtherCopy.Should().BeFalse();
        vm.StartupWarningText.Should().BeNull();
        vm.LaunchOnStartup.Should().BeTrue();
    }

    [Fact]
    public void Startup_changed_event_refreshes_the_checkbox_and_warning()
    {
        var startup = new FakeStartupManager();
        var vm = BuildVm(new SettingsManager(_path), startup);
        var changed = new System.Collections.Generic.List<string?>();
        vm.PropertyChanged += (s, e) => changed.Add(e.PropertyName);

        startup.SetEnabled(true);

        vm.LaunchOnStartup.Should().BeTrue();
        changed.Should().Contain(nameof(SettingsViewModel.LaunchOnStartup));
        changed.Should().Contain(nameof(SettingsViewModel.IsStartupOtherCopy));
        changed.Should().Contain(nameof(SettingsViewModel.StartupWarningText));
    }

    [Fact]
    public void Launch_draft_does_not_write_until_save()
    {
        var startup = new FakeStartupManager();
        var vm = BuildVm(new SettingsManager(_path), startup);

        vm.BeginEditSession();
        vm.LaunchOnStartup = true;

        startup.Registration.Should().Be(StartupRegistration.NotRegistered,
            "the draft is applied to the registry only on Save");
        vm.HasChanges.Should().BeTrue();

        vm.SaveCommand.Execute(null);

        startup.Registration.Should().Be(StartupRegistration.CurrentExe);
        vm.LaunchOnStartup.Should().BeTrue();
        vm.HasChanges.Should().BeFalse();
    }

    [Fact]
    public void Cancel_does_not_write_the_launch_draft()
    {
        var startup = new FakeStartupManager();
        var vm = BuildVm(new SettingsManager(_path), startup);

        vm.BeginEditSession();
        vm.LaunchOnStartup = true;
        vm.CancelCommand.Execute(null);

        startup.Registration.Should().Be(StartupRegistration.NotRegistered);
        vm.LaunchOnStartup.Should().BeFalse();
        vm.HasChanges.Should().BeFalse();
    }

    [Fact]
    public void External_registry_change_does_not_clobber_an_untouched_edit()
    {
        var startup = new FakeStartupManager();
        var vm = BuildVm(new SettingsManager(_path), startup);

        vm.BeginEditSession();
        vm.LaunchOnStartup = true;

        // Another app path writes the registry while the window is open.
        startup.SetEnabled(false);

        vm.LaunchOnStartup.Should().BeTrue("a user edit must win over the registry refresh");
        vm.HasChanges.Should().BeTrue();
    }
}

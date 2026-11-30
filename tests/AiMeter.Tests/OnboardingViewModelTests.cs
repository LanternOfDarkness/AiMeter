using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using AiMeter.Managers;
using AiMeter.Services;
using AiMeter.Tests.Fakes;
using AiMeter.ViewModels;
using FluentAssertions;
using Xunit;

namespace AiMeter.Tests;

public class OnboardingViewModelTests
{
    private static OnboardingViewModel BuildVm(ISettingsManager settings, ProviderManager manager,
        FakeClaudeSession claude, FakeTimeProvider? timeProvider = null,
        FakeStartupManager? startup = null, bool onboardingCompleted = false)
    {
        settings.Current.OnboardingCompleted = onboardingCompleted;
        var services = new FakeServiceProvider()
            .With(typeof(IClaudeSession), claude)
            .With(typeof(IOpenCodeSession), new FakeOpenCodeSession())
            .With(typeof(IMistralSession), new FakeMistralSession());
        var vm = new OnboardingViewModel(settings, manager, services, startup ?? new FakeStartupManager(),
            null!, timeProvider ?? new FakeTimeProvider(),
            new DeskbandAvailability(settings));
        vm.AttachOwner(null);
        return vm;
    }

    private static ProviderManager EmptyManager(ISettingsManager settings) =>
        new(Array.Empty<AiMeter.Providers.IProvider>(), settings);

    [Fact]
    public void Back_is_hidden_on_the_first_step()
    {
        var settings = new FakeSettingsManager();
        var vm = BuildVm(settings, EmptyManager(settings), new FakeClaudeSession());

        vm.CanGoBack.Should().BeFalse();

        vm.BackCommand.Execute(null);
        vm.CurrentIndex.Should().Be(0);

        vm.NextCommand.Execute(null);
        vm.CanGoBack.Should().BeTrue();
    }

    [Fact]
    public void Next_is_disabled_on_the_sign_in_step_until_a_provider_is_signed_in()
    {
        var settings = new FakeSettingsManager();
        var claude = new FakeClaudeSession();
        var vm = BuildVm(settings, EmptyManager(settings), claude);

        vm.NextCommand.Execute(null);
        vm.CurrentIndex.Should().Be(1);
        vm.CanGoNext.Should().BeFalse();

        claude.HasSession = true;
        vm.SignIn.RefreshSignedInState();

        vm.CanGoNext.Should().BeTrue();
    }

    [Fact]
    public void Skip_moves_to_the_customize_step()
    {
        var settings = new FakeSettingsManager();
        var vm = BuildVm(settings, EmptyManager(settings), new FakeClaudeSession());
        vm.NextCommand.Execute(null);

        vm.SkipSignInCommand.Execute(null);

        vm.CurrentIndex.Should().Be(2);
        vm.CurrentStep.Should().BeOfType<OnboardingCustomizeStep>();
        vm.SignIn.Skipped.Should().BeTrue();
    }

    [Fact]
    public void Finish_commits_marks_onboarding_complete_saves_and_raises_finished()
    {
        var settings = new FakeSettingsManager();
        var startup = new FakeStartupManager();
        var vm = BuildVm(settings, EmptyManager(settings), new FakeClaudeSession(), startup: startup);
        var finished = false;
        vm.Finished += (_, _) => finished = true;

        vm.FinishCommand.Execute(null);

        finished.Should().BeTrue();
        settings.Current.OnboardingCompleted.Should().BeTrue();
        settings.SaveCallCount.Should().Be(1);
        startup.IsEnabled.Should().BeTrue("the launch-at-startup draft defaults to on");
    }

    [Fact]
    public void Finish_commits_the_edit_session_to_disk()
    {
        var path = Path.Combine(Path.GetTempPath(), $"aimeter-onboarding-{Guid.NewGuid():N}.json");
        try
        {
            var settings = new SettingsManager(path);
            var vm = BuildVm(settings, EmptyManager(settings), new FakeClaudeSession());
            settings.IsEditing.Should().BeTrue("the wizard owns its edit session");

            vm.FinishCommand.Execute(null);

            settings.IsEditing.Should().BeFalse();
            File.Exists(path).Should().BeTrue();
            var saved = JsonSerializer.Deserialize<AiMeter.Models.AppConfig>(File.ReadAllText(path))!;
            saved.OnboardingCompleted.Should().BeTrue();
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void Closing_on_the_first_step_also_marks_onboarding_complete()
    {
        var settings = new FakeSettingsManager();
        var vm = BuildVm(settings, EmptyManager(settings), new FakeClaudeSession());
        var finished = false;
        vm.Finished += (_, _) => finished = true;

        vm.CurrentIndex.Should().Be(0);
        vm.FinishCommand.Execute(null);

        finished.Should().BeTrue();
        settings.Current.OnboardingCompleted.Should().BeTrue();
        settings.SaveCallCount.Should().Be(1);
    }

    [Fact]
    public void Rename_step_times_out_after_twenty_seconds_without_metrics()
    {
        var settings = new FakeSettingsManager();
        var claude = new FakeClaudeSession { HasSession = true };
        var time = new FakeTimeProvider();
        var vm = BuildVm(settings, EmptyManager(settings), claude, time);

        vm.NextCommand.Execute(null);
        vm.NextCommand.Execute(null);
        vm.NextCommand.Execute(null);

        vm.CurrentIndex.Should().Be(3);
        vm.CurrentStep.Should().BeOfType<OnboardingRenameStep>();
        var rename = vm.Rename;
        rename.IsWaiting.Should().BeTrue();
        rename.ShowEditor.Should().BeFalse();

        time.Advance(TimeSpan.FromSeconds(20));

        rename.IsWaiting.Should().BeFalse();
        rename.HasTimedOut.Should().BeTrue();
        rename.ShowEditor.Should().BeFalse();
    }

    [Fact]
    public async System.Threading.Tasks.Task Rename_rows_write_selection_and_labels_back_to_config()
    {
        var settings = new FakeSettingsManager();
        var provider = new FakeProvider
        {
            Metrics = new[]
            {
                new AiMeter.Models.UsageMetric { Name = "A", TotalQuota = 100, RemainingQuota = 68 },
            },
        };
        var manager = new ProviderManager(new AiMeter.Providers.IProvider[] { provider }, settings);
        await manager.RefreshAsync();
        var vm = BuildVm(settings, manager, new FakeClaudeSession { HasSession = true });

        vm.NextCommand.Execute(null);
        vm.NextCommand.Execute(null);
        vm.NextCommand.Execute(null);

        var option = vm.Rename.MetricOptions.Single(o => o.Name == "A");
        option.CurrentValueText.Should().Be("68% left");
        option.CustomLabel = " Alpha ";
        option.IsSelected = false;

        settings.Current.MetricLabels["A"].Should().Be("Alpha");
        settings.Current.SelectedMetrics.Should().NotContain("A");
    }

    [Fact]
    public void Rerun_does_not_enable_autostart_when_it_is_not_registered()
    {
        var settings = new FakeSettingsManager();
        var startup = new FakeStartupManager { Registration = StartupRegistration.NotRegistered };
        var vm = BuildVm(settings, EmptyManager(settings), new FakeClaudeSession(),
            startup: startup, onboardingCompleted: true);

        vm.Customize.LaunchOnStartup.Should().BeFalse();

        vm.FinishCommand.Execute(null);

        startup.Registration.Should().Be(StartupRegistration.NotRegistered);
    }

    [Fact]
    public void Rerun_with_autostart_registered_keeps_the_draft_and_registration()
    {
        var settings = new FakeSettingsManager();
        var startup = new FakeStartupManager { Registration = StartupRegistration.CurrentExe };
        var vm = BuildVm(settings, EmptyManager(settings), new FakeClaudeSession(),
            startup: startup, onboardingCompleted: true);

        vm.Customize.LaunchOnStartup.Should().BeTrue();

        vm.FinishCommand.Execute(null);

        startup.Registration.Should().Be(StartupRegistration.CurrentExe);
    }
}

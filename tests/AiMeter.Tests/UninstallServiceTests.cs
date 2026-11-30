using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using AiMeter.Services;
using AiMeter.Services.Updates;
using AiMeter.Tests.Fakes;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace AiMeter.Tests;

public class UninstallServiceTests
{
    private const string ExePath = @"C:\Tools\AiMeter\AiMeter.exe";
    private const string AppDataDirectory = @"C:\Users\Test\AppData\Roaming\AiMeter";
    private const string UninstallerA = @"C:\Users\Test\AppData\Local\Programs\AiMeter\unins000.exe";
    private const string UninstallerB = @"C:\Users\Test\AppData\Local\Programs\AiMeter\unins001.exe";

    private static string NewTempDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), "AiMeterUninstallTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    private static UninstallService CreateService(
        IStartupManager startupManager,
        IProcessLauncher launcher,
        Func<string, string?>? uninstallStringProbe = null,
        Func<string, bool>? fileExists = null,
        string? tempDirectory = null)
    {
        return new UninstallService(
            startupManager,
            launcher,
            uninstallStringProbe ?? (_ => null),
            fileExists,
            () => ExePath,
            () => tempDirectory ?? Path.GetTempPath(),
            () => AppDataDirectory,
            () => @"C:\Users\Test\AppData\Local",
            NullLogger<UninstallService>.Instance);
    }

    private static UninstallPlan ManualPlan()
    {
        return new UninstallPlan(UninstallMechanism.Manual, Array.Empty<string>(), ExePath, false, AppDataDirectory);
    }

    [Fact]
    public void BuildPlan_collects_live_uninstallers_in_app_id_order()
    {
        string? Probe(string appId)
        {
            if (appId == UninstallService.AppIds[0]) return $"\"{UninstallerA}\" --flag";
            if (appId == UninstallService.AppIds[1]) return $"  \"{UninstallerB}\"  ";
            return null;
        }

        var plan = CreateService(new FakeStartupManager(), new FakeProcessLauncher(), Probe, _ => true).BuildPlan();

        plan.Mechanism.Should().Be(UninstallMechanism.Installer);
        plan.UninstallerPaths.Should().Equal(UninstallerA, UninstallerB);
        plan.HasStaleInstaller.Should().BeFalse();
        plan.ExePath.Should().Be(ExePath);
        plan.AppDataDirectory.Should().Be(AppDataDirectory);
    }

    [Fact]
    public void BuildPlan_falls_back_to_manual_and_flags_a_stale_installer()
    {
        var probe = new Func<string, string?>(_ => $"\"{UninstallerA}\"");

        var plan = CreateService(new FakeStartupManager(), new FakeProcessLauncher(), probe, _ => false).BuildPlan();

        plan.Mechanism.Should().Be(UninstallMechanism.Manual);
        plan.UninstallerPaths.Should().BeEmpty();
        plan.HasStaleInstaller.Should().BeTrue();
    }

    [Fact]
    public void BuildPlan_is_manual_and_not_stale_when_no_uninstall_keys_exist()
    {
        var plan = CreateService(new FakeStartupManager(), new FakeProcessLauncher(), _ => null, _ => true).BuildPlan();

        plan.Mechanism.Should().Be(UninstallMechanism.Manual);
        plan.UninstallerPaths.Should().BeEmpty();
        plan.HasStaleInstaller.Should().BeFalse();
    }

    [Fact]
    public void Manual_batch_deletes_the_exe_and_updater_leftovers_without_an_uninstaller()
    {
        var batch = CreateService(new FakeStartupManager(), new FakeProcessLauncher()).BuildBatchScript(ManualPlan());

        batch.Should().Contain($"del /f /q \"{ExePath}\"");
        batch.Should().Contain($"del /f /q \"{ExePath}.old\"");
        batch.Should().Contain($"for %%f in (\"{ExePath}.old-*\")");
        batch.Should().NotContain("start /wait");
    }

    [Fact]
    public void Installer_batch_runs_every_live_uninstaller_and_keeps_the_exe()
    {
        var plan = new UninstallPlan(
            UninstallMechanism.Installer,
            new[] { UninstallerA, UninstallerB },
            ExePath,
            false,
            AppDataDirectory);

        var batch = CreateService(new FakeStartupManager(), new FakeProcessLauncher()).BuildBatchScript(plan);

        batch.Should().Contain($"start /wait \"\" \"{UninstallerA}\" /VERYSILENT /SUPPRESSMSGBOXES /NORESTART");
        batch.Should().Contain($"start /wait \"\" \"{UninstallerB}\" /VERYSILENT /SUPPRESSMSGBOXES /NORESTART");
        batch.IndexOf(UninstallerA, StringComparison.Ordinal)
            .Should().BeLessThan(batch.IndexOf(UninstallerB, StringComparison.Ordinal));
        batch.Should().NotContain($"del /f /q \"{ExePath}\"");
    }

    [Fact]
    public void Installer_batch_waits_for_each_uninstaller_image_and_manual_batch_does_not()
    {
        var plan = new UninstallPlan(
            UninstallMechanism.Installer,
            new[] { UninstallerA, UninstallerB },
            ExePath,
            false,
            AppDataDirectory);

        var batch = CreateService(new FakeStartupManager(), new FakeProcessLauncher()).BuildBatchScript(plan);

        var startA = $"start /wait \"\" \"{UninstallerA}\" /VERYSILENT /SUPPRESSMSGBOXES /NORESTART";
        var startB = $"start /wait \"\" \"{UninstallerB}\" /VERYSILENT /SUPPRESSMSGBOXES /NORESTART";
        var waitA = WaitLineFor("unins000");
        var waitB = WaitLineFor("unins001");

        batch.Should().Contain(waitA);
        batch.Should().Contain(waitB);
        batch.IndexOf(startA, StringComparison.Ordinal)
            .Should().BeLessThan(batch.IndexOf(waitA, StringComparison.Ordinal));
        batch.IndexOf(waitA, StringComparison.Ordinal)
            .Should().BeLessThan(batch.IndexOf(startB, StringComparison.Ordinal));
        batch.IndexOf(startB, StringComparison.Ordinal)
            .Should().BeLessThan(batch.IndexOf(waitB, StringComparison.Ordinal));

        var manualBatch = CreateService(new FakeStartupManager(), new FakeProcessLauncher()).BuildBatchScript(ManualPlan());
        manualBatch.Should().NotContain("Get-Process -Name");
    }

    [Fact]
    public void Wipe_loop_delays_with_ping_so_it_works_without_a_console()
    {
        var batch = CreateService(new FakeStartupManager(), new FakeProcessLauncher()).BuildBatchScript(ManualPlan());

        batch.Should().Contain("ping -n 2 127.0.0.1 >nul");
        batch.Should().NotContain("timeout /t");
    }

    [Fact]
    public void Batch_shape_starts_clean_ends_self_deleting_and_reaches_done_from_both_wipe_paths()
    {
        var batch = CreateService(new FakeStartupManager(), new FakeProcessLauncher()).BuildBatchScript(ManualPlan());
        var lines = batch.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        lines[0].Should().Be("@echo off");
        lines[^1].Should().Be("del /f /q \"%~f0\"");
        batch.Split($"Wait-Process -Id {Environment.ProcessId}", StringSplitOptions.None).Should().HaveCount(2);

        var wipeFailed = batch.IndexOf(":wipefailed", StringComparison.Ordinal);
        var wiped = batch.IndexOf("\r\n:wiped\r\n", StringComparison.Ordinal);
        var report = batch.IndexOf("\r\n:report\r\n", StringComparison.Ordinal);
        var done = batch.IndexOf("\r\n:done\r\n", StringComparison.Ordinal);

        wipeFailed.Should().BeGreaterThan(0);
        wiped.Should().BeGreaterThan(wipeFailed);
        report.Should().BeGreaterThan(wiped);
        done.Should().BeGreaterThan(report);

        batch[wipeFailed..wiped].Should().Contain("goto wiped");
        batch[wiped..report].Should().Contain("if defined wipeFailed goto report");
        batch[wiped..report].Should().Contain("goto done");
    }

    [Fact]
    public void Batch_waits_for_the_current_process()
    {
        var batch = CreateService(new FakeStartupManager(), new FakeProcessLauncher()).BuildBatchScript(ManualPlan());

        batch.Should().Contain($"Wait-Process -Id {Environment.ProcessId} -ErrorAction SilentlyContinue");
    }

    [Fact]
    public void Batch_reports_a_failed_wipe_through_the_log_and_a_dialog_after_cleanup()
    {
        var batch = CreateService(new FakeStartupManager(), new FakeProcessLauncher()).BuildBatchScript(ManualPlan());

        batch.Should().Contain(":wipefailed");
        batch.Should().Contain(">>\"%LOCALAPPDATA%\\AiMeter-uninstall.log\"");
        batch.Should().Contain("dir /b \"%APPDATA%\\AiMeter\"");
        batch.Should().Contain("MessageBox");
        batch.IndexOf(":report", StringComparison.Ordinal)
            .Should().BeGreaterThan(batch.IndexOf(":wiped", StringComparison.Ordinal));
    }

    [Fact]
    public void Uninstall_removes_autostart_before_writing_and_starting_the_batch()
    {
        var directory = NewTempDirectory();
        try
        {
            var batchPath = Path.Combine(directory, "aimeter-uninstall.cmd");
            var launcher = new FakeProcessLauncher();
            var startupManager = new RecordingStartupManager(launcher, batchPath);
            var service = CreateService(startupManager, launcher, tempDirectory: directory);

            var result = service.Uninstall();

            result.Succeeded.Should().BeTrue();
            result.ErrorMessage.Should().BeNull();
            startupManager.DisableCalls.Should().Be(1);
            startupManager.BatchExistedOnDisable.Should().BeFalse();
            startupManager.LaunchesOnDisable.Should().Be(0);
            File.Exists(batchPath).Should().BeTrue();
            launcher.StartInfos.Should().ContainSingle();
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Uninstall_starts_cmd_detached_on_the_generated_batch()
    {
        var directory = NewTempDirectory();
        try
        {
            var batchPath = Path.Combine(directory, "aimeter-uninstall.cmd");
            var launcher = new FakeProcessLauncher();
            var service = CreateService(new FakeStartupManager(), launcher, tempDirectory: directory);

            service.Uninstall().Succeeded.Should().BeTrue();

            var startInfo = launcher.StartInfos[0];
            startInfo.FileName.Should().Be("cmd.exe");
            startInfo.UseShellExecute.Should().BeFalse();
            startInfo.CreateNoWindow.Should().BeTrue();
            startInfo.ArgumentList.Should().Contain("/c");
            startInfo.ArgumentList.Should().Contain(batchPath);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Uninstall_restores_autostart_when_the_batch_cannot_be_written_and_it_was_registered()
    {
        var directory = NewTempDirectory();
        try
        {
            var missing = Path.Combine(directory, "missing");
            var launcher = new FakeProcessLauncher();
            var startupManager = new RecordingStartupManager(launcher, Path.Combine(missing, "aimeter-uninstall.cmd"));
            var service = CreateService(startupManager, launcher, tempDirectory: missing);

            var result = service.Uninstall();

            result.Succeeded.Should().BeFalse();
            result.ErrorMessage.Should().NotBeNullOrWhiteSpace();
            launcher.StartInfos.Should().BeEmpty();
            startupManager.SetEnabledCalls.Should().Equal(false, true);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Uninstall_leaves_autostart_off_when_the_batch_cannot_be_written_and_it_was_not_registered()
    {
        var directory = NewTempDirectory();
        try
        {
            var missing = Path.Combine(directory, "missing");
            var launcher = new FakeProcessLauncher();
            var startupManager = new RecordingStartupManager(
                launcher,
                Path.Combine(missing, "aimeter-uninstall.cmd"),
                StartupRegistration.NotRegistered);
            var service = CreateService(startupManager, launcher, tempDirectory: missing);

            var result = service.Uninstall();

            result.Succeeded.Should().BeFalse();
            launcher.StartInfos.Should().BeEmpty();
            startupManager.SetEnabledCalls.Should().Equal(false);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static string WaitLineFor(string imageName) =>
        $"powershell -NoProfile -Command \"$n='{imageName}'; for($i=0;$i -lt 120;$i++){{ if(-not (Get-Process -Name $n -ErrorAction SilentlyContinue)){{ break }}; Start-Sleep -Milliseconds 500 }}\"";

    private sealed class RecordingStartupManager : IStartupManager
    {
        private readonly FakeProcessLauncher _launcher;
        private readonly string _batchPath;

        public RecordingStartupManager(
            FakeProcessLauncher launcher,
            string batchPath,
            StartupRegistration initialRegistration = StartupRegistration.CurrentExe)
        {
            _launcher = launcher;
            _batchPath = batchPath;
            Registration = initialRegistration;
            RegisteredPath = initialRegistration == StartupRegistration.NotRegistered ? null : ExePath;
        }

        public int DisableCalls { get; private set; }

        public List<bool> SetEnabledCalls { get; } = new();

        public bool BatchExistedOnDisable { get; private set; }

        public int LaunchesOnDisable { get; private set; }

        public StartupRegistration Registration { get; private set; }

        public string? RegisteredPath { get; private set; }

        public event EventHandler? Changed;

        public void SetEnabled(bool enabled)
        {
            SetEnabledCalls.Add(enabled);
            if (!enabled)
            {
                DisableCalls++;
            }

            BatchExistedOnDisable = File.Exists(_batchPath);
            LaunchesOnDisable = _launcher.StartInfos.Count;
            Registration = enabled ? StartupRegistration.CurrentExe : StartupRegistration.NotRegistered;
            RegisteredPath = enabled ? ExePath : null;
            Changed?.Invoke(this, EventArgs.Empty);
        }

        public bool RepairIfDeadPath()
        {
            return false;
        }
    }
}

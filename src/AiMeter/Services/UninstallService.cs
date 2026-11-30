using System.Diagnostics;
using System.IO;
using System.Text;
using AiMeter.Services.Updates;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace AiMeter.Services;

/// <summary>
/// Builds the uninstall plan and prepares a cleanup batch that removes everything AiMeter
/// leaves behind once the process exits. Nothing is deleted in-process.
/// </summary>
public sealed class UninstallService : IUninstallService
{
    private const string UninstallKeyPrefix = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
    private const string BatchFileName = "aimeter-uninstall.cmd";
    private const string FailureLogFileName = "AiMeter-uninstall.log";
    private const int WipeAttempts = 10;

    private readonly IStartupManager _startupManager;
    private readonly IProcessLauncher _processLauncher;
    private readonly Func<string, string?> _uninstallStringProbe;
    private readonly Func<string, bool> _fileExists;
    private readonly Func<string?> _processPathProvider;
    private readonly Func<string> _tempDirectoryProvider;
    private readonly Func<string> _appDataDirectoryProvider;
    private readonly Func<string> _localAppDataDirectoryProvider;
    private readonly ILogger<UninstallService>? _logger;

    /// <summary>ARP entry ids the installers register; the <c>_is1</c> suffix is appended when probing.</summary>
    public static readonly string[] AppIds =
    {
        "8F3B7B7B-3B4B-4B9B-9B7B-1A2B3C4D5E6F",
        "A1C2D3E4-F5A6-4B7C-8D9E-0F1A2B3C4D5E",
    };

    /// <summary>
    /// Creates the service. Optional parameters replace environment probes in tests;
    /// Microsoft DI resolves the defaults.
    /// </summary>
    public UninstallService(
        IStartupManager startupManager,
        IProcessLauncher processLauncher,
        Func<string, string?>? uninstallStringProbe = null,
        Func<string, bool>? fileExists = null,
        Func<string?>? processPathProvider = null,
        Func<string>? tempDirectoryProvider = null,
        Func<string>? appDataDirectoryProvider = null,
        Func<string>? localAppDataDirectoryProvider = null,
        ILogger<UninstallService>? logger = null)
    {
        _startupManager = startupManager;
        _processLauncher = processLauncher;
        _uninstallStringProbe = uninstallStringProbe ?? ReadUninstallString;
        _fileExists = fileExists ?? File.Exists;
        _processPathProvider = processPathProvider ?? (() => Environment.ProcessPath);
        _tempDirectoryProvider = tempDirectoryProvider ?? Path.GetTempPath;
        _appDataDirectoryProvider = appDataDirectoryProvider ?? GetDefaultAppDataDirectory;
        _localAppDataDirectoryProvider = localAppDataDirectoryProvider ?? GetDefaultLocalAppDataDirectory;
        _logger = logger;
    }

    /// <inheritdoc />
    public UninstallPlan BuildPlan()
    {
        var uninstallers = new List<string>();
        var hasStaleInstaller = false;

        foreach (var appId in AppIds)
        {
            var uninstallString = _uninstallStringProbe(appId);
            if (uninstallString is null)
            {
                continue;
            }

            var path = ParseUninstallerPath(uninstallString);
            if (path is not null && _fileExists(path))
            {
                uninstallers.Add(path);
            }
            else
            {
                hasStaleInstaller = true;
            }
        }

        var mechanism = uninstallers.Count > 0 ? UninstallMechanism.Installer : UninstallMechanism.Manual;
        return new UninstallPlan(
            mechanism,
            uninstallers,
            _processPathProvider() ?? string.Empty,
            hasStaleInstaller,
            _appDataDirectoryProvider());
    }

    /// <inheritdoc />
    public UninstallResult Uninstall()
    {
        var wasRegistered = false;
        try
        {
            wasRegistered = _startupManager.Registration != StartupRegistration.NotRegistered;

            // First, so a crash before exit cannot leave autostart behind.
            _startupManager.SetEnabled(false);

            var plan = BuildPlan();
            var batchPath = Path.Combine(_tempDirectoryProvider(), BatchFileName);
            var batchText = BuildBatchScript(plan);
            File.WriteAllText(batchPath, batchText, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            var startInfo = new ProcessStartInfo("cmd.exe")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            startInfo.ArgumentList.Add("/c");
            startInfo.ArgumentList.Add(batchPath);
            _processLauncher.Start(startInfo);

            _logger?.LogInformation(
                "Started uninstall cleanup batch; wipe failures are reported in {LogPath}.",
                Path.Combine(_localAppDataDirectoryProvider(), FailureLogFileName));

            return new UninstallResult(true, null);
        }
        catch (Exception ex)
        {
            // The app keeps running, so put the user's autostart preference back.
            if (wasRegistered)
            {
                try
                {
                    _startupManager.SetEnabled(true);
                }
                catch (Exception restoreException)
                {
                    _logger?.LogDebug(restoreException, "Could not restore autostart after a failed uninstall.");
                }
            }

            _logger?.LogError(ex, "Could not prepare the uninstall.");
            return new UninstallResult(false, "AiMeter could not prepare the uninstall. See the log for details.");
        }
    }

    /// <summary>
    /// Generates the cleanup batch for <paramref name="plan"/>. Public so tests can assert on it
    /// without running cmd.
    /// </summary>
    public string BuildBatchScript(UninstallPlan plan)
    {
        var script = new StringBuilder();
        void Line(string text = "") => script.Append(text).Append("\r\n");

        Line("@echo off");
        Line("setlocal");
        Line("rem AiMeter uninstall cleanup batch (plan 0017). Generated fresh for every uninstall.");
        Line();
        Line($"powershell -NoProfile -Command \"Wait-Process -Id {Environment.ProcessId} -ErrorAction SilentlyContinue\"");
        Line();
        Line("powershell -NoProfile -Command \"Get-CimInstance Win32_Process -Filter 'Name=''msedgewebview2.exe''' | Where-Object { $_.CommandLine -like '*AiMeter\\WebView2*' } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }\"");
        Line();
        Line("set /a wipeAttempts=0");
        Line(":wipe");
        Line("rd /s /q \"%APPDATA%\\AiMeter\" >nul 2>&1");
        Line("if not exist \"%APPDATA%\\AiMeter\" goto wiped");
        Line("set /a wipeAttempts+=1");
        Line($"if %wipeAttempts% geq {WipeAttempts} goto wipefailed");
        Line("ping -n 2 127.0.0.1 >nul");
        Line("goto wipe");
        Line();
        Line(":wipefailed");
        Line("echo [%date% %time%] AiMeter uninstall could not remove \"%APPDATA%\\AiMeter\" after %wipeAttempts% attempts. Surviving entries:>>\"%LOCALAPPDATA%\\AiMeter-uninstall.log\"");
        Line("dir /b \"%APPDATA%\\AiMeter\" >>\"%LOCALAPPDATA%\\AiMeter-uninstall.log\" 2>nul");
        Line("set wipeFailed=1");
        Line("goto wiped");
        Line();
        Line(":wiped");
        if (plan.Mechanism == UninstallMechanism.Installer)
        {
            foreach (var uninstaller in plan.UninstallerPaths)
            {
                Line($"start /wait \"\" \"{uninstaller}\" /VERYSILENT /SUPPRESSMSGBOXES /NORESTART");

                // start /wait only waits for the bootstrap; poll until the real uninstaller image exits
                // (60 s cap) so two AppIds cannot tear down the same directory and ARP keys concurrently.
                var imageName = Path.GetFileNameWithoutExtension(uninstaller);
                Line($"powershell -NoProfile -Command \"$n='{imageName}'; for($i=0;$i -lt 120;$i++){{ if(-not (Get-Process -Name $n -ErrorAction SilentlyContinue)){{ break }}; Start-Sleep -Milliseconds 500 }}\"");
            }
        }
        else if (!string.IsNullOrWhiteSpace(plan.ExePath))
        {
            Line($"del /f /q \"{plan.ExePath}\" >nul 2>&1");
            Line($"del /f /q \"{plan.ExePath}.old\" >nul 2>&1");
            Line($"for %%f in (\"{plan.ExePath}.old-*\") do del /f /q \"%%~f\" >nul 2>&1");
        }

        Line();
        Line("if defined wipeFailed goto report");
        Line("goto done");
        Line();
        Line(":report");
        Line("powershell -NoProfile -Command \"Add-Type -AssemblyName PresentationFramework; [System.Windows.MessageBox]::Show('AiMeter could not remove all of its data from %APPDATA%\\AiMeter. See %LOCALAPPDATA%\\AiMeter-uninstall.log for details.','AiMeter uninstall')\"");
        Line();
        Line(":done");
        Line("del /f /q \"%~f0\"");
        return script.ToString();
    }

    private static string? ReadUninstallString(string appId)
    {
        using var key = Registry.CurrentUser.OpenSubKey($@"{UninstallKeyPrefix}\{appId}_is1");
        return key?.GetValue("UninstallString") as string;
    }

    private static string? ParseUninstallerPath(string uninstallString)
    {
        var value = uninstallString.Trim();
        if (value.Length == 0)
        {
            return null;
        }

        if (value[0] != '"')
        {
            return value;
        }

        var closingQuote = value.IndexOf('"', 1);
        return closingQuote > 1 ? value[1..closingQuote] : null;
    }

    private static string GetDefaultAppDataDirectory()
    {
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AiMeter");
    }

    private static string GetDefaultLocalAppDataDirectory()
    {
        return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    }
}

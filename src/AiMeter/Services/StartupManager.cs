using System;
using System.IO;
using Microsoft.Win32;

namespace AiMeter.Services;

/// <summary>
/// Toggles "launch at Windows startup" via the per-user Run registry key. The registry is the
/// single source of truth (Windows reads it at sign-in), so the settings checkbox reflects and
/// writes it directly rather than mirroring it into settings.json.
/// </summary>
public class StartupManager : IStartupManager
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "AiMeter";

    public StartupRegistration Registration =>
        StartupRegistrationEvaluator.Evaluate(ReadRunValue(), Environment.ProcessPath);

    public string? RegisteredPath => StartupRegistrationEvaluator.ExtractPath(ReadRunValue());

    public event EventHandler? Changed;

    public void SetEnabled(bool enabled)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
                        ?? Registry.CurrentUser.CreateSubKey(RunKeyPath);
        if (key is null) return;

        if (enabled)
        {
            WriteCurrentExe(key);
        }
        else
        {
            key.DeleteValue(ValueName, throwOnMissingValue: false);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public bool RepairIfDeadPath()
    {
        var registeredPath = RegisteredPath;
        if (registeredPath is null
            || string.Equals(registeredPath, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)
            || File.Exists(registeredPath))
        {
            return false;
        }

        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
                        ?? Registry.CurrentUser.CreateSubKey(RunKeyPath);
        if (key is null) return false;

        WriteCurrentExe(key);
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    private static string? ReadRunValue()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath);
        return key?.GetValue(ValueName) as string;
    }

    private static void WriteCurrentExe(RegistryKey key)
    {
        // Quote the path so a space in the install location doesn't split the command.
        var exePath = Environment.ProcessPath;
        if (!string.IsNullOrEmpty(exePath))
        {
            key.SetValue(ValueName, $"\"{exePath}\"");
        }
    }
}

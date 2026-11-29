using AiMeter.Services;

namespace AiMeter.Tests.Fakes;

/// <summary>In-memory IStartupManager stub (no registry access in tests).</summary>
public sealed class FakeStartupManager : IStartupManager
{
    public const string CurrentExePath = @"C:\AiMeter\AiMeter.exe";

    public StartupRegistration Registration { get; set; }

    public string? RegisteredPath { get; set; }

    public bool IsEnabled => Registration != StartupRegistration.NotRegistered;

    public bool RepairIfDeadPathResult { get; set; }

    public event EventHandler? Changed;

    public void SetEnabled(bool enabled)
    {
        if (enabled)
        {
            Registration = StartupRegistration.CurrentExe;
            RegisteredPath = CurrentExePath;
        }
        else
        {
            Registration = StartupRegistration.NotRegistered;
            RegisteredPath = null;
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public bool RepairIfDeadPath()
    {
        if (!RepairIfDeadPathResult) return false;

        SetEnabled(true);
        return true;
    }
}

using System;
using System.Collections.Generic;
using AiMeter.Services;

namespace AiMeter.Tests.Fakes;

/// <summary>In-memory IUninstallService stub; records calls and returns the configured plan/result.</summary>
public sealed class FakeUninstallService : IUninstallService
{
    public UninstallPlan Plan { get; set; } = new(UninstallMechanism.Manual,
        Array.Empty<string>(), @"C:\Apps\AiMeter.exe", false, @"%AppData%\AiMeter");

    public UninstallResult Result { get; set; } = new(true, null);

    /// <summary>Thrown by <see cref="BuildPlan"/> when set, like a failing registry probe.</summary>
    public Exception? PlanException { get; set; }

    public int BuildPlanCallCount { get; private set; }

    public int UninstallCallCount { get; private set; }

    public UninstallPlan BuildPlan()
    {
        BuildPlanCallCount++;
        if (PlanException is not null) throw PlanException;
        return Plan;
    }

    public UninstallResult Uninstall()
    {
        UninstallCallCount++;
        return Result;
    }
}

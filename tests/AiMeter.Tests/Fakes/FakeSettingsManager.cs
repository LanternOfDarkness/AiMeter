using System;
using AiMeter.Managers;
using AiMeter.Models;

namespace AiMeter.Tests.Fakes;

/// <summary>
/// Disk-free ISettingsManager for tests. Holds a live AppConfig and counts Save calls
/// so tests can assert whether persistence (or anything that triggers it) ran.
/// Edit-session tests use the real <see cref="SettingsManager"/> against a temp file.
/// </summary>
public sealed class FakeSettingsManager : ISettingsManager
{
    public AppConfig Current { get; set; } = new();

    public int SaveCallCount { get; private set; }

    public bool IsEditing => false;

    public bool HasPendingChanges => false;

    public event EventHandler? PendingChangesChanged
    {
        add { }
        remove { }
    }

    public void Load() { }

    public void Save() => SaveCallCount++;

    public void ApplyPersistentSetting(Action<AppConfig> apply) => apply(Current);

    public void BeginEdit() { }

    public void CommitEdit() { }

    public void CancelEdit() { }
}

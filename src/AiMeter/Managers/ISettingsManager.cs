using System;
using AiMeter.Models;

namespace AiMeter.Managers;

public interface ISettingsManager
{
    AppConfig Current { get; }

    /// <summary>True while a settings edit session is open (changes are previews).</summary>
    bool IsEditing { get; }

    /// <summary>True when the user settings differ from the edit session's snapshot.</summary>
    bool HasPendingChanges { get; }

    void Load();
    void Save();

    /// <summary>
    /// Applies a setting that must persist immediately even during an edit session: the change
    /// lands on <see cref="Current"/> and on the edit snapshot, so a later Save keeps it.
    /// </summary>
    void ApplyPersistentSetting(Action<AppConfig> apply);

    /// <summary>Snapshots the user settings so they can be restored by <see cref="CancelEdit"/>.</summary>
    void BeginEdit();

    /// <summary>Writes the current settings to disk and ends the edit session (no-op outside one).</summary>
    void CommitEdit();

    /// <summary>Restores the settings from the snapshot and ends the edit session (no-op outside one).</summary>
    void CancelEdit();

    event EventHandler? PendingChangesChanged;
}

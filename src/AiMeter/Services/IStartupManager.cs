namespace AiMeter.Services;

/// <summary>How the Windows Run value relates to the currently running exe.</summary>
public enum StartupRegistration
{
    /// <summary>No Run value is present.</summary>
    NotRegistered,

    /// <summary>The Run value points at the currently running exe.</summary>
    CurrentExe,

    /// <summary>The Run value exists but points at a different path.</summary>
    OtherPath,
}

/// <summary>Toggles whether AiMeter launches automatically when the user signs into Windows.</summary>
public interface IStartupManager
{
    /// <summary>Whether the Run entry is absent, points at this exe, or points elsewhere.</summary>
    StartupRegistration Registration { get; }

    /// <summary>Unquoted path from the Run value; null when no entry is present.</summary>
    string? RegisteredPath { get; }

    /// <summary>Registers the current exe (or removes the registration).</summary>
    void SetEnabled(bool enabled);

    /// <summary>Repoints a registration at a missing path to this exe; true if rewritten.</summary>
    bool RepairIfDeadPath();

    /// <summary>Raised after any registry write and after self-heal.</summary>
    event EventHandler? Changed;
}

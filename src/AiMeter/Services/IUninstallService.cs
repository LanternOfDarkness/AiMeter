namespace AiMeter.Services;

/// <summary>How the uninstall removes the program files.</summary>
public enum UninstallMechanism
{
    /// <summary>A live Inno uninstaller runs after the app exits.</summary>
    Installer,

    /// <summary>No live uninstaller exists; the cleanup batch deletes the exe itself.</summary>
    Manual,
}

/// <summary>What an uninstall will remove, produced without changing anything on disk or in the registry.</summary>
public sealed record UninstallPlan(
    UninstallMechanism Mechanism,
    IReadOnlyList<string> UninstallerPaths,
    string ExePath,
    bool HasStaleInstaller,
    string AppDataDirectory);

/// <summary>Outcome of preparing the uninstall; a failure means nothing was started.</summary>
public sealed record UninstallResult(bool Succeeded, string? ErrorMessage);

/// <summary>Removes AiMeter's per-user footprint after the app exits.</summary>
public interface IUninstallService
{
    /// <summary>Probes the registry and file system for a plan; deletes nothing.</summary>
    UninstallPlan BuildPlan();

    /// <summary>
    /// Removes the Run value, writes and starts the cleanup batch, and returns without waiting.
    /// The caller must exit immediately.
    /// </summary>
    UninstallResult Uninstall();
}

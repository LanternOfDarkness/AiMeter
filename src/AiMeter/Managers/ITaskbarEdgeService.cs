using AiMeter.Models;
using System.Windows;

namespace AiMeter.Managers;

/// <summary>
/// Answers where the Windows taskbar is docked. The service owns a hidden top-level window and
/// raises <see cref="Changed"/> when the primary taskbar's edge or thickness changes.
/// </summary>
public interface ITaskbarEdgeService
{
    /// <summary>The primary taskbar's edge; this is the edge a deskband attaches to.</summary>
    TaskbarEdge PrimaryEdge { get; }

    /// <summary>
    /// Detects the edge for another monitor and returns a DPI-scaled, clamped thickness in DIPs.
    /// </summary>
    (TaskbarEdge Edge, double Thickness) DetectForMonitor(Rect monitor, Rect work);

    /// <summary>Raised when the primary taskbar's edge or thickness actually changed.</summary>
    event EventHandler? Changed;
}

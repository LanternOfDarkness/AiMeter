using System;

namespace AiMeter.Managers;

/// <summary>
/// One answer to "can Deskband run right now", shared by the widget toggle, the host manager
/// and Settings. Carries the session latch set after a failed attach.
/// </summary>
public interface IDeskbandAvailability
{
    /// <summary>True when Deskband can be entered now: OS-capable, bottom taskbar, not latched.</summary>
    bool IsAvailable { get; }

    /// <summary>True once an attach failed this session; Deskband is not retried until restart.</summary>
    bool IsLatched { get; }

    /// <summary>Latches Deskband unavailable for the rest of the session. Idempotent.</summary>
    void MarkUnavailable();

    /// <summary>Raised when the taskbar edge changes, or once when the latch is first set.</summary>
    event EventHandler? Changed;
}

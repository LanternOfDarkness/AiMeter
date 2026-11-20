using System;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using AiMeter.Models;
using AiMeter.ViewModels;
using AiMeter.Views;
using Microsoft.Extensions.Logging;

namespace AiMeter.Managers;

/// <summary>
/// Owns the lifetime switch between the free-floating <see cref="WidgetWindow"/> and the
/// taskbar-hosted <see cref="Views.DeskbandWidgetWindow"/>. Exactly one of the two is live at
/// any time: in Deskband mode the floating window is hidden via <c>HideByUser()</c> (which its
/// self-heal timer respects) and the deskband host is created; every other mode disposes the
/// deskband host and shows the floating window again.
/// </summary>
public sealed class WidgetHostManager : IDisposable
{
    private readonly WidgetWindow _floating;
    private readonly WidgetViewModel _viewModel;
    private readonly ISettingsManager _settingsManager;
    private readonly IDeskbandAvailability _availability;
    private readonly ILogger<WidgetHostManager>? _logger;
    private DeskbandWidgetWindow? _deskband;

    // Guards the async mode-switch / recreation paths against re-entrancy: both run on the UI
    // thread but await the library's layout-ready task, during which another config change or
    // recreation event could otherwise start a second overlapping switch.
    private bool _switching;

    // Set when a mode change arrives while a switch is in flight (the deskband attach can take
    // up to 10s); re-runs the switch once afterwards so the change isn't dropped.
    private bool _applyAgain;

    // Set when the library asks for a recreation while a switch is in flight; replayed once
    // afterwards (and preferred over a queued apply, see EndSwitch).
    private bool _recreatePending;
    private bool _disposed;

    public WidgetHostManager(WidgetWindow floating, WidgetViewModel viewModel,
        ISettingsManager settingsManager, IDeskbandAvailability availability,
        ILogger<WidgetHostManager>? logger = null)
    {
        _floating = floating;
        _viewModel = viewModel;
        _settingsManager = settingsManager;
        _availability = availability;
        _logger = logger;
        _settingsManager.Current.PropertyChanged += OnConfigChanged;
        _availability.Changed += OnEdgeChanged;
    }

    /// <summary>Applies the persisted layout mode at startup.</summary>
    public void Initialize() => ApplyMode();

    /// <summary>
    /// Tray "Show Widget". In Deskband mode the library/taskbar governs visibility, so there
    /// is no floating window to re-show and this is intentionally a no-op.
    /// </summary>
    public void ShowWidget()
    {
        if (EffectiveMode() == WidgetLayoutMode.Deskband) return;

        // Re-showing from the tray is intentional, so clear any prior user-hide.
        _floating.IsUserHidden = false;
        _floating.Show();
        if (_floating.WindowState == WindowState.Minimized)
        {
            _floating.WindowState = WindowState.Normal;
        }
        _floating.Activate();
    }

    private void OnConfigChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppConfig.WidgetLayoutMode))
        {
            ApplyMode();
        }
    }

    private void OnEdgeChanged(object? sender, EventArgs e) => ApplyMode();

    /// <summary>
    /// The mode actually in force. Deskband requires 24H2+, a bottom primary taskbar (the edge
    /// a deskband attaches to) and no failed attach this session; otherwise, if the config asks
    /// for Deskband, fall back to Taskbar. Non-Deskband configs pass through unchanged.
    /// </summary>
    private WidgetLayoutMode EffectiveMode()
    {
        var config = _settingsManager.Current;
        if (config.WidgetLayoutMode != WidgetLayoutMode.Deskband)
        {
            return config.WidgetLayoutMode;
        }

        return _availability.IsAvailable
            ? WidgetLayoutMode.Deskband
            : WidgetLayoutMode.Taskbar;
    }

    private async void ApplyMode()
    {
        if (_disposed) return;
        if (_switching)
        {
            _applyAgain = true;
            return;
        }

        _switching = true;
        try
        {
            var effective = EffectiveMode();
            _viewModel.EffectiveLayoutMode = effective;
            if (effective == WidgetLayoutMode.Deskband)
            {
                // Hide through HideByUser so the floating window's self-heal timer doesn't
                // resurrect it while the deskband host is the visible representation.
                _floating.HideByUser();

                if (_deskband is null)
                {
                    // On failure this latches Taskbar for the session, so the re-evaluation
                    // below takes the fallback branch and shows the floating window.
                    await TryCreateAndAttachDeskbandAsync();
                    effective = EffectiveMode();
                    _viewModel.EffectiveLayoutMode = effective;
                }
            }

            if (effective != WidgetLayoutMode.Deskband)
            {
                DisposeDeskband();
                _floating.IsUserHidden = false;
                _floating.Show();
            }
        }
        finally
        {
            EndSwitch();
        }
    }

    /// <summary>
    /// Creates the deskband host and waits for the library to report its layout ready, with a
    /// bounded timeout so a shell replacement that never completes can't hang the switch.
    /// A failure (timeout, cancellation or any exception) latches Taskbar for this session and
    /// returns false; it never propagates. A fault after the timeout is logged.
    /// </summary>
    private async Task<bool> TryCreateAndAttachDeskbandAsync()
    {
        DeskbandWidgetWindow? window = null;
        Task? prepare = null;
        try
        {
            window = new DeskbandWidgetWindow(_viewModel);
            window.RecreationRequired += OnRecreationRequired;
            _deskband = window;

            // The library has no cancellable overload: WaitAsync only stops waiting, the attach
            // itself keeps running, so its task is kept to observe a failure after the timeout.
            prepare = window.PrepareAsync();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await prepare.WaitAsync(cts.Token);
            window.Show();
            return true;
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Deskband attach failed; falling back to Taskbar for this session.");
            if (prepare is { IsCompleted: false })
            {
                _ = prepare.ContinueWith(
                    t => _logger?.LogWarning(t.Exception, "Deskband attach failed after the switch timed out."),
                    TaskContinuationOptions.OnlyOnFaulted);
            }

            _availability.MarkUnavailable();
            DisposeDeskband();
            _viewModel.EffectiveLayoutMode = WidgetLayoutMode.Taskbar;
            _floating.IsUserHidden = false;
            _floating.Show();
            return false;
        }
    }

    /// <summary>
    /// The library recreated the taskbar window (e.g. Explorer restarted). Rebuild the host
    /// against the new taskbar HWND. A recreation that arrives during a switch is queued and
    /// replayed by <see cref="EndSwitch"/> instead of starting a second overlapping pass.
    /// </summary>
    private void OnRecreationRequired(object? sender, EventArgs e)
    {
        if (_disposed) return;
        if (_switching)
        {
            _recreatePending = true;
            return;
        }

        DisposeDeskband();
        ApplyMode();
    }

    /// <summary>
    /// Single exit path for both switch holders: releases <c>_switching</c> and replays the
    /// queued work. A queued recreation wins over a queued apply because the recreation pass
    /// re-evaluates the mode itself; otherwise one queued <see cref="ApplyMode"/> runs (bounded -
    /// that pass drains the latch again). A no-op after disposal.
    /// </summary>
    private void EndSwitch()
    {
        _switching = false;

        if (_disposed) return;

        if (_recreatePending)
        {
            _recreatePending = false;
            _applyAgain = false;
            DisposeDeskband();
            ApplyMode();
            return;
        }

        if (!_applyAgain) return;

        _applyAgain = false;
        ApplyMode();
    }

    private void DisposeDeskband()
    {
        if (_deskband is null) return;

        _deskband.RecreationRequired -= OnRecreationRequired;
        _deskband.DisposeHost();
        _deskband.Close();
        _deskband = null;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _settingsManager.Current.PropertyChanged -= OnConfigChanged;
        _availability.Changed -= OnEdgeChanged;
        DisposeDeskband();
    }
}

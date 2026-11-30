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

    // Set when the library asks for a recreation while a switch is in flight; replayed by the
    // converging loop (which prefers it over a plain mode re-evaluation, see ApplyMode).
    private bool _recreatePending;
    private bool _disposed;

    // A concurrent config/edge change can invalidate the mode while the deskband attach is in
    // flight, so ApplyMode re-evaluates after each switch. This bounds the retries in case the
    // environment keeps changing underneath it.
    private const int MaxSwitchAttempts = 8;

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
    /// Tray popup "Show Widget". Leaving tray-only mode persists the flag first so the config change
    /// shows or attaches the widget. In Deskband mode the library/taskbar governs visibility
    /// and the attach is asynchronous, so there is no floating window to re-show.
    /// </summary>
    public void ShowWidget()
    {
        var config = _settingsManager.Current;
        if (!config.WidgetVisible)
        {
            _settingsManager.ApplyPersistentSetting(c => c.WidgetVisible = true);
            _settingsManager.Save();
        }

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

    /// <summary>Tray popup "Hide Widget": enter tray-only mode and hide the Deskband and floating widget.</summary>
    public void HideWidget()
    {
        var config = _settingsManager.Current;
        if (!config.WidgetVisible) return;

        _settingsManager.ApplyPersistentSetting(c => c.WidgetVisible = false);
        _settingsManager.Save();
    }

    private void OnConfigChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppConfig.WidgetLayoutMode) ||
            e.PropertyName == nameof(AppConfig.WidgetVisible))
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

        // A call that arrives during a switch needs no flag: the loop below re-reads the
        // effective mode after every switch and runs again if it no longer matches.
        if (_switching) return;

        _switching = true;
        try
        {
            var converged = false;
            for (var attempt = 0; attempt < MaxSwitchAttempts; attempt++)
            {
                if (_disposed) return;

                if (_recreatePending)
                {
                    _recreatePending = false;
                    DisposeDeskband();
                }

                await ApplyModeOnceAsync();
                if (_disposed) return;

                // A switch is done only when the host matches what the config/availability now
                // ask for and no recreation is queued.
                if (!_recreatePending && EffectiveMode() == _viewModel.EffectiveLayoutMode)
                {
                    converged = true;
                    break;
                }
            }

            if (!converged)
            {
                _recreatePending = false;
                _logger?.LogWarning(
                    "Layout mode did not converge after {Attempts} switches; last applied mode {Mode}.",
                    MaxSwitchAttempts, _viewModel.EffectiveLayoutMode);
            }
        }
        finally
        {
            _switching = false;
        }
    }

    /// <summary>One switch pass: create/dispose the deskband and show/hide the floating window.</summary>
    private async Task ApplyModeOnceAsync()
    {
        var config = _settingsManager.Current;
        var effective = EffectiveMode();
        _viewModel.EffectiveLayoutMode = effective;

        // Tray-only mode hides both representations, before any attach or show.
        if (!config.WidgetVisible)
        {
            DisposeDeskband();
            _floating.HideByUser();
            return;
        }

        if (WidgetPresentation.ShouldAttachDeskband(effective, config.WidgetVisible))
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

                // A hide can arrive while the attach is in flight (up to 10 s); the newly
                // shown deskband or fallback floating window must not survive it.
                config = _settingsManager.Current;
                if (!config.WidgetVisible)
                {
                    DisposeDeskband();
                    _floating.HideByUser();
                    return;
                }
            }
        }

        if (WidgetPresentation.ShouldShowFloating(effective, config.WidgetVisible))
        {
            DisposeDeskband();
            _floating.IsUserHidden = false;
            _floating.Show();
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
    /// picked up by the converging loop in <see cref="ApplyMode"/>.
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

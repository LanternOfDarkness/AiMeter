using System;
using AiMeter.ViewModels;

namespace AiMeter.Managers;

/// <summary>
/// Live <see cref="IDeskbandAvailability"/>: evaluates OS support, the primary taskbar edge and
/// the session latch on every read, and relays taskbar edge changes so consumers re-query.
/// </summary>
public sealed class DeskbandAvailability : IDeskbandAvailability
{
    private readonly ITaskbarEdgeService _edgeService;
    private readonly ISettingsManager _settingsManager;
    private bool _latched;

    public DeskbandAvailability(ITaskbarEdgeService edgeService, ISettingsManager settingsManager)
    {
        _edgeService = edgeService;
        _settingsManager = settingsManager;
        _edgeService.Changed += OnEdgeChanged;
    }

    public bool IsAvailable => WidgetViewModel.IsDeskbandAvailable(
        _settingsManager.Current.IsDeskbandSupported, _edgeService.PrimaryEdge, _latched);

    public bool IsLatched => _latched;

    public void MarkUnavailable()
    {
        if (_latched) return;

        _latched = true;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public event EventHandler? Changed;

    private void OnEdgeChanged(object? sender, EventArgs e) => Changed?.Invoke(this, EventArgs.Empty);
}

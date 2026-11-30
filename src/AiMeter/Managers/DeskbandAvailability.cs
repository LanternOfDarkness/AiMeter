using System;
using AiMeter.ViewModels;

namespace AiMeter.Managers;

/// <summary>
/// Live <see cref="IDeskbandAvailability"/>: evaluates OS support and the session latch on
/// every read, and raises <see cref="Changed"/> when the latch is set so consumers re-query.
/// </summary>
public sealed class DeskbandAvailability : IDeskbandAvailability
{
    private readonly ISettingsManager _settingsManager;
    private bool _latched;

    public DeskbandAvailability(ISettingsManager settingsManager)
    {
        _settingsManager = settingsManager;
    }

    public bool IsAvailable => WidgetViewModel.IsDeskbandAvailable(
        _settingsManager.Current.IsDeskbandSupported, _latched);

    public bool IsLatched => _latched;

    public void MarkUnavailable()
    {
        if (_latched) return;

        _latched = true;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public event EventHandler? Changed;
}

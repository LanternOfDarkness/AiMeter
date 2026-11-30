using System;
using AiMeter.Interop;
using AiMeter.Views;
using Microsoft.Extensions.DependencyInjection;

namespace AiMeter.Services;

/// <summary>
/// Owns the single first-launch wizard window. The window is created on demand from DI and
/// closes for real when finished, so starting setup again always begins a fresh session.
/// </summary>
public sealed class OnboardingService
{
    private readonly IServiceProvider _serviceProvider;
    private OnboardingWindow? _window;

    public OnboardingService(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    /// <summary>True while the wizard window is open.</summary>
    public bool IsOpen => _window is not null;

    /// <summary>Raised once the wizard commits and closes.</summary>
    public event EventHandler? Finished;

    /// <summary>Shows the wizard, or activates the open one.</summary>
    public void Show()
    {
        if (TryActivate()) return;

        var window = _serviceProvider.GetRequiredService<OnboardingWindow>();
        _window = window;

        window.Finished += (_, _) => Finished?.Invoke(this, EventArgs.Empty);
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_window, window))
            {
                _window = null;
            }
        };

        window.Show();

        // The first-launch wizard is the app's whole UI on a fresh install, so it must not
        // end up behind other windows when the process was started without foreground
        // rights (autostart, scripted start).
        ForegroundWindow.BringToForeground(window);
    }

    /// <summary>Activates the open wizard; false when it is not open.</summary>
    public bool TryActivate()
    {
        if (_window is null) return false;

        if (_window.WindowState == System.Windows.WindowState.Minimized)
        {
            _window.WindowState = System.Windows.WindowState.Normal;
        }

        _window.Show();
        _window.Activate();
        return true;
    }
}

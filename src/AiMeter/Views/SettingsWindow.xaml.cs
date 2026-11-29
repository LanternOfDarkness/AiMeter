using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using AiMeter.Interop;
using AiMeter.ViewModels;

namespace AiMeter.Views;

public partial class SettingsWindow : Window
{
    public SettingsWindow(SettingsViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;

        // Applied here (not the ctor) so the HWND is only created when the window is
        // actually shown - avoids leaving a hidden, ghost HWND behind for this DI singleton.
        SourceInitialized += (s, e) => DarkTitleBar.ApplyToHwnd(new WindowInteropHelper(this).Handle);

        // A singleton window must never actually Close() (that disposes it for the rest of
        // the app lifetime), so intercept the X-button and route it through the VM.
        Closing += OnClosing;
        PreviewKeyDown += OnPreviewKeyDown;

        // The VM asks for a clean close (X or Esc without pending changes) by raising this;
        // the window is the only thing that can hide itself.
        viewModel.CloseRequested += (s, e) => Hide();
    }

    /// <summary>
    /// Shows the singleton settings window, or activates it if already open. Opening starts an
    /// edit session so Cancel can restore the committed values.
    /// </summary>
    public void ShowOrActivate()
    {
        if (DataContext is SettingsViewModel vm)
        {
            vm.BeginEditSession();
        }

        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }
        Activate();
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        e.Cancel = true;
        if (DataContext is SettingsViewModel vm)
        {
            vm.RequestCloseCommand.Execute(null);
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (DataContext is not SettingsViewModel vm) return;

        if (e.Key == Key.Escape)
        {
            if (vm.IsConfirmBarVisible)
            {
                vm.KeepEditingCommand.Execute(null);
            }
            else
            {
                vm.RequestCloseCommand.Execute(null);
            }

            e.Handled = true;
        }
        else if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
        {
            vm.SaveCommand.Execute(this);
            e.Handled = true;
        }
    }
}

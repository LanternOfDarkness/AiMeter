using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using AiMeter.Interop;
using AiMeter.ViewModels;

namespace AiMeter.Views;

public partial class OnboardingWindow : Window
{
    private bool _finishing;
    private bool _closingForFinish;

    public OnboardingWindow(OnboardingViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;

        // Build the login rows before Show so their auth dialogs can use this window as owner.
        viewModel.AttachOwner(this);

        SourceInitialized += (_, _) => DarkTitleBar.ApplyToHwnd(new WindowInteropHelper(this).Handle);

        viewModel.Finished += OnFinished;

        Closed += (_, _) => viewModel.Dispose();
        Closing += OnClosing;
    }

    /// <summary>Raised once the wizard has committed its edit session.</summary>
    public event EventHandler? Finished;

    private void OnFinished(object? sender, EventArgs e)
    {
        Finished?.Invoke(this, EventArgs.Empty);
        if (_closingForFinish) return;

        _finishing = true;
        Close();
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_finishing) return;

        // X means finish: the choices made so far are kept and the wizard is never shown again
        // unless the user explicitly re-runs it from Settings. Finish is synchronous, so this
        // same close request can proceed once the session is committed.
        if (DataContext is not OnboardingViewModel viewModel)
        {
            _finishing = true;
            return;
        }

        _closingForFinish = true;
        try
        {
            viewModel.FinishCommand.Execute(null);
        }
        finally
        {
            _closingForFinish = false;
        }

        if (viewModel.IsCompleted)
        {
            _finishing = true;
            return;
        }

        e.Cancel = true;
    }
}

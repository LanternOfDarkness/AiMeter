using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using AiMeter.Logging;
using AiMeter.Managers;
using AiMeter.Models;
using AiMeter.Services;
using AiMeter.Views;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AiMeter.ViewModels;

public partial class SettingsViewModel : ObservableObject
{
    private readonly ISettingsManager _settingsManager;
    private readonly IProviderManager _providerManager;
    private readonly IStartupManager _startupManager;
    private readonly IServiceProvider _serviceProvider;
    private readonly IDeskbandAvailability _deskbandAvailability;
    private readonly ILogger<SettingsViewModel>? _logger;

    private bool _launchDraft;
    private bool _launchDraftTouched;
    private bool _suppressMetricWriteThrough;

    public AppConfig Config => _settingsManager.Current;

    /// <summary>Live update state shared with the update window and tray menu.</summary>
    public UpdateViewModel Updates { get; }

    /// <summary>
    /// Whether Deskband mode can be offered on this machine (Windows 11 24H2+). Drives the
    /// enable/disable state of the third layout radio in Settings.
    /// </summary>
    public bool IsDeskbandSupported => Config.IsDeskbandSupported;

    /// <summary>
    /// Whether Deskband can be entered now: the OS supports it, the primary taskbar is at the
    /// bottom of the screen (where a deskband can attach) and no attach failed this session.
    /// </summary>
    public bool IsDeskbandAvailable => _deskbandAvailability.IsAvailable;

    /// <summary>
    /// True once a deskband attach failed this session; Deskband is not retried until restart.
    /// </summary>
    public bool IsDeskbandLatched => _deskbandAvailability.IsLatched;

    /// <summary>
    /// True only when the OS supports Deskband, no attach has failed, and the primary taskbar
    /// isn't at the bottom, which is what the "Requires the taskbar at the bottom" hint explains.
    /// </summary>
    public bool IsDeskbandEdgeBlocked => Config.IsDeskbandSupported && !IsDeskbandLatched && !IsDeskbandAvailable;

    public ObservableCollection<MetricOption> MetricOptions { get; } = new();

    /// <summary>One login/logout row per usage provider (Claude, OpenCode, …).</summary>
    public ObservableCollection<AccountRowViewModel> Accounts { get; } = new();

    /// <summary>
    /// Preset palette for the per-metric color picker. "Auto" (null) reverts a metric to the
    /// quota-threshold palette; the rest are stored as hex in AppConfig.MetricColors. A curated
    /// list avoids pulling in a third-party color-picker control.
    /// </summary>
    public IReadOnlyList<ColorPreset> ColorPresets { get; } = new List<ColorPreset>
    {
        new("Auto (quota)", null),
        new("Green", "#2ECC71"),
        new("Blue", "#3498DB"),
        new("Orange", "#E67E22"),
        new("Red", "#E74C3C"),
        new("Purple", "#9B59B6"),
        new("Teal", "#1ABC9C"),
        new("Pink", "#E84393"),
        new("Yellow", "#F1C40F"),
        new("Gray", "#95A5A6"),
    };

    /// <summary>
    /// Draft launch-at-Windows-startup value. It applies only when Save is pressed; Cancel
    /// restores it from the registry.
    /// </summary>
    public bool LaunchOnStartup
    {
        get => _launchDraft;
        set
        {
            if (_launchDraft == value) return;

            _launchDraft = value;
            _launchDraftTouched = true;
            OnPropertyChanged();
            RaiseHasChanges();
        }
    }

    /// <summary>True when the Run value points at a different exe than the running one.</summary>
    public bool IsStartupOtherCopy => _startupManager.Registration == StartupRegistration.OtherPath;

    /// <summary>Path currently registered, shown in the warning; null when not applicable.</summary>
    public string? StartupRegisteredPath => IsStartupOtherCopy ? _startupManager.RegisteredPath : null;

    /// <summary>Formatted warning line shown under the checkbox.</summary>
    public string? StartupWarningText => IsStartupOtherCopy
        ? $"Startup is registered to another copy: {_startupManager.RegisteredPath}"
        : null;

    /// <summary>True when Save is enabled; the confirm bar is shown when closing while dirty.</summary>
    public bool HasChanges => _settingsManager.HasPendingChanges || LaunchDraftDiffersFromRegistry;

    [ObservableProperty]
    private bool _isConfirmBarVisible;

    private bool LaunchDraftDiffersFromRegistry =>
        _launchDraft != (_startupManager.Registration != StartupRegistration.NotRegistered);

    /// <summary>Raised when a clean close is requested and the window should hide itself.</summary>
    public event EventHandler? CloseRequested;

    public SettingsViewModel(ISettingsManager settingsManager, IProviderManager providerManager,
        IClaudeSession claudeSession, IOpenCodeSession openCodeSession, IMistralSession mistralSession,
        IStartupManager startupManager,
        IServiceProvider serviceProvider, UpdateViewModel updates, IDeskbandAvailability deskbandAvailability,
        ILogger<SettingsViewModel>? logger = null)
    {
        _settingsManager = settingsManager;
        _providerManager = providerManager;
        _startupManager = startupManager;
        _serviceProvider = serviceProvider;
        _deskbandAvailability = deskbandAvailability;
        _logger = logger;
        Updates = updates;
        _launchDraft = IsStartupRegistered;

        // The availability can change while the window is open (user moves the taskbar, or a
        // deskband attach fails), and this VM is an app-lifetime singleton, so it stays subscribed.
        _deskbandAvailability.Changed += (s, e) =>
        {
            OnPropertyChanged(nameof(IsDeskbandAvailable));
            OnPropertyChanged(nameof(IsDeskbandEdgeBlocked));
            OnPropertyChanged(nameof(IsDeskbandLatched));
        };

        // Any registry write (tray toggle, self-heal, Use this copy) refreshes the checkbox and
        // warning without reopening the window. A user edit made in the open window wins.
        _startupManager.Changed += (s, e) =>
        {
            if (!_settingsManager.IsEditing || !_launchDraftTouched)
            {
                _launchDraft = IsStartupRegistered;
                OnPropertyChanged(nameof(LaunchOnStartup));
            }

            OnPropertyChanged(nameof(IsStartupOtherCopy));
            OnPropertyChanged(nameof(StartupRegisteredPath));
            OnPropertyChanged(nameof(StartupWarningText));
            RaiseHasChanges();
        };

        _settingsManager.PendingChangesChanged += (s, e) => RaiseHasChanges();
        Config.PropertyChanged += (s, e) => RaiseHasChanges();

        // Fetch right away after a login/logout so the new provider's metrics show up (and
        // appear in the Metrics tab) without waiting for the next poll tick.
        void RefreshNow() => _ = _providerManager.RefreshAsync();

        Accounts.Add(new AccountRowViewModel(claudeSession,
            () => serviceProvider.GetRequiredService<AuthWindow>(),
            "Requires logging into Claude.ai to fetch web limits.", RefreshNow));
        Accounts.Add(new AccountRowViewModel(openCodeSession,
            () => serviceProvider.GetRequiredService<OpenCodeAuthWindow>(),
            "Requires logging into opencode.ai to fetch usage.", RefreshNow));
        Accounts.Add(new AccountRowViewModel(mistralSession,
            () => serviceProvider.GetRequiredService<MistralKeyWindow>(),
            "Enter a Mistral API key with the see_org_inference_usage permission (console.mistral.ai → API keys).",
            RefreshNow,
            loggedInActionText: "Remove key",
            signedOutStatus: "Status: No API key",
            signedInStatus: "Status: API key set ✔️",
            signedInNoteFormat: "Status: API key set · {0}",
            signedOutActionText: "Set API key"));

        foreach (var name in _providerManager.KnownMetricNames)
        {
            AddMetricOption(name);
        }

        _providerManager.KnownMetricNames.CollectionChanged += KnownMetricNames_CollectionChanged;
    }

    private bool IsStartupRegistered => _startupManager.Registration != StartupRegistration.NotRegistered;

    private void KnownMetricNames_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems is null) return;
        foreach (string name in e.NewItems)
        {
            AddMetricOption(name);
        }
    }

    private void AddMetricOption(string name)
    {
        if (MetricOptions.Any(o => o.Name == name)) return;

        var isSelected = Config.SelectedMetrics.Count == 0 || Config.SelectedMetrics.Contains(name);
        var label = Config.MetricLabels.TryGetValue(name, out var l) ? l : string.Empty;
        var color = Config.MetricColors.TryGetValue(name, out var c) ? c : null;
        var option = new MetricOption(name, isSelected, label, color);
        option.PropertyChanged += MetricOption_PropertyChanged;
        MetricOptions.Add(option);
    }

    /// <summary>
    /// Starts an edit session when the window opens and re-applies the committed metric
    /// settings to the option rows, discarding whatever the closed window last showed.
    /// </summary>
    public void BeginEditSession()
    {
        if (_settingsManager.IsEditing) return;

        _settingsManager.BeginEdit();
        ResyncMetricOptions();
        IsConfirmBarVisible = false;
        ResetLaunchDraft();
    }

    private void ResyncMetricOptions()
    {
        // Add newly-discovered metrics and drop placeholders that may have leaked in.
        foreach (var name in _providerManager.KnownMetricNames)
        {
            AddMetricOption(name);
        }

        for (var i = MetricOptions.Count - 1; i >= 0; i--)
        {
            if (ProviderManager.IsPlaceholderMetric(MetricOptions[i].Name))
            {
                MetricOptions.RemoveAt(i);
            }
        }

        _suppressMetricWriteThrough = true;
        try
        {
            foreach (var option in MetricOptions)
            {
                option.IsSelected = Config.SelectedMetrics.Count == 0 || Config.SelectedMetrics.Contains(option.Name);
                option.CustomLabel = Config.MetricLabels.TryGetValue(option.Name, out var l) ? l : string.Empty;
                option.CustomColor = Config.MetricColors.TryGetValue(option.Name, out var c) ? c : null;
            }
        }
        finally
        {
            _suppressMetricWriteThrough = false;
        }
    }

    private void MetricOption_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_suppressMetricWriteThrough) return;

        ApplyMetricOptionsToConfig();
    }

    /// <summary>
    /// Writes the option rows into a fresh Config selection/labels/colors set. ProviderManager
    /// re-filters automatically on those property changes, which is the live preview.
    /// </summary>
    private void ApplyMetricOptionsToConfig()
    {
        Config.SelectedMetrics = MetricOptions.Where(o => o.IsSelected).Select(o => o.Name).ToList();

        Config.MetricLabels = MetricOptions
            .Where(o => !string.IsNullOrWhiteSpace(o.CustomLabel))
            .ToDictionary(o => o.Name, o => o.CustomLabel.Trim());
        Config.MetricColors = MetricOptions
            .Where(o => !string.IsNullOrWhiteSpace(o.CustomColor))
            .ToDictionary(o => o.Name, o => o.CustomColor!);
    }

    private void ResetLaunchDraft()
    {
        _launchDraft = IsStartupRegistered;
        _launchDraftTouched = false;
        OnPropertyChanged(nameof(LaunchOnStartup));
        RaiseHasChanges();
    }

    private void ApplyLaunchDraft()
    {
        if (LaunchDraftDiffersFromRegistry)
        {
            _startupManager.SetEnabled(_launchDraft);
        }

        _launchDraftTouched = false;
        RaiseHasChanges();
    }

    private void RaiseHasChanges() => OnPropertyChanged(nameof(HasChanges));

    public string LogsFolderPath => LogPaths.Directory;

    [RelayCommand]
    private void UseThisCopy()
    {
        _startupManager.SetEnabled(true);
        _launchDraft = true;
        _launchDraftTouched = false;
        OnPropertyChanged(nameof(LaunchOnStartup));
        RaiseHasChanges();
    }

    [RelayCommand]
    private void OpenLogsFolder()
    {
        try
        {
            Directory.CreateDirectory(LogsFolderPath);
            Process.Start(new ProcessStartInfo
            {
                FileName = LogsFolderPath,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Failed to open logs folder {Path}", LogsFolderPath);
        }
    }

    [RelayCommand]
    private void ShowUpdateWindow()
    {
        _serviceProvider.GetRequiredService<UpdateWindow>().ShowOrActivate();
    }

    [RelayCommand]
    private void Save(Window? window)
    {
        ApplyMetricOptionsToConfig();
        ApplyLaunchDraft();
        _settingsManager.CommitEdit();
        IsConfirmBarVisible = false;
        RaiseHasChanges();
        // The settings window is a singleton: never Close() it (that disposes it), just hide.
        window?.Hide();
    }

    [RelayCommand]
    private void Cancel(Window? window)
    {
        _settingsManager.CancelEdit();
        ResetLaunchDraft();
        ResyncMetricOptions();
        IsConfirmBarVisible = false;
        RaiseHasChanges();
        window?.Hide();
    }

    [RelayCommand]
    private void Discard(Window? window) => Cancel(window);

    [RelayCommand]
    private void KeepEditing() => IsConfirmBarVisible = false;

    [RelayCommand]
    private void RequestClose()
    {
        if (!HasChanges)
        {
            _settingsManager.CancelEdit();
            ResetLaunchDraft();
            RaiseHasChanges();
            CloseRequested?.Invoke(this, EventArgs.Empty);
            return;
        }

        IsConfirmBarVisible = true;
    }
}

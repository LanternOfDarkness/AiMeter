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
    private readonly IFontCatalog _fontCatalog;
    private readonly IStartupManager _startupManager;
    private readonly IServiceProvider _serviceProvider;
    private readonly IDeskbandAvailability _deskbandAvailability;
    private readonly OnboardingService? _onboardingService;
    private readonly ILogger<SettingsViewModel>? _logger;

    private bool _launchDraft;
    private bool _launchDraftTouched;
    private bool _suppressMetricWriteThrough;
    private bool _setupAfterConfirm;
    private readonly ObservableCollection<FontChoice> _fontChoices = new();
    private bool _buildingFontChoices;

    public AppConfig Config => _settingsManager.Current;

    /// <summary>
    /// Selectable widget fonts: bundled Ubuntu families first, then every installed family.
    /// Built lazily when Settings opens because enumerating system fonts is not free.
    /// </summary>
    public IReadOnlyList<FontChoice> FontChoices => _fontChoices;

    /// <summary>
    /// The picker's current item. Reads through to <see cref="AppConfig.WidgetFontFamily"/> and
    /// writes the selected <see cref="FontChoice.Key"/> back, so a missing stored font shows as
    /// its "(not installed)" row without overwriting the saved name.
    /// </summary>
    public FontChoice SelectedFont
    {
        get
        {
            var key = Config.WidgetFontFamily;
            foreach (var choice in _fontChoices)
            {
                if (string.Equals(choice.Key, key, StringComparison.OrdinalIgnoreCase))
                {
                    return choice;
                }
            }

            return _fontCatalog.ChoiceFor(key);
        }
        set
        {
            if (value is null) return;

            if (string.Equals(Config.WidgetFontFamily, value.Key, StringComparison.Ordinal)) return;

            Config.WidgetFontFamily = value.Key;
            OnPropertyChanged();
        }
    }

    /// <summary>Live update state shared with the update window and tray menu.</summary>
    public UpdateViewModel Updates { get; }

    /// <summary>
    /// Whether Deskband mode can be offered on this machine (Windows 11 24H2+). Drives the
    /// enable/disable state of the third layout radio in Settings.
    /// </summary>
    public bool IsDeskbandSupported => Config.IsDeskbandSupported;

    /// <summary>
    /// Whether Deskband can be entered now: the OS supports it and no attach failed this
    /// session.
    /// </summary>
    public bool IsDeskbandAvailable => _deskbandAvailability.IsAvailable;

    /// <summary>
    /// True once a deskband attach failed this session; Deskband is not retried until restart.
    /// </summary>
    public bool IsDeskbandLatched => _deskbandAvailability.IsLatched;

    public ObservableCollection<MetricOption> MetricOptions { get; } = new();

    /// <summary>One login/logout row per usage provider (Claude, OpenCode, …).</summary>
    public ObservableCollection<AccountRowViewModel> Accounts { get; } = new();

    /// <summary>
    /// Preset palette for the per-metric color picker. "Auto" (null) reverts a metric to the
    /// quota-threshold palette; the rest are stored as hex in AppConfig.MetricColors.
    /// </summary>
    public IReadOnlyList<ColorPreset> ColorPresets => ColorPreset.Defaults;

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
        IFontCatalog fontCatalog,
        IStartupManager startupManager,
        IServiceProvider serviceProvider, UpdateViewModel updates, IDeskbandAvailability deskbandAvailability,
        OnboardingService? onboardingService = null, ILogger<SettingsViewModel>? logger = null)
    {
        _settingsManager = settingsManager;
        _providerManager = providerManager;
        _fontCatalog = fontCatalog;
        _startupManager = startupManager;
        _serviceProvider = serviceProvider;
        _deskbandAvailability = deskbandAvailability;
        _onboardingService = onboardingService;
        _logger = logger;
        Updates = updates;
        _launchDraft = IsStartupRegistered;

        // The availability can change while the window is open (user moves the taskbar, or a
        // deskband attach fails), and this VM is an app-lifetime singleton, so it stays subscribed.
        _deskbandAvailability.Changed += (s, e) =>
        {
            OnPropertyChanged(nameof(IsDeskbandAvailable));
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
        Config.PropertyChanged += (s, e) =>
        {
            RaiseHasChanges();

            // Cancel restores the config in place, so the picker must follow the restored key.
            if (e.PropertyName == nameof(AppConfig.WidgetFontFamily))
            {
                OnPropertyChanged(nameof(SelectedFont));
            }
        };

        foreach (var account in AccountRowFactory.Create(serviceProvider, providerManager))
        {
            Accounts.Add(account);
        }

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

        var option = MetricOption.FromConfig(name, Config);
        option.PropertyChanged += MetricOption_PropertyChanged;
        MetricOptions.Add(option);
    }

    /// <summary>
    /// Starts an edit session when the window opens and re-applies the committed metric
    /// settings to the option rows, discarding whatever the closed window last showed.
    /// </summary>
    public void BeginEditSession()
    {
        EnsureFontChoices();

        if (_settingsManager.IsEditing) return;

        _settingsManager.BeginEdit();
        ResyncMetricOptions();
        IsConfirmBarVisible = false;
        ResetLaunchDraft();
    }

    private void EnsureFontChoices()
    {
        if (_fontChoices.Count > 0 || _buildingFontChoices) return;

        _buildingFontChoices = true;
        try
        {
            var choices = new List<FontChoice>(_fontCatalog.BundledFonts);
            var selected = _fontCatalog.ChoiceFor(Config.WidgetFontFamily);
            if (selected.IsMissing)
            {
                // Top of the installed group so the combo can show the saved-but-uninstalled
                // name as selected instead of snapping to Consolas.
                choices.Add(selected);
            }

            choices.AddRange(_fontCatalog.InstalledFonts);

            _fontChoices.Clear();
            foreach (var choice in choices)
            {
                _fontChoices.Add(choice);
            }
        }
        finally
        {
            _buildingFontChoices = false;
        }

        OnPropertyChanged(nameof(FontChoices));
        OnPropertyChanged(nameof(SelectedFont));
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

        if (_setupAfterConfirm)
        {
            LaunchSetup(window);
        }
    }

    [RelayCommand]
    private void Cancel(Window? window)
    {
        _setupAfterConfirm = false;
        _settingsManager.CancelEdit();
        ResetLaunchDraft();
        ResyncMetricOptions();
        IsConfirmBarVisible = false;
        RaiseHasChanges();
        window?.Hide();
    }

    [RelayCommand]
    private void Discard(Window? window)
    {
        var setupAfterDiscard = _setupAfterConfirm;
        Cancel(window);
        if (setupAfterDiscard)
        {
            LaunchSetup(window);
        }
    }

    [RelayCommand]
    private void KeepEditing()
    {
        _setupAfterConfirm = false;
        IsConfirmBarVisible = false;
    }

    [RelayCommand]
    private void RunSetupAgain(Window? window)
    {
        if (HasChanges)
        {
            _setupAfterConfirm = true;
            IsConfirmBarVisible = true;
            return;
        }

        Cancel(window);
        LaunchSetup(window);
    }

    /// <summary>
    /// Drops the Settings edit session (the wizard owns its own one) and opens the wizard.
    /// </summary>
    private void LaunchSetup(Window? window)
    {
        _setupAfterConfirm = false;
        _settingsManager.CancelEdit();
        ResetLaunchDraft();
        ResyncMetricOptions();
        IsConfirmBarVisible = false;
        RaiseHasChanges();
        window?.Hide();
        _onboardingService?.Show();
    }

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

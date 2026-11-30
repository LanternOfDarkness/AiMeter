using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Data;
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
    private readonly IUninstallService? _uninstallService;
    private readonly Func<IReadOnlyList<string>, bool> _confirmUninstall;
    private readonly Action _shutdown;

    // Owner captured by UninstallCommand so the confirm dialog is modal to the clicked window.
    private Window? _uninstallOwner;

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

    /// <summary>
    /// One index entry of the settings sheet. <see cref="SearchText"/> is the section's full
    /// visible text (title, hint, row labels, segmented options), so searching matches
    /// anything the user can read in that section.
    /// </summary>
    public sealed record SectionInfo(string Id, string Title, string Hint, string Icon, string SearchText);

    /// <summary>The twelve settings sections, in index order.</summary>
    public IReadOnlyList<SectionInfo> Sections { get; }

    /// <summary>The index list's view: <see cref="Sections"/> filtered by <see cref="SearchText"/>.</summary>
    public ICollectionView SectionsView { get; }

    /// <summary>
    /// Highlighted section, set by the index and by the scroll spy. When the search filter
    /// hides it, it moves to the first visible section (or null when nothing matches).
    /// </summary>
    [ObservableProperty]
    private SectionInfo? _selectedSection;

    /// <summary>
    /// Index search box. Empty shows every section. The window clears it when it reopens
    /// (it is hidden, not recreated, so the value would otherwise survive).
    /// </summary>
    [ObservableProperty]
    private string _searchText = "";

    /// <summary>
    /// Pre-exit uninstall failure, shown under the danger row. Null until a failure is reported;
    /// the hint stays collapsed until then.
    /// </summary>
    [ObservableProperty]
    private string? _uninstallStatus;

    /// <summary>Whether the danger row shows a status hint.</summary>
    public bool HasUninstallStatus => !string.IsNullOrEmpty(UninstallStatus);

    partial void OnUninstallStatusChanged(string? value) => OnPropertyChanged(nameof(HasUninstallStatus));

    private bool LaunchDraftDiffersFromRegistry =>
        _launchDraft != (_startupManager.Registration != StartupRegistration.NotRegistered);

    /// <summary>Raised when a clean close is requested and the window should hide itself.</summary>
    public event EventHandler? CloseRequested;

    public SettingsViewModel(ISettingsManager settingsManager, IProviderManager providerManager,
        IFontCatalog fontCatalog,
        IStartupManager startupManager,
        IServiceProvider serviceProvider, UpdateViewModel updates, IDeskbandAvailability deskbandAvailability,
        OnboardingService? onboardingService = null, ILogger<SettingsViewModel>? logger = null,
        IUninstallService? uninstallService = null,
        Func<IReadOnlyList<string>, bool>? confirmUninstall = null,
        Action? shutdown = null)
    {
        _settingsManager = settingsManager;
        _providerManager = providerManager;
        _fontCatalog = fontCatalog;
        _startupManager = startupManager;
        _serviceProvider = serviceProvider;
        _deskbandAvailability = deskbandAvailability;
        _onboardingService = onboardingService;
        _logger = logger;
        _uninstallService = uninstallService;
        _confirmUninstall = confirmUninstall ?? ShowUninstallDialog;
        _shutdown = shutdown ?? (() => Application.Current?.Shutdown());
        Updates = updates;
        _launchDraft = IsStartupRegistered;

        Sections = BuildSections();
        SectionsView = new CollectionViewSource { Source = Sections }.View;
        SectionsView.Filter = MatchesSearch;
        _selectedSection = Sections[0];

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

    partial void OnSearchTextChanged(string value)
    {
        SectionsView.Refresh();

        if (SelectedSection is null || !SectionsView.Contains(SelectedSection))
        {
            SelectedSection = SectionsView.Cast<SectionInfo>().FirstOrDefault();
        }
    }

    private bool MatchesSearch(object item) =>
        item is SectionInfo section
        && (string.IsNullOrEmpty(SearchText)
            || section.SearchText.Contains(SearchText, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The twelve sections in index order, each with the text it shows: search matches a
    /// section's whole text, not just its title, so "quota" finds Alerts and the Colors
    /// section's rendered mode descriptions. Each <see cref="SectionInfo.SearchText"/> is
    /// the sheet's visible text verbatim — title, hint, then row labels, hints and option
    /// labels in sheet order — so a match never highlights a section that cannot show the
    /// word (tooltips excluded). <see cref="SectionInfo.Icon"/> is a 24×24 stroke geometry.
    /// </summary>
    private static IReadOnlyList<SectionInfo> BuildSections() => new List<SectionInfo>
    {
        new("appearance", "Appearance", "opacity & spacing of the floating widget",
            "M12,3A9,9 0 1 1 12,21A9,9 0 1 1 12,3Z M12,8A4,4 0 1 1 12,16A4,4 0 1 1 12,8Z",
            "Appearance opacity & spacing of the floating widget Widget opacity Dim the whole "
            + "widget. Off means fully opaque. Background opacity How solid the widget's background "
            + "panel is. Widget padding Space between the widget's edge and its content."),
        new("text", "Text", "font & numbers on the widget",
            "M5,20L12,4L19,20 M8,14.5H16",
            "Text font & numbers on the widget Font Ubuntu and Ubuntu Mono are bundled with "
            + "AiMeter. Font size Show numeric values (% and reset time) When off, the widget shows "
            + "just the label and colored bar; numbers stay on hover."),
        new("layout", "Layout", "where the widget lives",
            "M4,4H20V20H4Z M4,9H20",
            "Layout where the widget lives Layout mode Compact (bars) Taskbar (docked) Deskband "
            + "Deskband mode requires Windows 11 24H2 (build 26100) or later. Deskband couldn't "
            + "attach to the taskbar. AiMeter will try again on the next start. Bar orientation "
            + "Auto follows the taskbar; forcing an axis in Taskbar mode can clip. Horizontal "
            + "Vertical Auto Show the widget Off = tray-only mode: left-click the tray icon to "
            + "see usage."),
        new("compact", "Compact bars", "tuning for the Compact (bars) layout",
            "M3,6H21 M3,12H14 M3,18H18",
            "Compact bars tuning for the Compact (bars) layout Bars per column Once a column "
            + "reaches this many bars, the rest wrap into a new column. Column gap Bar width The bar "
            + "track's length: width for horizontal bars, height for vertical bars. Cell gap Gap "
            + "between a row's label, bar, percentage and reset text."),
        new("metrics", "Metrics shown", "visibility, custom label & color per metric",
            "M3,6H21 M3,12H21 M3,18H21 M8,4.4A1.6,1.6 0 1 1 8,7.6A1.6,1.6 0 1 1 8,4.4Z"
            + " M15,10.4A1.6,1.6 0 1 1 15,13.6A1.6,1.6 0 1 1 15,10.4Z"
            + " M9,16.4A1.6,1.6 0 1 1 9,19.6A1.6,1.6 0 1 1 9,16.4Z",
            "Metrics shown visibility, custom label & color per metric Tick to show a metric; "
            + "optionally give it a custom label (Compact mode) and bar color. Label Color"),
        new("behavior", "Behavior", "startup & fullscreen",
            "M20,12A8,8 0 1 1 12,4 M12,4L15.5,7.5 M12,4L8.5,7.5",
            "Behavior startup & fullscreen Launch at Windows startup Show over fullscreen apps "
            + "Keeps the widget on top of borderless-fullscreen games. True exclusive fullscreen "
            + "can't be overlaid by any window. Run setup again Reopens the first-launch wizard "
            + "with your current choices. Use this copy"),
        new("colors", "Colors", "how uncustomized bars are colored",
            "M12,3C12,3 18,10 18,14.2A6,6 0 0 1 6,14.2C6,10 12,3 12,3Z",
            "Colors how uncustomized bars are colored Bar color mode Per-metric custom colors "
            + "(Metrics shown) still override the selected mode. Threshold Progressive Pace "
            + "Threshold — color by remaining quota bands (green / yellow / red). Progressive — "
            + "smooth blend by remaining quota. Pace — compares remaining quota with time to reset."),
        new("alerts", "Alerts", "toast notifications",
            "M12,3L21,19H3Z M12,9V14 M12,16.2V16.8",
            "Alerts toast notifications Enable notifications Notify when quota is low Notify when "
            + "quota is exhausted Notify when quota resets"),
        new("updates", "Updates", "version & update checks",
            "M12,3V13 M7.5,8.5L12,13L16.5,8.5 M4,16.5V18.5A2.5,2.5 0 0 0 6.5,21H17.5A2.5,2.5 0 0 0 20,18.5V16.5",
            "Updates version & update checks Current version Last checked Status Check for updates "
            + "automatically Checked daily in the background. Downloads still require your "
            + "approval. Check now Open update"),
        new("accounts", "Accounts", "sign-in changes take effect immediately",
            "M12,4A3.4,3.4 0 1 1 12,10.8A3.4,3.4 0 1 1 12,4Z M4.5,20.5A7.5,7.5 0 0 1 19.5,20.5",
            "Accounts sign-in changes take effect immediately Log into Claude Requires logging into "
            + "Claude.ai to fetch web limits. Log out Status: Not Logged In Status: Logged In Log "
            + "into OpenCode Requires logging into opencode.ai to fetch usage. Set API key Enter "
            + "a Mistral API key with the see_org_inference_usage permission (console.mistral.ai → "
            + "API keys). Remove key Status: No API key Status: API key set"),
        new("diagnostics", "Diagnostics", "logs",
            "M3,12H7L9.5,6L14,18L16.5,12H21",
            "Diagnostics logs Open logs folder %AppData%\\AiMeter\\logs"),
        new("danger", "Uninstall", "removes logins, logs and the program",
            "M5,7H19 M9.5,7V4.5H14.5V7 M7,7L8,20H16L17,7 M10.5,10.5V16.5 M13.5,10.5V16.5",
            "Uninstall removes logins, logs and the program "
            + "removes everything AiMeter left on this machine Uninstall AiMeter "
            + "Removes logins, logs, settings and the program itself. This cannot be undone."),
    };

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

    /// <summary>
    /// Confirms and starts the uninstall. The confirmation dialog is the only gate; on success
    /// the app shuts down immediately (the cleanup batch waits for this process to exit).
    /// </summary>
    [RelayCommand]
    private void Uninstall(Window? window)
    {
        UninstallStatus = null;

        if (_uninstallService is null)
        {
            UninstallStatus = "Uninstall is not available in this build.";
            return;
        }

        UninstallPlan plan;
        try
        {
            plan = _uninstallService.BuildPlan();
        }
        catch (Exception ex)
        {
            // The probe reads HKCU, which can fail (security policy, corrupt value); a throw
            // here must not escape the command.
            _logger?.LogWarning(ex, "Failed to build the uninstall plan");
            UninstallStatus = "Uninstall could not check what is installed.";
            return;
        }

        if (plan.Mechanism == UninstallMechanism.Manual && string.IsNullOrWhiteSpace(plan.ExePath))
        {
            UninstallStatus = "AiMeter could not locate its own program file, so the uninstall was not started.";
            return;
        }

        _uninstallOwner = window;
        if (!_confirmUninstall(BuildRemovalLines(plan))) return;

        var result = _uninstallService.Uninstall();
        if (!result.Succeeded)
        {
            UninstallStatus = result.ErrorMessage ?? "Uninstall could not start.";
            return;
        }

        _shutdown();
    }

    /// <summary>
    /// The confirm dialog's list: only rows that apply to this plan, in the order the dialog
    /// shows them, so it never claims something the uninstall will not remove.
    /// </summary>
    private static IReadOnlyList<string> BuildRemovalLines(UninstallPlan plan)
    {
        var lines = new List<string>
        {
            $"Settings, cache and update state ({plan.AppDataDirectory})",
            "Sign-ins for Claude and OpenCode, and the saved Mistral API key",
            @"Logs (%AppData%\AiMeter\logs)",
            "The autostart entry, if AiMeter starts with Windows",
        };

        if (plan.Mechanism == UninstallMechanism.Installer)
        {
            lines.Add("The program, its Start-Menu and desktop shortcuts, and its Add/Remove-Programs entry");
        }
        else
        {
            lines.Add($"The program file ({plan.ExePath})");
        }

        if (plan.HasStaleInstaller)
        {
            lines.Add("Note: shortcuts, Add/Remove-Programs entry and program files left by an earlier install will stay behind");
        }

        return lines;
    }

    /// <summary>Live default: modal confirm dialog owned by the window that issued the command.</summary>
    private bool ShowUninstallDialog(IReadOnlyList<string> removals)
    {
        var dialog = new UninstallConfirmWindow(removals);
        var owner = _uninstallOwner ?? VisibleSettingsWindow();
        if (owner is not null)
        {
            dialog.Owner = owner;
        }

        return dialog.ShowDialog() == true;
    }

    private static Window? VisibleSettingsWindow() =>
        Application.Current?.Windows.OfType<SettingsWindow>().FirstOrDefault(w => w.IsVisible);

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

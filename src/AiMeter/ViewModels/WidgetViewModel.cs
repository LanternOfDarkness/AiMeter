using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using AiMeter.Managers;
using AiMeter.Models;
using AiMeter.Services;
using AiMeter.Views;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AiMeter.ViewModels;

public partial class WidgetViewModel : ObservableObject
{
    private readonly IProviderManager _providerManager;
    private readonly ISettingsManager _settingsManager;
    private readonly IFontCatalog _fontCatalog;
    private readonly SettingsWindow _settingsWindow;
    private readonly IDeskbandAvailability _deskbandAvailability;
    private readonly OnboardingService? _onboarding;
    private readonly DispatcherTimer _clockTimer;

    public ObservableCollection<UsageMetric> Metrics => _providerManager.Metrics;
    public AppConfig Config => _settingsManager.Current;
    public bool HasFetchedOnce => _providerManager.HasFetchedOnce;

    /// <summary>
    /// True once the first poll has completed and no provider has an active session at all.
    /// Distinct from a fetch error on a logged-in provider (that keeps showing its
    /// "Error Fetching" tile) - this is specifically "nothing to show, go log in".
    /// </summary>
    public bool IsEmptyState => MetricPresentation.IsEmptyState(HasFetchedOnce, Config);

    public bool ShowSkeleton => MetricPresentation.ShowSkeleton(HasFetchedOnce, Metrics.Count, IsEmptyState);

    public bool ShowRealContent => MetricPresentation.ShowRealContent(HasFetchedOnce, Metrics.Count, IsEmptyState);

    private static readonly double ConsolasLineSpacing = new FontFamily("Consolas").LineSpacing;

    /// <summary>The font the widget renders in, resolved from the configured key.</summary>
    public FontFamily WidgetFont => _fontCatalog.Resolve(Config.WidgetFontFamily);

    /// <summary>
    /// Fixed pixel height of a single Compact bar row, derived from the configured font size
    /// and the resolved face's line spacing so tall fonts don't clip and tight ones don't leave
    /// gaps. The row template pins its root to this height (no outer margin), so a column of N
    /// rows is exactly N × this tall. With Consolas the spacing ratio is exactly 1, keeping the
    /// historical <c>ceil(size × 1.5) + 4</c> height at every size.
    /// </summary>
    public double CompactRowHeight =>
        Math.Ceiling(Config.WidgetFontSize * 1.5
            * Math.Max(WidgetFont.LineSpacing / ConsolasLineSpacing, 0.9)) + 4;

    /// <summary>
    /// Height cap the Compact WrapPanel wraps at: once a column reaches BarsPerColumn rows it
    /// starts a new column. 0 bars-per-column means a single unbounded column (never wraps).
    /// The small epsilon absorbs floating-point rounding so exactly N rows fit per column.
    /// </summary>
    public double CompactColumnMaxHeight => Config.BarsPerColumn > 0
        ? Config.BarsPerColumn * CompactRowHeight + 0.5
        : double.PositiveInfinity;

    /// <summary>
    /// Height cap for Deskband mode's Compact-style column: exactly two rows before wrapping
    /// into the next column to the right, so the taskbar shows Compact bars two-high.
    /// </summary>
    public double DeskbandColumnMaxHeight => 2 * CompactRowHeight + 0.5;

    /// <summary>
    /// The layout actually in force: the configured mode, unless Deskband cannot run right now
    /// (then Taskbar). Not persisted - the configured request stays on disk - and kept current
    /// by <c>WidgetHostManager</c>, so the widget and window render and behave as what is live.
    /// </summary>
    [ObservableProperty]
    private WidgetLayoutMode _effectiveLayoutMode;

    /// <summary>
    /// True when the metric bars fill vertically: the configured orientation resolved against
    /// the live layout mode and taskbar edge (see <see cref="ResolveBarVertical"/>).
    /// </summary>
    public bool IsBarVertical => ResolveBarVertical(Config.BarOrientation, EffectiveLayoutMode, TaskbarEdge);

    [ObservableProperty]
    private DateTime _now = DateTime.Now;

    public WidgetViewModel(IProviderManager providerManager, ISettingsManager settingsManager,
        IFontCatalog fontCatalog, SettingsWindow settingsWindow,
        IDeskbandAvailability deskbandAvailability, OnboardingService? onboarding = null)
    {
        _providerManager = providerManager;
        _settingsManager = settingsManager;
        _fontCatalog = fontCatalog;
        _settingsWindow = settingsWindow;
        _deskbandAvailability = deskbandAvailability;
        _onboarding = onboarding;
        _effectiveLayoutMode = Config.WidgetLayoutMode;

        _providerManager.Metrics.CollectionChanged += (s, e) =>
        {
            OnPropertyChanged(nameof(ShowSkeleton));
            OnPropertyChanged(nameof(ShowRealContent));
        };

        // Relay HasFetchedOnce changes from the manager so the widget's skeleton/real
        // toggle updates via binding (the manager owns the source of truth).
        _providerManager.PropertyChanged += (s, e) =>
        {
            if (e.PropertyName == nameof(HasFetchedOnce))
            {
                OnPropertyChanged(nameof(HasFetchedOnce));
                OnPropertyChanged(nameof(IsEmptyState));
                OnPropertyChanged(nameof(ShowSkeleton));
                OnPropertyChanged(nameof(ShowRealContent));
            }
        };

        // IsEmptyState also depends on the session flags, which live on Config (not this VM),
        // so neither is an automatic [ObservableProperty] dependency - relay explicitly.
        Config.PropertyChanged += (s, e) =>
        {
            if (e.PropertyName is nameof(AppConfig.HasClaudeSession) or nameof(AppConfig.HasOpenCodeSession)
                or nameof(AppConfig.HasMistralSession))
            {
                OnPropertyChanged(nameof(IsEmptyState));
                OnPropertyChanged(nameof(ShowSkeleton));
                OnPropertyChanged(nameof(ShowRealContent));
            }

            // The Compact column layout is computed from these settings; relay so the
            // WrapPanel's row height / wrap cap re-bind when the user changes them in Settings.
            if (e.PropertyName is nameof(AppConfig.WidgetFontSize) or nameof(AppConfig.BarsPerColumn)
                or nameof(AppConfig.WidgetFontFamily))
            {
                if (e.PropertyName == nameof(AppConfig.WidgetFontFamily))
                {
                    OnPropertyChanged(nameof(WidgetFont));
                }

                OnPropertyChanged(nameof(CompactRowHeight));
                OnPropertyChanged(nameof(CompactColumnMaxHeight));
                OnPropertyChanged(nameof(DeskbandColumnMaxHeight));
            }

            if (e.PropertyName == nameof(AppConfig.BarOrientation))
            {
                OnPropertyChanged(nameof(IsBarVertical));
            }
        };

        // Ticks independently of provider polling so reset countdowns stay live.
        _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _clockTimer.Tick += (s, e) => Now = DateTime.Now;
        _clockTimer.Start();
    }

    [RelayCommand]
    private void Hide(object? target)
    {
        // The title-bar button passes the Window directly; the context menu passes its
        // PlacementTarget (the root Border), so resolve the owning window in that case.
        var window = target as Window
            ?? (target is DependencyObject dep ? Window.GetWindow(dep) : null);

        // Route through HideByUser so the self-heal timer knows this was an intentional
        // hide and does not resurrect the widget a few seconds later.
        if (window is WidgetWindow widgetWindow)
        {
            widgetWindow.HideByUser();
        }
        else
        {
            window?.Hide();
        }
    }

    [RelayCommand]
    private void ToggleLayout()
    {
        Config.WidgetLayoutMode = NextLayoutMode(
            EffectiveLayoutMode,
            _deskbandAvailability.IsAvailable);
        _settingsManager.Save();
    }

    /// <summary>
    /// Whether Deskband mode can be entered now: the OS must be able to host it and no attach
    /// may have failed this session. The taskbar edge is deliberately not a gate - the 10 s
    /// attach timeout plus latch is the real guard, so a vertical taskbar can host it too.
    /// </summary>
    public static bool IsDeskbandAvailable(bool osSupported, bool latched) => osSupported && !latched;

    /// <summary>
    /// Whether the metric bars fill vertically. Horizontal / Vertical force the axis in every
    /// mode; Auto keeps the per-mode geometry: Taskbar mode follows its dock (vertical columns
    /// on a bottom/top taskbar), Compact and Deskband align the bars with the taskbar axis
    /// (vertical bars when it is docked left or right).
    /// </summary>
    public static bool ResolveBarVertical(BarOrientation setting, WidgetLayoutMode mode, TaskbarEdge edge) =>
        setting switch
        {
            BarOrientation.Horizontal => false,
            BarOrientation.Vertical => true,
            _ => mode == WidgetLayoutMode.Taskbar
                ? edge is TaskbarEdge.Bottom or TaskbarEdge.Top
                : edge is TaskbarEdge.Left or TaskbarEdge.Right,
        };

    /// <summary>
    /// Cycles the layout modes in order <c>Compact → Taskbar → (Deskband) → Compact</c>.
    /// Deskband is skipped when it isn't available (OS can't host it, or an attach already
    /// failed this session), so such a machine alternates Compact/Taskbar exactly as before.
    /// </summary>
    public static WidgetLayoutMode NextLayoutMode(WidgetLayoutMode current, bool deskbandSupported) => current switch
    {
        WidgetLayoutMode.Compact => WidgetLayoutMode.Taskbar,
        WidgetLayoutMode.Taskbar => deskbandSupported ? WidgetLayoutMode.Deskband : WidgetLayoutMode.Compact,
        WidgetLayoutMode.Deskband => WidgetLayoutMode.Compact,
        _ => WidgetLayoutMode.Compact,
    };

    /// <summary>
    /// Edge the taskbar is docked to, set by <c>WidgetWindow</c> from the edge service.
    /// Not persisted; <see cref="PersistPosition"/> uses it to pick the saved axis.
    /// </summary>
    [ObservableProperty]
    private TaskbarEdge _taskbarEdge = Models.TaskbarEdge.Bottom;

    /// <summary>True when the taskbar is docked to the left or right screen edge.</summary>
    public bool IsVerticalTaskbar => TaskbarEdge is Models.TaskbarEdge.Left or Models.TaskbarEdge.Right;

    /// <summary>Relays the derived orientation flags whenever the edge changes.</summary>
    partial void OnTaskbarEdgeChanged(Models.TaskbarEdge value)
    {
        OnPropertyChanged(nameof(IsVerticalTaskbar));
        OnPropertyChanged(nameof(IsBarVertical));
    }

    /// <summary>Relays the resolved orientation whenever the effective mode changes.</summary>
    partial void OnEffectiveLayoutModeChanged(WidgetLayoutMode value) => OnPropertyChanged(nameof(IsBarVertical));

    /// <summary>
    /// Decides which saved-position field to write: Taskbar mode saves only the coordinate
    /// along the docked edge (WidgetLeft for a horizontal taskbar, TaskbarDockTop for a
    /// vertical one), because the other axis is always recomputed from the work area
    /// (see WidgetWindow.KeepOnScreen). A null component means "leave that field alone".
    /// </summary>
    public static (double? WidgetLeft, double? WidgetTop, double? TaskbarDockTop) ResolvePersistedPosition(
        WidgetLayoutMode mode, TaskbarEdge edge, double left, double top)
    {
        if (mode != WidgetLayoutMode.Taskbar)
        {
            return (left, top, null);
        }

        var vertical = edge is Models.TaskbarEdge.Left or Models.TaskbarEdge.Right;
        return vertical ? (null, null, top) : (left, null, null);
    }

    public void PersistPosition(double left, double top)
    {
        var (widgetLeft, widgetTop, taskbarDockTop) =
            ResolvePersistedPosition(EffectiveLayoutMode, TaskbarEdge, left, top);

        if (widgetLeft is not null)
        {
            Config.WidgetLeft = widgetLeft;
        }

        if (widgetTop is not null)
        {
            Config.WidgetTop = widgetTop;
        }

        if (taskbarDockTop is not null)
        {
            Config.TaskbarDockTop = taskbarDockTop;
        }

        _settingsManager.Save();
    }

    [RelayCommand]
    private async Task Refresh() => await _providerManager.RefreshAsync();

    [RelayCommand]
    private void OpenSettings()
    {
        if (_onboarding?.TryActivate() == true) return;

        _settingsWindow.ShowOrActivate();
    }
}

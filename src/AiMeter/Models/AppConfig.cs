using System.Collections.Generic;
using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AiMeter.Models;

public partial class AppConfig : ObservableObject
{
    [ObservableProperty]
    private double _widgetOpacity = 0.9;

    [ObservableProperty]
    private bool _opacityEnabled = true;

    [ObservableProperty]
    private double _hoverOpacity = 0.35;

    [ObservableProperty]
    private double _widgetPadding = 6;

    [ObservableProperty]
    private double _backgroundOpacity = 0.6;

    // --- Compact-mode layout customization (defaults match the previously hardcoded values,
    // so existing users see no visual change on upgrade). ---

    /// <summary>
    /// Compact mode: how many bars stack in one column before wrapping into the next column.
    /// 0 means a single unbounded column (the pre-1.2 behavior).
    /// </summary>
    [ObservableProperty]
    private int _barsPerColumn = 6;

    /// <summary>Compact mode: pixel width of each quota bar's track.</summary>
    [ObservableProperty]
    private double _barWidth = 120;

    /// <summary>Compact mode: horizontal gap between the cells of a row (label / bar / % / reset).</summary>
    [ObservableProperty]
    private double _compactCellGap = 8;

    /// <summary>
    /// Compact mode: horizontal gap between wrapped bar columns. Only visible once
    /// <see cref="BarsPerColumn"/> forces a second column.
    /// </summary>
    [ObservableProperty]
    private double _compactColumnGap = 14;

    /// <summary>Compact mode: base font size for the metric label (secondary text derives from it).</summary>
    [ObservableProperty]
    private double _widgetFontSize = 11;

    /// <summary>
    /// Widget font: "bundled:&lt;family&gt;" for a font shipped inside AiMeter, otherwise an
    /// installed system family name. Unknown or uninstalled names fall back to Consolas at
    /// render time.
    /// </summary>
    [ObservableProperty]
    private string _widgetFontFamily = "Consolas";

    /// <summary>
    /// When false, the always-visible % and reset text are hidden in both layouts, leaving
    /// just the label/code and the colored bar; the numbers stay available on hover.
    /// </summary>
    [ObservableProperty]
    private bool _showNumericValues = true;

    /// <summary>Per-metric display-name overrides (metric Name → custom label). Compact mode only.</summary>
    [ObservableProperty]
    private Dictionary<string, string> _metricLabels = new();

    /// <summary>Per-metric bar-color overrides (metric Name → hex like "#2ECC71"); absent = quota palette.</summary>
    [ObservableProperty]
    private Dictionary<string, string> _metricColors = new();

    /// <summary>
    /// How plain metric bars are colored: the fixed quota thresholds (default), a smooth
    /// remaining-percentage gradient, or remaining quota compared against time-to-reset.
    /// Per-metric overrides in <see cref="MetricColors"/> still win in every mode.
    /// </summary>
    [ObservableProperty]
    private BarColorMode _barColorMode = BarColorMode.Threshold;

    /// <summary>
    /// Axis of the metric bars. Auto (the default, and what an absent saved value becomes)
    /// follows the taskbar; Horizontal / Vertical force the axis in every layout mode.
    /// </summary>
    [ObservableProperty]
    private BarOrientation _barOrientation = BarOrientation.Auto;

    [ObservableProperty]
    [property: RuntimeState]
    private double? _widgetLeft;

    [ObservableProperty]
    [property: RuntimeState]
    private double? _widgetTop;

    /// <summary>Vertical-dock (left/right taskbar) offset along the edge, in DIPs, top coordinate.</summary>
    [ObservableProperty]
    [property: RuntimeState]
    private double? _taskbarDockTop;

    [ObservableProperty]
    private int _pollingIntervalSeconds = 60;

    [ObservableProperty]
    [property: RuntimeState]
    private bool _hasClaudeSession;

    [ObservableProperty]
    [property: RuntimeState]
    private bool _hasOpenCodeSession;

    /// <summary>True once a validated Mistral API key is stored (the key itself is DPAPI-protected on disk).</summary>
    [ObservableProperty]
    private bool _hasMistralSession;

    /// <summary>
    /// True once the first-launch wizard has been shown and finished. Defaults to true so a
    /// settings file from an older version (which has no such key) never triggers the wizard;
    /// only a missing settings file sets it to false on load.
    /// </summary>
    [ObservableProperty]
    [property: RuntimeState]
    private bool _onboardingCompleted = true;

    [ObservableProperty]
    private List<string> _selectedMetrics = new();

    /// <summary>
    /// Every real metric name ever reported, so a metric seen for the first time (e.g. right
    /// after logging into a new provider) is auto-selected once, while one the user has since
    /// unchecked stays unchecked. Null = settings file predates this field.
    /// </summary>
    [ObservableProperty]
    [property: RuntimeState]
    private List<string>? _seenMetrics;

    // Serialized under a new JSON name ("LayoutMode", not "WidgetLayoutMode") deliberately:
    // the old enum stored Detailed=0/Compact=1 as a bare number, and the new enum reuses
    // value 1 for Taskbar. Keeping the old property name would silently reinterpret a
    // pre-upgrade user's saved "Compact" (1) as "Taskbar" on load. The stale field is now
    // just an unknown property that System.Text.Json ignores.
    [ObservableProperty]
    [property: JsonPropertyName("LayoutMode")]
    private WidgetLayoutMode _widgetLayoutMode = WidgetLayoutMode.Compact;

    /// <summary>
    /// False is tray-only mode: neither the floating widget nor the Deskband is shown. The
    /// selected <see cref="WidgetLayoutMode"/> is kept so showing the widget restores it.
    /// </summary>
    [ObservableProperty]
    private bool _widgetVisible = true;

    /// <summary>
    /// True on Windows 11 24H2 (build 26100)+, where Deskband11Lib can host content in the
    /// taskbar. Not serialized - it's a runtime capability probe, not a user setting.
    /// </summary>
    [JsonIgnore]
    public bool IsDeskbandSupported =>
        OperatingSystem.IsWindows() && OperatingSystem.IsWindowsVersionAtLeast(10, 0, 26100);

    [ObservableProperty]
    private bool _showOverFullscreen = true;

    /// <summary>
    /// When true the app checks GitHub Releases in the background; downloading and installing
    /// an update still require an explicit click.
    /// </summary>
    [ObservableProperty]
    private bool _checkForUpdatesAutomatically = true;

    [ObservableProperty]
    private bool _notificationsEnabled = true;

    [ObservableProperty]
    private double _lowQuotaThreshold = 15;

    [ObservableProperty]
    private bool _notifyOnLowQuota = true;

    [ObservableProperty]
    private bool _notifyOnExhausted = true;

    [ObservableProperty]
    private bool _notifyOnReset = false;
}

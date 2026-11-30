using System;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using AiMeter.Managers;
using AiMeter.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AiMeter.ViewModels;

/// <summary>
/// State for the tray flyout. It owns no window or host-manager types: navigation commands
/// raise <see cref="NavigationRequested"/> and the window performs the hide-plus-navigate.
/// </summary>
public sealed partial class TrayFlyoutViewModel : ObservableObject
{
    private readonly IProviderManager _providerManager;
    private readonly ISettingsManager _settingsManager;
    private readonly TimeProvider _timeProvider;
    private readonly HashSet<UsageMetric> _watchedMetrics = new();
    private DateTimeOffset _now;

    public TrayFlyoutViewModel(
        IProviderManager providerManager,
        ISettingsManager settingsManager,
        UpdateViewModel updates,
        TimeProvider timeProvider)
    {
        _providerManager = providerManager;
        _settingsManager = settingsManager;
        _timeProvider = timeProvider;
        Updates = updates;
        _now = timeProvider.GetLocalNow();

        foreach (var metric in Metrics)
        {
            AttachMetric(metric);
        }

        Metrics.CollectionChanged += OnMetricsChanged;
        _providerManager.PropertyChanged += OnProviderChanged;
        Config.PropertyChanged += OnConfigChanged;
    }

    public ObservableCollection<UsageMetric> Metrics => _providerManager.Metrics;

    public AppConfig Config => _settingsManager.Current;

    public UpdateViewModel Updates { get; }

    public bool HasFetchedOnce => _providerManager.HasFetchedOnce;

    public bool IsEmptyState => MetricPresentation.IsEmptyState(HasFetchedOnce, Config);

    public bool ShowSkeleton => MetricPresentation.ShowSkeleton(HasFetchedOnce, Metrics.Count, IsEmptyState);

    public bool ShowRealContent => MetricPresentation.ShowRealContent(HasFetchedOnce, Metrics.Count, IsEmptyState);

    /// <summary>Signed in and fetched, but the user has no metrics selected to show.</summary>
    public bool HasNoVisibleMetrics => HasFetchedOnce && !IsEmptyState && Metrics.Count == 0;

    public bool IsWidgetVisible => Config.WidgetVisible;

    public string WidgetActionText => IsWidgetVisible ? "Hide widget" : "Show widget";

    /// <summary>Local time of the last <see cref="Tick"/>; drives the relative subtitle.</summary>
    public DateTime Now => _now.DateTime;

    public string UpdatedText => FormatUpdatedText(NewestUpdatedUtc, AllMetricsStale, AnyMetricStale, _now);

    public bool IsUpdatedStale => AllMetricsStale || AnyMetricStale;

    public event EventHandler<TrayFlyoutAction>? NavigationRequested;

    /// <summary>
    /// Subtitle under the header. Fully stale data wins over the mixed suffix; a missing
    /// timestamp means no poll has produced values yet.
    /// </summary>
    public string FormatUpdatedText(DateTime? newestUtc, bool allStale, bool anyStale, DateTimeOffset now)
    {
        if (newestUtc is not { } newest)
        {
            return "Waiting for first update…";
        }

        if (allStale)
        {
            var local = new DateTimeOffset(DateTime.SpecifyKind(newest, DateTimeKind.Utc)).ToOffset(now.Offset);
            return $"Offline · data from {local:HH:mm}";
        }

        var age = now.UtcDateTime - newest;
        if (age < TimeSpan.FromMinutes(1))
        {
            return "Updated just now";
        }

        var minutes = (int)age.TotalMinutes;
        return anyStale
            ? $"Updated {minutes} min ago · some values stale"
            : $"Updated {minutes} min ago";
    }

    /// <summary>Re-reads the clock; the window calls this on its visible-only 30 s timer.</summary>
    public void Tick()
    {
        _now = _timeProvider.GetLocalNow();
        OnPropertyChanged(nameof(Now));
        RaiseUpdated();
    }

    [RelayCommand]
    private async Task Refresh() => await _providerManager.RefreshAsync();

    [RelayCommand]
    private void OpenSettings() => NavigationRequested?.Invoke(this, TrayFlyoutAction.OpenSettings);

    [RelayCommand]
    private void OpenUpdate() => NavigationRequested?.Invoke(this, TrayFlyoutAction.OpenUpdate);

    [RelayCommand]
    private void ToggleWidget() => NavigationRequested?.Invoke(this, TrayFlyoutAction.ToggleWidget);

    private DateTime? NewestUpdatedUtc => Metrics.Count == 0
        ? null
        : Metrics.Max(metric => metric.LastUpdatedUtc);

    private bool AllMetricsStale => Metrics.Count > 0 && Metrics.All(metric => metric.IsStale);

    private bool AnyMetricStale => Metrics.Any(metric => metric.IsStale);

    private void OnProviderChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(IProviderManager.HasFetchedOnce))
        {
            return;
        }

        OnPropertyChanged(nameof(HasFetchedOnce));
        RaisePresentation();
        RaiseUpdated();
    }

    private void OnConfigChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(AppConfig.HasClaudeSession) or nameof(AppConfig.HasOpenCodeSession)
            or nameof(AppConfig.HasMistralSession))
        {
            RaisePresentation();
        }

        if (e.PropertyName == nameof(AppConfig.WidgetVisible))
        {
            OnPropertyChanged(nameof(IsWidgetVisible));
            OnPropertyChanged(nameof(WidgetActionText));
        }
    }

    private void OnMetricsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Reset)
        {
            foreach (var metric in _watchedMetrics.ToList())
            {
                DetachMetric(metric);
            }

            foreach (var metric in Metrics)
            {
                AttachMetric(metric);
            }
        }
        else
        {
            if (e.OldItems is not null)
            {
                foreach (UsageMetric metric in e.OldItems)
                {
                    DetachMetric(metric);
                }
            }

            if (e.NewItems is not null)
            {
                foreach (UsageMetric metric in e.NewItems)
                {
                    AttachMetric(metric);
                }
            }
        }

        RaisePresentation();
        RaiseUpdated();
    }

    private void OnMetricChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(UsageMetric.LastUpdatedUtc) or nameof(UsageMetric.IsStale))
        {
            RaiseUpdated();
        }
    }

    private void AttachMetric(UsageMetric metric)
    {
        if (_watchedMetrics.Add(metric))
        {
            metric.PropertyChanged += OnMetricChanged;
        }
    }

    private void DetachMetric(UsageMetric metric)
    {
        if (_watchedMetrics.Remove(metric))
        {
            metric.PropertyChanged -= OnMetricChanged;
        }
    }

    private void RaisePresentation()
    {
        OnPropertyChanged(nameof(IsEmptyState));
        OnPropertyChanged(nameof(ShowSkeleton));
        OnPropertyChanged(nameof(ShowRealContent));
        OnPropertyChanged(nameof(HasNoVisibleMetrics));
    }

    private void RaiseUpdated()
    {
        OnPropertyChanged(nameof(UpdatedText));
        OnPropertyChanged(nameof(IsUpdatedStale));
    }
}

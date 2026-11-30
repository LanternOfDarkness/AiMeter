using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Threading.Tasks;
using AiMeter.Managers;
using AiMeter.Models;

namespace AiMeter.Tests.Fakes;

/// <summary>In-memory <see cref="IProviderManager"/> whose fetch state tests drive directly.</summary>
public sealed class FakeProviderManager : IProviderManager
{
    private bool _hasFetchedOnce;

    public ObservableCollection<UsageMetric> Metrics { get; } = new();

    public ObservableCollection<string> KnownMetricNames { get; } = new();

    public bool HasFetchedOnce
    {
        get => _hasFetchedOnce;
        set
        {
            if (_hasFetchedOnce == value) return;

            _hasFetchedOnce = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasFetchedOnce)));
        }
    }

    public int RefreshCallCount { get; private set; }

    /// <summary>Optional work to run inside <see cref="RefreshAsync"/>.</summary>
    public Func<Task>? RefreshHandler { get; set; }

    public event PropertyChangedEventHandler? PropertyChanged;

    public event EventHandler<QuotaAlert>? AlertRaised
    {
        add { }
        remove { }
    }

    public Task StartAsync() => Task.CompletedTask;

    public Task StopAsync() => Task.CompletedTask;

    public Task RefreshAsync()
    {
        RefreshCallCount++;
        return RefreshHandler?.Invoke() ?? Task.CompletedTask;
    }

    public void RefilterMetrics()
    {
    }
}

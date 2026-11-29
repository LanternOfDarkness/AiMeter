using CommunityToolkit.Mvvm.ComponentModel;

namespace AiMeter.Models;

public partial class MetricOption : ObservableObject
{
    public string Name { get; }

    [ObservableProperty]
    private bool _isSelected;

    /// <summary>Optional per-metric display name shown in Compact mode; empty = use Name.</summary>
    [ObservableProperty]
    private string _customLabel = string.Empty;

    /// <summary>Optional per-metric bar color (hex); null = quota-threshold palette.</summary>
    [ObservableProperty]
    private string? _customColor;

    /// <summary>Latest formatted remaining quota (e.g. "68% left"), shown by the bar editor.</summary>
    [ObservableProperty]
    private string? _currentValueText;

    public bool HasCurrentValue => !string.IsNullOrEmpty(CurrentValueText);

    partial void OnCurrentValueTextChanged(string? value) => OnPropertyChanged(nameof(HasCurrentValue));

    public MetricOption(string name, bool isSelected, string customLabel = "", string? customColor = null)
    {
        Name = name;
        _isSelected = isSelected;
        _customLabel = customLabel;
        _customColor = customColor;
    }

    public static MetricOption FromConfig(string name, AppConfig config)
    {
        var isSelected = config.SelectedMetrics.Count == 0 || config.SelectedMetrics.Contains(name);
        var label = config.MetricLabels.TryGetValue(name, out var l) ? l : string.Empty;
        var color = config.MetricColors.TryGetValue(name, out var c) ? c : null;
        return new MetricOption(name, isSelected, label, color);
    }
}

using System.Collections.Generic;

namespace AiMeter.Models;

/// <summary>
/// One entry in the per-metric color picker: a friendly name plus the hex value stored in
/// AppConfig.MetricColors. A null <see cref="Value"/> means "Auto" — fall back to the
/// quota-threshold palette.
/// </summary>
public record ColorPreset(string Name, string? Value)
{
    /// <summary>
    /// Preset palette for the per-metric color picker. "Auto" (null) reverts a metric to the
    /// quota-threshold palette; the rest are stored as hex in AppConfig.MetricColors. A curated
    /// list avoids pulling in a third-party color-picker control.
    /// </summary>
    public static IReadOnlyList<ColorPreset> Defaults { get; } = new List<ColorPreset>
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
}

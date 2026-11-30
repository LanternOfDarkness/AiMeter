using AiMeter.Models;

namespace AiMeter.ViewModels;

/// <summary>
/// Shared skeleton/empty/real-content rules. The widget and the tray flyout both use these so
/// their loading states cannot drift apart.
/// </summary>
public static class MetricPresentation
{
    /// <summary>
    /// True once the first poll has completed and no provider has an active session at all.
    /// Distinct from a fetch error on a logged-in provider (that keeps showing its tile).
    /// </summary>
    public static bool IsEmptyState(bool hasFetchedOnce, AppConfig config)
        => hasFetchedOnce
            && !config.HasClaudeSession
            && !config.HasOpenCodeSession
            && !config.HasMistralSession;

    /// <summary>Skeleton rows show until the first poll and while a non-empty selection is empty.</summary>
    public static bool ShowSkeleton(bool hasFetchedOnce, int metricCount, bool isEmpty)
        => !hasFetchedOnce || (metricCount == 0 && !isEmpty);

    /// <summary>Real content shows once fetched, when there are metrics or the empty state explains why not.</summary>
    public static bool ShowRealContent(bool hasFetchedOnce, int metricCount, bool isEmpty)
        => hasFetchedOnce && (metricCount > 0 || isEmpty);
}

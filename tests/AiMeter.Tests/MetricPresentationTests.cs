using AiMeter.Models;
using AiMeter.ViewModels;
using FluentAssertions;
using Xunit;

namespace AiMeter.Tests;

public class MetricPresentationTests
{
    [Theory]
    [InlineData(false, false, false, false, false)]
    [InlineData(true, false, false, false, true)]
    [InlineData(true, true, false, false, false)]
    [InlineData(true, false, true, false, false)]
    [InlineData(true, false, false, true, false)]
    public void IsEmptyState_requires_a_completed_fetch_and_no_sessions(
        bool hasFetchedOnce, bool claude, bool openCode, bool mistral, bool expected)
    {
        var config = new AppConfig
        {
            HasClaudeSession = claude,
            HasOpenCodeSession = openCode,
            HasMistralSession = mistral,
        };

        MetricPresentation.IsEmptyState(hasFetchedOnce, config).Should().Be(expected);
    }

    [Theory]
    [InlineData(false, 0, false, true)]
    [InlineData(false, 5, true, true)]
    [InlineData(true, 0, false, true)]
    [InlineData(true, 0, true, false)]
    [InlineData(true, 3, false, false)]
    [InlineData(true, 3, true, false)]
    public void ShowSkeleton_matches_the_pre_fetch_and_empty_selection_rules(
        bool hasFetchedOnce, int metricCount, bool isEmpty, bool expected)
    {
        MetricPresentation.ShowSkeleton(hasFetchedOnce, metricCount, isEmpty).Should().Be(expected);
    }

    [Theory]
    [InlineData(false, 0, false, false)]
    [InlineData(false, 5, true, false)]
    [InlineData(true, 0, false, false)]
    [InlineData(true, 0, true, true)]
    [InlineData(true, 3, false, true)]
    [InlineData(true, 3, true, true)]
    public void ShowRealContent_requires_a_completed_fetch_and_metrics_or_empty_state(
        bool hasFetchedOnce, int metricCount, bool isEmpty, bool expected)
    {
        MetricPresentation.ShowRealContent(hasFetchedOnce, metricCount, isEmpty).Should().Be(expected);
    }
}

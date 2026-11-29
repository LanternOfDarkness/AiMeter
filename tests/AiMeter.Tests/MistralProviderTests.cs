using System;
using System.Linq;
using System.Threading.Tasks;
using AiMeter.Providers;
using AiMeter.Services;
using AiMeter.Tests.Fakes;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace AiMeter.Tests;

public class MistralProviderTests
{
    private const string BothBudgetsJson = """
        {
          "api_budget": {
            "usage_percentage": "10",
            "initial_budget": "25.0",
            "currency": "EUR",
            "reset_at": "2026-12-01T00:00:00Z",
            "payg_enabled": false
          },
          "vibe_budget": {
            "usage_percentage": 42.5,
            "initial_budget": 300,
            "currency": "EUR",
            "reset_at": "2026-12-01T00:00:00Z",
            "payg_enabled": false
          }
        }
        """;

    private static MistralProvider Build(FakeMistralSession session, FakeMistralApiClient api) =>
        new(session, api, NullLogger<MistralProvider>.Instance);

    [Fact]
    public async Task Missing_key_returns_auth_required_without_a_request()
    {
        var api = new FakeMistralApiClient();
        var provider = Build(new FakeMistralSession(), api);

        var result = await provider.GetMetricsAsync();

        result.Status.Should().Be(ProviderFetchStatus.NoSession);
        result.Metrics.Should().ContainSingle().Which.Name.Should().Be("Mistral (Auth Required)");
        api.RequestedPaths.Should().BeEmpty();
    }

    [Fact]
    public async Task Parses_both_budgets_with_money_display_and_resets()
    {
        var session = new FakeMistralSession { Key = "key" };
        var api = new FakeMistralApiClient().When(MistralProvider.BudgetPath, 200, BothBudgetsJson);

        var result = await Build(session, api).GetMetricsAsync();

        result.Status.Should().Be(ProviderFetchStatus.Success);
        result.Metrics.Select(m => m.Name).Should().Equal("Mistral API", "Mistral Vibe");

        var apiMetric = result.Metrics[0];
        apiMetric.RemainingQuota.Should().Be(90);
        apiMetric.IsMoneyMetric.Should().BeTrue();
        apiMetric.UsedAmount.Should().Be(2.5);
        apiMetric.LimitAmount.Should().Be(25);
        apiMetric.Currency.Should().Be("EUR");
        apiMetric.ResetTime.Should().NotBeNull();
        apiMetric.ResetTime!.Value.ToUniversalTime().Should().Be(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));
        apiMetric.WindowDuration.Should().BeGreaterThan(TimeSpan.FromDays(28)).And.BeLessThan(TimeSpan.FromDays(32));

        var vibeMetric = result.Metrics[1];
        vibeMetric.RemainingQuota.Should().Be(57.5);
        vibeMetric.UsedAmount.Should().Be(127.5);
        vibeMetric.LimitAmount.Should().Be(300);
        session.StatusNote.Should().BeNull();
        api.RequestedPaths.Should().Equal(MistralProvider.BudgetPath);
        api.RequestedKeys.Should().Equal("key");
    }

    [Theory]
    [InlineData(120, 0)]
    [InlineData(-5, 100)]
    public void Clamps_percentages(double usedPercent, double expectedRemaining)
    {
        var json = "{\"api_budget\":{\"usage_percentage\":"
            + usedPercent.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + ",\"initial_budget\":10}}";

        var metrics = MistralProvider.ParseBudgets(json);

        metrics.Should().ContainSingle();
        metrics[0].RemainingQuota.Should().Be(expectedRemaining);
    }

    [Fact]
    public void Skips_a_budget_with_no_configured_total()
    {
        var json = """
            {
              "api_budget": {"usage_percentage": 10, "initial_budget": 0},
              "vibe_budget": {"usage_percentage": 25, "initial_budget": 40}
            }
            """;

        var metrics = MistralProvider.ParseBudgets(json);

        metrics.Should().ContainSingle().Which.Name.Should().Be("Mistral Vibe");
        metrics[0].RemainingQuota.Should().Be(75);
    }

    [Fact]
    public void Keeps_a_budget_without_currency_as_a_plain_percentage()
    {
        var json = """{"api_budget":{"usage_percentage":30,"initial_budget":10}}""";

        var metrics = MistralProvider.ParseBudgets(json);

        metrics.Should().ContainSingle();
        metrics[0].IsMoneyMetric.Should().BeFalse();
        metrics[0].RemainingQuota.Should().Be(70);
        metrics[0].WindowDuration.Should().Be(TimeSpan.FromDays(30));
    }

    [Fact]
    public async Task A_payload_without_configured_budgets_is_no_data()
    {
        var session = new FakeMistralSession { Key = "key" };
        var api = new FakeMistralApiClient().When(MistralProvider.BudgetPath, 200, "{}");

        var result = await Build(session, api).GetMetricsAsync();

        result.Status.Should().Be(ProviderFetchStatus.NoData);
        result.Metrics.Should().ContainSingle().Which.Name.Should().Be("Mistral (No Usage Data)");
        session.StatusNote.Should().Be(MistralProvider.NoIncludedUsageNote);
    }

    [Fact]
    public async Task Forbidden_reports_the_permission_note_and_keeps_the_key()
    {
        var session = new FakeMistralSession { Key = "key" };
        var api = new FakeMistralApiClient().When(MistralProvider.BudgetPath, 403, "{}");

        var result = await Build(session, api).GetMetricsAsync();

        result.Status.Should().Be(ProviderFetchStatus.NoData);
        session.StatusNote.Should().Be(MistralProvider.NoPermissionNote);
        session.Key.Should().Be("key");
        session.HasSession.Should().BeTrue();
    }

    [Fact]
    public async Task Unauthorized_clears_the_key()
    {
        var session = new FakeMistralSession { Key = "key" };
        var api = new FakeMistralApiClient().When(MistralProvider.BudgetPath, 401, "{}");

        var result = await Build(session, api).GetMetricsAsync();

        result.Status.Should().Be(ProviderFetchStatus.SessionExpired);
        result.Metrics.Should().ContainSingle().Which.Name.Should().Be("Mistral (Session Expired)");
        session.Key.Should().BeNull();
    }

    [Fact]
    public async Task Server_error_returns_an_error_and_keeps_the_key()
    {
        var session = new FakeMistralSession { Key = "key" };
        var api = new FakeMistralApiClient().When(MistralProvider.BudgetPath, 500, "boom");

        var result = await Build(session, api).GetMetricsAsync();

        result.Status.Should().Be(ProviderFetchStatus.Error);
        result.Metrics.Should().ContainSingle().Which.Name.Should().Be("Mistral (Error Fetching)");
        session.StatusNote.Should().Be(MistralProvider.ErrorNote);
        session.Key.Should().Be("key");
    }

    [Fact]
    public async Task Malformed_json_returns_an_error_instead_of_throwing()
    {
        var session = new FakeMistralSession { Key = "key" };
        var api = new FakeMistralApiClient().When(MistralProvider.BudgetPath, 200, "{not json");

        var result = await Build(session, api).GetMetricsAsync();

        result.Status.Should().Be(ProviderFetchStatus.Error);
        result.Metrics.Should().ContainSingle().Which.Name.Should().Be("Mistral (Error Fetching)");
    }

    [Fact]
    public async Task A_successful_read_clears_a_previous_status_note()
    {
        var session = new FakeMistralSession { Key = "key" };
        session.SetStatusNote("old note");
        var api = new FakeMistralApiClient().When(MistralProvider.BudgetPath, 200, BothBudgetsJson);

        await Build(session, api).GetMetricsAsync();

        session.StatusNote.Should().BeNull();
    }

    [Fact]
    public void Taskbar_codes_distinguish_the_two_mistral_bars()
    {
        AiMeter.Converters.MetricLabelConverter.CodeFor("Mistral API").Should().Be("MAI");
        AiMeter.Converters.MetricLabelConverter.CodeFor("Mistral Vibe").Should().Be("MVI");
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using AiMeter.Models;
using AiMeter.Services;
using Microsoft.Extensions.Logging;

namespace AiMeter.Providers;

/// <summary>
/// Reports Mistral's two included monthly allowances from the documented Beta Billing API:
///   GET https://api.mistral.ai/v1/billing/budget
///     → { api_budget: BudgetDetail, vibe_budget: BudgetDetail }
/// Each BudgetDetail carries usage_percentage (0–100), initial_budget, currency, reset_at
/// and payg_enabled. A normal org-scoped API key works; the Enterprise Admin API is not
/// needed. A key without the see_org_inference_usage permission gets 403 on this route only.
///
/// The key is stored via <see cref="IMistralSession"/> (DPAPI-protected on disk) and is
/// never sent anywhere except api.mistral.ai.
/// </summary>
public sealed class MistralProvider : IProvider
{
    public string Name => "Mistral";

    public const string BudgetPath = MistralApiClient.BudgetPath;

    public const string ErrorNote = "Usage unavailable (see log)";
    public const string NoPermissionNote = "API key lacks the see_org_inference_usage permission";
    public const string BillingUnavailableNote = "Billing API is not available for this account";
    public const string NoIncludedUsageNote = "No included usage on this plan";

    private const string AuthRequiredName = "Mistral (Auth Required)";
    private const string SessionExpiredName = "Mistral (Session Expired)";
    private const string ErrorFetchingName = "Mistral (Error Fetching)";
    private const string NoUsageDataName = "Mistral (No Usage Data)";

    private const double DaysInAverageMonth = 30;

    private readonly IMistralSession _session;
    private readonly IMistralApiClient _apiClient;
    private readonly ILogger<MistralProvider> _logger;

    public MistralProvider(IMistralSession session, IMistralApiClient apiClient, ILogger<MistralProvider> logger)
    {
        _session = session;
        _apiClient = apiClient;
        _logger = logger;
    }

    public async Task<ProviderFetchResult> GetMetricsAsync()
    {
        if (!_session.HasSession) return Report(Placeholder(AuthRequiredName), ProviderFetchStatus.NoSession, note: null);

        var apiKey = _session.GetKey();
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return Report(Placeholder(AuthRequiredName), ProviderFetchStatus.NoSession, note: null);
        }

        try
        {
            var (status, body) = await _apiClient.GetAsync(BudgetPath, apiKey);

            switch (status)
            {
                case 401:
                    _logger.LogWarning("Mistral rejected the stored API key (401); clearing it");
                    _session.Clear();
                    return Report(Placeholder(SessionExpiredName), ProviderFetchStatus.SessionExpired, note: null);

                case 403:
                    return Report(Placeholder(NoUsageDataName), ProviderFetchStatus.NoData, NoPermissionNote);

                case 404:
                    return Report(Placeholder(NoUsageDataName), ProviderFetchStatus.NoData, BillingUnavailableNote);
            }

            if (status != 200 || string.IsNullOrWhiteSpace(body))
            {
                _logger.LogWarning("Mistral billing request failed (HTTP {Status}, {Length} chars)",
                    status, body?.Length ?? 0);
                return Error();
            }

            var metrics = ParseBudgets(body);
            if (metrics.Count == 0)
            {
                if (_session.StatusNote != NoIncludedUsageNote)
                {
                    _logger.LogInformation("Mistral returned no configured monthly allowances");
                }
                return Report(Placeholder(NoUsageDataName), ProviderFetchStatus.NoData, NoIncludedUsageNote);
            }

            _session.SetStatusNote(null);
            _logger.LogInformation("Mistral usage: {Meters}", string.Join(", ",
                metrics.Select(m => $"{m.Name} {100 - m.RemainingQuota:0.#}% used, resets {m.ResetTime:g}")));

            return new ProviderFetchResult(metrics, ProviderFetchStatus.Success);
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "Mistral: could not parse the billing response");
            return Error();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Mistral usage fetch threw an unhandled exception");
            return Error();
        }
    }

    private ProviderFetchResult Error()
    {
        return Report(Placeholder(ErrorFetchingName), ProviderFetchStatus.Error, ErrorNote);
    }

    /// <summary>Publishes the account status note shown in Settings, then wraps the metrics and status.</summary>
    private ProviderFetchResult Report(IReadOnlyList<UsageMetric> metrics, ProviderFetchStatus status, string? note)
    {
        _session.SetStatusNote(note);
        return new ProviderFetchResult(metrics, status);
    }

    /// <summary>
    /// Maps <c>api_budget</c> then <c>vibe_budget</c> to widget metrics. A budget with no
    /// usable <c>initial_budget</c> (absent, zero or negative) is not configured and is
    /// skipped. Percentages are clamped; the reset timestamp and currency are optional so a
    /// shape change degrades to a plainer bar rather than an error. Both fields are accepted
    /// as JSON numbers or quoted numbers because Mistral's examples show both.
    /// </summary>
    public static List<UsageMetric> ParseBudgets(string json)
    {
        var metrics = new List<UsageMetric>();

        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Object) return metrics;

        AddBudget(doc.RootElement, "api_budget", "Mistral API", metrics);
        AddBudget(doc.RootElement, "vibe_budget", "Mistral Vibe", metrics);

        return metrics;
    }

    private static void AddBudget(JsonElement root, string property, string name, List<UsageMetric> metrics)
    {
        if (!root.TryGetProperty(property, out var budget) || budget.ValueKind != JsonValueKind.Object) return;
        if (!TryReadNumber(budget, "usage_percentage", out var usedPercent)) return;
        if (!TryReadNumber(budget, "initial_budget", out var initialBudget) || initialBudget <= 0) return;

        var used = Math.Clamp(usedPercent, 0, 100);

        DateTime? resetTime = null;
        TimeSpan? windowDuration = null;
        if (budget.TryGetProperty("reset_at", out var resetElement)
            && resetElement.ValueKind == JsonValueKind.String
            && DateTimeOffset.TryParse(resetElement.GetString(), CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind, out var reset))
        {
            resetTime = reset.LocalDateTime;

            // reset_at is the start of the next period, so the current window is exactly one
            // calendar month back from it. Guard against a nonsensical tiny/negative value.
            var duration = resetTime.Value - resetTime.Value.AddMonths(-1);
            if (duration > TimeSpan.Zero)
            {
                windowDuration = duration;
            }
        }

        windowDuration ??= TimeSpan.FromDays(DaysInAverageMonth);

        var metric = new UsageMetric
        {
            Name = name,
            TotalQuota = 100,
            RemainingQuota = 100 - used,
            ResetTime = resetTime,
            WindowDuration = windowDuration,
        };

        if (budget.TryGetProperty("currency", out var currencyElement)
            && currencyElement.ValueKind == JsonValueKind.String
            && currencyElement.GetString() is { } currency
            && !string.IsNullOrWhiteSpace(currency))
        {
            metric.IsMoneyMetric = true;
            metric.UsedAmount = initialBudget * used / 100;
            metric.LimitAmount = initialBudget;
            metric.Currency = currency.Trim().ToUpperInvariant();
        }

        metrics.Add(metric);
    }

    private static bool TryReadNumber(JsonElement parent, string property, out double value)
    {
        value = 0;
        if (!parent.TryGetProperty(property, out var element)) return false;

        return element.ValueKind switch
        {
            JsonValueKind.Number => element.TryGetDouble(out value),
            JsonValueKind.String => double.TryParse(element.GetString(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out value),
            _ => false,
        };
    }

    private static IReadOnlyList<UsageMetric> Placeholder(string name) => new[]
    {
        new UsageMetric
        {
            Name = name,
            TotalQuota = 100,
            RemainingQuota = 0,
        },
    };
}

using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using AiMeter.Services.Updates;

namespace AiMeter.Services;

/// <summary>
/// Raw HttpClient caller for Mistral's documented Beta Billing API. The API key is sent in
/// both <c>Authorization: Bearer</c> and <c>x-api-key</c>: Mistral's docs show the former
/// while its OpenAPI security scheme documents the latter, and either is accepted in
/// practice. Redirects are disabled so the key can never follow a 3xx to another origin.
/// </summary>
public sealed class MistralApiClient : IMistralApiClient, IDisposable
{
    public const string BudgetPath = "/v1/billing/budget";

    private const string BaseUrl = "https://api.mistral.ai";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    private readonly HttpClient _client;

    /// <summary>Creates the client used by the application container.</summary>
    public MistralApiClient()
        : this(new HttpClientHandler { AllowAutoRedirect = false })
    {
    }

    /// <summary>Creates the client with a caller-supplied handler, for tests.</summary>
    public MistralApiClient(HttpMessageHandler handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        _client = new HttpClient(handler, disposeHandler: true) { Timeout = Timeout };
        _client.DefaultRequestHeaders.UserAgent.ParseAdd("AiMeter/" + AppInfo.CurrentDisplay.TrimStart('v'));
        _client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    public async Task<(int StatusCode, string? Body)> GetAsync(string path, string apiKey)
    {
        if (!string.Equals(path, BudgetPath, StringComparison.Ordinal))
        {
            throw new ArgumentException($"Unsupported Mistral API path '{path}'.", nameof(path));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);

        using var request = new HttpRequestMessage(HttpMethod.Get, BaseUrl + BudgetPath);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        request.Headers.TryAddWithoutValidation("x-api-key", apiKey);

        using var response = await _client
            .SendAsync(request, HttpCompletionOption.ResponseContentRead)
            .ConfigureAwait(false);

        var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        return ((int)response.StatusCode, body);
    }

    public void Dispose() => _client.Dispose();
}

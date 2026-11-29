using System.Threading.Tasks;

namespace AiMeter.Services;

/// <summary>
/// Fetches Mistral's documented billing endpoints with a standard, org-scoped API key.
/// No WebView2/browser session is involved: <c>GET /v1/billing/budget</c> works with an
/// ordinary key and returns both monthly allowances.
/// </summary>
public interface IMistralApiClient
{
    /// <summary>
    /// Performs a GET against the fixed Mistral API origin. The only accepted path is
    /// <see cref="MistralApiClient.BudgetPath"/>; anything else throws before any request.
    /// HTTP error statuses are returned, not thrown.
    /// </summary>
    Task<(int StatusCode, string? Body)> GetAsync(string path, string apiKey);
}

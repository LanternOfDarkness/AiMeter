# Mistral provider — plan

**Date:** 2026-11-29
**Status:** Implemented; pending live verification with a real Mistral API key
**Out of scope:** metering Le Chat/Vibe *message* fair-use limits (Mistral doesn't expose
them); prepaid credit balance; spend history charts; Enterprise Admin API ingestion; an
API-key provider abstraction for other services (only Mistral needs one today).

## Overview

Add **Mistral** as a third provider, showing the two monthly allowances every paid Mistral
plan has: **Included API usage** and **Included Vibe Code usage**, with reset times. Data
comes from Mistral's official, documented Beta Billing API using a normal, org-scoped API
key — no browser session, no WebView2, no Enterprise Admin key:

- `GET https://api.mistral.ai/v1/billing/budget`
- `GET https://api.mistral.ai/v1/billing/subscription` (available; not used in v1)

The key is entered once in Settings and stored encrypted with Windows DPAPI (current-user
scope). The widget then polls the same way it does for Claude/OpenCode.

## Research findings

### What Mistral actually exposes

| Surface | Auth | Returns | Usable? |
|---|---|---|---|
| `GET /v1/billing/budget` | standard API key | `api_budget` + `vibe_budget`, each `{ usage_percentage, initial_budget, currency, reset_at, payg_enabled }` | **Yes — primary source** |
| `GET /v1/billing/subscription` | standard API key | `{ plan_name: FREE\|INDIVIDUAL\|EDU\|TEAM, enterprise, payg_enabled, vibe_payg_enabled }` | Yes, diagnostic only |
| `GET /v1/admin/usage`, `/v1/admin/spend-limit`, `/v1/admin/rate-limit` | Enterprise Admin API key | Cost/consumption, spend cap, RPS/token limits | No: Enterprise-only, preview, doesn't return included allowances |
| `GET /v1/billing/usage` | standard API key | Daily cost rows | No: 404s for standard keys |
| `admin.mistral.ai/api/billing/v2/usage?month=&year=` | admin console session cookie | Internal payload incl. budgets + billed spend | Fallback only (undocumented) |
| `console.mistral.ai/api-ui/trpc/billing.vibeUsage` | console session cookie | `usage_percentage`, `reset_at`, `payg_enabled` | Fallback only (undocumented) |

The budget endpoint is documented at
<https://docs.mistral.ai/api/endpoint/beta/billing>. It is the source Mistral's own Vibe
client reads (`vibe/app_server/_billing.py` in `mistralai/mistral-vibe`). A third-party
provider guide reports a live standard API key getting `200` on both routes — no Enterprise
plan required. A key without the `see_org_inference_usage` permission gets `403` on
`/budget` only; a self-hosted platform may return `404`. Both are non-fatal and should show
a "no usage data" note.

Auth header ambiguity: the docs' cURL example shows `Authorization: Bearer`, while the
OpenAPI security scheme is `DashboardContextAuth`/`x-api-key`. Real-world clients use one or
the other. Send **both** (`Authorization: Bearer <key>` and `x-api-key: <key>`); this is
harmless and removes the ambiguity.

### Plan semantics

Mistral plans have **two separate included monthly allowances** — API (API + Studio) and
Vibe Code — and both reset at the start of the next calendar month (`reset_at` is the start
of the next period). They are not the same pool, and using up Vibe doesn't stop API calls.
`initial_budget <= 0` means "not configured", so that bar is skipped. `usage_percentage` is
0–100 (clamp defensively). Free mode has a Vibe/Studio budget but no API access; a key may
still return an `api_budget` block with zero total.

### Verification gate (spike, before coding)

On the user's own account, with a standard API key from console.mistral.ai → API keys:

```
curl -sS -o budget.json -w "%{http_code}\n" \
  -H "Authorization: Bearer $MISTRAL_API_KEY" \
  -H "x-api-key: $MISTRAL_API_KEY" \
  https://api.mistral.ai/v1/billing/budget
```

Redact and paste the response shape (not the key). Confirm:
1. HTTP 200 (not 401/403).
2. Both budget blocks and their real types (`initial_budget`/`usage_percentage` as number
   *or* string — the docs example quotes them).
3. `reset_at` format.
4. Whether `currency` is present.

If it returns `403`, either grant `see_org_inference_usage` in the Admin Panel or use the
session fallback in the appendix; don't ship a provider that can only show an error.

## Decisions

| # | Decision |
|---|----------|
| D1 | Use the **documented API-key** route, not a WebView2 console session. It is simpler, officially documented, and needs no third embedded-browser process. |
| D2 | Send the key in both `Authorization: Bearer` and `x-api-key`; never log it. |
| D3 | Store the key with **DPAPI CurrentUser** in `%AppData%\AiMeter\mistral.key`, not in `settings.json`. Only a `HasMistralSession` marker lives in config, matching Claude/OpenCode. |
| D4 | Two metrics: **`Mistral API`** and **`Mistral Vibe`**, both 100-point quotas (`RemainingQuota = 100 - usage_percentage`). |
| D5 | When `currency` and `initial_budget > 0` are present, present each as a **money metric** (`UsedAmount`, `LimitAmount`, `Currency`) so Compact shows `EUR 2.50 / EUR 25.00`; otherwise fall back to a plain percentage bar. |
| D6 | `ResetTime = reset_at` (local), `WindowDuration = reset_at - first day of the reset month` (28–31 days, exact for the calendar-month window). |
| D7 | A key missing `see_org_inference_usage` (403), a 404, or a valid payload with no configured budgets → `NoData` + a specific `StatusNote`, not an error. A 5xx/network/parse failure → `Error` so `ProviderManager` keeps the cached bars. A 401 → `SessionExpired`, clear the key. |
| D8 | Validate the key in the entry dialog before saving: `200` saves, `401` rejects, `403` explains the permission, other statuses show the HTTP code. |
| D9 | Only `https://api.mistral.ai/v1/billing/budget` may be requested with the key. No redirects (`AllowAutoRedirect = false`), no user-supplied URL. |
| D10 | Do not fetch `/subscription` at all in v1. `/budget` is the only request needed for the bars; the plan name/pay-as-you-go state are not surfaced (a `StatusNote` is reserved for warnings). |

## Metric mapping

| Widget name | Source | Total / Remaining | Reset | Money display |
|---|---|---|---|---|
| `Mistral API` | `api_budget` | `100` / `100 − clamp(usage_percentage)` | `reset_at` | spent = `initial_budget × pct/100`, limit = `initial_budget`, currency = `currency` |
| `Mistral Vibe` | `vibe_budget` | same | same | same |

Placeholders (all match `ProviderManager.IsPlaceholderMetric`):
- `Mistral (Auth Required)` — no key stored, `NoSession`.
- `Mistral (Session Expired)` — 401, key cleared, `SessionExpired`.
- `Mistral (No Usage Data)` — 403 / 404 / valid payload with no configured budgets,
  `NoData`; the `StatusNote` explains which.
- `Mistral (Error Fetching)` — network/5xx/malformed JSON, `Error`.

Status notes:
- 403: `API key lacks the see_org_inference_usage permission`
- 404: `Billing API is not available for this account`
- no budgets: `No included usage on this plan`
- error: `Usage unavailable (see log)`
- clear on success.

## UX

Settings → General → Accounts gets a third row, rendered by the existing generic
`ItemsControl`:

```
[Set API key]   Status: No API key
Enter a Mistral API key with the see_org_inference_usage permission
(console.mistral.ai → API keys).
```

Once set: `[Remove key]  Status: API key set ✔️`. Clicking opens
`MistralKeyWindow`: title "Mistral API key", one masked `PasswordBox`, a short hint and a
link-free explanation of the permission, a `Save` button that validates, and a status line
that shows the exact failure (`Mistral rejected this key` / `missing permission` / `HTTP
N`). The key text is never re-displayed; the field is empty on every open.

Taskbar mode needs short codes: add `Mistral API → MAI`, `Mistral Vibe → MVI` to
`MetricLabelConverter.CodeFor` (longest-prefix rules, like Claude/OpenCode).

## Steps

### 1. Credential store — `Services/IMistralCredentialStore.cs` + `MistralCredentialStore.cs` (new)

```csharp
public interface IMistralCredentialStore
{
    bool HasKey { get; }
    string? GetKey();
    void Save(string apiKey);
    void Clear();
}
```

- Default path `%AppData%\AiMeter\mistral.key`; ctor overload takes a path for tests.
- `Save`: `ProtectedData.Protect(Encoding.UTF8.GetBytes(key), optionalEntropy: null,
  DataProtectionScope.CurrentUser)`, base64, write atomically (temp file + move, mirroring
  `FileMetricCacheStore`), and `File.SetAttributes(Hidden)` best-effort.
- `Clear` deletes the file; `HasKey`/`GetKey` tolerate unreadable/corrupt blobs (log
  warning once, treat as no key).
- Add `System.Security.Cryptography.ProtectedData` `PackageReference` (10.0.x) to
  `src/AiMeter/AiMeter.csproj`.
- Never log the key or its length.

### 2. Session state — `Services/IMistralSession.cs` + `MistralSession.cs` (new)

Mirror `OpenCodeSession`, but backed by the credential store:

- `IProviderSession`: `ProviderName => "Mistral"`, `HasSession => store.HasKey && config.HasMistralSession`,
  `StatusNote` + `StatusNoteChanged`, `Clear()`.
- `string? GetKey()` → the decrypted key (null when absent/unreadable), used by the provider.
- `void Store(string apiKey)` → `store.Save(key)`, `config.HasMistralSession = true`,
  `settings.Save()`, clear note.
- `void SetStatusNote(string? note)`.
- `Clear()` → `store.Clear()`, `config.HasMistralSession = false`, save, clear note.
- Add `AppConfig.HasMistralSession` (`[ObservableProperty] private bool _hasMistralSession;`).

### 3. API client — `Services/IMistralApiClient.cs` + `MistralApiClient.cs` (new)

```csharp
public interface IMistralApiClient
{
    Task<(int StatusCode, string? Body)> GetAsync(string path, string apiKey);
}
```

- Fixed base `https://api.mistral.ai`; allow only `/v1/billing/budget`; throw
  `ArgumentException` for anything else (before any network call).
- `HttpClient` with `Timeout = 15s`, `HttpClientHandler { AllowAutoRedirect = false }`,
  `User-Agent: AiMeter/<version>`.
- Headers per request: `Accept: application/json`, `Authorization: Bearer <key>`,
  `x-api-key: <key>`.
- Read the body as a string; return `(status, body)`; never throw for HTTP statuses.
- `IDisposable`; log only status and a shortened body (≤300 chars) — no headers.

### 4. Provider + parsing — `Providers/MistralProvider.cs` (new)

- `Name => "Mistral"`; `public const string BudgetPath = "/v1/billing/budget";`
- `GetMetricsAsync`:
  1. `var key = _session.GetKey();` — null → `Auth Required`, `NoSession`.
  2. `GetAsync(BudgetPath, key)`.
     - 401 → clear key, `Session Expired`, `SessionExpired`.
     - 403 → `No Usage Data`, `NoData`, note "API key lacks the see_org_inference_usage permission".
     - 404 → same placeholder, note "Billing API is not available for this account".
     - other non-200 → `Error Fetching`, `Error`, note `ErrorNote`.
     - 200 → `ParseBudgets(body)`.
       - zero usable budgets → `No Usage Data`, `NoData`, note "No included usage on this plan".
       - otherwise `SetStatusNote(null)`, log and return `Success` with the metrics.
  3. Catch `JsonException`/`HttpRequestException`/`TaskCanceledException`/other → `Error`.
- Pure parser, public for tests:

```csharp
public static List<UsageMetric> ParseBudgets(string json);
```

  - `budget` block may be absent/null; skip it.
  - Read `usage_percentage` and `initial_budget` as number **or** quoted number
    (invariant culture); `initial_budget <= 0` → skip this budget.
  - Clamp percentage to `[0, 100]`; `RemainingQuota = 100 - pct`.
  - `currency`: non-empty string → set `IsMoneyMetric`, `UsedAmount =
    initial_budget * pct / 100`, `LimitAmount = initial_budget`, `Currency`.
  - `reset_at`: ISO-8601 with/without fractional seconds → `DateTimeOffset` →
    `.LocalDateTime`; if absent, leave `ResetTime` null.
  - `WindowDuration`: if `reset_at` parses, `reset - reset.AddMonths(-1)` (clamped to
    `>= 28d`); else 30 days.
- Metric order: API first, then Vibe (matches the admin Subscription page).

### 5. Key entry — `Views/MistralKeyWindow.xaml` + `.xaml.cs` (new)

- Dark window like `AuthWindow`, 420×230, `PasswordBox` + `Save`/`Cancel`, status
  `TextBlock`.
- Ctor `(IMistralSession session, IMistralApiClient apiClient, ILogger<MistralKeyWindow>? logger)`.
- Save: trim; reject empty/whitespace; disable the button; call `GetAsync(BudgetPath, key)`.
  - 200 → `session.Store(key)`, `DialogResult = true`, close.
  - 401 → "Mistral rejected this API key."
  - 403 → "This key works, but it lacks the see_org_inference_usage permission. Grant it in
    the Admin Panel or create a key that has it."
  - 404 → "The billing API is not available for this account."
  - other → `Mistral returned HTTP {status}.`
  - exception → "Could not reach Mistral. Check the connection and try again."
- Re-enable the button in `finally`; never store a key that failed validation.

### 6. Settings wiring

- `SettingsViewModel` ctor gains `IMistralSession mistralSession`; add:
  ```csharp
  Accounts.Add(new AccountRowViewModel(mistralSession,
      () => serviceProvider.GetRequiredService<MistralKeyWindow>(),
      "Enter a Mistral API key with the see_org_inference_usage permission (console.mistral.ai → API keys).",
      RefreshNow,
      actionText: "Set API key",
      loggedInActionText: "Remove key",
      signedOutStatus: "Status: No API key",
      signedInStatus: "Status: API key set"));
  ```
- Extend `AccountRowViewModel` with those optional label parameters (defaults preserve the
  current Claude/OpenCode text) and use them in `StatusText`/`ButtonText`. No XAML change:
  the Accounts template binds the same properties.
- Update `tests/AiMeter.Tests/SettingsViewModelResyncTests.cs` to pass a
  `FakeMistralSession`.

### 7. App wiring

- `App.xaml.cs` registrations (before providers):
  ```csharp
  services.AddSingleton<IMistralCredentialStore, MistralCredentialStore>();
  services.AddSingleton<IMistralSession, MistralSession>();
  services.AddSingleton<IMistralApiClient, MistralApiClient>();
  services.AddTransient<IProvider, MistralProvider>();
  services.AddTransient<Views.MistralKeyWindow>();
  ```
- Dispose the client in `OnExit` alongside Claude/OpenCode clients.
- `WidgetViewModel.IsEmptyState`: include `!Config.HasMistralSession`; relay
  `HasMistralSession` in the `Config.PropertyChanged` handler.
- `MetricLabelConverter.CodeFor`: `Mistral API → MAI`, `Mistral Vibe → MVI`.

### 8. Tests — `tests/AiMeter.Tests/`

- `Fakes/FakeMistralApiClient.cs` — path → (status, body), records requested paths.
- `Fakes/FakeMistralSession.cs` — `HasSession`, `Store/Clear`, notes.
- `Fakes/FakeMistralCredentialStore.cs` (in-memory) if the session is tested directly.
- `MistralProviderTests.cs`:
  - no key → `Mistral (Auth Required)` + `NoSession`, no request.
  - both budgets (mixed number/string types) → two metrics, names, remaining %, reset,
    money fields, window duration.
  - one budget / missing block / `initial_budget: 0` → only the configured bar(s).
  - percentage 120 and −5 → clamped to 0/100.
  - valid JSON, no budgets → `Mistral (No Usage Data)` + `NoData` + plan note.
  - 403 → `NoData`, permission note, key **kept**.
  - 401 → `SessionExpired`, key cleared.
  - 500/malformed → `Error`, key kept, `ErrorNote`.
  - requested path is exactly `/v1/billing/budget` (no month query).
- `MistralApiClientTests.cs` (inject `HttpMessageHandler`, like `GithubReleaseFeed`):
  - sends both auth headers and `Accept`;
  - throws for a path outside `/v1/billing/budget` without sending;
  - returns a `302` response as-is (proves redirects are not followed).
- `MetricLabelConverterTests`: `MAI`/`MVI` (add to the existing converter test file if one
  exists; otherwise assert in `MistralProviderTests`).
- `SettingsViewModelResyncTests`: ctor update only.

### 9. Docs

- `README.md`: intro provider list, First run (paste a key), Features, **Your data** table
  (encrypted `mistral.key`; `api.mistral.ai` connection).
- `CHANGELOG.md` `[Unreleased] → Added`: "Mistral support — Included API and Vibe Code
  monthly allowances from Mistral's billing API, with an API key stored via Windows DPAPI."
- `docs/privacy.md`: add `api.mistral.ai`, the stored encrypted key, and update the date.
- `docs/design.md`: add Mistral to the provider diagram/list (optional, one line).
- `docs/plans/done/` move after implementation (repo convention).

## Verification

1. **Spike** above: `budget` returns 200 and the captured shape matches the parser.
2. `dotnet test tests/AiMeter.Tests/AiMeter.Tests.csproj --filter "FullyQualifiedName~Mistral"`,
   then the full test project once at the end.
3. Manual, with the real account:
   - Settings → Accounts → Set API key → both bars appear; compare percentages, currency
     amounts and reset dates with `admin.mistral.ai/subscription`.
   - Restart AiMeter: key persists (DPAPI), bars restore from cache and refresh.
   - Remove key: bars disappear, the widget shows the signed-out empty state only when no
     other provider is connected.
   - Invalid key: dialog shows "rejected" and nothing is saved.
   - Key without permission (if reproducible): status note explains it; no error tile.
   - Disconnect the network: bars stay, dimmed stale (existing `ProviderManager` behavior).
   - Check `%AppData%\AiMeter\mistral.key` is binary/base64, not plaintext, and no key
     appears in `logs/`.
4. Taskbar layout: `MAI` / `MVI` codes fit; Compact shows money text for both.

## Risks

- **Beta API.** `/v1/billing/*` is tagged beta; fields can change. Parsers are pure and
  tested against the documented shape; a shape change should degrade to `NoData`/`Error`,
  not crash. Keep the shortened raw payload (no key) in the warning log for diagnosis.
- **Permission.** `see_org_inference_usage` may be missing on workspace-scoped keys. The
  dialog explains it; the fallback is the console-session path (appendix).
- **Key storage.** DPAPI protects against another Windows user, not against malware running
  as the same user. Document this; the key is only sent to `api.mistral.ai`.
- **Money semantics.** `initial_budget` is in the budget's currency (docs say organization
  billing currency; pi-usage says EUR). Do not convert; display the returned currency. If
  currency is missing, show the percentage bar.
- **No quota for Free/no-plan.** Zero/unconfigured budgets are a normal `NoData` state, not
  a bug; the status note must say so.
- **Le Chat fair-use message caps are not exposed by any API** — don't advertise them.
- **Taskbar code collisions.** `MAI`/`MVI` are unique against existing codes; the generic
  fallback (first three letters) would otherwise produce `MIS` for both.

## Fallback: console-session route (only if `/v1/billing/budget` is 403 and the permission
cannot be granted)

Undocumented and higher-risk; reuse the OpenCode pattern:

- `MistralAuthWindow` navigates to `https://admin.mistral.ai/organization/usage`; on return
  to an authenticated admin page with an `ory_session_*` cookie, store the marker.
- Hidden WebView2 fetches `https://admin.mistral.ai/api/billing/v2/usage?month=<M>&year=<Y>`
  in page context (`credentials: 'include'`, `X-CSRFTOKEN` read from `document.cookie`).
- The payload carries `api_budget` / `vibe_budget` (same `BudgetDetail` shape) plus spend
  data; optional `console.mistral.ai/api-ui/trpc/billing.vibeUsage` supplies `reset_at`.
- This is what third-party trackers do; it adds a third embedded browser and an expiry mode.
  Do not implement unless the spike forces it.

## Sources

- Mistral Beta Billing API: <https://docs.mistral.ai/api/endpoint/beta/billing>
  (`GET /v1/billing/budget`, `GET /v1/billing/subscription`, `BudgetDetail`).
- Mistral Subscriptions (two separate included monthly allowances, calendar-month reset):
  <https://docs.mistral.ai/admin/billing-usage/subscriptions>
- Mistral Admin API (Enterprise-only, not required):
  <https://docs.mistral.ai/admin/admin-api/usage-metrics>
- Official Mistral Vibe client reading the same routes, and degrading on 403/404:
  <https://github.com/mistralai/mistral-vibe/blob/main/vibe/app_server/_billing.py>
- Live-key status codes and `initial_budget <= 0` semantics:
  `@narumitw/pi-usage` provider guide (mistral).
- Internal console endpoints (fallback): `derlt/openchamber-mistral-quota`
  (`src/mistral.ts`) and `masakav3/AIQuota` (`MistralUsageFetcher.swift`).

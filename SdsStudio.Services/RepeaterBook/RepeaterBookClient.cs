using System.Net;
using System.Text;
using SdsStudio.Core.Import.RepeaterBook;

namespace SdsStudio.Services.RepeaterBook;

/// <summary>Why a RepeaterBook call failed.</summary>
public enum RbErrorKind
{
    None,
    /// <summary>No token, a shared server token, or a bad search; nothing was sent.</summary>
    InvalidInput,
    /// <summary>The token was missing, invalid, inactive or revoked (auth_* codes, HTTP 401).</summary>
    Authentication,
    /// <summary>The token isn't approved for this endpoint (auth_scope_denied), or the User-Agent didn't match (ua_mismatch).</summary>
    Forbidden,
    /// <summary>HTTP 429 / rate_limited — the client is backing off and will not send until <see cref="RbResult{T}.RetryAfter"/>.</summary>
    RateLimited,
    /// <summary>Any other HTTP error.</summary>
    Http,
    Network,
    Timeout,
    Cancelled,
    /// <summary>The reply was not the JSON shape the clients cited in <see cref="RbFields"/> read.</summary>
    Parse,
}

/// <summary>Result of a RepeaterBook call. Never thrown; messages never contain the token.</summary>
public sealed record RbResult<T>
{
    private RbResult(bool success, T? value, RbErrorKind error, string message, string apiCode, TimeSpan? retryAfter)
    {
        Success = success; Value = value; Error = error; Message = message; ApiCode = apiCode; RetryAfter = retryAfter;
    }

    public bool Success { get; }
    public T? Value { get; }
    public RbErrorKind Error { get; }
    public string Message { get; }
    /// <summary>RepeaterBook's own error code (auth_missing, ua_mismatch, rate_limited, ...) when it sent one.</summary>
    public string ApiCode { get; }
    /// <summary>For <see cref="RbErrorKind.RateLimited"/>: how long until the client will send again.</summary>
    public TimeSpan? RetryAfter { get; }

    public static RbResult<T> Ok(T value) => new(true, value, RbErrorKind.None, "", "", null);
    public static RbResult<T> Fail(RbErrorKind error, string message, string apiCode = "", TimeSpan? retryAfter = null) =>
        new(false, default, error, message, apiCode, retryAfter);

    public override string ToString() => Success ? $"OK: {Value}" : $"{Error}: {Message}";
}

/// <summary>
/// The user's own RepeaterBook app token ("rbuapp_…"). RepeaterBook's API page: distributed apps such as
/// SDS Studio "must not receive, embed, or distribute one shared app_ token. Instead, each RepeaterBook
/// user generates their own app-bound user token for the approved application" at /user/api_apps.php.
/// Not a record, so no generated ToString/Equals can print it; nothing logs or saves it except
/// <see cref="Settings.AppSecrets"/> when the user turns "Remember on this computer" on.
/// </summary>
public sealed class RepeaterBookToken
{
    /// <summary>Prefix of a distributed app's per-user token (API page, "Distributed/client-side applications").</summary>
    public const string UserTokenPrefix = "rbuapp_";
    /// <summary>Prefix of a shared server-side token, which must never be used in a desktop app (API page).</summary>
    public const string SharedTokenPrefix = "app_";

    public RepeaterBookToken(string? value) => Value = (value ?? "").Trim();

    internal string Value { get; }
    public bool IsEmpty => Value.Length == 0;
    public bool IsSharedServerToken => Value.StartsWith(SharedTokenPrefix, StringComparison.Ordinal);

    /// <summary>Removes the token from any text before it is shown or logged.</summary>
    public string Redact(string text) => Value.Length == 0 ? text : text.Replace(Value, "[token hidden]", StringComparison.Ordinal);

    public override string ToString() => IsEmpty ? "RepeaterBook token (none)" : "RepeaterBook token (hidden)";
}

/// <summary>What to search for. Exactly one of County / City may be given with the state (or neither: whole state).</summary>
public sealed record RbQuery
{
    public RbState? State { get; init; }
    public string County { get; init; } = "";
    public string City { get; init; } = "";

    public override string ToString() =>
        (State?.Name ?? "?") + (County.Length > 0 ? $", {RepeaterBookMapper.CountyName(County)}" : "") + (City.Length > 0 ? $", {City}" : "");
}

/// <summary>
/// Remembers a 429 so no request is sent until the back-off ends. RepeaterBook's API page: "Rate limits
/// are intentionally unpublished" and "Clients must back off immediately on 429 responses … slow down or
/// stop requests until later." There is no documented wait, so: honor Retry-After when the server sends
/// one (RFC 9110 §10.2.3: seconds or an HTTP date), in full; otherwise wait <see cref="InitialBackoff"/>,
/// doubling on each further 429 up to <see cref="MaxBackoff"/>. Those two values are SDS Studio's own choice.
/// Requests are never retried automatically — the user sees the wait and searches again later.
/// </summary>
public sealed class RbBackoff
{
    public static readonly TimeSpan InitialBackoff = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan MaxBackoff = TimeSpan.FromMinutes(15);

    private readonly TimeProvider _clock;
    private readonly object _lock = new();
    private DateTimeOffset _until = DateTimeOffset.MinValue;
    private TimeSpan _next = InitialBackoff;

    public RbBackoff(TimeProvider? clock = null) => _clock = clock ?? TimeProvider.System;

    /// <summary>Time left before a request may be sent; zero when free to send.</summary>
    public TimeSpan Remaining
    {
        get { lock (_lock) { var left = _until - _clock.GetUtcNow(); return left > TimeSpan.Zero ? left : TimeSpan.Zero; } }
    }

    /// <summary>Records a 429 and returns how long the client will now wait.</summary>
    public TimeSpan OnRateLimited(TimeSpan? retryAfter)
    {
        lock (_lock)
        {
            // A server-given Retry-After is always honored in full (never shortened).
            var wait = retryAfter is { } ra && ra > TimeSpan.Zero ? ra : _next;
            if (retryAfter is null) _next = _next * 2 > MaxBackoff ? MaxBackoff : _next * 2;
            _until = _clock.GetUtcNow() + wait;
            return wait;
        }
    }

    /// <summary>A successful reply resets the doubling.</summary>
    public void OnSuccess() { lock (_lock) _next = InitialBackoff; }
}

/// <summary>
/// Client for RepeaterBook's Export API — North America endpoint only (api/export.php).
/// Contract, from repeaterbook.com/wiki/doku.php?id=api (read 2026-10-18):
/// - GET https://www.repeaterbook.com/api/export.php with query parameters callsign, city, landmark,
///   state_id, country, county, frequency, mode (analog, DMR, NXDN, P25, tetra), emcomm, stype. This client
///   sends state_id plus county OR city; band/mode filtering is done on the reply, so one search is one
///   request. There is no latitude/longitude/distance parameter, so "near a ZIP code" is a state search
///   filtered here by distance.
/// - Token in the X-RB-App-Token header ("preferred and more reliable"); never in the URL.
/// - A User-Agent with the application identifier and a contact email (<see cref="UserAgentFor"/>).
/// - JSON reply; errors auth_missing / auth_invalid / auth_inactive / auth_revoked / auth_scope_denied /
///   ua_mismatch / rate_limited, "returned as JSON when possible"; 429 on rate limiting.
/// - "Approved programming clients may cache only the minimum data": this client caches nothing.
/// The token is never put in a URL, a message, a log line or ToString.
/// </summary>
public sealed class RepeaterBookClient
{
    public static readonly Uri NorthAmericaEndpoint = new("https://www.repeaterbook.com/api/export.php");
    public const string TokenHeader = "X-RB-App-Token";
    /// <summary>Where a user generates their own app token (API page, "User Flow for Approved Distributed Apps").</summary>
    public const string TokenPageUrl = "https://www.repeaterbook.com/user/api_apps.php";
    public const string ProjectUrl = "https://github.com/KE4CON/SdsStudio";
    public const string ContactEmail = "ke4con@users.noreply.github.com";

    // Query parameter names, verbatim from the API page's "api/export.php" list.
    public const string ParamStateId = "state_id", ParamCounty = "county", ParamCity = "city";

    public const string ErrAuthMissing = "auth_missing", ErrAuthInvalid = "auth_invalid", ErrAuthInactive = "auth_inactive",
        ErrAuthRevoked = "auth_revoked", ErrScopeDenied = "auth_scope_denied", ErrUaMismatch = "ua_mismatch", ErrRateLimited = "rate_limited";

    private readonly HttpClient _http;
    private readonly RepeaterBookToken _token;
    private readonly string _userAgent;
    private readonly Uri _endpoint;

    public RepeaterBookClient(HttpClient http, RepeaterBookToken token, string userAgent, RbBackoff? backoff = null, Uri? endpoint = null)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _token = token ?? throw new ArgumentNullException(nameof(token));
        _userAgent = string.IsNullOrWhiteSpace(userAgent) ? throw new ArgumentException("A User-Agent is required.", nameof(userAgent)) : userAgent;
        Backoff = backoff ?? new RbBackoff();
        _endpoint = endpoint ?? NorthAmericaEndpoint;
    }

    public RbBackoff Backoff { get; }

    /// <summary>"SDSStudio/1.2.0 (+https://github.com/KE4CON/SdsStudio; ke4con@users.noreply.github.com)".</summary>
    public static string UserAgentFor(string version) =>
        $"SDSStudio/{(string.IsNullOrWhiteSpace(version) ? "0.0.0-dev" : version.Trim())} (+{ProjectUrl}; {ContactEmail})";

    /// <summary>The request URL for a query (no token — it goes in a header). Null + message when the query is incomplete.</summary>
    public Uri? BuildUri(RbQuery query, out string? problem)
    {
        problem = null;
        if (query.State is null) { problem = "Choose a state."; return null; }
        var county = query.County.Trim();
        if (county.EndsWith(" County", StringComparison.OrdinalIgnoreCase)) county = county[..^" County".Length].TrimEnd();
        var city = query.City.Trim();
        if (county.Length > 0 && city.Length > 0) { problem = "Search by county or by city, not both."; return null; }
        var sb = new StringBuilder();
        void Add(string name, string value) => sb.Append(sb.Length == 0 ? '?' : '&').Append(name).Append('=').Append(Uri.EscapeDataString(value));
        Add(ParamStateId, query.State.Fips);
        if (county.Length > 0) Add(ParamCounty, county);
        if (city.Length > 0) Add(ParamCity, city);
        return new Uri(_endpoint + sb.ToString());
    }

    /// <summary>Runs one search. Never throws.</summary>
    public async Task<RbResult<RbExport>> SearchAsync(RbQuery query, CancellationToken ct = default)
    {
        if (_token.IsEmpty)
            return RbResult<RbExport>.Fail(RbErrorKind.InvalidInput,
                $"Enter your RepeaterBook app token first. Each user makes their own at {TokenPageUrl}.");
        if (_token.IsSharedServerToken)
            return RbResult<RbExport>.Fail(RbErrorKind.InvalidInput,
                "That is a shared server token (it starts with \"app_\"). RepeaterBook does not allow those in desktop apps — " +
                $"generate your own personal token (it starts with \"{RepeaterBookToken.UserTokenPrefix}\") at {TokenPageUrl}.");
        var uri = BuildUri(query, out var problem);
        if (uri is null) return RbResult<RbExport>.Fail(RbErrorKind.InvalidInput, problem!);

        var wait = Backoff.Remaining;
        if (wait > TimeSpan.Zero)
            return RbResult<RbExport>.Fail(RbErrorKind.RateLimited, RateLimitMessage(wait), ErrRateLimited, wait);

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.TryAddWithoutValidation("User-Agent", _userAgent);
            request.Headers.TryAddWithoutValidation(TokenHeader, _token.Value);
            request.Headers.TryAddWithoutValidation("Accept", "application/json");

            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            var apiError = RepeaterBookJson.TryReadApiError(body);
            var code = apiError?.Code ?? "";

            if (response.StatusCode == HttpStatusCode.TooManyRequests || code == ErrRateLimited)
            {
                var backoff = Backoff.OnRateLimited(RetryAfter(response));
                return RbResult<RbExport>.Fail(RbErrorKind.RateLimited, RateLimitMessage(backoff), ErrRateLimited, backoff);
            }
            if (apiError is not null || !response.IsSuccessStatusCode)
                return Fail(response, apiError);

            var export = RepeaterBookJson.Parse(body, out var parseError, out _);
            if (export is null)
                return RbResult<RbExport>.Fail(RbErrorKind.Parse, _token.Redact($"RepeaterBook's reply could not be read: {parseError}"));
            Backoff.OnSuccess();
            return RbResult<RbExport>.Ok(export);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return RbResult<RbExport>.Fail(RbErrorKind.Cancelled, "The search was cancelled.");
        }
        catch (OperationCanceledException)
        {
            return RbResult<RbExport>.Fail(RbErrorKind.Timeout, "RepeaterBook did not answer in time.");
        }
        catch (HttpRequestException ex)
        {
            return RbResult<RbExport>.Fail(RbErrorKind.Network, _token.Redact($"Could not reach RepeaterBook: {ex.Message}"));
        }
        catch (Exception ex)
        {
            // House rule for network services: never throw into the caller; surface the message.
            return RbResult<RbExport>.Fail(RbErrorKind.Parse, _token.Redact($"Could not read RepeaterBook's reply: {ex.GetType().Name}: {ex.Message}"));
        }
    }

    private RbResult<RbExport> Fail(HttpResponseMessage response, RbApiError? apiError)
    {
        var code = apiError?.Code ?? "";
        var serverText = apiError is { Message.Length: > 0 } ? $" RepeaterBook says: {_token.Redact(apiError.Message)}" : "";
        var status = (int)response.StatusCode;
        var kind = code switch
        {
            ErrAuthMissing or ErrAuthInvalid or ErrAuthInactive or ErrAuthRevoked => RbErrorKind.Authentication,
            ErrScopeDenied or ErrUaMismatch => RbErrorKind.Forbidden,
            _ => response.StatusCode switch
            {
                HttpStatusCode.Unauthorized => RbErrorKind.Authentication,
                HttpStatusCode.Forbidden => RbErrorKind.Forbidden,
                _ => RbErrorKind.Http,
            },
        };
        var what = code.Length > 0 ? $"{code} (HTTP {status})" : $"HTTP {status} {response.ReasonPhrase}";
        return RbResult<RbExport>.Fail(kind, $"RepeaterBook refused the search: {what}.{serverText}", code);
    }

    /// <summary>Retry-After as seconds or an HTTP date (RFC 9110 §10.2.3); null when absent/unreadable.</summary>
    private static TimeSpan? RetryAfter(HttpResponseMessage response)
    {
        var ra = response.Headers.RetryAfter;
        if (ra?.Delta is { } d) return d;
        if (ra?.Date is { } date) { var left = date - DateTimeOffset.UtcNow; return left > TimeSpan.Zero ? left : TimeSpan.Zero; }
        return null;
    }

    public static string RateLimitMessage(TimeSpan wait)
    {
        var secs = (int)Math.Ceiling(wait.TotalSeconds);
        var when = secs >= 120 ? $"{(secs + 59) / 60} minutes" : $"{secs} seconds";
        return $"RepeaterBook says too many requests. SDS Studio will not ask again for {when} — please wait, then search again.";
    }

    public override string ToString() => $"RepeaterBookClient({_endpoint.Host}, {_token})";
}

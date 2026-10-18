using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace SdsStudio.Services.Alerts;

/// <summary>
/// ntfy settings. <see cref="AccessToken"/>, <see cref="Username"/> and <see cref="Password"/> are
/// supplied at runtime (e.g. from the OS credential store) and are never serialized.
/// </summary>
public sealed record NtfyOptions
{
    public const string PublicServer = "https://ntfy.sh";

    /// <summary>Server base URL: the public ntfy.sh or a self-hosted server (e.g. http://192.168.1.50:8080).</summary>
    public string ServerUrl { get; init; } = PublicServer;

    /// <summary>Topic name: letters, digits, '-' and '_' only, up to 64 characters (ntfy's rule).</summary>
    public string Topic { get; init; } = "";

    /// <summary>Used when a rule leaves its priority at the default (3).</summary>
    public int DefaultPriority { get; init; } = 3;

    /// <summary>Tag always added (ntfy shows emoji short codes like "radio" as icons).</summary>
    public string DefaultTag { get; init; } = "radio";

    [JsonIgnore] public string? AccessToken { get; init; }
    [JsonIgnore] public string? Username { get; init; }
    [JsonIgnore] public string? Password { get; init; }

    public override string ToString() => $"{ServerUrl.TrimEnd('/')}/{Topic}"; // never prints secrets
}

/// <summary>
/// Sends alerts to a phone via ntfy (https://docs.ntfy.sh/publish/): an HTTP POST of the message text
/// to <c>&lt;server&gt;/&lt;topic&gt;</c> with the <c>Title</c>, <c>Priority</c> and <c>Tags</c> headers.
/// Auth: <c>Authorization: Bearer &lt;token&gt;</c> or <c>Authorization: Basic base64(user:pass)</c>.
/// Best-effort: never throws, records <see cref="LastError"/>.
/// </summary>
public sealed partial class NtfySink : IAlertSink
{
    public const string SinkName = "ntfy";
    public const string TitleHeader = "Title";
    public const string PriorityHeader = "Priority";
    public const string TagsHeader = "Tags";
    public const int MinPriority = 1, MaxPriority = 5;
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);

    private readonly HttpClient _http;

    public NtfySink(HttpClient http, NtfyOptions options)
    {
        _http = http;
        Options = options;
    }

    public NtfyOptions Options { get; }
    public string Name => SinkName;
    public string? LastError { get; private set; }
    public DateTime? LastErrorAt { get; private set; }
    public DateTime? LastSentAt { get; private set; }

    [GeneratedRegex("^[-_A-Za-z0-9]{1,64}$")]
    private static partial Regex TopicRegex();

    public static bool IsValidTopic(string? topic) => topic is not null && TopicRegex().IsMatch(topic);

    /// <summary>Builds the HTTP request (pure; exposed for tests).</summary>
    public HttpRequestMessage BuildRequest(AlertEvent alert)
    {
        if (!IsValidTopic(Options.Topic)) throw new InvalidOperationException("ntfy topic must be 1-64 letters, digits, '-' or '_'.");
        var url = new Uri(Options.ServerUrl.TrimEnd('/') + "/" + Options.Topic);
        var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(alert.Body, Encoding.UTF8, "text/plain"),
        };
        req.Headers.TryAddWithoutValidation(TitleHeader, HeaderSafe(alert.Title));
        var priority = alert.Rule.Priority is >= MinPriority and <= MaxPriority && alert.Rule.Priority != 3
            ? alert.Rule.Priority : Math.Clamp(Options.DefaultPriority, MinPriority, MaxPriority);
        req.Headers.TryAddWithoutValidation(PriorityHeader, priority.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var tags = new[] { Options.DefaultTag }.Concat(alert.Rule.Tags)
            .Select(t => HeaderSafe(t).Replace(",", "")).Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (tags.Count > 0) req.Headers.TryAddWithoutValidation(TagsHeader, string.Join(',', tags));

        if (!string.IsNullOrEmpty(Options.AccessToken))
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Options.AccessToken);
        else if (!string.IsNullOrEmpty(Options.Username))
            req.Headers.Authorization = new AuthenticationHeaderValue("Basic",
                Convert.ToBase64String(Encoding.UTF8.GetBytes($"{Options.Username}:{Options.Password}")));
        return req;
    }

    /// <summary>HTTP headers are ASCII: replace anything else (and control characters) so the send can't fail on a name.</summary>
    public static string HeaderSafe(string s) =>
        new string(s.Select(ch => ch is >= ' ' and <= '~' ? ch : ch is '—' or '–' ? '-' : char.IsWhiteSpace(ch) ? ' ' : '?').ToArray()).Trim();

    public async Task<bool> SendAsync(AlertEvent alert, CancellationToken ct = default)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(DefaultTimeout);
            using var req = BuildRequest(alert);
            using var resp = await _http.SendAsync(req, timeout.Token).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                var body = await resp.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
                return Fail($"HTTP {(int)resp.StatusCode} {resp.ReasonPhrase}: {Truncate(body, 200)}");
            }
            LastSentAt = DateTime.Now;
            return true;
        }
        catch (Exception ex) { return Fail(ex.Message); }
    }

    private bool Fail(string message)
    {
        LastError = message;
        LastErrorAt = DateTime.Now;
        return false;
    }

    private static string Truncate(string s, int n) => s.Length <= n ? s : s[..n] + "…";
}

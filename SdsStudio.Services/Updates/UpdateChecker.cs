using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json;

namespace SdsStudio.Services.Updates;

/// <summary>A newer release that is available to download.</summary>
/// <param name="Version">The release version, e.g. <c>1.2.0</c> (no leading "v").</param>
/// <param name="Url">The GitHub release page where the user downloads the installer.</param>
/// <param name="Notes">The release notes (Markdown), possibly empty.</param>
public sealed record UpdateInfo(string Version, Uri Url, string Notes);

/// <summary>User-facing switches for the update check (stored with the other user settings).</summary>
/// <param name="Enabled">Opt-out: when false no network request is ever made.</param>
public sealed record UpdateCheckOptions(bool Enabled = true)
{
    public static UpdateCheckOptions Default { get; } = new();
}

/// <summary>
/// Asks GitHub whether a newer SDS Studio release exists. It only TELLS the user — it never
/// downloads or installs anything (same policy as IcomRigControl: the user runs the installer).
/// </summary>
/// <remarks>
/// Never throws: any failure (offline, timeout, rate limit, bad JSON) returns <c>null</c> and is
/// recorded in <see cref="LastError"/> for the status bar. Uses a short timeout so a slow network
/// never delays start-up, and sends a User-Agent because the GitHub API rejects requests without one.
/// </remarks>
public sealed class UpdateChecker
{
    public const string RepositoryOwner = "KE4CON";
    public const string RepositoryName = "SdsStudio";

    /// <summary>GitHub REST "get the latest release" endpoint (excludes drafts and pre-releases).</summary>
    public static readonly Uri LatestReleaseApi =
        new($"https://api.github.com/repos/{RepositoryOwner}/{RepositoryName}/releases/latest");

    /// <summary>Where the user is sent if the API's link is missing or does not point at this repo.</summary>
    public static readonly Uri ReleasesPage =
        new($"https://github.com/{RepositoryOwner}/{RepositoryName}/releases/latest");

    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(5);

    private const string GitHubJsonMediaType = "application/vnd.github+json";
    private const string GitHubApiVersionHeader = "X-GitHub-Api-Version";
    private const string GitHubApiVersion = "2022-11-28";
    private const string ProductToken = "SdsStudio";

    private readonly HttpClient _http;
    private readonly TimeSpan _timeout;

    /// <param name="http">Injected for tests (fake handler); the app passes one shared client.</param>
    /// <param name="timeout">Whole-request timeout; defaults to <see cref="DefaultTimeout"/>.</param>
    public UpdateChecker(HttpClient http, TimeSpan? timeout = null)
    {
        _http = http;
        _timeout = timeout ?? DefaultTimeout;
    }

    /// <summary>Why the last check found nothing, or null if it succeeded.</summary>
    public string? LastError { get; private set; }

    /// <summary>
    /// Returns the newer release, or <c>null</c> if up to date, disabled, or the check failed.
    /// </summary>
    /// <param name="currentVersion">This build's version, e.g. from <see cref="GetCurrentVersion"/>.</param>
    public async Task<UpdateInfo?> CheckAsync(string currentVersion, UpdateCheckOptions? options = null,
        CancellationToken ct = default)
    {
        LastError = null;
        if (!(options ?? UpdateCheckOptions.Default).Enabled) return null;

        if (!SemanticVersion.TryParse(currentVersion, out var current))
        {
            LastError = $"Current version '{currentVersion}' is not a semantic version.";
            return null;
        }

        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(_timeout);

            using var request = new HttpRequestMessage(HttpMethod.Get, LatestReleaseApi);
            request.Headers.UserAgent.Add(new ProductInfoHeaderValue(ProductToken, current.ToString()));
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(GitHubJsonMediaType));
            request.Headers.TryAddWithoutValidation(GitHubApiVersionHeader, GitHubApiVersion);

            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cts.Token)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                LastError = $"Update server returned {(int)response.StatusCode} {response.ReasonPhrase}.";
                return null;
            }

            await using var body = await response.Content.ReadAsStreamAsync(cts.Token).ConfigureAwait(false);
            using var doc = await JsonDocument.ParseAsync(body, cancellationToken: cts.Token).ConfigureAwait(false);
            return Interpret(doc.RootElement, current);
        }
        catch (OperationCanceledException)
        {
            LastError = ct.IsCancellationRequested ? "Update check cancelled." : "Update check timed out.";
            return null;
        }
        catch (Exception ex)
        {
            // Deliberately broad: the contract is "never throws". Not silent — the reason is
            // recorded in LastError for the caller to show in its status bar.
            LastError = $"Update check failed: {ex.Message}";
            return null;
        }
    }

    private UpdateInfo? Interpret(JsonElement root, SemanticVersion current)
    {
        if (root.ValueKind != JsonValueKind.Object) { LastError = "Unexpected update response."; return null; }
        if (Bool(root, "draft") || Bool(root, "prerelease")) return null;

        var tag = Str(root, "tag_name");
        if (!SemanticVersion.TryParse(tag, out var latest))
        {
            LastError = $"Latest release tag '{tag}' is not a semantic version.";
            return null;
        }
        if (!(latest > current)) return null;

        // Only ever send the user to this project's own GitHub pages.
        var url = Uri.TryCreate(Str(root, "html_url"), UriKind.Absolute, out var u)
                  && u.Scheme == Uri.UriSchemeHttps
                  && u.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase)
                  && u.AbsolutePath.StartsWith($"/{RepositoryOwner}/{RepositoryName}/", StringComparison.OrdinalIgnoreCase)
            ? u
            : ReleasesPage;

        return new UpdateInfo(latest.ToString(), url, Str(root, "body") ?? "");
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;

    private static bool Bool(JsonElement e, string name) =>
        e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.True;

    /// <summary>
    /// This build's version from the entry assembly's informational version (set from the git tag
    /// by the release workflow via <c>-p:Version=</c>); <c>0.0.0-dev</c> for local builds.
    /// </summary>
    public static string GetCurrentVersion(Assembly? assembly = null)
    {
        var info = (assembly ?? Assembly.GetEntryAssembly())
            ?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (string.IsNullOrWhiteSpace(info)) return "0.0.0-dev";
        var plus = info.IndexOf('+'); // the SDK appends "+<commit>" — not part of the version
        return plus >= 0 ? info[..plus] : info;
    }
}

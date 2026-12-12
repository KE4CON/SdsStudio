using System.Net;
using System.Text;

using SdsStudio.Services.Updates;

namespace SdsStudio.Tests.Services;

public class SemanticVersionTests
{
    [Theory]
    [InlineData("1.0.0", "1.0.1")]
    [InlineData("1.0.9", "1.1.0")]
    [InlineData("1.9.9", "2.0.0")]
    [InlineData("1.0.0-alpha", "1.0.0-beta")]
    [InlineData("1.0.0-beta", "1.0.0-beta.2")]
    [InlineData("1.0.0-beta.2", "1.0.0-beta.10")]
    [InlineData("1.0.0-beta.10", "1.0.0-rc.1")]
    [InlineData("1.0.0-rc.1", "1.0.0")]
    [InlineData("1.0.0-1", "1.0.0-alpha")]   // numeric identifiers sort before text
    [InlineData("v0.9.0", "v1.0.0-beta.1")]
    public void Orders_by_semver_precedence(string lower, string higher)
    {
        Assert.True(SemanticVersion.TryParse(lower, out var a));
        Assert.True(SemanticVersion.TryParse(higher, out var b));
        Assert.True(b > a, $"{higher} should be newer than {lower}");
        Assert.True(a < b);
    }

    [Theory]
    [InlineData("1.2.3", "v1.2.3")]
    [InlineData("1.2.3+abcdef", "1.2.3")]
    [InlineData("1.2", "1.2.0")]
    [InlineData("1.0.0-RC.1", "1.0.0-rc.1")]
    public void Equal_versions(string x, string y)
    {
        Assert.True(SemanticVersion.TryParse(x, out var a));
        Assert.True(SemanticVersion.TryParse(y, out var b));
        Assert.Equal(0, a.CompareTo(b));
        Assert.Equal(a, b);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("latest")]
    [InlineData("1")]
    [InlineData("1.2.3.4")]
    [InlineData("1.x.0")]
    [InlineData("1.0.0-")]
    [InlineData("1.0.0-beta..1")]
    public void Rejects_non_versions(string? text) => Assert.False(SemanticVersion.TryParse(text, out _));
}

[Collection(SerialIoCollection.Name)]
public class UpdateCheckerTests
{
    private const string ReleaseUrl = "https://github.com/KE4CON/SdsStudio/releases/tag/v1.2.0";

    private static string Release(string tag, string url = ReleaseUrl, string body = "Fixes", bool prerelease = false) =>
        $$"""{"tag_name":"{{tag}}","html_url":"{{url}}","body":"{{body}}","draft":false,"prerelease":{{(prerelease ? "true" : "false")}}}""";

    private static (UpdateChecker Checker, FakeHandler Handler) Make(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond,
        TimeSpan? timeout = null)
    {
        var handler = new FakeHandler(respond);
        return (new UpdateChecker(new HttpClient(handler), timeout), handler);
    }

    private static Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> Json(string json, HttpStatusCode code = HttpStatusCode.OK) =>
        (_, _) => Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent(json, Encoding.UTF8, "application/json") });

    [Fact]
    public async Task Newer_release_is_reported()
    {
        var (checker, _) = Make(Json(Release("v1.2.0")));
        var info = await checker.CheckAsync("1.1.0");
        Assert.NotNull(info);
        Assert.Equal("1.2.0", info.Version);
        Assert.Equal(new Uri(ReleaseUrl), info.Url);
        Assert.Equal("Fixes", info.Notes);
        Assert.Null(checker.LastError);
    }

    [Fact]
    public async Task Final_release_supersedes_running_rc()
    {
        var (checker, _) = Make(Json(Release("v1.2.0")));
        Assert.NotNull(await checker.CheckAsync("1.2.0-rc.2"));
    }

    [Theory]
    [InlineData("1.2.0")]
    [InlineData("1.3.0-beta.1")]
    [InlineData("2.0.0")]
    public async Task Same_or_older_release_returns_null(string current)
    {
        var (checker, _) = Make(Json(Release("v1.2.0")));
        Assert.Null(await checker.CheckAsync(current));
        Assert.Null(checker.LastError);
    }

    [Fact]
    public async Task Prerelease_flag_is_ignored()
    {
        var (checker, _) = Make(Json(Release("v9.0.0-beta.1", prerelease: true)));
        Assert.Null(await checker.CheckAsync("1.0.0"));
    }

    [Fact]
    public async Task Disabled_makes_no_request()
    {
        var (checker, handler) = Make(Json(Release("v9.0.0")));
        Assert.Null(await checker.CheckAsync("1.0.0", new UpdateCheckOptions(Enabled: false)));
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task Sends_user_agent_and_github_accept_header_to_latest_release_api()
    {
        var (checker, handler) = Make(Json(Release("v1.0.0")));
        await checker.CheckAsync("1.0.0");
        var req = Assert.Single(handler.Requests);
        Assert.Equal(UpdateChecker.LatestReleaseApi, req.RequestUri);
        Assert.Contains("SdsStudio/1.0.0", req.Headers.UserAgent.ToString());
        Assert.Contains("application/vnd.github+json", req.Headers.Accept.ToString());
    }

    [Fact]
    public async Task Foreign_url_is_replaced_with_project_releases_page()
    {
        var (checker, _) = Make(Json(Release("v2.0.0", url: "https://example.com/evil.exe")));
        var info = await checker.CheckAsync("1.0.0");
        Assert.NotNull(info);
        Assert.Equal(UpdateChecker.ReleasesPage, info.Url);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Forbidden)]          // GitHub rate limit
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task Http_error_returns_null_with_reason(HttpStatusCode code)
    {
        var (checker, _) = Make(Json("{}", code));
        Assert.Null(await checker.CheckAsync("1.0.0"));
        Assert.Contains(((int)code).ToString(), checker.LastError);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{\"tag_name\":\"nightly\"}")]
    [InlineData("{}")]
    public async Task Bad_payload_returns_null(string json)
    {
        var (checker, _) = Make(Json(json));
        Assert.Null(await checker.CheckAsync("1.0.0"));
        Assert.NotNull(checker.LastError);
    }

    [Fact]
    public async Task Network_exception_returns_null()
    {
        var (checker, _) = Make((_, _) => throw new HttpRequestException("No route to host"));
        Assert.Null(await checker.CheckAsync("1.0.0"));
        Assert.Contains("No route to host", checker.LastError);
    }

    [Fact]
    public async Task Bad_current_version_returns_null_without_request()
    {
        var (checker, handler) = Make(Json(Release("v1.0.0")));
        Assert.Null(await checker.CheckAsync("dev"));
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task Slow_server_times_out_and_returns_null()
    {
        // The handler never answers; the checker's own (short) timeout must end the wait.
        var (checker, _) = Make(async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }, timeout: TimeSpan.FromMilliseconds(200));

        var task = checker.CheckAsync("1.0.0");
        // Generous outer bound (house rule for background-task tests) with a clear failure message.
        var finished = await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(10)));
        Assert.True(finished == task, "Update check did not honor its timeout within 10 s.");
        Assert.Null(await task);
        Assert.Contains("timed out", checker.LastError);
    }

    [Fact]
    public async Task Caller_cancellation_returns_null()
    {
        var (checker, _) = Make(async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        using var cts = new CancellationTokenSource();
        var task = checker.CheckAsync("1.0.0", ct: cts.Token);
        cts.Cancel();
        Assert.Null(await task);
        Assert.Contains("cancelled", checker.LastError);
    }

    [Fact]
    public void Current_version_strips_build_metadata()
    {
        var v = UpdateChecker.GetCurrentVersion(typeof(UpdateChecker).Assembly);
        Assert.DoesNotContain("+", v);
        Assert.True(SemanticVersion.TryParse(v, out _), $"'{v}' should parse");
    }

    // Regression: `sds check-update` used AssemblyName.Version.ToString(3), which drops the
    // pre-release tag ("1.2.0-beta.1" became "1.2.0").
    [Fact]
    public void Cli_current_version_keeps_the_prerelease_tag()
    {
        var name = new System.Reflection.AssemblyName("PrereleaseProbe") { Version = new Version(1, 2, 0, 0) };
        var builder = System.Reflection.Emit.AssemblyBuilder.DefineDynamicAssembly(name, System.Reflection.Emit.AssemblyBuilderAccess.Run);
        builder.SetCustomAttribute(new System.Reflection.Emit.CustomAttributeBuilder(
            typeof(System.Reflection.AssemblyInformationalVersionAttribute).GetConstructor([typeof(string)])!,
            ["1.2.0-beta.1+abc123"]));

        Assert.Equal("1.2.0-beta.1", Cli.CurrentVersion(builder));
        Assert.Equal(UpdateChecker.GetCurrentVersion(typeof(Cli).Assembly), Cli.CurrentVersion());
    }

    private sealed class FakeHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public List<HttpRequestMessage> Requests { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            Requests.Add(request);
            return respond(request, ct);
        }
    }
}

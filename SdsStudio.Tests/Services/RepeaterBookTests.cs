using System.Net;
using System.Text;
using SdsStudio.Core.Favorites;
using SdsStudio.Core.Geo;
using SdsStudio.Core.Import;
using SdsStudio.Core.Import.RepeaterBook;
using SdsStudio.Core.Validation;
using SdsStudio.Services.RepeaterBook;
using SdsStudio.Services.Settings;

namespace SdsStudio.Tests.Services;

/// <summary>Records every request and answers from a callback. Shared by the RepeaterBook tests.</summary>
internal sealed class FakeRbHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;
    public List<HttpRequestMessage> Requests { get; } = new();

    public FakeRbHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) => _respond = respond;

    public static FakeRbHandler Fixture(string file, HttpStatusCode status = HttpStatusCode.OK) =>
        new(_ => Json(File.ReadAllText(RepeaterBookTests.Fixture(file)), status));

    public static HttpResponseMessage Json(string body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Requests.Add(request);
        return Task.FromResult(_respond(request));
    }
}

/// <summary>A clock the test moves by hand.</summary>
internal sealed class ManualClock : TimeProvider
{
    public DateTimeOffset Now { get; set; } = new(2026, 10, 18, 12, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => Now;
}

/// <summary>
/// RepeaterBook import. Fixtures (Fixtures/RepeaterBook/*.json) are SYNTHETIC — invented call signs and
/// places — shaped like the export reply as the three clients cited in <see cref="RbFields"/> read it
/// ({"count": n, "results": [ {...} ]}, every key of the python package's RepeaterJSON, values as
/// strings except "Rptr ID" and "Precise"). RepeaterBook's API page shows no sample reply.
/// </summary>
public class RepeaterBookTests
{
    internal static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", "RepeaterBook", name);

    internal const string Token = "rbuapp_TESTTOKEN_0123456789abcdef";
    internal static readonly RbState Illinois = RbStates.Find("IL")!;

    private static IReadOnlyList<RbRepeater> Load(string file = "export_mchenry.json") =>
        RepeaterBookJson.Parse(File.ReadAllText(Fixture(file)), out _, out _)!.Repeaters;

    private static RbRepeater Call(string callsign) => Load().Single(r => r.Callsign == callsign);

    private static RepeaterBookClient Client(FakeRbHandler h, RbBackoff? backoff = null, string token = Token) =>
        new(new HttpClient(h), new RepeaterBookToken(token), RepeaterBookClient.UserAgentFor("1.2.3"), backoff);

    private static readonly RbQuery McHenry = new() { State = Illinois, County = "McHenry" };

    // ------------------------------------------------------------------ JSON

    [Fact]
    public void Parses_the_export_reply()
    {
        var export = RepeaterBookJson.Parse(File.ReadAllText(Fixture("export_mchenry.json")), out var error, out var api);
        Assert.Null(error);
        Assert.Null(api);
        Assert.Equal(10, export!.Count);
        Assert.Equal(10, export.Repeaters.Count);
        var r = export.Repeaters[0];
        Assert.Equal(("17", "9001"), (r.StateId, r.RepeaterId)); // "Rptr ID" arrives as a JSON number
        Assert.Equal(146_880_000, r.OutputHz);
        Assert.Equal(146_280_000, r.InputHz);
        Assert.Equal(("91.5", "91.5"), (r.UplinkTone, r.DownlinkTone));
        Assert.Equal(25.0m, r.FmBandwidthKhz);
        Assert.True(r.FmAnalog);
        Assert.False(r.Dmr);
        Assert.False(r.Precise); // integer 0
        Assert.True(r.IsOnAir);
        Assert.Equal(42.314, r.Latitude);
        Assert.Equal("https://www.repeaterbook.com/repeaters/details.php?state_id=17&ID=9001", r.DetailUrl);
    }

    [Fact]
    public void Missing_keys_are_unknown_not_a_crash()
    {
        var export = RepeaterBookJson.Parse("""{"count":2,"results":[{"Frequency":"146.520000"},{"Callsign":"N0CALL"}]}""", out var error, out _);
        Assert.Null(error);
        var r = Assert.Single(export!.Repeaters);
        Assert.Null(r.FmAnalog);
        Assert.Null(r.Latitude);
        Assert.Contains("N0CALL", Assert.Single(export.Problems)); // no frequency: listed, not thrown

        var plan = RepeaterBookMapper.Plan(r);
        Assert.True(plan.CanImport);
        Assert.Contains(plan.Notes, n => n.Kind == ImportIssueKind.Warning && n.Message.Contains("no operating mode"));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[1,2]")]
    [InlineData("""{"count":3}""")]
    public void Unreadable_replies_are_reported(string body)
    {
        Assert.Null(RepeaterBookJson.Parse(body, out var error, out _));
        Assert.False(string.IsNullOrEmpty(error));
    }

    [Fact]
    public void Empty_search_is_not_an_error()
    {
        var export = RepeaterBookJson.Parse(File.ReadAllText(Fixture("empty.json")), out var error, out _);
        Assert.Null(error);
        Assert.Empty(export!.Repeaters);
    }

    [Fact]
    public void Api_error_body_is_recognized()
    {
        Assert.Null(RepeaterBookJson.Parse(File.ReadAllText(Fixture("error_auth_invalid.json")), out _, out var api));
        Assert.Equal("auth_invalid", api!.Code);
    }

    [Fact]
    public void State_table_matches_census_fips_codes()
    {
        Assert.Equal(54, RbStates.All.Count);
        Assert.Equal("17", RbStates.Find("IL")!.Fips);
        Assert.Equal("06", RbStates.Find("california")!.Fips);
        Assert.Equal("VA", RbStates.Find("51")!.Code); // the API page's own example, state_id=51
        Assert.Equal("Alabama", RbStates.Find("1")!.Name);
        Assert.Null(RbStates.Find("ZZ"));
        Assert.Equal(RbStates.All.Count, RbStates.All.Select(s => s.Fips).Distinct().Count());
    }

    // ------------------------------------------------------------------ mapping

    [Fact]
    public void Wide_analog_with_output_tone()
    {
        var p = RepeaterBookMapper.Plan(Call("N0CALL"));
        Assert.True(p.CanImport);
        Assert.Equal("N0CALL Synthville", p.Name);
        Assert.Equal("FM", p.Modulation);
        Assert.Equal("Tone=C91.5", p.AudioOption);
        Assert.Equal("CTCSS 91.5 Hz (output tone)", p.ToneSource);
        Assert.Equal(RbBand.TwoMeters, p.Band);
        Assert.Contains(p.Notes, n => n.Message.Contains("OUTPUT tone (RepeaterBook TSQ / downlink)"));
    }

    [Fact]
    public void Narrow_analog_with_only_the_access_tone_says_which_tone_it_used()
    {
        var r = Call("N1CALL");
        var p = RepeaterBookMapper.Plan(r, new RbImportOptions { UseAccessToneWhenNoOutputTone = true });
        Assert.Equal("NFM", p.Modulation);
        Assert.Equal("Tone=C114.8", p.AudioOption);
        Assert.Equal("CTCSS 114.8 Hz (access tone)", p.ToneSource);
        Assert.Contains(p.Notes, n => n.Kind == ImportIssueKind.Warning && n.Message.Contains("ACCESS tone (RepeaterBook PL / uplink)"));

        var off = RepeaterBookMapper.Plan(r); // the default: access tone not used for receive
        Assert.Equal("NFM", off.Modulation);
        Assert.Equal("", off.AudioOption);
        Assert.Contains(off.Notes, n => n.Message.Contains("not used for receive"));
    }

    [Fact]
    public void Dcs_and_carrier_squelch()
    {
        var dcs = RepeaterBookMapper.Plan(Call("N6CALL"));
        Assert.Equal("Tone=D023", dcs.AudioOption);
        Assert.Equal(RbBand.SixMeters, dcs.Band);
        var csq = RepeaterBookMapper.Plan(Call("N9CALL"));
        Assert.Equal("", csq.AudioOption);
        Assert.Equal("AUTO", csq.Modulation); // no FM Bandwidth given
        Assert.Equal(RbBand.TenMeters, csq.Band);
    }

    [Fact]
    public void Digital_modes_get_color_code_nac_or_ran()
    {
        var dmr = RepeaterBookMapper.Plan(Call("N2CALL"));
        Assert.Equal(("AUTO", "ColorCode=3"), (dmr.Modulation, dmr.AudioOption));
        var p25 = RepeaterBookMapper.Plan(Call("N7CALL"));
        Assert.Equal(("AUTO", "NAC=293"), (p25.Modulation, p25.AudioOption));
        var nxdn = RepeaterBookMapper.Plan(Call("N8CALL"));
        Assert.Equal(("AUTO", ""), (nxdn.Modulation, nxdn.AudioOption)); // no RAN in the JSON reply
        Assert.Contains(nxdn.Notes, n => n.Message.Contains("no NXDN RAN"));
        Assert.Equal("RAN=5", RepeaterBookMapper.Plan(Call("N8CALL") with { NxdnRan = "5" }).AudioOption);
    }

    [Fact]
    public void Dstar_only_is_skipped_and_fusion_mixed_mode_is_imported_with_a_note()
    {
        var dstar = RepeaterBookMapper.Plan(Call("N3CALL"));
        Assert.False(dstar.CanImport);
        Assert.Contains("D-STAR only", dstar.SkipReason);

        var fusionOnly = RepeaterBookMapper.Plan(Call("N3CALL") with { DStar = false, Fusion = true });
        Assert.False(fusionOnly.CanImport);
        Assert.Contains("System Fusion only", fusionOnly.SkipReason);

        var mixed = RepeaterBookMapper.Plan(Call("N4CALL"));
        Assert.True(mixed.CanImport);
        Assert.Equal("Tone=C103.5", mixed.AudioOption);
        Assert.Contains(mixed.Notes, n => n.Message.Contains("System Fusion, which the SDS100/SDS200 can't decode"));
    }

    [Fact]
    public void Mixed_analog_and_digital_hears_everything()
    {
        var p = RepeaterBookMapper.Plan(Call("N0CALL") with { Dmr = true, DmrColorCode = "1" });
        Assert.Equal(("AUTO", ""), (p.Modulation, p.AudioOption));
    }

    [Fact]
    public void Names_fit_the_scanner_limit()
    {
        var p = RepeaterBookMapper.Plan(Call("N0CALL") with { NearestCity = new string('x', 200) });
        Assert.Equal(Validator.MaxNameLength, p.Name.Length);
        Assert.Equal("146.8800", RepeaterBookMapper.Plan(Call("N0CALL") with { Callsign = "", NearestCity = "" }).Name);
    }

    [Fact]
    public void Filter_keeps_on_air_and_chosen_bands_and_modes()
    {
        var plans = Load().Select(r => RepeaterBookMapper.Plan(r)).ToList();
        var all = RepeaterBookMapper.Filter(plans, new RbFilter());
        Assert.DoesNotContain(all, p => p.Repeater.Callsign == "N5CALL"); // Off-air
        Assert.Equal(9, all.Count);
        Assert.Contains(all, p => !p.CanImport); // the D-STAR one is still listed, as a skip

        Assert.Contains(RepeaterBookMapper.Filter(plans, new RbFilter { OnAirOnly = false }), p => p.Repeater.Callsign == "N5CALL");

        var uhfDmr = RepeaterBookMapper.Filter(plans, new RbFilter
        {
            Bands = new HashSet<RbBand> { RbBand.SeventyCm },
            Modes = new HashSet<RbMode> { RbMode.Dmr },
        });
        Assert.Equal(new[] { "N2CALL" }, uhfDmr.Select(p => p.Repeater.Callsign));
    }

    [Fact]
    public void Distance_filter_drops_far_and_unlocated_repeaters_nearest_first()
    {
        var plans = Load().Select(r => RepeaterBookMapper.Plan(r));
        var near = RepeaterBookMapper.Filter(plans, new RbFilter { Near = new GeoPoint(42.314, -88.448), RadiusMiles = 3 });
        Assert.Equal("N0CALL", near[0].Repeater.Callsign);
        Assert.DoesNotContain(near, p => p.Repeater.NearestCity == "Mocktown"); // ~10 miles away
        Assert.DoesNotContain(near, p => p.Repeater.Callsign == "N9CALL");      // no coordinates
    }

    [Theory]
    [InlineData("2m", RbBand.TwoMeters)]
    [InlineData("70cm", RbBand.SeventyCm)]
    [InlineData("1.25 m", RbBand.OneTwentyFiveCm)]
    [InlineData("6m", RbBand.SixMeters)]
    [InlineData("10m", RbBand.TenMeters)]
    public void Band_names_parse(string text, RbBand band) => Assert.Equal(band, RepeaterBookMapper.ParseBand(text));

    [Fact]
    public void Import_builds_ham_channels_by_county_with_location_and_attribution()
    {
        var list = FavoritesList.CreateNew();
        var plans = RepeaterBookMapper.Filter(Load().Select(r => RepeaterBookMapper.Plan(r)), new RbFilter());
        var report = RepeaterBookMapper.Import(list, plans.Select(p => p.Repeater));

        Assert.Equal(RepeaterBookAttribution.Line, report.Issues[0].Message);
        Assert.Equal("Data courtesy of RepeaterBook.com. https://www.repeaterbook.com/", RepeaterBookAttribution.Line);
        Assert.Equal(8, report.Added);
        Assert.Contains(report.Skipped, s => s.Message.Contains("N3CALL") && s.Message.Contains("D-STAR only"));

        var sys = Assert.Single(list.ConventionalSystems);
        Assert.Equal("Ham Repeaters", sys.Name);
        var dept = Assert.Single(sys.Groups);
        Assert.Equal("McHenry County", dept.Name);
        Assert.All(dept.Channels, c => Assert.Equal("13", c.FuncTagId));
        Assert.Equal("Ham", dept.Channels.First().ServiceType);
        var ch = dept.Channels.Single(c => c.Name == "N0CALL Synthville");
        Assert.Equal((146_880_000L, "FM", "Tone=C91.5"), (ch.FrequencyHz, ch.Modulation, ch.AudioOption));

        // Location: the middle of the 7 located repeaters, range = spread + 25 miles.
        Assert.True(GeoPoint.TryParse(dept.Latitude, dept.Longitude, out var center));
        Assert.InRange(center.Latitude, 42.24, 42.41);
        Assert.InRange(double.Parse(dept.Range, System.Globalization.CultureInfo.InvariantCulture), 25.0, 40.0);
        Assert.Equal("Circle", dept.LocationType);
        Assert.DoesNotContain(Validator.Validate(list), i => i.Severity == Severity.Error);

        // The list writes and re-reads.
        var reread = FavoritesList.Parse(list.ToString());
        Assert.Equal(8, reread.AllChannels().Count());
    }

    [Fact]
    public void Import_by_band_and_without_locations()
    {
        var list = FavoritesList.CreateNew();
        RepeaterBookMapper.Import(list, Load().Where(r => r.IsOnAir),
            new RbImportOptions { Grouping = RbGrouping.ByBand, ApplyLocations = false, SystemName = "Hams" });
        var sys = list.ConventionalSystems.Single(s => s.Name == "Hams");
        Assert.Equal(new[] { "10 m", "2 m", "6 m", "70 cm" }, sys.Groups.Select(g => g.Name).OrderBy(n => n, StringComparer.Ordinal));
        Assert.All(sys.Groups, g => Assert.Equal("0.000000", g.Latitude));
    }

    [Fact]
    public void Import_that_adds_nothing_leaves_the_list_unchanged()
    {
        var list = FavoritesList.CreateNew();
        var before = list.ToString();
        var report = RepeaterBookMapper.Import(list, new[] { Call("N3CALL") });
        Assert.Equal(0, report.Added);
        Assert.Single(report.Skipped);
        Assert.Equal(before, list.ToString());
    }

    // ------------------------------------------------------------------ HTTP client

    [Fact]
    public async Task Sends_token_in_header_and_the_required_user_agent_never_in_the_url()
    {
        var h = FakeRbHandler.Fixture("export_mchenry.json");
        var r = await Client(h).SearchAsync(McHenry);

        Assert.True(r.Success, r.Message);
        var req = Assert.Single(h.Requests);
        Assert.Equal("https://www.repeaterbook.com/api/export.php?state_id=17&county=McHenry", req.RequestUri!.ToString());
        Assert.DoesNotContain("TESTTOKEN", req.RequestUri.ToString());
        Assert.Equal(Token, req.Headers.GetValues("X-RB-App-Token").Single());
        Assert.Equal("SDSStudio/1.2.3 (+https://github.com/KE4CON/SdsStudio; ke4con@users.noreply.github.com)",
            string.Join(" ", req.Headers.GetValues("User-Agent")));
        Assert.False(req.Headers.Contains("Authorization"));
    }

    [Fact]
    public async Task County_suffix_is_dropped_and_city_search_is_encoded()
    {
        var h = FakeRbHandler.Fixture("empty.json");
        await Client(h).SearchAsync(new RbQuery { State = Illinois, County = "McHenry County" });
        await Client(h).SearchAsync(new RbQuery { State = Illinois, City = "St. Charles" });
        Assert.EndsWith("state_id=17&county=McHenry", h.Requests[0].RequestUri!.ToString());
        Assert.EndsWith("state_id=17&city=St.%20Charles", h.Requests[1].RequestUri!.AbsoluteUri);
    }

    [Fact]
    public async Task Back_off_after_429_honors_retry_after_and_sends_nothing_until_it_ends()
    {
        var clock = new ManualClock();
        var backoff = new RbBackoff(clock);
        var first = true;
        var h = new FakeRbHandler(_ =>
        {
            if (!first) return FakeRbHandler.Json(File.ReadAllText(Fixture("empty.json")));
            first = false;
            var resp = FakeRbHandler.Json("""{"status":"error","error_code":"rate_limited","message":"Too many requests"}""", HttpStatusCode.TooManyRequests);
            resp.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(120));
            return resp;
        });
        var client = Client(h, backoff);

        var r1 = await client.SearchAsync(McHenry);
        Assert.Equal(RbErrorKind.RateLimited, r1.Error);
        Assert.Equal(TimeSpan.FromSeconds(120), r1.RetryAfter);
        Assert.Contains("will not ask again for 2 minutes", r1.Message);

        clock.Now += TimeSpan.FromSeconds(60);
        var r2 = await client.SearchAsync(McHenry);
        Assert.Equal(RbErrorKind.RateLimited, r2.Error);
        Assert.Single(h.Requests); // backed off: nothing was sent

        clock.Now += TimeSpan.FromSeconds(61);
        Assert.True((await client.SearchAsync(McHenry)).Success);
        Assert.Equal(2, h.Requests.Count);
    }

    [Fact]
    public async Task Back_off_without_retry_after_starts_at_a_minute_and_doubles()
    {
        var clock = new ManualClock();
        var backoff = new RbBackoff(clock);
        var h = new FakeRbHandler(_ => FakeRbHandler.Json("", HttpStatusCode.TooManyRequests));
        var client = Client(h, backoff);

        Assert.Equal(RbBackoff.InitialBackoff, (await client.SearchAsync(McHenry)).RetryAfter);
        clock.Now += RbBackoff.InitialBackoff;
        Assert.Equal(RbBackoff.InitialBackoff * 2, (await client.SearchAsync(McHenry)).RetryAfter);
        clock.Now += RbBackoff.MaxBackoff * 4;
        for (var i = 0; i < 6; i++) { backoff.OnRateLimited(null); }
        Assert.True(backoff.Remaining <= RbBackoff.MaxBackoff);
        Assert.Equal(2, h.Requests.Count);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "auth_invalid", RbErrorKind.Authentication)]
    [InlineData(HttpStatusCode.Unauthorized, "auth_revoked", RbErrorKind.Authentication)]
    [InlineData(HttpStatusCode.Forbidden, "auth_scope_denied", RbErrorKind.Forbidden)]
    [InlineData(HttpStatusCode.Forbidden, "ua_mismatch", RbErrorKind.Forbidden)]
    [InlineData(HttpStatusCode.OK, "auth_missing", RbErrorKind.Authentication)]
    public async Task Api_errors_map_to_kinds(HttpStatusCode status, string code, RbErrorKind kind)
    {
        var h = new FakeRbHandler(_ => FakeRbHandler.Json($$"""{"status":"error","error_code":"{{code}}","message":"Denied."}""", status));
        var r = await Client(h).SearchAsync(McHenry);
        Assert.Equal(kind, r.Error);
        Assert.Equal(code, r.ApiCode);
    }

    [Fact]
    public async Task Refuses_empty_and_shared_tokens_without_sending()
    {
        var h = FakeRbHandler.Fixture("empty.json");
        Assert.Equal(RbErrorKind.InvalidInput, (await Client(h, token: "  ").SearchAsync(McHenry)).Error);
        var shared = await Client(h, token: "app_SHAREDSERVER").SearchAsync(McHenry);
        Assert.Equal(RbErrorKind.InvalidInput, shared.Error);
        Assert.Contains("shared server token", shared.Message);
        Assert.Equal(RbErrorKind.InvalidInput, (await Client(h).SearchAsync(new RbQuery())).Error);
        Assert.Empty(h.Requests);
    }

    [Fact]
    public async Task Token_never_appears_in_messages_or_to_string()
    {
        // The server echoes the token back, and the network layer fails with it in the text.
        var echo = new FakeRbHandler(_ => FakeRbHandler.Json($$"""{"status":"error","error_code":"auth_invalid","message":"bad token {{Token}}"}""", HttpStatusCode.Unauthorized));
        var r1 = await Client(echo).SearchAsync(McHenry);
        var boom = new FakeRbHandler(_ => throw new HttpRequestException($"proxy rejected header X-RB-App-Token: {Token}"));
        var r2 = await Client(boom).SearchAsync(McHenry);
        var garbage = new FakeRbHandler(_ => FakeRbHandler.Json("{not json " + Token));
        var r3 = await Client(garbage).SearchAsync(McHenry);

        foreach (var text in new[]
                 {
                     r1.Message, r1.ToString(), r2.Message, r2.ToString(), r3.Message, r3.ToString(),
                     new RepeaterBookToken(Token).ToString(), Client(echo).ToString(),
                     new AppSecrets { RepeaterBookToken = Token }.ToString(),
                 })
            Assert.DoesNotContain("TESTTOKEN", text);
        Assert.Contains("[token hidden]", r1.Message);
        Assert.Equal(RbErrorKind.Network, r2.Error);
    }

    [Fact]
    public async Task Cancelled_search_reports_cancelled()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var r = await Client(FakeRbHandler.Fixture("empty.json")).SearchAsync(McHenry, cts.Token);
        Assert.Equal(RbErrorKind.Cancelled, r.Error);
    }

    [Fact]
    public void Token_is_saved_only_in_secrets_json()
    {
        var dir = Path.Combine(Path.GetTempPath(), "SdsStudioTests", Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SettingsStore(dir);
            store.UpdateSecrets(s => s with { RepeaterBookToken = Token });
            store.Update(s => s with { RepeaterBook = new RepeaterBookSettings { State = "IL", County = "McHenry" } });
            Assert.Equal(Token, new SettingsStore(dir).LoadSecrets().RepeaterBookToken);
            Assert.DoesNotContain("TESTTOKEN", File.ReadAllText(store.SettingsPath));
            Assert.Equal("McHenry", new SettingsStore(dir).Load().RepeaterBook.County);
        }
        finally { try { Directory.Delete(dir, recursive: true); } catch (IOException) { } }
    }
}

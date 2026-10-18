using System.Net;
using System.Text;
using SdsStudio.Core.Favorites;
using SdsStudio.Core.Validation;
using SdsStudio.Services.RadioReference;

namespace SdsStudio.Tests.Services;

/// <summary>Answers SOAP calls from fixture files, keyed by operation name; records every request.</summary>
internal sealed class FakeRrHandler : HttpMessageHandler
{
    private readonly Func<string, HttpResponseMessage> _respond;
    public List<(string Action, string Body, Uri? Uri, string ContentType)> Requests { get; } = new();

    public FakeRrHandler(Func<string, HttpResponseMessage> respond) => _respond = respond;

    public static FakeRrHandler FromFixtures(Dictionary<string, string> fileByOperation) => new(op =>
        fileByOperation.TryGetValue(op, out var file)
            ? Xml(File.ReadAllBytes(RadioReferenceTests.Fixture(file)))
            : new HttpResponseMessage(HttpStatusCode.InternalServerError) { Content = new ByteArrayContent(Array.Empty<byte>()) });

    public static HttpResponseMessage Xml(byte[] body, HttpStatusCode status = HttpStatusCode.OK)
    {
        var content = new ByteArrayContent(body);
        content.Headers.TryAddWithoutValidation("Content-Type", "text/xml; charset=utf-8");
        return new HttpResponseMessage(status) { Content = content };
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
        var action = request.Headers.TryGetValues("SOAPAction", out var v) ? v.Single() : "";
        Requests.Add((action, body, request.RequestUri, request.Content?.Headers.ContentType?.MediaType ?? ""));
        var op = action.Trim('"').Split('#').Last();
        return _respond(op);
    }
}

public class RadioReferenceTests
{
    internal static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", "RadioReference", name);

    private const string Password = "s3cret-Pa55";
    private const string AppKey = "app-key-1234";
    private static RadioReferenceCredentials Creds() => new("ke4con", Password, AppKey);

    private static readonly Dictionary<string, string> P25 = new()
    {
        ["getTrsDetails"] = "trs_details_p25.xml",
        ["getTrsSites"] = "trs_sites_p25.xml",
        ["getTrsTalkgroupCats"] = "trs_talkgroup_cats_p25.xml",
        ["getTrsTalkgroups"] = "trs_talkgroups_p25.xml",
    };

    private static (RadioReferenceClient Client, FakeRrHandler Handler) Client(FakeRrHandler handler, RadioReferenceCredentials? creds = null) =>
        (new RadioReferenceClient(new HttpClient(handler), creds ?? Creds()), handler);

    [Fact]
    public async Task Sends_rpc_encoded_request_and_reads_zip_info()
    {
        var (client, h) = Client(FakeRrHandler.FromFixtures(new() { ["getZipcodeInfo"] = "zipcode_info.xml" }));
        var r = await client.GetZipcodeInfoAsync(52401);

        Assert.True(r.Success, r.Message);
        Assert.Equal(841, r.Value!.CountyId);
        Assert.Equal(19, r.Value.StateId);
        Assert.Equal("Cedar Rapids", r.Value.City);
        Assert.Equal(41.974698m, r.Value.Latitude);

        var req = h.Requests.Single();
        Assert.Equal("\"http://api.radioreference.com/soap2#getZipcodeInfo\"", req.Action);
        Assert.Equal(new Uri("https://api.radioreference.com/soap2/index.php"), req.Uri);
        Assert.Equal("text/xml", req.ContentType);
        Assert.Contains("<ns1:getZipcodeInfo>", req.Body);
        Assert.Contains("<zipcode xsi:type=\"xsd:int\">52401</zipcode>", req.Body);
        Assert.Contains("<authInfo xsi:type=\"ns1:authInfo\">", req.Body);
        Assert.Contains("<version xsi:type=\"xsd:string\">18</version>", req.Body);
        Assert.Contains("<style xsi:type=\"xsd:string\">rpc</style>", req.Body);
        Assert.Contains("<appKey xsi:type=\"xsd:string\">app-key-1234</appKey>", req.Body);
    }

    [Fact]
    public async Task Talkgroup_request_sends_every_part_with_zero_filters()
    {
        var (client, h) = Client(FakeRrHandler.FromFixtures(P25));
        var r = await client.GetTalkgroupsAsync(6673);
        Assert.True(r.Success, r.Message);
        var body = h.Requests.Single().Body;
        foreach (var part in new[] { "<sid xsi:type=\"xsd:int\">6673</sid>", "<tgCid xsi:type=\"xsd:int\">0</tgCid>",
                     "<tgTag xsi:type=\"xsd:int\">0</tgTag>", "<tgDec xsi:type=\"xsd:int\">0</tgDec>" })
            Assert.Contains(part, body);
    }

    [Fact]
    public async Task Missing_credentials_fail_without_sending()
    {
        var (client, h) = Client(FakeRrHandler.FromFixtures(new()), new RadioReferenceCredentials("ke4con", "", AppKey));
        var r = await client.GetUserDataAsync();
        Assert.False(r.Success);
        Assert.Equal(RrErrorKind.InvalidInput, r.Error);
        Assert.Empty(h.Requests);
    }

    [Fact]
    public async Task Auth_fault_is_reported_without_leaking_the_password()
    {
        var fault = File.ReadAllBytes(Fixture("fault_auth.xml")); // ISO-8859-1, HTTP 500, as captured live
        var (client, _) = Client(new FakeRrHandler(_ => FakeRrHandler.Xml(fault, HttpStatusCode.InternalServerError)));
        var r = await client.GetUserDataAsync();
        Assert.False(r.Success);
        Assert.Equal(RrErrorKind.Authentication, r.Error);
        Assert.Contains("Invalid Username or Password", r.Message);
        Assert.DoesNotContain(Password, r.Message);
        Assert.DoesNotContain(AppKey, r.Message);
    }

    [Fact]
    public async Task Empty_http_500_is_an_http_error()
    {
        var (client, _) = Client(new FakeRrHandler(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError)
            { Content = new ByteArrayContent(Array.Empty<byte>()) }));
        var r = await client.GetSitesAsync(1);
        Assert.Equal(RrErrorKind.Http, r.Error);
        Assert.Contains("500", r.Message);
    }

    [Fact]
    public async Task Network_errors_and_garbage_never_throw()
    {
        var (c1, _) = Client(new FakeRrHandler(_ => throw new HttpRequestException("connection refused")));
        var r1 = await c1.GetCountyInfoAsync(841);
        Assert.Equal(RrErrorKind.Network, r1.Error);
        Assert.DoesNotContain(Password, r1.Message);

        var (c2, _) = Client(new FakeRrHandler(_ => FakeRrHandler.Xml(Encoding.UTF8.GetBytes("<html>maintenance</html"))));
        Assert.Equal(RrErrorKind.Parse, (await c2.GetCountyInfoAsync(841)).Error);

        var (c3, _) = Client(new FakeRrHandler(_ => FakeRrHandler.Xml(Encoding.UTF8.GetBytes(
            "<?xml version=\"1.0\"?><SOAP-ENV:Envelope xmlns:SOAP-ENV=\"http://schemas.xmlsoap.org/soap/envelope/\"><SOAP-ENV:Body/></SOAP-ENV:Envelope>"))));
        Assert.Equal(RrErrorKind.Parse, (await c3.GetCountyInfoAsync(841)).Error);
    }

    [Fact]
    public async Task Cancellation_is_a_result_not_an_exception()
    {
        var (client, _) = Client(FakeRrHandler.FromFixtures(P25));
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var r = await client.GetTrunkedSystemAsync(6673, cts.Token);
        Assert.Equal(RrErrorKind.Cancelled, r.Error);
    }

    [Fact]
    public async Task Reads_county_info()
    {
        var (client, _) = Client(FakeRrHandler.FromFixtures(new() { ["getCountyInfo"] = "county_info.xml" }));
        var r = await client.GetCountyInfoAsync(841);
        Assert.True(r.Success, r.Message);
        var c = r.Value!;
        Assert.Equal("Linn", c.Name);
        Assert.Equal(2, c.Categories.Count);
        Assert.Equal("Linn County", c.Categories[0].Name);
        Assert.Equal(24967, c.Categories[0].Subcategories.Single().Id);
        Assert.Contains(c.TrunkedSystems, s => s.SystemId == 6673 && s.Type == RrSystemTypes.Project25 && s.Flavor == 33);
        Assert.Contains(c.TrunkedSystems, s => s.Type == RrSystemTypes.Ltr);
        Assert.Single(c.Agencies);
    }

    // The UI applies downloads on the UI thread; fetching must not touch any list.
    [Fact]
    public async Task Fetch_then_apply_matches_import_and_fetch_changes_nothing()
    {
        var (client, _) = Client(FakeRrHandler.FromFixtures(P25));
        var prepared = await new RadioReferenceImporter(client).FetchTrunkedSystemAsync(6673);
        Assert.True(prepared.Success, prepared.Message);

        var list = FavoritesList.CreateNew();
        var before = list.ToString();
        var report = prepared.Value!.ApplyTo(list);
        Assert.NotEqual(before, list.ToString());

        var (client2, _) = Client(FakeRrHandler.FromFixtures(P25));
        var viaImport = FavoritesList.CreateNew();
        var r = await new RadioReferenceImporter(client2).ImportTrunkedSystemAsync(viaImport, 6673);
        Assert.Equal(viaImport.ToString(), list.ToString());
        Assert.Equal(r.Value!.Added, report.Added);
    }

    [Fact]
    public async Task Imports_a_p25_phase2_system()
    {
        var (client, _) = Client(FakeRrHandler.FromFixtures(P25));
        var list = FavoritesList.CreateNew();
        var r = await new RadioReferenceImporter(client).ImportTrunkedSystemAsync(list, 6673);
        Assert.True(r.Success, r.Message);

        var sys = list.TrunkSystems.Single();
        Assert.Equal("SARA Network", sys.Name);
        Assert.Equal("P25Standard", sys.SystemType); // spec: "P25Standard — it is P25 Phase I & II"
        var site = sys.Sites.First();
        Assert.Equal("Johnson Co Simulcast", site.Name);
        Assert.Equal("41.655030", site.Latitude);
        Assert.Equal("-91.602440", site.Longitude);
        Assert.Equal("20.0", site.Range);
        Assert.Equal(new long[] { 851_050_000, 851_787_500, 852_825_000 }, site.Frequencies.Select(f => f.FrequencyHz));
        Assert.All(site.Frequencies, f => Assert.Equal("0", f.Lcn));

        var tgs = list.AllTalkgroups().ToList();
        var fire = tgs.Single(t => t.Talkgroup.Tgid == "52401").Talkgroup;
        Assert.Equal("52 FIRE DISPATCH", fire.Name);
        Assert.Equal("3", fire.FuncTagId);               // RR tag 3 → Fire Dispatch
        Assert.Equal("Johnson County", tgs.Single(t => t.Talkgroup.Tgid == "52401").Group.Name);
        Assert.Equal(3, r.Value!.Added);                 // the two fully-encrypted talkgroups are left out
        Assert.Contains(r.Value.Skipped, s => s.Message.Contains("2 fully encrypted"));
        Assert.Contains(r.Value.Issues, s => s.Message.Contains("partly encrypted"));
        Assert.DoesNotContain(Validator.Validate(list), i => i.Severity == Severity.Error);
    }

    [Fact]
    public async Task Encrypted_talkgroups_can_be_included_as_avoided()
    {
        var (client, _) = Client(FakeRrHandler.FromFixtures(P25));
        var list = FavoritesList.CreateNew();
        var r = await new RadioReferenceImporter(client).ImportTrunkedSystemAsync(list, 6673, new RrImportOptions { IncludeEncrypted = true });
        Assert.Equal(5, r.Value!.Added);
        Assert.True(list.AllTalkgroups().Single(t => t.Talkgroup.Name == "RESERVOIR RANGRS").Talkgroup.Avoid);
        Assert.Contains(list.AllTalkgroups(), t => t.Talkgroup.Name == "CR MERCY ER O"); // UTF-8 Ø cleaned for the display
    }

    [Fact]
    public async Task Imports_an_edacs_system_with_afs_ids_and_lcns()
    {
        var (client, _) = Client(FakeRrHandler.FromFixtures(new()
        {
            ["getTrsDetails"] = "trs_details_edacs.xml",
            ["getTrsSites"] = "trs_sites_edacs.xml",
            ["getTrsTalkgroupCats"] = "trs_talkgroup_cats_p25.xml", // categories don't match → fallback group names
            ["getTrsTalkgroups"] = "trs_talkgroups_edacs.xml",
        }));
        var list = FavoritesList.CreateNew();
        var r = await new RadioReferenceImporter(client).ImportTrunkedSystemAsync(list, 220);
        Assert.True(r.Success, r.Message);
        var sys = list.TrunkSystems.Single();
        Assert.Equal("Edacs", sys.SystemType);
        Assert.Equal(new[] { "1", "2", "3", "4" }, sys.Sites.Single().Frequencies.Select(f => f.Lcn));
        var ids = list.AllTalkgroups().Select(t => t.Talkgroup.Tgid).ToList();
        Assert.Equal(new[] { "08-061", "10-001" }, ids); // 1073, 1281; tg 341 is fully encrypted → left out
        Assert.DoesNotContain(Validator.Validate(list), i => i.Severity == Severity.Error);
    }

    [Fact]
    public async Task Imports_conventional_subcategories()
    {
        var (client, _) = Client(FakeRrHandler.FromFixtures(new()
        {
            ["getMode"] = "modes.xml",
            ["getSubcatFreqs"] = "subcat_freqs.xml",
        }));
        var list = FavoritesList.CreateNew();
        var sub = new RrSubcategory(500, "Sheriff", 42.0m, -88.4m, 15m);
        var r = await new RadioReferenceImporter(client).ImportSubcategoriesAsync(list, "McHenry County", new[] { sub });
        Assert.True(r.Success, r.Message);

        var dept = list.ConventionalSystems.Single().Groups.Single();
        Assert.Equal("Sheriff", dept.Name);
        Assert.Equal("42.000000", dept.Latitude);
        Assert.Equal("15.0", dept.Range);
        var ch = dept.Channels.ToDictionary(c => c.Name);
        Assert.Equal(("NFM", "Tone=C156.7", "2"), (ch["SO Disp"].Modulation, ch["SO Disp"].AudioOption, ch["SO Disp"].FuncTagId));
        Assert.Equal("Tone=D023", ch["FD Tac"].AudioOption);
        Assert.Equal(769_243_750, ch["7CALL50"].FrequencyHz);
        Assert.Equal(("AUTO", "NAC=293"), (ch["7CALL50"].Modulation, ch["7CALL50"].AudioOption));
        Assert.Equal("ColorCode=1", ch["PW DMR"].AudioOption);
        Assert.Equal(("FM", "", "13"), (ch["W9ABC Rptr"].Modulation, ch["W9ABC Rptr"].AudioOption, ch["W9ABC Rptr"].FuncTagId));
        Assert.False(ch.ContainsKey("Narco"));   // fully encrypted
        Assert.False(ch.ContainsKey("EM Net"));  // 7.2 MHz, out of coverage
        Assert.Equal(5, r.Value!.Added);
        Assert.Equal(2, r.Value.Skipped.Count());
        Assert.DoesNotContain(Validator.Validate(list), i => i.Severity == Severity.Error);
    }

    [Fact]
    public async Task Failed_download_leaves_the_list_untouched()
    {
        var (client, _) = Client(FakeRrHandler.FromFixtures(new() { ["getTrsDetails"] = "trs_details_p25.xml" })); // sites → empty 500
        var list = FavoritesList.CreateNew();
        var before = list.ToString();
        var r = await new RadioReferenceImporter(client).ImportTrunkedSystemAsync(list, 6673);
        Assert.False(r.Success);
        Assert.Equal(before, list.ToString());
    }

    [Theory]
    [InlineData(8, 20, RrSystemKind.Trunked, "P25Standard")]
    [InlineData(8, 33, RrSystemKind.Trunked, "P25Standard")]
    [InlineData(8, 30, RrSystemKind.Trunked, "P25X2_TDMA")]
    [InlineData(8, 48, RrSystemKind.ConventionalNetworked, "")]
    [InlineData(1, 24, RrSystemKind.Trunked, "Motorola")]
    [InlineData(1, 1, RrSystemKind.Unsupported, "")]
    [InlineData(2, 8, RrSystemKind.Trunked, "Edacs")]
    [InlineData(2, 22, RrSystemKind.Unsupported, "")]
    [InlineData(3, 12, RrSystemKind.Trunked, "Ltr")]
    [InlineData(11, 29, RrSystemKind.Trunked, "Nxdn")]
    [InlineData(12, 38, RrSystemKind.Trunked, "MotoTrbo")]
    [InlineData(12, 43, RrSystemKind.ConventionalNetworked, "")]
    [InlineData(5, 17, RrSystemKind.Unsupported, "")]
    public void Maps_rr_system_types(int type, int flavor, RrSystemKind kind, string uniden)
    {
        var m = RrSystemTypes.Map(type, flavor);
        Assert.Equal(kind, m.Kind);
        Assert.Equal(uniden, m.UnidenSystemType);
    }

    [Theory]
    [InlineData("Edacs", 8, 341, "02-105")]     // 2*128 + 10*8 + 5
    [InlineData("Edacs", 8, 1073, "08-061")]    // 8*128 + 6*8 + 1
    [InlineData("Edacs", 39, 3000, "3000")]     // Extended Addressing: decimal
    [InlineData("P25Standard", 33, 52401, "52401")]
    [InlineData("Ltr", 12, 101001, "1-01-001")]
    public void Converts_talkgroup_ids(string unidenType, int flavor, long dec, string expected)
    {
        Assert.Equal(expected, RadioReferenceMapper.Tgid(unidenType, flavor, dec));
    }

    [Fact]
    public void Conventional_networked_dmr_becomes_conventional_channels_with_color_codes()
    {
        var details = new RrTrsDetails("Ham DMR Net", RrSystemTypes.Dmr, RrSystemTypes.DmrConvNetworked, 29, "", null, null, null, Array.Empty<RrSysId>());
        var sites = new[]
        {
            new RrSite(1, 310011, "Waukee", null, "", "", null, "", null, null, null, false, false,
                new[] { new RrSiteFrequency(1, 442_500_000, "", "1", "") }),
            new RrSite(2, 311471, "Ames", null, "", "", null, "", null, null, null, false, false,
                new[] { new RrSiteFrequency(1, 443_275_000, "", "2", "") }),
        };
        var list = FavoritesList.CreateNew();
        var report = RadioReferenceMapper.AddTrunkedSystem(list, details, sites, Array.Empty<RrTalkgroupCategory>(), Array.Empty<RrTalkgroup>());
        Assert.Empty(list.TrunkSystems);
        Assert.Equal(new[] { "ColorCode=1", "ColorCode=2" }, list.AllChannels().Select(c => c.Channel.AudioOption));
        Assert.Equal(2, report.Added);
    }

    [Fact]
    public void Unsupported_system_adds_nothing()
    {
        var details = new RrTrsDetails("Some TETRA", RrSystemTypes.Tetra, 17, 13, "", null, null, null, Array.Empty<RrSysId>());
        var list = FavoritesList.CreateNew();
        var report = RadioReferenceMapper.AddTrunkedSystem(list, details, Array.Empty<RrSite>(), Array.Empty<RrTalkgroupCategory>(), Array.Empty<RrTalkgroup>());
        Assert.Empty(list.Systems);
        Assert.Single(report.Skipped);
    }

    [Theory]
    [InlineData("156.7 PL", "", "Tone=C156.7")]
    [InlineData("023 DPL", "", "Tone=D023")]
    [InlineData("293 NAC", "", "NAC=293")]
    [InlineData("CSQ", "", "")]
    [InlineData("", "3", "ColorCode=3")]
    public void Converts_rr_tones(string tone, string cc, string expected) =>
        Assert.Equal(expected, RadioReferenceMapper.ToneToAudioOption(tone, cc, out _));

    [Fact]
    public void Credentials_never_print_secrets()
    {
        var text = Creds().ToString();
        Assert.DoesNotContain(Password, text);
        Assert.DoesNotContain(AppKey, text);
    }
}

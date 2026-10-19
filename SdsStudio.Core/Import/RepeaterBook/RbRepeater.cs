using System.Globalization;
using System.Text.Json;

namespace SdsStudio.Core.Import.RepeaterBook;

/// <summary>
/// JSON key names in RepeaterBook's export (api/export.php) reply.
///
/// IMPORTANT — WHERE THESE COME FROM. RepeaterBook's API page (repeaterbook.com/wiki/doku.php?id=api,
/// read 2026-10-18) lists only the DATA CATEGORIES ("State ID (FIPS)", "Frequency", "Input Frequency",
/// "PL/CTCSS Uplink", "PL/CTCSS TSQ Downlink", "Location/Nearest City", "DMR Color Code", "P-25 NAC",
/// "Operational Status", ...). It shows NO sample reply and NO key names. The names below are taken
/// from three independent open-source clients that parse the live reply, and are used only where
/// they agree with each other and with a category on the API page:
///   [Q] QDMR src/repeaterbooksource.cc (hmatuschek/qdmr, master) — an app RepeaterBook's API page
///       itself names as an approved distributed client: "results", Callsign, Frequency, Input Freq,
///       Lat, Long, Nearest City, FM Analog, PL, TSQ, DMR, DMR Color Code.
///   [C] CHIRP chirp/sources/repeaterbook.py (kk7ds/chirp, master): "count", "results", the above plus
///       Rptr ID, State, County, Landmark, Use, Notes, Region, D-Star, System Fusion, Operational
///       Status (compared with 'On-air').
///   [P] Python "repeaterbook" package src/repeaterbook/models.py RepeaterJSON (MicaelJarniac/
///       repeaterbook, main): every key here, including State ID, Country, Precise, FM Bandwidth
///       (" kHz" suffix), NXDN, APCO P-25, P-25 NAC, M17, Tetra, Last Update; the error shape
///       {"status":"error","message":...} / "error_code".
/// Keys found ONLY in [P] (no second client confirms them): State ID, Country, Precise, FM Bandwidth,
/// NXDN, APCO P-25, P-25 NAC, M17, Tetra, Last Update. None of the three shows an NXDN RAN key in the
/// JSON reply (RepeaterBook's CSV export has an "NXDN RAN" column), so <see cref="NxdnRan"/> is read
/// only if a reply happens to carry it. Every key is optional to this parser: a missing key means
/// "unknown", never a crash. Listed in CLAUDE.md "Unverified on hardware" (Importers).
/// </summary>
public static class RbFields
{
    public const string Count = "count", Results = "results";
    public const string StateId = "State ID", RepeaterId = "Rptr ID";
    public const string Frequency = "Frequency", InputFrequency = "Input Freq";
    /// <summary>Uplink (access) tone — what the USER radio transmits. RepeaterBook "enters and displays data
    /// from the perspective of the remote (user) radio" (wiki: uplink_tone).</summary>
    public const string UplinkTone = "PL";
    /// <summary>Downlink tone — the tone the REPEATER transmits on its output (wiki: downlink_tone, tone_squelch).</summary>
    public const string DownlinkTone = "TSQ";
    public const string NearestCity = "Nearest City", Landmark = "Landmark", County = "County", State = "State",
        Country = "Country", Region = "Region";
    public const string Latitude = "Lat", Longitude = "Long", Precise = "Precise";
    public const string Callsign = "Callsign", Use = "Use", OperationalStatus = "Operational Status";
    public const string FmAnalog = "FM Analog", FmBandwidth = "FM Bandwidth";
    public const string Dmr = "DMR", DmrColorCode = "DMR Color Code";
    public const string DStar = "D-Star", Fusion = "System Fusion";
    public const string Nxdn = "NXDN", NxdnRan = "NXDN RAN";
    public const string P25 = "APCO P-25", P25Nac = "P-25 NAC";
    public const string M17 = "M17", Tetra = "Tetra";
    public const string Notes = "Notes", LastUpdate = "Last Update";
    public const string ErrorStatus = "status", ErrorStatusValue = "error", ErrorCode = "error_code", ErrorMessage = "message";

    /// <summary>The "Operational Status" value of a working repeater ([C] compares with 'On-air'; [P] lists On-air/Off-air/Unknown).</summary>
    public const string OnAir = "On-air";
}

/// <summary>
/// One repeater from RepeaterBook's export. Frequencies are the USER radio's view: <see cref="OutputHz"/>
/// is what a scanner listens to (the repeater's downlink); <see cref="InputHz"/> is the uplink.
/// Capability flags are null when the reply didn't say.
/// </summary>
public sealed record RbRepeater
{
    public string StateId { get; init; } = "";
    public string RepeaterId { get; init; } = "";
    public long OutputHz { get; init; }
    public long InputHz { get; init; }
    /// <summary>Raw "PL" text: the uplink (access) tone, e.g. "100.0", "D023", "CSQ", "Restricted" or "".</summary>
    public string UplinkTone { get; init; } = "";
    /// <summary>Raw "TSQ" text: the downlink (output) tone the repeater transmits, same forms.</summary>
    public string DownlinkTone { get; init; } = "";
    public string Callsign { get; init; } = "";
    public string NearestCity { get; init; } = "";
    public string Landmark { get; init; } = "";
    public string County { get; init; } = "";
    public string State { get; init; } = "";
    public string Country { get; init; } = "";
    public double? Latitude { get; init; }
    public double? Longitude { get; init; }
    public bool? Precise { get; init; }
    public string Use { get; init; } = "";
    public string OperationalStatus { get; init; } = "";
    public bool? FmAnalog { get; init; }
    /// <summary>"FM Bandwidth" in kHz (12.5 or 25.0), when given.</summary>
    public decimal? FmBandwidthKhz { get; init; }
    public bool? Dmr { get; init; }
    public string DmrColorCode { get; init; } = "";
    public bool? DStar { get; init; }
    public bool? Fusion { get; init; }
    public bool? Nxdn { get; init; }
    public string NxdnRan { get; init; } = "";
    public bool? P25 { get; init; }
    public string P25Nac { get; init; } = "";
    public bool? M17 { get; init; }
    public bool? Tetra { get; init; }
    public string Notes { get; init; } = "";
    public string LastUpdate { get; init; } = "";

    public bool IsOnAir => OperationalStatus.Trim().Equals(RbFields.OnAir, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The repeater's page on repeaterbook.com — the "detail page" RepeaterBook asks apps to link
    /// to. The URL form is taken from repeaterbook.com's own county listing pages
    /// (repeaters/location_search.php links "details.php?state_id=17&amp;ID=89"); null when the reply
    /// lacks either id.
    /// </summary>
    public string? DetailUrl =>
        StateId.Length > 0 && RepeaterId.Length > 0
            ? $"{RepeaterBookAttribution.SiteUrl}repeaters/details.php?state_id={Uri.EscapeDataString(StateId)}&ID={Uri.EscapeDataString(RepeaterId)}"
            : null;

    public bool HasLocation => Latitude is { } la && Longitude is { } lo && !(la == 0 && lo == 0) &&
                               Math.Abs(la) <= 90 && Math.Abs(lo) <= 180;
}

/// <summary>RepeaterBook's attribution requirement (API page, "Public Data Use and Attribution" / "Use Authorization").</summary>
public static class RepeaterBookAttribution
{
    /// <summary>The wording RepeaterBook requires, verbatim (API page, read 2026-10-18).</summary>
    public const string Text = "Data courtesy of RepeaterBook.com.";
    public const string SiteUrl = "https://www.repeaterbook.com/";
    /// <summary>The attribution line with its link, for plain-text places (import report, CLI).</summary>
    public const string Line = Text + " " + SiteUrl;
}

/// <summary>A parsed export reply: the repeaters, the reply's own count, and rows that couldn't be read.</summary>
public sealed record RbExport(IReadOnlyList<RbRepeater> Repeaters, int? Count, IReadOnlyList<string> Problems);

/// <summary>An error the API reported inside a JSON body (error codes per the API page's "Common API Errors").</summary>
public sealed record RbApiError(string Code, string Message);

/// <summary>Reads RepeaterBook export JSON. Never throws on unexpected content — it reports it.</summary>
public static class RepeaterBookJson
{
    /// <summary>
    /// Parses an export reply. Returns null and sets <paramref name="error"/> when the text is not an
    /// export at all (not JSON, an API error body, or no "results" array); <paramref name="apiError"/>
    /// is set when the body is one of RepeaterBook's JSON error replies.
    /// </summary>
    public static RbExport? Parse(string json, out string? error, out RbApiError? apiError)
    {
        error = null;
        apiError = null;
        JsonDocument doc;
        try { doc = JsonDocument.Parse(json); }
        catch (JsonException ex) { error = $"The reply is not JSON ({ex.Message})."; return null; }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) { error = "The reply is not a JSON object."; return null; }
            apiError = ReadApiError(root);
            if (apiError is not null) { error = apiError.Message.Length > 0 ? apiError.Message : apiError.Code; return null; }

            int? count = root.TryGetProperty(RbFields.Count, out var c) && c.ValueKind == JsonValueKind.Number && c.TryGetInt32(out var n) ? n : null;
            if (!root.TryGetProperty(RbFields.Results, out var results) || results.ValueKind != JsonValueKind.Array)
            {
                // An empty search may omit the array; only a reply that claims results without them is broken.
                if (count == 0) return new RbExport(Array.Empty<RbRepeater>(), 0, Array.Empty<string>());
                error = "The reply has no \"results\" list.";
                return null;
            }

            var list = new List<RbRepeater>();
            var problems = new List<string>();
            var index = 0;
            foreach (var row in results.EnumerateArray())
            {
                index++;
                if (row.ValueKind != JsonValueKind.Object) { problems.Add($"Result {index} is not an object."); continue; }
                var r = ReadRepeater(row);
                if (r.OutputHz <= 0) { problems.Add($"Result {index} ({Describe(r)}): no readable output frequency."); continue; }
                list.Add(r);
            }
            return new RbExport(list, count, problems);
        }
    }

    /// <summary>RepeaterBook's JSON error body: {"status":"error","message":...} and/or "error_code" ([P] services.py).</summary>
    public static RbApiError? ReadApiError(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) return null;
        var code = Text(root, RbFields.ErrorCode);
        var status = Text(root, RbFields.ErrorStatus);
        var isError = code.Length > 0 || status.Equals(RbFields.ErrorStatusValue, StringComparison.OrdinalIgnoreCase) ||
                      (root.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.False);
        return isError ? new RbApiError(code, Text(root, RbFields.ErrorMessage)) : null;
    }

    /// <summary>Tries to read an API error from any text (e.g. the body of an HTTP 401). Null when it isn't one.</summary>
    public static RbApiError? TryReadApiError(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            return ReadApiError(doc.RootElement);
        }
        catch (JsonException) { return null; }
    }

    private static string Describe(RbRepeater r) =>
        string.Join(" ", new[] { r.Callsign, r.NearestCity }.Where(s => s.Length > 0)) is { Length: > 0 } d ? d : "unnamed";

    public static RbRepeater ReadRepeater(JsonElement j) => new()
    {
        StateId = Text(j, RbFields.StateId),
        RepeaterId = Text(j, RbFields.RepeaterId),
        OutputHz = MHzToHz(Text(j, RbFields.Frequency)),
        InputHz = MHzToHz(Text(j, RbFields.InputFrequency)),
        UplinkTone = Text(j, RbFields.UplinkTone),
        DownlinkTone = Text(j, RbFields.DownlinkTone),
        Callsign = Text(j, RbFields.Callsign),
        NearestCity = Text(j, RbFields.NearestCity),
        Landmark = Text(j, RbFields.Landmark),
        County = Text(j, RbFields.County),
        State = Text(j, RbFields.State),
        Country = Text(j, RbFields.Country),
        Latitude = Number(Text(j, RbFields.Latitude)),
        Longitude = Number(Text(j, RbFields.Longitude)),
        Precise = Flag(j, RbFields.Precise),
        Use = Text(j, RbFields.Use),
        OperationalStatus = Text(j, RbFields.OperationalStatus),
        FmAnalog = Flag(j, RbFields.FmAnalog),
        FmBandwidthKhz = BandwidthKhz(Text(j, RbFields.FmBandwidth)),
        Dmr = Flag(j, RbFields.Dmr),
        DmrColorCode = Text(j, RbFields.DmrColorCode),
        DStar = Flag(j, RbFields.DStar),
        Fusion = Flag(j, RbFields.Fusion),
        Nxdn = Flag(j, RbFields.Nxdn),
        NxdnRan = Text(j, RbFields.NxdnRan),
        P25 = Flag(j, RbFields.P25),
        P25Nac = Text(j, RbFields.P25Nac),
        M17 = Flag(j, RbFields.M17),
        Tetra = Flag(j, RbFields.Tetra),
        Notes = Text(j, RbFields.Notes),
        LastUpdate = Text(j, RbFields.LastUpdate),
    };

    /// <summary>Any scalar as trimmed text ("" when missing/null). [P] notes some keys arrive as numbers (e.g. "Rptr ID", "EchoLink Node").</summary>
    private static string Text(JsonElement j, string key)
    {
        if (!j.TryGetProperty(key, out var v)) return "";
        return v.ValueKind switch
        {
            JsonValueKind.String => v.GetString()?.Trim() ?? "",
            JsonValueKind.Number => v.GetRawText(),
            JsonValueKind.True => "Yes",
            JsonValueKind.False => "No",
            _ => "",
        };
    }

    /// <summary>"Yes"/"No" strings or 1/0 numbers ([P] BOOL_MAP); anything else (or missing) = unknown.</summary>
    private static bool? Flag(JsonElement j, string key) => Text(j, key) switch
    {
        "Yes" or "yes" or "1" => true,
        "No" or "no" or "0" => false,
        _ => null,
    };

    private static double? Number(string text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : null;

    /// <summary>"146.940000" (MHz, as [Q]/[C]/[P] all read it) → Hz. 0 when unreadable.</summary>
    public static long MHzToHz(string text)
    {
        if (!decimal.TryParse(text.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var mhz) || mhz <= 0 || mhz > 100_000)
            return 0;
        return (long)Math.Round(mhz * 1_000_000m);
    }

    /// <summary>"12.5 kHz" / "25.0 kHz" / "12.5" → kHz ([P] parse_fm_bandwidth strips " kHz").</summary>
    public static decimal? BandwidthKhz(string text)
    {
        var t = text.Trim();
        if (t.EndsWith("kHz", StringComparison.OrdinalIgnoreCase)) t = t[..^3].Trim();
        return decimal.TryParse(t, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var k) && k > 0 ? k : null;
    }
}

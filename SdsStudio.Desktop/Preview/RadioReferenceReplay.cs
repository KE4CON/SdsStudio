using System.Net;

namespace SdsStudio.Desktop.Preview;

/// <summary>
/// DEVELOPER-ONLY (screenshot mode's --radioreference-replies): answers the RadioReference web service's
/// requests with saved replies from a folder (the test fixtures in SdsStudio.Tests/Fixtures/RadioReference),
/// chosen by the SOAP operation name. Nothing is sent to RadioReference. An operation with no saved reply
/// gets a 500, as an unknown request to the real service would fail.
/// </summary>
public sealed class RadioReferenceReplay(string folder) : HttpMessageHandler
{
    /// <summary>SOAP operation → saved reply file (the same pairs the view-model tests use).</summary>
    public static readonly IReadOnlyDictionary<string, string> Files = new Dictionary<string, string>
    {
        ["getZipcodeInfo"] = "zipcode_info.xml",
        ["getCountyInfo"] = "county_info.xml",
        ["getTrsDetails"] = "trs_details_p25.xml",
        ["getTrsSites"] = "trs_sites_p25.xml",
        ["getTrsTalkgroupCats"] = "trs_talkgroup_cats_p25.xml",
        ["getTrsTalkgroups"] = "trs_talkgroups_p25.xml",
        ["getMode"] = "modes.xml",
        ["getSubcatFreqs"] = "subcat_freqs.xml",
    };

    /// <summary>The SOAP operation a request asks for ("…#getCountyInfo" → getCountyInfo).</summary>
    public static string Operation(HttpRequestMessage request) =>
        request.Headers.TryGetValues("SOAPAction", out var v) ? v.Single().Trim('"').Split('#').Last() : "";

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!Files.TryGetValue(Operation(request), out var file))
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError) { Content = new ByteArrayContent(Array.Empty<byte>()) });
        var content = new ByteArrayContent(File.ReadAllBytes(Path.Combine(folder, file)));
        content.Headers.TryAddWithoutValidation("Content-Type", "text/xml; charset=utf-8");
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
    }
}

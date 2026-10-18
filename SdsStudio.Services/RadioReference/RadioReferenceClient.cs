using System.Globalization;
using System.Net;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace SdsStudio.Services.RadioReference;

/// <summary>
/// A small hand-written SOAP 1.1 client for the RadioReference.com Database Web Service.
///
/// Contract (authoritative): the live WSDL, https://api.radioreference.com/soap2/?wsdl&amp;v=latest
/// (fetched 2026-10-18; byte-identical to v=18): binding style="rpc", use="encoded",
/// namespace http://api.radioreference.com/soap2, soapAction "http://api.radioreference.com/soap2#&lt;op&gt;",
/// service address api.radioreference.com/soap2/index.php. Message parts used here:
///   getZipcodeInfo(zipcode:int, authInfo)            → ZipInfo
///   getCountyInfo(ctid:int, authInfo)                → CountyInfo
///   getSubcatFreqs(scid:int, authInfo)               → Freqs (freq[])
///   getMode(mode:int, authInfo)                      → modes (mode[])   mode 0 = all
///   getTrsDetails(sid:int, authInfo)                 → Trs
///   getTrsSites(sid:int, authInfo)                   → TrsSites
///   getTrsTalkgroupCats(sid:int, authInfo)           → TalkgroupCats
///   getTrsTalkgroups(sid, tgCid, tgTag, tgDec:int, authInfo) → Talkgroups   (0 = no filter)
///   getUserData(authInfo)                            → UserInfo
/// authInfo = { username, password, appKey, version, style } (RR wiki "RadioReference.com Web
/// Service3.1"): version is pinned to 18 and style to "rpc" — an unspecified version means v1,
/// which lacks fields used here (enc, colorCode, ch_id, tdma_cc).
/// Observed wire behaviour (dsd-neo live v18 captures, NOTES.md): every declared part must be
/// sent (a missing part gives HTTP 500 with an EMPTY body, no fault); faults come back as HTTP 500
/// with faultcode "AUTH" for a bad login; replies declare utf-8, faults ISO-8859-1.
///
/// We POST to HTTPS even though the WSDL's address is http: — the request carries the password.
/// Credentials are only ever placed in the request body; they are never logged, persisted, or
/// included in any result message.
/// </summary>
public sealed class RadioReferenceClient
{
    public static readonly Uri DefaultEndpoint = new("https://api.radioreference.com/soap2/index.php");
    public const string ServiceNamespace = "http://api.radioreference.com/soap2";
    public const string ApiVersion = "18";
    public const string ApiStyle = "rpc";
    public const string AuthFaultCode = "AUTH";

    private static readonly XNamespace Soap = "http://schemas.xmlsoap.org/soap/envelope/";
    private static readonly XNamespace Xsi = "http://www.w3.org/2001/XMLSchema-instance";
    private static readonly XNamespace Xsd = "http://www.w3.org/2001/XMLSchema";
    private static readonly XNamespace Tns = ServiceNamespace;
    private const string SoapEncoding = "http://schemas.xmlsoap.org/soap/encoding/";

    private readonly HttpClient _http;
    private readonly RadioReferenceCredentials _credentials;
    private readonly Uri _endpoint;

    public RadioReferenceClient(HttpClient http, RadioReferenceCredentials credentials, Uri? endpoint = null)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _credentials = credentials ?? throw new ArgumentNullException(nameof(credentials));
        _endpoint = endpoint ?? DefaultEndpoint;
    }

    private sealed record Part(string Name, int Value);

    public Task<RrResult<RrZipInfo>> GetZipcodeInfoAsync(int zipCode, CancellationToken ct = default) =>
        zipCode is <= 0 or > 99999
            ? Task.FromResult(RrResult<RrZipInfo>.Fail(RrErrorKind.InvalidInput, "A ZIP code is five digits, for example 60098."))
            : CallAsync("getZipcodeInfo", new[] { new Part("zipcode", zipCode) }, RrXml.ZipInfo, ct);

    public Task<RrResult<RrCountyInfo>> GetCountyInfoAsync(int countyId, CancellationToken ct = default) =>
        CallAsync("getCountyInfo", new[] { new Part("ctid", countyId) }, RrXml.CountyInfo, ct);

    public Task<RrResult<IReadOnlyList<RrFrequency>>> GetSubcategoryFrequenciesAsync(int subcategoryId, CancellationToken ct = default) =>
        CallAsync<IReadOnlyList<RrFrequency>>("getSubcatFreqs", new[] { new Part("scid", subcategoryId) },
            r => RrXml.Items(r).Select(RrXml.Freq).ToList(), ct);

    /// <summary>All conventional mode definitions (getMode with mode 0), as id → name ("FM", "FMN", "AM", "P25", ...).</summary>
    public Task<RrResult<IReadOnlyList<RrMode>>> GetModesAsync(CancellationToken ct = default) =>
        CallAsync<IReadOnlyList<RrMode>>("getMode", new[] { new Part("mode", 0) }, r => RrXml.Items(r).Select(RrXml.Mode).ToList(), ct);

    public Task<RrResult<RrTrsDetails>> GetTrunkedSystemAsync(int systemId, CancellationToken ct = default) =>
        CallAsync("getTrsDetails", new[] { new Part("sid", systemId) }, RrXml.TrsDetails, ct);

    public Task<RrResult<IReadOnlyList<RrSite>>> GetSitesAsync(int systemId, CancellationToken ct = default) =>
        CallAsync<IReadOnlyList<RrSite>>("getTrsSites", new[] { new Part("sid", systemId) }, r => RrXml.Items(r).Select(RrXml.Site).ToList(), ct);

    public Task<RrResult<IReadOnlyList<RrTalkgroupCategory>>> GetTalkgroupCategoriesAsync(int systemId, CancellationToken ct = default) =>
        CallAsync<IReadOnlyList<RrTalkgroupCategory>>("getTrsTalkgroupCats", new[] { new Part("sid", systemId) },
            r => RrXml.Items(r).Select(RrXml.TalkgroupCategory).ToList(), ct);

    /// <summary>Talkgroups of a system. Each filter of 0 means "no filter" (all four parts are always sent).</summary>
    public Task<RrResult<IReadOnlyList<RrTalkgroup>>> GetTalkgroupsAsync(int systemId, int categoryId = 0, int tagId = 0, int decimalId = 0,
        CancellationToken ct = default) =>
        CallAsync<IReadOnlyList<RrTalkgroup>>("getTrsTalkgroups",
            new[] { new Part("sid", systemId), new Part("tgCid", categoryId), new Part("tgTag", tagId), new Part("tgDec", decimalId) },
            r => RrXml.Items(r).Select(RrXml.Talkgroup).ToList(), ct);

    /// <summary>Checks the login; <see cref="RrUserInfo.SubscriptionExpires"/> shows when Premium runs out.</summary>
    public Task<RrResult<RrUserInfo>> GetUserDataAsync(CancellationToken ct = default) =>
        CallAsync("getUserData", Array.Empty<Part>(), RrXml.UserInfo, ct);

    /// <summary>The SOAP request body for an operation. Contains the credentials — never log it.</summary>
    private string BuildEnvelope(string operation, IReadOnlyList<(string Name, int Value)> parts)
    {
        var call = new XElement(Tns + operation);
        foreach (var (name, value) in parts)
            call.Add(new XElement(name, new XAttribute(Xsi + "type", "xsd:int"), value.ToString(CultureInfo.InvariantCulture)));
        XElement S(string name, string value) => new(name, new XAttribute(Xsi + "type", "xsd:string"), value);
        call.Add(new XElement("authInfo", new XAttribute(Xsi + "type", "ns1:authInfo"),
            S("username", _credentials.Username.Trim()), S("password", _credentials.Password), S("appKey", _credentials.AppKey.Trim()),
            S("version", ApiVersion), S("style", ApiStyle)));
        var env = new XElement(Soap + "Envelope",
            new XAttribute(XNamespace.Xmlns + "SOAP-ENV", Soap.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "ns1", ServiceNamespace),
            new XAttribute(XNamespace.Xmlns + "xsd", Xsd.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "xsi", Xsi.NamespaceName),
            new XAttribute(Soap + "encodingStyle", SoapEncoding),
            new XElement(Soap + "Body", call));
        return new XDeclaration("1.0", "UTF-8", null) + "\n" + env.ToString(SaveOptions.DisableFormatting);
    }

    private async Task<RrResult<T>> CallAsync<T>(string operation, IReadOnlyList<Part> parts, Func<XElement, T> read, CancellationToken ct)
    {
        if (!_credentials.IsComplete)
            return RrResult<T>.Fail(RrErrorKind.InvalidInput,
                "Enter your RadioReference username, password and the application key first (a Premium Subscription is required).");
        try
        {
            var body = BuildEnvelope(operation, parts.Select(p => (p.Name, p.Value)).ToList());
            using var request = new HttpRequestMessage(HttpMethod.Post, _endpoint)
            {
                Content = new StringContent(body, new UTF8Encoding(false), "text/xml"),
            };
            request.Headers.TryAddWithoutValidation("SOAPAction", $"\"{ServiceNamespace}#{operation}\"");

            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);
            var bytes = await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
            if (bytes.Length == 0)
                return RrResult<T>.Fail(RrErrorKind.Http,
                    $"RadioReference returned HTTP {(int)response.StatusCode} with an empty reply to {operation}.");

            XDocument doc;
            try
            {
                // Load from bytes so the XML declaration's encoding (utf-8 or ISO-8859-1) is honoured,
                // not the HTTP charset header. No DTDs, no external resolution.
                using var ms = new MemoryStream(bytes);
                using var xr = XmlReader.Create(ms, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
                doc = XDocument.Load(xr);
            }
            catch (XmlException ex)
            {
                return RrResult<T>.Fail(response.IsSuccessStatusCode ? RrErrorKind.Parse : RrErrorKind.Http,
                    $"RadioReference sent a reply to {operation} that is not valid XML (HTTP {(int)response.StatusCode}): {ex.Message}");
            }

            var bodyEl = doc.Root?.Element(Soap + "Body");
            var fault = bodyEl?.Element(Soap + "Fault");
            if (fault is not null)
            {
                var code = RrXml.Str(fault, "faultcode");
                var text = RrXml.Str(fault, "faultstring");
                return code.Equals(AuthFaultCode, StringComparison.OrdinalIgnoreCase)
                    ? RrResult<T>.Fail(RrErrorKind.Authentication,
                        $"RadioReference did not accept the login: {text} (Use your RadioReference username, not your e-mail address.)")
                    : RrResult<T>.Fail(RrErrorKind.Fault, $"RadioReference error {code}: {text}");
            }
            if (!response.IsSuccessStatusCode)
                return RrResult<T>.Fail(RrErrorKind.Http, $"RadioReference returned HTTP {(int)response.StatusCode} {response.ReasonPhrase} to {operation}.");

            var ret = bodyEl?.Elements().FirstOrDefault()?.Elements().FirstOrDefault(e => e.Name.LocalName == "return");
            if (ret is null)
                return RrResult<T>.Fail(RrErrorKind.Parse, $"RadioReference's reply to {operation} has no result element.");
            return RrResult<T>.Ok(read(ret));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return RrResult<T>.Fail(RrErrorKind.Cancelled, $"{operation} was cancelled.");
        }
        catch (OperationCanceledException)
        {
            return RrResult<T>.Fail(RrErrorKind.Timeout, $"RadioReference did not answer {operation} in time.");
        }
        catch (HttpRequestException ex)
        {
            var status = ex.StatusCode is HttpStatusCode s ? $" (HTTP {(int)s})" : "";
            return RrResult<T>.Fail(RrErrorKind.Network, $"Could not reach RadioReference{status}: {ex.Message}");
        }
        catch (Exception ex)
        {
            // Last resort so a surprise in the reply can never throw into the caller (house rule for
            // network services). The message is surfaced, never swallowed; it holds no credentials.
            return RrResult<T>.Fail(RrErrorKind.Parse, $"Could not read RadioReference's reply to {operation}: {ex.GetType().Name}: {ex.Message}");
        }
    }
}

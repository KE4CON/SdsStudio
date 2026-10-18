using System.Text;
using System.Text.RegularExpressions;

namespace SdsStudio.Protocol;

/// <summary>One reply from the scanner, e.g. "MDL,SDS200" or "GSI,&lt;XML&gt;," followed by an XML document.</summary>
public sealed record ScannerResponse(string Command, IReadOnlyList<string> Fields, string? Xml, string Raw)
{
    /// <summary>"ERR" (unknown command) or "NG" (command refused in the current mode).</summary>
    public bool IsError => Command == ScannerCommands.Error ||
        (Fields.Count > 0 && (Fields[0] == ScannerCommands.NotGood || Fields[0] == ScannerCommands.Error));
    public bool IsOk => Fields.Count > 0 && Fields[0] == ScannerCommands.Ok;
    public string Field(int i) => i < Fields.Count ? Fields[i] : string.Empty;

    public static ScannerResponse ParseLine(string line)
    {
        var parts = line.Split(ScannerCommands.FieldSeparator);
        return new ScannerResponse(parts[0], parts.Skip(1).ToList(), null, line);
    }
}

/// <summary>
/// Turns the raw byte stream from the scanner into complete responses.
/// Plain responses end with CR — including the long comma-separated GST / GWF / PWF lines (whose
/// trailing comma before CR yields an empty last field) and AST,ACTIVITY_LOG / AST,BAND_SCOPE lines.
/// XML responses (GSI, PSI, GLT, MSI, AST) start with
/// "XXX,&lt;XML&gt;," and continue across many CR-terminated lines until the root element closes,
/// so they may arrive split across several serial reads or UDP datagrams.
/// </summary>
public sealed partial class ResponseFramer
{
    private readonly StringBuilder _buffer = new();

    [GeneratedRegex(@"^([A-Z]{3}),<XML>,")]
    private static partial Regex XmlHeader();

    [GeneratedRegex(@"<([A-Za-z_][\w\-.]*)[\s/>]")]
    private static partial Regex FirstElement();

    public int BufferedLength => _buffer.Length;

    public IReadOnlyList<ScannerResponse> Feed(string chunk)
    {
        _buffer.Append(chunk);
        var output = new List<ScannerResponse>();
        while (TryTakeOne(out var response)) output.Add(response!);
        return output;
    }

    private bool TryTakeOne(out ScannerResponse? response)
    {
        response = null;
        var s = _buffer.ToString();
        int start = 0;
        while (start < s.Length && (s[start] == '\r' || s[start] == '\n')) start++;
        if (start > 0) { _buffer.Remove(0, start); s = s[start..]; }
        if (s.Length == 0) return false;

        var header = XmlHeader().Match(s);
        if (header.Success)
        {
            var xmlStart = header.Length;
            var root = FirstElement().Matches(s, xmlStart).FirstOrDefault(m => !s.AsSpan(m.Index).StartsWith("<?"));
            if (root is null) return false;                     // root element not received yet
            var close = $"</{root.Groups[1].Value}>";
            var closeAt = s.IndexOf(close, root.Index, StringComparison.Ordinal);
            if (closeAt < 0) return false;                      // document not complete yet
            var end = closeAt + close.Length;
            var xml = s[xmlStart..end].Trim('\r', '\n', ' ');
            var cmd = header.Groups[1].Value;
            response = new ScannerResponse(cmd, new[] { ScannerCommands.XmlMarker }, xml, s[..end]);
            _buffer.Remove(0, end);
            return true;
        }

        var eol = s.IndexOfAny(new[] { '\r', '\n' });
        if (eol < 0)
        {
            // A partial "XXX,<XM" header must wait for more data rather than be treated as a line.
            return false;
        }
        var line = s[..eol];
        _buffer.Remove(0, eol + 1);
        response = ScannerResponse.ParseLine(line);
        return true;
    }
}

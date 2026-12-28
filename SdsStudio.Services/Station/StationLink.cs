using System.Net;
using System.Net.Http.Headers;
using System.Net.Security;
using System.Net.WebSockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;

using SdsStudio.Protocol;
using SdsStudio.Protocol.Audio;

namespace SdsStudio.Services.Station;

/// <summary>A problem with a station, in words for the user.</summary>
public sealed class StationException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>A scanner a station offers (a few fields of its <see cref="ScannerSnapshot"/>).</summary>
public sealed record StationScannerInfo(string Id, string Name, string Model = "", bool AudioAvailable = false)
{
    public override string ToString() => string.IsNullOrWhiteSpace(Name) ? Id : Name;
}

/// <summary>
/// How to reach one scanner on a station server from another computer: address, access token and scanner id.
/// The token always travels in the Authorization header, never in an address.
/// </summary>
public sealed record StationLink(Uri BaseUri, string Token, string ScannerId = "", string? ScannerName = null)
{
    /// <summary>The station server's normal port.</summary>
    public const int DefaultPort = 8536;
    /// <summary>In the certificate a station makes for itself with --https.</summary>
    private const string CertificateSubjectMarker = "SDS Studio Station";
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan KeepAlive = TimeSpan.FromSeconds(10);

    public override string ToString() => $"Station {BaseUri.Authority} / {ScannerId}";   // never the token

    /// <summary>
    /// Reads what a person types: "192.168.1.40", "raspberrypi.local:8536", or the web remote's whole address.
    /// Null when it isn't an address.
    /// </summary>
    public static Uri? ParseAddress(string? text)
    {
        var t = (text ?? "").Trim();
        if (t.Length == 0 || t.Any(char.IsWhiteSpace)) return null;
        var typedScheme = t.Contains("://", StringComparison.Ordinal);
        if (!Uri.TryCreate(typedScheme ? t : "http://" + t, UriKind.Absolute, out var u)) return null;
        if (u.Scheme is not ("http" or "https") || u.Host.Length == 0 || u.UserInfo.Length > 0) return null;
        // Uri hides whether ":80" was typed, so look for it: no port typed means the station's normal port.
        var authority = t[(typedScheme ? t.IndexOf("://", StringComparison.Ordinal) + 3 : 0)..].Split('/', '?', '#')[0];
        var portTyped = authority.LastIndexOf(':') > authority.LastIndexOf(']');
        return new UriBuilder(u.Scheme, u.Host, portTyped ? u.Port : DefaultPort).Uri;
    }

    /// <summary>The station's scanners. Throws <see cref="StationException"/> with a plain-language message.</summary>
    public async Task<IReadOnlyList<StationScannerInfo>> ListScannersAsync(CancellationToken ct = default)
    {
        using var handler = new HttpClientHandler { ServerCertificateCustomValidationCallback = (_, cert, _, errors) => AcceptCertificate(cert, errors) };
        using var http = new HttpClient(handler) { BaseAddress = BaseUri, Timeout = RequestTimeout };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        try
        {
            using var r = await http.GetAsync("/api/scanners", ct).ConfigureAwait(false);
            if (r.StatusCode == HttpStatusCode.Unauthorized) throw new StationException(TokenRejected);
            if (!r.IsSuccessStatusCode) throw new StationException(NotAStation);
            var json = await r.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            return JsonSerializer.Deserialize<List<StationScannerInfo>>(json, JsonSerializerOptions.Web) ?? [];
        }
        catch (Exception ex) when (ex is JsonException) { throw new StationException(NotAStation, ex); }
        catch (Exception ex) when (ex is HttpRequestException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            throw new StationException(Unreachable, ex);
        }
    }

    private const string TokenRejected = "The station didn't accept the access token. Check it and try again.";
    private const string NotAStation = "Something answered at that address, but it isn't an SDS Studio station. Check the address.";
    private string Unreachable => $"No station answered at {BaseUri.Authority}. Check the address, that the station is turned on, and that this computer is on the same network.";

    /// <summary>Opens one of the station's WebSockets. Throws <see cref="StationException"/>.</summary>
    internal async Task<ClientWebSocket> OpenSocketAsync(string path, string notFound, CancellationToken ct)
    {
        var ws = new ClientWebSocket();
        try
        {
            ws.Options.SetRequestHeader("Authorization", "Bearer " + Token);
            ws.Options.CollectHttpResponseDetails = true;
            ws.Options.KeepAliveInterval = KeepAlive;
            ws.Options.KeepAliveTimeout = KeepAlive;   // a station that vanished is noticed within ~20 s
            ws.Options.RemoteCertificateValidationCallback = (_, cert, _, errors) => AcceptCertificate(cert as X509Certificate2, errors);
            var uri = new UriBuilder(BaseUri)
            {
                Scheme = BaseUri.Scheme == Uri.UriSchemeHttps ? "wss" : "ws",
                Path = path, Query = "scanner=" + Uri.EscapeDataString(ScannerId),
            }.Uri;
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(RequestTimeout);
            await ws.ConnectAsync(uri, limit.Token).ConfigureAwait(false);
            return ws;
        }
        catch (Exception ex)
        {
            var status = ws.HttpStatusCode;
            ws.Dispose();
            if (ex is OperationCanceledException && ct.IsCancellationRequested) throw;
            throw new StationException(status switch
            {
                HttpStatusCode.Unauthorized => TokenRejected,
                HttpStatusCode.NotFound => notFound,
                HttpStatusCode.ServiceUnavailable => "Too many computers are using that scanner through the station already.",
                _ => Unreachable,
            }, ex);
        }
    }

    /// <summary>
    /// Accepts a normal certificate, or the one a station makes for itself (it is new at every start, so it can't
    /// be remembered). That keeps the link encrypted but does NOT prove which computer answered; like plain
    /// http, it is for a home network or VPN only.
    /// </summary>
    private static bool AcceptCertificate(X509Certificate2? cert, SslPolicyErrors errors) =>
        errors == SslPolicyErrors.None || cert?.Subject.Contains(CertificateSubjectMarker, StringComparison.Ordinal) == true;

    /// <summary>Receives one whole message; null when the station closed the connection.</summary>
    internal static async Task<(WebSocketMessageType Type, byte[] Data)?> ReceiveAsync(WebSocket ws, byte[] buffer, CancellationToken ct)
    {
        var used = 0;
        while (true)
        {
            if (used == buffer.Length) throw new StationException("The station sent a message that is too long.");
            var r = await ws.ReceiveAsync(new ArraySegment<byte>(buffer, used, buffer.Length - used), ct).ConfigureAwait(false);
            if (r.MessageType == WebSocketMessageType.Close) return null;
            used += r.Count;
            if (r.EndOfMessage) return (r.MessageType, buffer[..used]);
        }
    }

    internal static async Task CloseAsync(ClientWebSocket? ws)
    {
        if (ws is null) return;
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(1));
        try { if (ws.State is WebSocketState.Open or WebSocketState.CloseReceived) await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "bye", limit.Token).ConfigureAwait(false); }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException or ObjectDisposedException) { /* already gone */ }
        ws.Dispose();
    }
}

/// <summary>A scanner on a station, seen as an ordinary transport: <see cref="ScannerClient"/> can't tell the difference.</summary>
public sealed class StationScannerTransport(StationLink link) : IScannerTransport
{
    private const int MaxMessageBytes = 2 * 1024 * 1024;   // above ResponseFramer's own limit for one reply
    private readonly CancellationTokenSource _cts = new();
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private ClientWebSocket? _ws;
    private Task? _receiveLoop;
    private volatile bool _closing;

    public string Description => $"station {link.BaseUri.Authority}";
    public bool IsOpen => _ws?.State == WebSocketState.Open;
    public event Action<string>? DataReceived;
    public event Action<Exception>? Faulted;

    public async Task OpenAsync(CancellationToken ct = default)
    {
        _ws = await link.OpenSocketAsync("/ws/scanner",
            "The station doesn't have that scanner any more, or it runs an older SDS Studio. Pick the scanner again, or update the station.", ct).ConfigureAwait(false);
        _receiveLoop = Task.Run(() => ReceiveLoopAsync(_ws, _cts.Token));
    }

    public async Task WriteAsync(string text, CancellationToken ct = default)
    {
        if (_ws is not { } ws) throw new InvalidOperationException("Transport not open.");
        await _sendLock.WaitAsync(ct).ConfigureAwait(false);
        // Not `ct`: cancelling a WebSocket send aborts the whole connection, not just this command.
        try { await ws.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, _cts.Token).ConfigureAwait(false); }
        finally { _sendLock.Release(); }
    }

    private async Task ReceiveLoopAsync(ClientWebSocket ws, CancellationToken ct)
    {
        var buffer = new byte[MaxMessageBytes];
        try
        {
            while (await StationLink.ReceiveAsync(ws, buffer, ct).ConfigureAwait(false) is { } m)
            {
                using var doc = JsonDocument.Parse(m.Data);
                var type = doc.RootElement.GetProperty("type").GetString();
                if (type == "data") DataReceived?.Invoke(doc.RootElement.GetProperty("text").GetString() ?? "");
                else if (type == "error") Fault(new StationException(doc.RootElement.GetProperty("message").GetString() ?? "The station lost contact with the scanner."));
            }
            Fault(new StationException("The station closed the connection."));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (StationException ex) { Fault(ex); }
        catch (Exception ex) { Fault(new StationException("Lost the connection to the station.", ex)); }
    }

    private void Fault(Exception ex) { if (!_closing) Faulted?.Invoke(ex); }

    public async ValueTask DisposeAsync()
    {
        if (_closing) return;
        _closing = true;
        await StationLink.CloseAsync(_ws).ConfigureAwait(false);
        _cts.Cancel();
        if (_receiveLoop is not null) { try { await _receiveLoop.ConfigureAwait(false); } catch (Exception) { /* it reports through Faulted */ } }
        _cts.Dispose();
    }
}

/// <summary>The scanner's sound through a station (<c>/ws/audio</c>; the format is described in StationServer).</summary>
public sealed class StationAudioStream(StationLink link) : IScannerAudioStream
{
    private const int MaxMessageBytes = 64 * 1024;
    private static readonly TimeSpan FirstSoundTimeout = TimeSpan.FromSeconds(20);
    private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly CancellationTokenSource _cts = new();
    private ClientWebSocket? _ws;
    private Task? _receiveLoop;
    private int _stopped;

    public event Action<AudioFrame>? FrameReceived;
    public string Url => $"the station at {link.BaseUri.Authority}";
    public string FormatDescription => $"mu-law/{SampleRate}";
    public int SampleRate { get; private set; } = G711.SampleRate;
    public RtpStatistics? Statistics => null;
    public Task Completion => _completion.Task;

    /// <summary>Returns once the station has sound from the scanner; throws when it says it has none.</summary>
    public async Task StartAsync(CancellationToken ct = default)
    {
        _ws = await link.OpenSocketAsync("/ws/audio", "The station has no sound for this scanner. Only an SDS200 on the network can send it.", ct).ConfigureAwait(false);
        _receiveLoop = Task.Run(() => ReceiveLoopAsync(_ws, _cts.Token));
        try { await _started.Task.WaitAsync(FirstSoundTimeout, ct).ConfigureAwait(false); }
        catch (TimeoutException) { throw new StationException("The station has not received any sound from the scanner."); }
    }

    private async Task ReceiveLoopAsync(ClientWebSocket ws, CancellationToken ct)
    {
        var buffer = new byte[MaxMessageBytes];
        try
        {
            while (await StationLink.ReceiveAsync(ws, buffer, ct).ConfigureAwait(false) is { } m)
            {
                if (m.Type == WebSocketMessageType.Binary)
                {
                    try { FrameReceived?.Invoke(new AudioFrame(G711.DecodeMuLaw(m.Data), SampleRate, false)); }
                    catch (Exception) { /* a subscriber's bug must not stop the stream (same rule as RtspAudioStream) */ }
                    continue;
                }
                using var doc = JsonDocument.Parse(m.Data);
                var root = doc.RootElement;
                switch (root.GetProperty("type").GetString())
                {
                    case "audio":
                        if (root.GetProperty("codec").GetString() != "mulaw") throw new StationException("The station sends a sound format this version doesn't know. Update SDS Studio.");
                        SampleRate = root.GetProperty("sampleRate").GetInt32();
                        _started.TrySetResult();
                        break;
                    case "status" when root.TryGetProperty("error", out var e) && e.GetString() is { Length: > 0 } error:
                        throw new StationException($"The station has no sound from the scanner right now: {error}");
                }
            }
            End(new StationException("The station stopped sending sound."));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { End(null); }
        catch (StationException ex) { End(ex); }
        catch (Exception ex) { End(new StationException("Lost the sound from the station.", ex)); }
    }

    private void End(Exception? error)
    {
        if (error is null || Volatile.Read(ref _stopped) == 1) { _started.TrySetCanceled(); _completion.TrySetResult(); return; }
        // Whoever is waiting gets it once: StartAsync before the first sound, Completion afterwards.
        if (_started.TrySetException(error)) _completion.TrySetResult();
        else _completion.TrySetException(error);
    }

    public async Task StopAsync(CancellationToken ct = default)
    {
        if (Interlocked.Exchange(ref _stopped, 1) == 1) return;
        await StationLink.CloseAsync(_ws).ConfigureAwait(false);
        _cts.Cancel();
        if (_receiveLoop is not null) await _receiveLoop.ConfigureAwait(false);   // never throws: it ends through End()
        End(null);
        _cts.Dispose();
    }

    public async ValueTask DisposeAsync() => await StopAsync().ConfigureAwait(false);
}

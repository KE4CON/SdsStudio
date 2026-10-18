using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace SdsStudio.Protocol.Audio;

/// <summary>
/// Minimal RTSP/1.0 (RFC 2326) client for the SDS200's "Scanner Audio Server".
/// <para>
/// Request URLs follow Uniden's RTSP.pdf packet trace exactly: OPTIONS and DESCRIBE use the
/// presentation URL <em>without</em> a trailing slash (<c>rtsp://ip/au:scanner.au</c>); SETUP uses
/// Content-Base + the SDP track control (<c>.../au:scanner.au/trackID=1</c>); PLAY, GET_PARAMETER
/// and TEARDOWN use the Content-Base <em>with</em> the trailing slash (<c>.../au:scanner.au/</c>).
/// </para>
/// <para>
/// One background reader parses everything arriving on the TCP connection, so responses and
/// RTP-over-TCP interleaved frames (<c>$</c>-framed) can share it. Requests are serialized; each
/// carries an incrementing CSeq and the reply is matched by CSeq. No authentication: Uniden's
/// trace shows none, so a 401 is reported as an error rather than answered.
/// </para>
/// </summary>
public sealed class RtspClient : IAsyncDisposable
{
    public const string DefaultUserAgent = "SDS Studio";
    public const string SdpContentType = "application/sdp";

    private readonly string _host;
    private readonly int _port;
    private readonly string _path;
    private readonly SemaphoreSlim _requestLock = new(1, 1);
    private readonly RtspStreamParser _parser = new();
    private readonly object _pendingLock = new();
    private TcpClient? _tcp;
    private NetworkStream? _stream;
    private CancellationTokenSource? _readerCts;
    private Task? _reader;
    private TaskCompletionSource<RtspResponse>? _pending;
    private int _pendingCSeq;
    private int _cseq;
    private volatile bool _connected;

    public RtspClient(string host, int port, string path, string userAgent = DefaultUserAgent, TimeSpan? requestTimeout = null)
    {
        if (string.IsNullOrWhiteSpace(host)) throw new ArgumentException("Host is required.", nameof(host));
        _host = host.Trim();
        _port = port;
        _path = "/" + (path ?? "").Trim().TrimStart('/');
        UserAgent = userAgent;
        RequestTimeout = requestTimeout ?? TimeSpan.FromSeconds(5);
        PresentationUrl = BuildUrl(_host, _port, _path);
    }

    /// <summary>e.g. <c>rtsp://192.168.1.50/au:scanner.au</c> (port shown only when not 554).</summary>
    public string PresentationUrl { get; }
    /// <summary>Base for session-level requests; from DESCRIBE's Content-Base, else presentation URL + "/".</summary>
    public string ContentBase { get; private set; } = "";
    public string UserAgent { get; }
    public TimeSpan RequestTimeout { get; }
    public string? SessionId { get; private set; }
    public int? SessionTimeoutSeconds { get; private set; }
    public bool IsConnected => _connected;
    /// <summary>The scanner's address as seen on the TCP connection (used to filter RTP sources).</summary>
    public IPAddress? RemoteAddress { get; private set; }
    /// <summary>The local address the connection uses (the interface RTP will arrive on).</summary>
    public IPAddress? LocalAddress { get; private set; }

    /// <summary>RTP/RTCP frames received in interleaved mode (raised on the reader thread).</summary>
    public event Action<RtspInterleavedFrame>? InterleavedFrameReceived;
    /// <summary>The TCP connection closed or failed unexpectedly (raised once, on the reader thread).</summary>
    public event Action<Exception>? ConnectionLost;

    public static string BuildUrl(string host, int port, string path)
    {
        var h = host.Contains(':') && !host.StartsWith('[') ? $"[{host}]" : host; // IPv6 literal
        var authority = port == ScannerAudio.DefaultRtspPort ? h : $"{h}:{port.ToString(CultureInfo.InvariantCulture)}";
        return $"rtsp://{authority}{path}";
    }

    public async Task ConnectAsync(CancellationToken ct = default)
    {
        if (_connected) return;
        var tcp = new TcpClient { NoDelay = true };
        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            timeout.CancelAfter(RequestTimeout);
            try { await tcp.ConnectAsync(_host, _port, timeout.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                tcp.Dispose();
                throw new RtspException($"Timed out connecting to {_host}:{_port}.");
            }
            catch (SocketException ex)
            {
                tcp.Dispose();
                throw new RtspException($"Could not connect to {_host}:{_port}: {ex.Message}", inner: ex);
            }
        }
        _tcp = tcp;
        _stream = tcp.GetStream();
        RemoteAddress = (tcp.Client.RemoteEndPoint as IPEndPoint)?.Address;
        LocalAddress = (tcp.Client.LocalEndPoint as IPEndPoint)?.Address;
        ContentBase = PresentationUrl + "/";
        _connected = true;
        _readerCts = new CancellationTokenSource();
        _reader = Task.Run(() => ReadLoopAsync(_readerCts.Token));
    }

    public Task<RtspResponse> OptionsAsync(CancellationToken ct = default) =>
        SendAsync(RtspMethods.Options, PresentationUrl, null, ct);

    /// <summary>DESCRIBE: returns the SDP and records Content-Base (and any Session id offered).</summary>
    public async Task<SdpDescription> DescribeAsync(CancellationToken ct = default)
    {
        var r = await SendAsync(RtspMethods.Describe, PresentationUrl,
            new Dictionary<string, string> { [RtspHeaders.Accept] = SdpContentType }, ct).ConfigureAwait(false);
        var type = r.Header(RtspHeaders.ContentType);
        if (type is not null && !type.StartsWith(SdpContentType, StringComparison.OrdinalIgnoreCase))
            throw new RtspException($"DESCRIBE returned '{type}', expected {SdpContentType}.");
        var baseUrl = r.Header(RtspHeaders.ContentBase) ?? r.Header(RtspHeaders.ContentLocation);
        if (!string.IsNullOrWhiteSpace(baseUrl)) ContentBase = baseUrl.EndsWith('/') ? baseUrl : baseUrl + "/";
        return Sdp.Parse(r.BodyText);
    }

    /// <summary>Resolves an SDP <c>a=control</c> value against Content-Base (RFC 2326 C.1.1).</summary>
    public string ResolveControlUrl(string? control)
    {
        if (string.IsNullOrWhiteSpace(control) || control == "*") return ContentBase;
        if (control.StartsWith("rtsp://", StringComparison.OrdinalIgnoreCase)) return control;
        return ContentBase + control.TrimStart('/');
    }

    /// <summary>SETUP one track. <paramref name="transport"/> is the full Transport header value.</summary>
    public async Task<RtspTransportInfo> SetupAsync(string controlUrl, string transport, CancellationToken ct = default)
    {
        var r = await SendAsync(RtspMethods.Setup, controlUrl,
            new Dictionary<string, string> { [RtspHeaders.Transport] = transport }, ct).ConfigureAwait(false);
        var session = RtspSessionHeader.Parse(r.Header(RtspHeaders.Session))
                      ?? throw new RtspException("SETUP reply has no Session header.");
        SessionId = session.Id;
        SessionTimeoutSeconds = session.TimeoutSeconds ?? SessionTimeoutSeconds;
        var t = r.Header(RtspHeaders.Transport) ?? throw new RtspException("SETUP reply has no Transport header.");
        return RtspTransportInfo.Parse(t);
    }

    public Task<RtspResponse> PlayAsync(CancellationToken ct = default) =>
        SendAsync(RtspMethods.Play, ContentBase, SessionHeaders(new() { [RtspHeaders.Range] = "npt=0.000-" }), ct);

    /// <summary>Session keepalive (the SDS200's session has <c>timeout=60</c>).</summary>
    public Task<RtspResponse> GetParameterAsync(CancellationToken ct = default) =>
        SendAsync(RtspMethods.GetParameter, ContentBase, SessionHeaders(new()), ct);

    public async Task TeardownAsync(CancellationToken ct = default)
    {
        if (SessionId is null || !_connected) return;
        try { await SendAsync(RtspMethods.Teardown, ContentBase, SessionHeaders(new()), ct).ConfigureAwait(false); }
        finally { SessionId = null; }
    }

    private Dictionary<string, string> SessionHeaders(Dictionary<string, string> extra)
    {
        if (SessionId is not null) extra[RtspHeaders.Session] = SessionId;
        return extra;
    }

    /// <summary>Sends one request and waits for its reply; throws <see cref="RtspException"/> on non-2xx.</summary>
    public async Task<RtspResponse> SendAsync(string method, string url, IReadOnlyDictionary<string, string>? headers, CancellationToken ct = default)
    {
        await _requestLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!_connected || _stream is null) throw new RtspException("RTSP connection is not open.");
            int cseq = ++_cseq;
            var tcs = new TaskCompletionSource<RtspResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (_pendingLock) { _pending = tcs; _pendingCSeq = cseq; }

            var sb = new StringBuilder();
            sb.Append(method).Append(' ').Append(url).Append(" RTSP/1.0\r\n");
            sb.Append(RtspHeaders.CSeq).Append(": ").Append(cseq.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
            sb.Append(RtspHeaders.UserAgent).Append(": ").Append(UserAgent).Append("\r\n");
            if (headers is not null)
                foreach (var (k, v) in headers) sb.Append(k).Append(": ").Append(v).Append("\r\n");
            sb.Append("\r\n");
            var bytes = Encoding.ASCII.GetBytes(sb.ToString());

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(RequestTimeout);
            try
            {
                await _stream.WriteAsync(bytes, timeout.Token).ConfigureAwait(false);
                var response = await tcs.Task.WaitAsync(timeout.Token).ConfigureAwait(false);
                if (!response.IsSuccess)
                {
                    var hint = response.StatusCode == 401 ? " (the scanner asked for a password, which SDS Studio does not support)" : "";
                    throw new RtspException($"{method} failed: {response.StatusCode} {response.Reason}{hint}", response.StatusCode);
                }
                return response;
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                throw new RtspException($"{method} timed out after {RequestTimeout.TotalSeconds:0.#} s (no reply from the scanner).");
            }
            catch (IOException ex)
            {
                throw new RtspException($"{method} failed: connection lost ({ex.Message}).", inner: ex);
            }
            finally
            {
                lock (_pendingLock) { if (ReferenceEquals(_pending, tcs)) _pending = null; }
            }
        }
        finally
        {
            _requestLock.Release();
        }
    }

    private async Task ReadLoopAsync(CancellationToken ct)
    {
        var buffer = new byte[16 * 1024];
        Exception? failure = null;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                int n = await _stream!.ReadAsync(buffer, ct).ConfigureAwait(false);
                if (n == 0) { failure = new RtspException("The scanner closed the RTSP connection."); break; }
                foreach (var item in _parser.Feed(buffer.AsSpan(0, n))) Dispatch(item);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex) { failure = ex is RtspException ? ex : new RtspException($"RTSP connection error: {ex.Message}", inner: ex); }

        if (failure is not null && !ct.IsCancellationRequested)
        {
            _connected = false;
            TaskCompletionSource<RtspResponse>? pending;
            lock (_pendingLock) { pending = _pending; _pending = null; }
            pending?.TrySetException(failure);
            try { ConnectionLost?.Invoke(failure); }
            catch { /* subscriber bug must not kill the reader; nothing else to do here */ }
        }
    }

    private void Dispatch(RtspItem item)
    {
        switch (item)
        {
            case RtspResponse r:
                TaskCompletionSource<RtspResponse>? tcs = null;
                lock (_pendingLock)
                {
                    // Match by CSeq; a reply with no CSeq is accepted for the one outstanding request.
                    if (_pending is not null && (r.CSeq is null || r.CSeq == _pendingCSeq)) { tcs = _pending; _pending = null; }
                }
                tcs?.TrySetResult(r); // stale replies (old CSeq) are dropped
                break;
            case RtspInterleavedFrame f:
                InterleavedFrameReceived?.Invoke(f);
                break;
            // RtspServerRequest: the SDS200 is not documented to send any; ignore.
        }
    }

    public async ValueTask DisposeAsync()
    {
        _connected = false;
        _readerCts?.Cancel();
        try { _stream?.Dispose(); } catch (ObjectDisposedException) { }
        _tcp?.Dispose();
        if (_reader is not null)
        {
            try { await _reader.ConfigureAwait(false); } catch { /* reader already reported via ConnectionLost */ }
        }
        _readerCts?.Dispose();
        lock (_pendingLock) { _pending?.TrySetCanceled(); _pending = null; }
    }
}

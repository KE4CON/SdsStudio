using System.Threading.Channels;

using SdsStudio.Protocol;

namespace SdsStudio.Services.Station;

/// <summary>Something for the remote computer: the scanner's own words, or (IsError) why there are none.</summary>
public sealed record RelayMessage(string Text, bool IsError = false);

public enum RelayOutcome { Answered, NoReply, Refused, NotConnected }

/// <summary>
/// Lets SDS Studio on another computer use a station's scanner as if it were plugged in there. The remote
/// computer sends scanner commands; this class checks each one, passes it to the station's own
/// <see cref="ScannerClient"/> (which already takes turns with the station's polling), and returns the
/// scanner's reply unchanged, so the remote program's live view, waterfall and site analysis work as usual.
/// <para>
/// Only the commands SDS Studio itself uses are passed on (<see cref="AllowedCommands"/>); everything else is
/// refused. Status requests are answered from the station's latest poll, so extra computers add no load on the
/// scanner. Nothing here throws to the caller.
/// </para>
/// </summary>
public sealed class StationRelay : IDisposable
{
    /// <summary>Longest command accepted. SDS Studio's own are well under this.</summary>
    public const int MaxCommandLength = 128;
    private const int OutgoingCapacity = 256;
    /// <summary>A stored status this many poll intervals old is still current.</summary>
    private const int StatusFreshPolls = 2;

    /// <summary>
    /// Deliberately missing: menu (MNU/MSI/MSV/MSB), recording control (URC), quick keys, service types and STS.
    /// SDS Studio doesn't send them, so the station has no reason to pass them on. PSI is missing because its
    /// interval is one setting shared by the whole scanner.
    /// </summary>
    public static readonly IReadOnlySet<string> AllowedCommands = new HashSet<string>(StringComparer.Ordinal)
    {
        ScannerCommands.Model, ScannerCommands.Version, ScannerCommands.GetScannerInfo, ScannerCommands.Key,
        ScannerCommands.QuickSearchHold, ScannerCommands.JumpNumberTag, ScannerCommands.Next, ScannerCommands.Previous,
        ScannerCommands.GetList, ScannerCommands.Hold, ScannerCommands.Avoid, ScannerCommands.JumpMode,
        ScannerCommands.DateAndTime, ScannerCommands.LocationRange, ScannerCommands.AnalyzeStart,
        ScannerCommands.AnalyzePauseResume, ScannerCommands.GetWaterfallStatus, ScannerCommands.PushWaterfallFft,
        ScannerCommands.GetWaterfallFft,
    };

    private readonly StationScanner _scanner;
    private readonly Channel<RelayMessage> _outgoing = Channel.CreateBounded<RelayMessage>(
        new BoundedChannelOptions(OutgoingCapacity) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });
    private readonly object _lock = new();
    private ScannerClient? _client;
    private string? _lastStatus;
    private long _lastStatusAt;
    private string? _waterfallStop;   // the command that ends the waterfall this computer started
    private bool _disposed;

    internal StationRelay(StationScanner scanner)
    {
        _scanner = scanner;
        _scanner.ClientConnected += Attach;
        _scanner.ClientLost += OnClientLost;
        if (_scanner.Client is { } c) Attach(c);
    }

    /// <summary>Everything for the remote computer, in order.</summary>
    public ChannelReader<RelayMessage> Outgoing => _outgoing.Reader;

    internal bool WatchesWaterfall { get { lock (_lock) return _waterfallStop is not null; } }

    /// <summary>Checks one command, runs it, and queues the scanner's reply.</summary>
    public async Task<RelayOutcome> HandleAsync(string command, CancellationToken ct)
    {
        command = command.TrimEnd('\r', '\n');
        if (!IsAllowed(command))
        {
            Send(ScannerCommands.Error);
            return RelayOutcome.Refused;
        }
        if (_scanner.Client is not { } client)
        {
            SendError($"The station isn't connected to {_scanner.Config.DisplayName} right now.");
            return RelayOutcome.NotConnected;
        }

        var code = ScannerCommands.CodeOf(command);
        if (code == ScannerCommands.GetScannerInfo && FreshStatus() is { } status)
        {
            Send(status);
            return RelayOutcome.Answered;
        }
        if (code == ScannerCommands.PushWaterfallFft && !TrackWaterfall(command))
        {
            // Someone else is still watching: this computer stops getting lines, the scanner keeps sending.
            Send(ScannerCommands.Build(code, ScannerCommands.Ok));
            return RelayOutcome.Answered;
        }

        try
        {
            var reply = await client.SendAsync(command, ct: ct).ConfigureAwait(false);
            Send(reply.Raw);
            return RelayOutcome.Answered;
        }
        catch (TimeoutException) { return RelayOutcome.NoReply; }   // the remote program has its own time limit
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { return RelayOutcome.NoReply; }
        catch (Exception ex)
        {
            SendError($"The station lost contact with {_scanner.Config.DisplayName}: {ex.Message}");
            return RelayOutcome.NotConnected;
        }
    }

    internal static bool IsAllowed(string command)
    {
        if (command.Length is 0 or > MaxCommandLength || command.Any(c => c is < ' ' or > '~')) return false;
        var fields = command.Split(ScannerCommands.FieldSeparator);
        // Exact match: CodeOf() would also accept " mdl", which the scanner would not.
        if (!AllowedCommands.Contains(fields[0])) return false;
        // Raw data output streams binary and would garble every reply (see ScannerClient).
        return !(fields[0] == ScannerCommands.AnalyzeStart && fields.Skip(1).Any(f =>
            f.Trim().Equals(ScannerCommands.AnalyzeModes.RawDataOutput, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>Notes a waterfall start or stop. False = don't pass this stop on, another computer is watching.</summary>
    private bool TrackWaterfall(string command)
    {
        var fields = command.Split(ScannerCommands.FieldSeparator);
        if (fields.Length != 3) return true;
        var starting = fields[2] == ScannerCommands.Switch.On;
        lock (_lock)
            _waterfallStop = starting ? ScannerCommands.Build(fields[0], fields[1], ScannerCommands.Switch.Off) : null;
        return starting || !_scanner.AnotherRelayWatchesWaterfall(this);
    }

    private string? FreshStatus()
    {
        lock (_lock)
            return _lastStatus is not null
                   && Environment.TickCount64 - _lastStatusAt <= StatusFreshPolls * (long)_scanner.Config.PollIntervalMs
                ? _lastStatus : null;
    }

    private void Attach(ScannerClient client)
    {
        lock (_lock)
        {
            if (_disposed || ReferenceEquals(_client, client)) return;
            if (_client is not null) _client.ResponseReceived -= OnResponse;
            _client = client;
            client.ResponseReceived += OnResponse;
        }
    }

    private void OnClientLost()
    {
        lock (_lock)
        {
            if (_client is null) return;
            _client.ResponseReceived -= OnResponse;
            _client = null;
            _lastStatus = null;
            _waterfallStop = null;
        }
        SendError($"The station lost contact with {_scanner.Config.DisplayName}.");
    }

    private void OnResponse(ScannerResponse r, bool answered)
    {
        if (r.Command == ScannerCommands.GetScannerInfo && r.Xml is not null)
        {
            lock (_lock) { _lastStatus = r.Raw; _lastStatusAt = Environment.TickCount64; }
            return;
        }
        if (answered) return;   // goes to whoever asked
        if (r.Command == ScannerCommands.AnalyzeStart || (r.Command == ScannerCommands.PushWaterfallFft && WatchesWaterfall))
            Send(r.Raw);
    }

    private void Send(string raw) => _outgoing.Writer.TryWrite(new RelayMessage(raw + ScannerCommands.Terminator));
    private void SendError(string message) => _outgoing.Writer.TryWrite(new RelayMessage(message, IsError: true));

    /// <summary>Ends the relay. If this computer was the last one watching the waterfall, the waterfall is stopped too.</summary>
    public void Dispose()
    {
        string? stop;
        ScannerClient? client;
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
            (stop, client) = (_waterfallStop, _client);
            _waterfallStop = null;
            if (_client is not null) _client.ResponseReceived -= OnResponse;
            _client = null;
        }
        _scanner.ClientConnected -= Attach;
        _scanner.ClientLost -= OnClientLost;
        _scanner.RemoveRelay(this);
        _outgoing.Writer.TryComplete();
        if (stop is not null && client is not null && !_scanner.AnotherRelayWatchesWaterfall(this)) _ = StopWaterfallAsync(client, stop);
    }

    private async Task StopWaterfallAsync(ScannerClient client, string stop)
    {
        try { await client.SendAsync(stop).ConfigureAwait(false); }
        catch (TimeoutException) { /* the spec documents no reply to PWF */ }
        catch (Exception ex) { _scanner.RecordError($"Stopping the waterfall: {ex.Message}"); }
    }
}

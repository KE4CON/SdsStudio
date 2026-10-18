namespace SdsStudio.Protocol.Audio;

/// <summary>
/// One unit of media leaving the depacketizer, in sequence order. A lost packet is reported as a
/// concealment frame (<see cref="IsConcealment"/> = true, empty payload) whose
/// <see cref="SampleCount"/> is the best estimate of how much audio went missing, so playback and
/// recordings keep real-time length instead of jumping.
/// </summary>
public sealed record RtpFrame(ushort SequenceNumber, uint Timestamp, ReadOnlyMemory<byte> Payload, bool IsConcealment, int SampleCount);

/// <summary>Counters kept by <see cref="RtpDepacketizer"/>.</summary>
public sealed record RtpStatistics(
    long Received, long Delivered, long Lost, long Duplicates, long Late, long Reordered, long Resyncs,
    double JitterSamples);

/// <summary>
/// Small reorder/jitter buffer for an RTP audio stream (RFC 3550):
/// <list type="bullet">
/// <item>delivers packets strictly in sequence order, handling 16-bit sequence wrap-around;</item>
/// <item>holds up to <see cref="ReorderWindow"/> out-of-order packets waiting for a gap to fill;</item>
/// <item>declares the gap lost when the window overflows and emits concealment (silence) frames;</item>
/// <item>drops duplicates and packets that arrive after their slot was already played/concealed;</item>
/// <item>resynchronizes on a huge jump (sender restart / SSRC change);</item>
/// <item>computes RFC 3550 §6.4.1 inter-arrival jitter when arrival times are supplied.</item>
/// </list>
/// Not thread-safe: feed it from one receive loop.
/// </summary>
public sealed class RtpDepacketizer
{
    /// <summary>A forward jump larger than this many sequence numbers is treated as a stream restart.</summary>
    public const int ResyncThreshold = 1000;
    /// <summary>At most this many concealment frames are emitted for a single gap.</summary>
    public const int MaxConcealmentFrames = 50;
    /// <summary>Samples assumed per packet before any packet has been seen (40 ms at 8 kHz).</summary>
    public const int DefaultSamplesPerPacket = 320;

    private readonly Dictionary<ushort, RtpPacket> _pendingBySeq = new();
    private bool _started;
    private ushort _next;
    private uint? _ssrc;
    private int _lastPayloadSamples = DefaultSamplesPerPacket;
    private long _received, _delivered, _lost, _duplicates, _late, _reordered, _resyncs;
    // Jitter state (RFC 3550 A.8).
    private bool _haveTransit;
    private double _lastTransit;
    private double _jitter;

    public RtpDepacketizer(int reorderWindow = 4, int bytesPerSample = 1)
    {
        if (reorderWindow < 0) throw new ArgumentOutOfRangeException(nameof(reorderWindow));
        if (bytesPerSample < 1) throw new ArgumentOutOfRangeException(nameof(bytesPerSample));
        ReorderWindow = reorderWindow;
        BytesPerSample = bytesPerSample;
    }

    /// <summary>How many packets may be held while waiting for a missing one.</summary>
    public int ReorderWindow { get; }

    /// <summary>Payload bytes per audio sample (1 for G.711).</summary>
    public int BytesPerSample { get; }

    public RtpStatistics Statistics => new(_received, _delivered, _lost, _duplicates, _late, _reordered, _resyncs, _jitter);

    /// <summary>
    /// Accepts one packet and returns whatever can now be delivered in order (possibly nothing).
    /// <paramref name="arrivalTimeInClockUnits"/> is the receive time expressed in RTP clock units
    /// (e.g. seconds × 8000); pass null to skip jitter calculation.
    /// </summary>
    public IReadOnlyList<RtpFrame> Push(RtpPacket packet, double? arrivalTimeInClockUnits = null)
    {
        _received++;
        if (arrivalTimeInClockUnits is { } arrival) UpdateJitter(packet, arrival);

        var output = new List<RtpFrame>();
        if (!_started || (_ssrc is { } s && s != packet.Ssrc))
        {
            if (_started) Resync();
            _started = true;
            _ssrc = packet.Ssrc;
            _next = packet.SequenceNumber;
        }

        int distance = (short)(packet.SequenceNumber - _next);
        if (distance < 0)
        {
            if (-distance > ResyncThreshold) { Resync(); _next = packet.SequenceNumber; distance = 0; }
            else { _late++; return output; }
        }
        else if (distance > ResyncThreshold)
        {
            Resync();
            _next = packet.SequenceNumber;
            distance = 0;
        }

        if (distance == 0)
        {
            Deliver(packet, output);
            DrainContiguous(output);
        }
        else
        {
            if (_pendingBySeq.ContainsKey(packet.SequenceNumber)) { _duplicates++; return output; }
            _pendingBySeq[packet.SequenceNumber] = packet;
            _reordered++;
            if (_pendingBySeq.Count > ReorderWindow) ConcealUpToOldestPending(output);
        }
        return output;
    }

    /// <summary>Delivers everything still held (concealing gaps) — call when the stream stops.</summary>
    public IReadOnlyList<RtpFrame> Flush()
    {
        var output = new List<RtpFrame>();
        while (_pendingBySeq.Count > 0) ConcealUpToOldestPending(output);
        return output;
    }

    private void Deliver(RtpPacket packet, List<RtpFrame> output)
    {
        int samples = packet.Payload.Length / BytesPerSample;
        if (samples > 0) _lastPayloadSamples = samples;
        output.Add(new RtpFrame(packet.SequenceNumber, packet.Timestamp, packet.Payload, false, samples));
        _delivered++;
        _next = (ushort)(packet.SequenceNumber + 1);
    }

    private void DrainContiguous(List<RtpFrame> output)
    {
        while (_pendingBySeq.Remove(_next, out var p))
        {
            // It was counted as reordered when parked; it is now delivered in order.
            Deliver(p, output);
        }
    }

    private void ConcealUpToOldestPending(List<RtpFrame> output)
    {
        // Oldest pending = smallest forward distance from _next.
        ushort oldest = _pendingBySeq.Keys.MinBy(seq => (ushort)(seq - _next));
        int gap = (ushort)(oldest - _next);
        _lost += gap;
        int emit = Math.Min(gap, MaxConcealmentFrames);
        for (int i = 0; i < emit; i++)
        {
            output.Add(new RtpFrame((ushort)(_next + i), 0, ReadOnlyMemory<byte>.Empty, true, _lastPayloadSamples));
        }
        _next = oldest;
        DrainContiguous(output);
    }

    private void Resync()
    {
        _resyncs++;
        _pendingBySeq.Clear();
        _haveTransit = false;
    }

    private void UpdateJitter(RtpPacket packet, double arrival)
    {
        double transit = arrival - packet.Timestamp;
        if (_haveTransit)
        {
            double d = Math.Abs(transit - _lastTransit);
            _jitter += (d - _jitter) / 16.0;
        }
        _lastTransit = transit;
        _haveTransit = true;
    }
}

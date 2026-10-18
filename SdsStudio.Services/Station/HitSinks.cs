using System.Text;

namespace SdsStudio.Services.Station;

// Hit sinks use the shared SdsStudio.Services.IHitSink (also implemented by the SQLite
// ActivityStore, AlertEngine and MqttSink). Sinks given to StationHost (and each scanner's own CSV
// sink) are called from its background hit pump, never from the polling loop, so a slow or failing
// one can't stop scanners being polled. A sink added directly to a scanner's HitLogger.Sinks is
// different: HitLogger calls it SYNCHRONOUSLY on the polling loop (catching exceptions). LiveSession
// registers AlertEngine that way so rules can fire at hit start; AlertEngine therefore only matches
// rules there and starts every network send with Task.Run.

/// <summary>A hit plus which station scanner heard it.</summary>
public sealed record StationHit(string ScannerId, string ScannerName, Hit Hit);

/// <summary>Appends hits to a CSV file (header written when the file is created).</summary>
public sealed class CsvHitSink(string path) : IHitSink
{
    private readonly object _lock = new();

    public string Path { get; } = path;

    public void OnHitEnded(Hit hit)
    {
        lock (_lock)
        {
            var exists = File.Exists(Path);
            File.AppendAllText(Path, (exists ? "" : Hit.CsvHeader + "\n") + hit.ToCsv() + "\n", Encoding.UTF8);
        }
    }
}

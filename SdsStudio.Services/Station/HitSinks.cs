using System.Text;

namespace SdsStudio.Services.Station;

// Hit sinks use the shared SdsStudio.Services.IHitSink (also implemented by the SQLite
// ActivityStore, AlertEngine and MqttSink). The station calls OnHitEnded from its background hit
// pump — never from the polling loop — so a slow or failing sink can't stop scanners being polled.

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

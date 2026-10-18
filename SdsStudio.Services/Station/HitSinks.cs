using System.Text;

namespace SdsStudio.Services.Station;

/// <summary>
/// Somewhere finished hits are sent (CSV file, SQLite activity store, MQTT, …). Called from the
/// station's background hit pump — never from the polling loop — so a slow or failing sink can't
/// stop scanners being polled. Implementations may throw; the station records the error and moves on.
/// </summary>
public interface IHitSink
{
    Task WriteAsync(Hit hit, CancellationToken ct);
}

/// <summary>A hit plus which station scanner heard it.</summary>
public sealed record StationHit(string ScannerId, string ScannerName, Hit Hit);

/// <summary>Appends hits to a CSV file (header written when the file is created).</summary>
public sealed class CsvHitSink(string path) : IHitSink
{
    private readonly SemaphoreSlim _lock = new(1, 1);

    public string Path { get; } = path;

    public async Task WriteAsync(Hit hit, CancellationToken ct)
    {
        await _lock.WaitAsync(ct);
        try
        {
            var exists = File.Exists(Path);
            await File.AppendAllTextAsync(Path, (exists ? "" : Hit.CsvHeader + "\n") + hit.ToCsv() + "\n", Encoding.UTF8, ct);
        }
        finally { _lock.Release(); }
    }
}

using SdsStudio.Services;
using SdsStudio.Services.Activity;
using SdsStudio.Services.Settings;

namespace SdsStudio.Desktop.Preview;

/// <summary>
/// DEVELOPER-ONLY made-up activity history for the guide pictures (screenshot mode's --example-activity).
/// Fills the activity database of the THROW-AWAY settings with 220 invented hits over the last 7 days on
/// three invented systems, a few transcripts, one short silent recording and one unit name. The same
/// seed gives the same hits every time; only their dates follow today's date, so "Last 7 days" always
/// shows them. Never used outside screenshot mode, and never on real data.
/// </summary>
public static class ExampleActivity
{
    private const int Seed = 2026;
    public const int HitCount = 220;
    private const string FavoritesList = "Sample";
    private const string ScannerName = "SDS200";

    /// <summary>One invented channel or talkgroup, how many hits it gets, and its unit IDs (none = no unit ID).</summary>
    private sealed record Channel(string System, string Department, string Name, string Frequency, string Tgid,
        string ServiceType, int Hits, int[] Units);

    private static readonly int[] FireUnits = Enumerable.Range(4500, 13).ToArray();
    private static readonly int[] EmsUnits = Enumerable.Range(4600, 7).ToArray();
    private static readonly int[] SheriffUnits = { 7105, 7108, 7112, 7115, 7120, 7123, 7124 };

    private static readonly Channel[] Channels =
    {
        new("Sample P25", "Fire", "Fire Dispatch", "", "1201", "Fire Dispatch", 52, FireUnits),
        new("Sample P25", "Sheriff", "Sheriff Dispatch", "", "2101", "Law Dispatch", 41, SheriffUnits),
        new("Sample P25", "EMS", "EMS Dispatch", "", "1301", "EMS Dispatch", 35, EmsUnits),
        new("Sample County", "City Police", "City PD Dispatch", "154.4150MHz", "", "Law Dispatch", 25, Array.Empty<int>()),
        new("State Police VHF", "District 2", "District 2 Dispatch", "155.4750MHz", "", "Law Dispatch", 18, Array.Empty<int>()),
        new("Sample P25", "Public Works", "Highway Dept", "", "3401", "Public Works", 16, Array.Empty<int>()),
        new("Sample P25", "Sheriff", "Sheriff Tac 1", "", "2105", "Law Tac", 12, SheriffUnits),
        new("Sample P25", "Fire", "Fire Tac 2", "", "1203", "Fire-Tac", 10, FireUnits),
        new("Sample County", "City Police", "City PD Car-to-Car", "155.5800MHz", "", "Law Talk", 8, Array.Empty<int>()),
        new("Sample County", "Schools", "School Buses", "151.1300MHz", "", "Schools", 3, Array.Empty<int>()),
    };

    private static readonly string[] Transcripts =
    {
        "Engine 3, Medic 3, respond to a report of smoke in the building, 400 block of Oak Street.",
        "County, 7112, I'll be out on a traffic stop, Route 14 at Main.",
        "All units, be advised, the north lot is closed for paving until 3 p.m.",
    };

    private static readonly Dictionary<string, string> UnitNames = new()
    {
        ["Fire"] = "Engine 3", ["EMS"] = "Medic 3", ["Sheriff"] = "Deputy 12",
    };

    /// <summary>Relative weight of each hour of the day (busier in the daytime).</summary>
    private static readonly int[] HourWeights = { 3, 4, 4, 2, 3, 4, 2, 5, 10, 12, 8, 4, 8, 8, 8, 8, 4, 6, 8, 8, 3, 2, 2, 4 };

    /// <summary>Writes the example history into <paramref name="settings"/>' activity database and recordings folder.</summary>
    public static void Fill(AppSettings settings, DateTime now)
    {
        // Never mix invented hits into someone's real history: only a database that does not exist yet.
        var database = settings.Activity.ResolveDatabasePath();
        if (File.Exists(database))
            throw new InvalidOperationException($"Example activity is only added to a new, empty database; {database} already exists.");
        var hits = Build(now, settings.Audio.EffectiveRecordingsFolder);
        foreach (var path in hits.Select(h => h.RecordingPath).OfType<string>())
            WriteSilentWav(path);
        using var store = new ActivityStore(settings.Activity);
        Task.Run(async () =>
        {
            await store.InsertManyAsync(hits).ConfigureAwait(false);
            // Name the most-heard unit, so a named row is at the top of the Unit names tab.
            var top = hits.Where(h => h.UnitId is not null).GroupBy(h => (h.Department, Unit: h.UnitId!.Value))
                .OrderByDescending(g => g.Count()).ThenBy(g => g.Key.Unit).First().Key;
            await store.SetUnitNameAsync("Sample P25", top.Unit, UnitNames.GetValueOrDefault(top.Department, "Unit 1")).ConfigureAwait(false);
        }).GetAwaiter().GetResult();
    }

    /// <summary>The invented hits, newest a few minutes before <paramref name="now"/>.</summary>
    public static IReadOnlyList<Hit> Build(DateTime now, string recordingsFolder)
    {
        // Two generators: the times depend on today's date and time, everything else must not.
        var random = new Random(Seed);
        var clock = new Random(Seed + 1);
        var hourTotal = HourWeights.Sum();
        var newest = now.AddMinutes(-3);
        var hits = new List<Hit>(HitCount);
        foreach (var ch in Channels)
        {
            for (var i = 0; i < ch.Hits; i++)
            {
                var start = PickTime(clock, newest, hourTotal);
                var seconds = 2 + random.Next(22);
                int? unit = ch.Units.Length > 0 && random.Next(4) > 0 ? ch.Units[random.Next(ch.Units.Length)] : null;
                hits.Add(new Hit(start, start.AddSeconds(seconds), FavoritesList, ch.System, ch.Department, ch.Name,
                    ch.Frequency, ch.Tgid, ch.ServiceType) { UnitId = unit, ScannerName = ScannerName });
            }
        }
        // The newest hit is a conventional one with a recording and a transcript, so the Hits tab's first
        // row shows everything beside it; the next hits get the other transcripts.
        var first = hits.FindIndex(h => h.System == "State Police VHF");
        hits[first] = hits[first] with { Start = newest, End = newest.AddSeconds(9) };
        hits.Sort((a, b) => b.Start.CompareTo(a.Start));
        var recorded = 0;
        for (var i = 0; i < Transcripts.Length; i++)
        {
            var index = i == 0 ? recorded : hits.FindIndex(recorded + 1, h => h.Transcript is null && h.System != "State Police VHF");
            if (index < 0) continue;
            var hit = hits[index];
            hits[index] = hit with
            {
                Transcript = Transcripts[i],
                RecordingPath = i == 0 ? Path.Combine(recordingsFolder, $"{hit.Start:yyyyMMdd-HHmmss}-example.wav") : null,
            };
        }
        return hits;
    }

    private static DateTime PickTime(Random random, DateTime newest, int hourTotal)
    {
        while (true)
        {
            var roll = random.Next(hourTotal);
            var hour = 0;
            while (roll >= HourWeights[hour]) roll -= HourWeights[hour++];
            var time = newest.Date.AddDays(-random.Next(7)).AddHours(hour).AddSeconds(random.Next(3600));
            if (time <= newest && time > newest.AddDays(-7)) return time;
        }
    }

    /// <summary>One second of 8 kHz, 16-bit mono silence — enough for the Play button to be offered.</summary>
    private static void WriteSilentWav(string path)
    {
        const int sampleRate = 8000, bytesPerSample = 2, dataBytes = sampleRate * bytesPerSample;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var w = new BinaryWriter(File.Create(path));
        w.Write("RIFF"u8); w.Write(36 + dataBytes); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(sampleRate); w.Write(sampleRate * bytesPerSample); w.Write((short)bytesPerSample); w.Write((short)16);
        w.Write("data"u8); w.Write(dataBytes); w.Write(new byte[dataBytes]);
    }
}

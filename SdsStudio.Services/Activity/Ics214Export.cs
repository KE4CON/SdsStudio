using SdsStudio.Core.Import;

namespace SdsStudio.Services.Activity;

/// <summary>
/// The activity-log side of the ICS 214 export: reads every hit matching a filter from the
/// <see cref="ActivityStore"/> and hands them to <see cref="Ics214"/> (Core), which owns the form's
/// layout and the hit → "Notable Activities" wording. Shared by the desktop Activity tab and
/// <c>sds export-ics214</c>.
/// </summary>
public static class Ics214Export
{
    /// <summary>Hits are read from the store this many at a time.</summary>
    public const int ReadPageSize = 5000;

    public static Ics214Hit ToIcs214Hit(StoredHit h) =>
        new(h.Start, h.Duration, h.System, h.Department, h.Channel, h.Frequency, h.Tgid, h.Hit.Transcript);

    /// <summary>Every hit matching <paramref name="query"/> (its Page/PageSize are ignored), oldest first.</summary>
    public static async Task<IReadOnlyList<StoredHit>> LoadHitsAsync(ActivityStore store, HitQuery query, CancellationToken ct = default)
    {
        var all = new List<StoredHit>();
        for (int page = 0; ; page++)
        {
            ct.ThrowIfCancellationRequested();
            var result = await store.SearchAsync(query with { Page = page, PageSize = ReadPageSize }, ct).ConfigureAwait(false);
            all.AddRange(result.Items);
            if (result.Items.Count < ReadPageSize || all.Count >= result.TotalCount) break;
        }
        all.Reverse(); // SearchAsync is newest first
        return all;
    }

    /// <summary>Block 7 rows for every hit matching <paramref name="query"/>.</summary>
    public static async Task<IReadOnlyList<Ics214Entry>> BuildEntriesAsync(
        ActivityStore store, HitQuery query, Ics214Options options, CancellationToken ct = default)
    {
        var hits = await LoadHitsAsync(store, query, ct).ConfigureAwait(false);
        return Ics214.BuildEntries(hits.Select(ToIcs214Hit), options);
    }
}

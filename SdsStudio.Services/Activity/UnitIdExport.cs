using System.Globalization;

using SdsStudio.Core.Favorites;
using SdsStudio.Core.Hpd;
using SdsStudio.Core.Import;

namespace SdsStudio.Services.Activity;

/// <summary>
/// Typed view over a [UnitIds] record. Column layout from the SDS Series File Specification v2.00:
/// <c>UnitIds  Reserve  Reserve  NameTag  UnitID  AlertTone  AlertVolume  AlertColor  AlertPattern</c>.
/// Values: Unit ID 1-16777215; Alert Tone Off/1-9; Alert Volume Auto/1-15;
/// Alert Color Off/Blue/Red/Magenta/Green/Cyan/Yellow/White; Alert Pattern On/Slow Blink/Fast Blink.
/// Columns are read/written in place, so unknown trailing columns survive.
/// </summary>
public sealed class UnitIdRecord
{
    public const string Keyword = "UnitIds";
    public const string DefaultAlertTone = "Off";
    public const string DefaultAlertVolume = "Auto";
    public const string DefaultAlertColor = "Off";
    public const string DefaultAlertPattern = "On";

    private const int NameColumn = 2, UnitIdColumn = 3, ToneColumn = 4, VolumeColumn = 5, ColorColumn = 6, PatternColumn = 7;

    public UnitIdRecord(HpdRecord record)
    {
        if (record.Keyword != Keyword) throw new ArgumentException($"Not a {Keyword} record: {record.Keyword}", nameof(record));
        Record = record;
    }

    public HpdRecord Record { get; }
    public string Name { get => Record.Get(NameColumn); set => Record.Set(NameColumn, value); }
    public int? UnitId
    {
        get => int.TryParse(Record.Get(UnitIdColumn), NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? v : null;
        set => Record.Set(UnitIdColumn, value?.ToString(CultureInfo.InvariantCulture) ?? "");
    }
    public string AlertTone { get => Record.Get(ToneColumn); set => Record.Set(ToneColumn, value); }
    public string AlertVolume { get => Record.Get(VolumeColumn); set => Record.Set(VolumeColumn, value); }
    public string AlertColor { get => Record.Get(ColorColumn); set => Record.Set(ColorColumn, value); }
    public string AlertPattern { get => Record.Get(PatternColumn); set => Record.Set(PatternColumn, value); }

    /// <summary>A new record with the alert columns off (both Reserve columns empty, as the spec shows).</summary>
    public static UnitIdRecord Create(string name, int unitId) => new(new HpdRecord(Keyword, new[]
    {
        "", "", name, unitId.ToString(CultureInfo.InvariantCulture),
        DefaultAlertTone, DefaultAlertVolume, DefaultAlertColor, DefaultAlertPattern,
    }));
}

/// <summary>Writes named units into a trunked system of a favorites list as [UnitIds] records.</summary>
public static class UnitIdExport
{
    /// <summary>Longest name tag kept (same 64-character limit the scanner reports for names).</summary>
    public const int MaxNameLength = Core.Validation.Validator.MaxNameLength;

    /// <summary>Existing [UnitIds] records directly under a trunked system.</summary>
    public static IReadOnlyList<UnitIdRecord> ReadUnitIds(TrunkSystem trunk) =>
        trunk.RawChildren.Where(r => r.Keyword == UnitIdRecord.Keyword).Select(r => new UnitIdRecord(r)).ToList();

    /// <summary>
    /// Adds or renames [UnitIds] records for <paramref name="units"/>. An existing record for the same
    /// unit ID gets its Name Tag column updated in place (its alert settings are kept). New records go
    /// after the last existing [UnitIds] record, or else right after the system line and before its
    /// first site / department. The spec does not state where UnitIds lines belong in a favorites file;
    /// this placement (child of the Trunk line) is unverified against Sentinel output.
    /// Units with an empty name or an ID outside 1-16777215 are skipped.
    /// Returns the number of records added or renamed.
    /// </summary>
    public static int Export(TrunkSystem trunk, IEnumerable<UnitName> units)
    {
        var existing = ReadUnitIds(trunk).Where(u => u.UnitId is not null)
            .GroupBy(u => u.UnitId!.Value).ToDictionary(g => g.Key, g => g.First());
        var changed = 0;
        foreach (var unit in units)
        {
            if (unit.UnitId is < 1 or > UnitIdParser.MaxUnitId) continue;
            var name = CleanName(unit.Name);
            if (name.Length == 0) continue;
            if (existing.TryGetValue(unit.UnitId, out var rec))
            {
                if (rec.Name == name) continue;
                rec.Name = name;
                changed++;
                continue;
            }
            var created = UnitIdRecord.Create(name, unit.UnitId);
            trunk.Children.Insert(InsertIndex(trunk), created.Record);
            existing[unit.UnitId] = created;
            changed++;
        }
        return changed;
    }

    /// <summary>Exports every unit named in the store for <paramref name="systemName"/> into <paramref name="trunk"/>.</summary>
    public static async Task<int> ExportAsync(ActivityStore store, string systemName, TrunkSystem trunk, CancellationToken ct = default) =>
        Export(trunk, await store.GetUnitNamesAsync(systemName, ct).ConfigureAwait(false));

    private static int InsertIndex(TrunkSystem trunk)
    {
        var lastUnit = trunk.Children.FindLastIndex(c => c is HpdRecord { Keyword: UnitIdRecord.Keyword });
        if (lastUnit >= 0) return lastUnit + 1;
        var firstNode = trunk.Children.FindIndex(c => c is HpdNode);
        return firstNode >= 0 ? firstNode : trunk.Children.Count;
    }

    /// <summary>
    /// A name tag the scanner can store: the spec's Name Tag is an "ASCII character string", so this uses
    /// the importers' cleaner (<see cref="ImportText.CleanName"/>) — accents folded, anything else outside
    /// printable ASCII 0x20-0x7E becomes '?', tabs/line breaks (which would corrupt the tab-separated
    /// file) and runs of whitespace become one space — and cuts the result to 64 characters. The output
    /// always passes the Validator's name rule.
    /// </summary>
    public static string CleanName(string? name) => ImportText.CleanName(name);
}

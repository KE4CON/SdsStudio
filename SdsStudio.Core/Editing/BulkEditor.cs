using SdsStudio.Core.Favorites;

namespace SdsStudio.Core.Editing;

/// <summary>The channel/talkgroup settings that can be changed on many items at once.</summary>
public enum BulkField
{
    ServiceType,
    Delay,
    Avoid,
    Priority,
    VolumeOffset,
    AlertTone,
    AlertVolume,
    AlertColor,
    AlertPattern,
    /// <summary>C-Freq only.</summary>
    Attenuator,
    /// <summary>TGID only.</summary>
    AudioType,
    /// <summary>TGID only.</summary>
    TdmaSlot,
    /// <summary>C-Freq only.</summary>
    Modulation,
}

public enum BulkItemStatus
{
    /// <summary>The column was rewritten with the new value.</summary>
    Changed,
    /// <summary>The item already had that value; its line was not touched.</summary>
    Unchanged,
    /// <summary>The setting doesn't exist on this kind of item (e.g. Attenuator on a talkgroup).</summary>
    NotApplicable,
    /// <summary>Nothing was applied because the value is not allowed by the spec.</summary>
    Rejected,
}

public sealed record BulkItemResult(HpdNode Node, BulkItemStatus Status, string? OldValue, string? NewValue, string Message);

public sealed record BulkEditResult(string FieldLabel, string Value, bool ValueAccepted, string? Error, IReadOnlyList<BulkItemResult> Items)
{
    public int ChangedCount => Items.Count(i => i.Status == BulkItemStatus.Changed);
    public int UnchangedCount => Items.Count(i => i.Status == BulkItemStatus.Unchanged);
    public int NotApplicableCount => Items.Count(i => i.Status == BulkItemStatus.NotApplicable);

    /// <summary>Human-readable summary, suitable as an undo description.</summary>
    public string Description => !ValueAccepted
        ? $"{FieldLabel}: {Error}"
        : $"Set {FieldLabel} to {Value} on {NodeTree.Count(ChangedCount, "item", "items")}";
}

/// <summary>
/// Applies one setting to many channels (C-Freq) and talkgroups (TGID) at once. The value is
/// checked against the spec's allowed set first (<see cref="SpecValues"/>); if it isn't
/// allowed, nothing is changed. Only the one column is written, in place — every other column
/// of every line is left exactly as it was, and lines that already hold the value aren't touched.
/// </summary>
public static class BulkEditor
{
    public static string Label(BulkField field) => field switch
    {
        BulkField.ServiceType => "Service Type",
        BulkField.Delay => "Delay",
        BulkField.Avoid => "Avoid",
        BulkField.Priority => "Priority",
        BulkField.VolumeOffset => "Volume Offset",
        BulkField.AlertTone => "Alert Tone",
        BulkField.AlertVolume => "Alert Volume",
        BulkField.AlertColor => "Alert Light Color",
        BulkField.AlertPattern => "Alert Light Pattern",
        BulkField.Attenuator => "Attenuator",
        BulkField.AudioType => "Audio Type",
        BulkField.TdmaSlot => "TDMA Slot",
        BulkField.Modulation => "Modulation",
        _ => field.ToString(),
    };

    /// <summary>
    /// The values the spec allows for a field, in file spelling. Service Type lists the IDs
    /// named on the spec's "Service Type" sheet (see <see cref="TryNormalize"/>).
    /// </summary>
    public static IReadOnlyList<string> AllowedValues(BulkField field) => field switch
    {
        BulkField.ServiceType => ServiceTypes.All.Keys.OrderBy(k => k).Select(k => k.ToString()).ToList(),
        BulkField.Delay => SpecValues.Delays,
        BulkField.Avoid or BulkField.Priority or BulkField.Attenuator => SpecValues.OnOff,
        BulkField.VolumeOffset => SpecValues.VolumeOffsets,
        BulkField.AlertTone => SpecValues.AlertTones,
        BulkField.AlertVolume => SpecValues.AlertVolumes,
        BulkField.AlertColor => SpecValues.AlertColors,
        BulkField.AlertPattern => SpecValues.AlertPatterns,
        BulkField.AudioType => SpecValues.AudioTypes,
        BulkField.TdmaSlot => SpecValues.TdmaSlots,
        BulkField.Modulation => SpecValues.ConventionalModulations,
        _ => Array.Empty<string>(),
    };

    /// <summary>
    /// Converts user input to the exact file value, or explains why it isn't allowed.
    /// Case and surrounding spaces are ignored; a volume offset may be written "+2".
    /// Service Type accepts an ID or a name. The spec's parameter line says "1-37,208-218",
    /// but its "Service Type" sheet marks 5, 10, 18, 19, 27, 28, 35 and 36 as "non" and stops at
    /// 217, so only the IDs the sheet actually names are offered for bulk edit.
    /// </summary>
    public static bool TryNormalize(BulkField field, string? input, out string value, out string error)
    {
        value = ""; error = "";
        var t = (input ?? "").Trim();
        if (field == BulkField.ServiceType)
        {
            var id = int.TryParse(t, out var n) ? (ServiceTypes.All.ContainsKey(n) ? n.ToString() : null) : ServiceTypes.IdOf(t);
            if (id is null)
            {
                error = $"'{t}' is not a service type on the spec's Service Type sheet.";
                return false;
            }
            value = id;
            return true;
        }
        if (field == BulkField.VolumeOffset && t.StartsWith('+')) t = t[1..];
        var allowed = AllowedValues(field);
        var match = SpecValues.Match(allowed, t);
        if (match is null)
        {
            error = $"'{t}' is not allowed for {Label(field)}; use one of: {string.Join(", ", allowed)}.";
            return false;
        }
        value = match;
        return true;
    }

    /// <summary>Applies <paramref name="value"/> to <paramref name="field"/> on every item.</summary>
    public static BulkEditResult Apply(IEnumerable<ChannelNode> items, BulkField field, string? value)
    {
        var list = items.Distinct().ToList();
        var label = Label(field);
        if (!TryNormalize(field, value, out var fileValue, out var error))
        {
            var rejected = list.Select(n => new BulkItemResult(n, BulkItemStatus.Rejected, null, null, error)).ToList();
            return new BulkEditResult(label, (value ?? "").Trim(), false, error, rejected);
        }

        var results = new List<BulkItemResult>(list.Count);
        foreach (var node in list)
        {
            var accessor = Accessor(node, field);
            if (accessor is null)
            {
                results.Add(new(node, BulkItemStatus.NotApplicable, null, null,
                    $"{NodeTree.KindName(node)} '{node.Name}' has no {label} setting."));
                continue;
            }
            var (get, set) = accessor.Value;
            var old = get();
            if (string.Equals(old, fileValue, StringComparison.Ordinal))
            {
                results.Add(new(node, BulkItemStatus.Unchanged, old, fileValue, $"'{node.Name}' already has {label} {fileValue}."));
                continue;
            }
            set(fileValue);
            results.Add(new(node, BulkItemStatus.Changed, old, fileValue, $"'{node.Name}': {label} {Show(old)} → {fileValue}."));
        }
        return new BulkEditResult(label, fileValue, true, null, results);
    }

    /// <summary>
    /// Avoids or un-avoids systems, departments, sites, channels and talkgroups (the Avoid
    /// column is common to all of them). Site frequencies are skipped: their Avoid column is
    /// "Reserve(Avoid)" in the spec, always Off.
    /// </summary>
    public static BulkEditResult SetAvoid(IEnumerable<HpdNode> nodes, bool avoid)
    {
        var value = avoid ? SpecValues.On : SpecValues.Off;
        var label = Label(BulkField.Avoid);
        var results = new List<BulkItemResult>();
        foreach (var node in nodes.Distinct())
        {
            if (node is SiteFrequency)
            {
                results.Add(new(node, BulkItemStatus.NotApplicable, null, null, "Site frequencies have no Avoid setting (the column is reserved)."));
                continue;
            }
            var old = node.Avoid ? SpecValues.On : SpecValues.Off;
            if (old == value)
            {
                results.Add(new(node, BulkItemStatus.Unchanged, old, value, $"'{node.Name}' already has Avoid {value}."));
                continue;
            }
            node.Avoid = avoid;
            results.Add(new(node, BulkItemStatus.Changed, old, value, $"'{node.Name}': Avoid {old} → {value}."));
        }
        return new BulkEditResult(label, value, true, null, results);
    }

    private static string Show(string v) => v.Length == 0 ? "(blank)" : v;

    private static string OnOff(bool b) => b ? SpecValues.On : SpecValues.Off;

    /// <summary>Getter/setter for one column of one item; null when the item has no such column.</summary>
    private static (Func<string> Get, Action<string> Set)? Accessor(ChannelNode node, BulkField field)
    {
        var c = node as ConventionalChannel;
        var t = node as Talkgroup;
        return field switch
        {
            BulkField.ServiceType => (() => node.FuncTagId, v => node.FuncTagId = v),
            BulkField.Delay => (() => node.Delay, v => node.Delay = v),
            BulkField.Avoid => (() => OnOff(node.Avoid), v => node.Avoid = v == SpecValues.On),
            BulkField.Priority => (() => OnOff(node.Priority), v => node.Priority = v == SpecValues.On),
            BulkField.VolumeOffset when c is not null => (() => c.VolumeOffset, v => c.VolumeOffset = v),
            BulkField.VolumeOffset when t is not null => (() => t.VolumeOffset, v => t.VolumeOffset = v),
            BulkField.AlertTone when c is not null => (() => c.AlertTone, v => c.AlertTone = v),
            BulkField.AlertTone when t is not null => (() => t.AlertTone, v => t.AlertTone = v),
            BulkField.AlertVolume when c is not null => (() => c.AlertVolume, v => c.AlertVolume = v),
            BulkField.AlertVolume when t is not null => (() => t.AlertVolume, v => t.AlertVolume = v),
            BulkField.AlertColor when c is not null => (() => c.AlertColor, v => c.AlertColor = v),
            BulkField.AlertColor when t is not null => (() => t.AlertColor, v => t.AlertColor = v),
            BulkField.AlertPattern when c is not null => (() => c.AlertPattern, v => c.AlertPattern = v),
            BulkField.AlertPattern when t is not null => (() => t.AlertPattern, v => t.AlertPattern = v),
            BulkField.Attenuator when c is not null => (() => OnOff(c.Attenuator), v => c.Attenuator = v == SpecValues.On),
            BulkField.Modulation when c is not null => (() => c.Modulation, v => c.Modulation = v),
            BulkField.AudioType when t is not null => (() => t.AudioType, v => t.AudioType = v),
            BulkField.TdmaSlot when t is not null => (() => t.TdmaSlot, v => t.TdmaSlot = v),
            _ => null,
        };
    }
}

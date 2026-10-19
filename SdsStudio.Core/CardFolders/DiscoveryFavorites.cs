using SdsStudio.Core.Favorites;
using SdsStudio.Core.Import;

namespace SdsStudio.Core.CardFolders;

/// <summary>
/// Adds discovered channels / talkgroups to a department of a favorites list. New records are made
/// with the same factories every other importer uses (<see cref="ConventionalChannel.Create"/>,
/// <see cref="Talkgroup.Create"/>), so the columns are the spec's defaults; only frequency,
/// modulation, Audio Option (C-Freq) or TGID and audio type (TGID), and the name are filled in.
/// Items already in the department are skipped, never duplicated.
/// </summary>
public static class DiscoveryFavorites
{
    /// <summary>C-Freq Modulation values in the spec's favorites format.</summary>
    public static readonly IReadOnlySet<string> ChannelModulations =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "AUTO", "AM", "NFM", "FM", "WFM", "FMB" };

    /// <summary>TGID Audio Type values (ALL / ANALOG / DIGITAL).</summary>
    public static readonly IReadOnlySet<string> TalkgroupAudioTypes =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "ALL", "ANALOG", "DIGITAL" };

    /// <summary>Name for a new channel: the database name the scanner logged, else "Disc 154.4150".</summary>
    public static string NameFor(DiscoveryItem item) =>
        item.Name.Length > 0 ? item.Name
        : item.Kind == DiscoveryKind.Conventional ? $"Disc {(item.FrequencyHz is { } hz ? Frequency.FormatMHz(hz) : "?")}"
        : $"Disc TG {item.Tgid}";

    /// <summary>Adds conventional items to <paramref name="group"/>; trunk items are skipped with a reason.</summary>
    public static ImportReport AddChannels(ChannelGroup group, IEnumerable<DiscoveryItem> items)
    {
        var report = new ImportReport();
        foreach (var item in items)
        {
            if (item.Kind != DiscoveryKind.Conventional) { report.Skip(null, $"{item.Display}: a talkgroup can't go in a conventional department."); continue; }
            if (item.FrequencyHz is not { } hz) { report.Skip(null, $"{item.Display}: no frequency."); continue; }

            var audio = item.Tone.FavoritesAudioOption;
            if (audio is null)
            {
                report.Warn(null, $"{item.Display}: {item.Tone.Display} can't be written as a favorites Audio Option, so the channel was added with no tone (it will open on any signal).");
                audio = "";
            }
            if (item.Tone.ToneLockout)
                report.Note(null, $"{item.Display}: the scanner had this tone set to lock out (L/O); favorites lists have no lock-out column, so it was added as a normal tone.");

            if (group.Channels.Any(c => c.FrequencyHz == hz && string.Equals(c.AudioOption, audio, StringComparison.OrdinalIgnoreCase)))
            {
                report.Skip(null, $"{item.Display} {item.Tone.Display}: already in \"{group.Name}\".");
                continue;
            }

            var modulation = ChannelModulations.Contains(item.Modulation) ? item.Modulation.ToUpperInvariant() : "AUTO";
            if (item.Modulation.Length > 0 && modulation == "AUTO" && !item.Modulation.Equals("AUTO", StringComparison.OrdinalIgnoreCase))
                report.Warn(null, $"{item.Display}: modulation \"{item.Modulation}\" isn't a favorites value; AUTO was used.");
            var channel = group.AddChannel(NameFor(item), hz, modulation);
            channel.AudioOption = audio;
            if (!Frequency.InSdsCoverage(hz))
                report.Warn(null, $"{item.Display}: outside the SDS100/SDS200 receive range.");
            report.CountAdded();
        }
        return report;
    }

    /// <summary>Adds trunk items to <paramref name="group"/>; conventional items are skipped with a reason.</summary>
    public static ImportReport AddTalkgroups(TalkgroupGroup group, IEnumerable<DiscoveryItem> items)
    {
        var report = new ImportReport();
        foreach (var item in items)
        {
            if (item.Kind != DiscoveryKind.Trunk) { report.Skip(null, $"{item.Display}: a frequency can't go in a talkgroup department."); continue; }
            var tgid = item.Tgid.Trim();
            if (tgid.Length == 0) { report.Skip(null, "A talkgroup with no TGID."); continue; }
            if (group.Talkgroups.Any(t => string.Equals(t.Tgid.Trim(), tgid, StringComparison.OrdinalIgnoreCase)))
            {
                report.Skip(null, $"TGID {tgid}: already in \"{group.Name}\".");
                continue;
            }
            var talkgroup = group.AddTalkgroup(NameFor(item), tgid);
            if (TalkgroupAudioTypes.Contains(item.AudioMode)) talkgroup.AudioType = item.AudioMode.ToUpperInvariant();
            report.CountAdded();
        }
        return report;
    }
}

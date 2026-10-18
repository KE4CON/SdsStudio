using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using SdsStudio.Core.Favorites;
using SdsStudio.Services.Activity;

namespace SdsStudio.Desktop.ViewModels;

/// <summary>Plain-English formatting shared by the Activity tab's rows and charts.</summary>
public static class ActivityFormat
{
    /// <summary>"8 s", "2 min 05 s", "3 h 12 min".</summary>
    public static string Duration(TimeSpan t)
    {
        if (t.TotalSeconds < 60) return $"{Math.Round(t.TotalSeconds):0} s";
        if (t.TotalMinutes < 60) return $"{(int)t.TotalMinutes} min {t.Seconds:00} s";
        return $"{(int)t.TotalHours} h {t.Minutes:00} min";
    }

    /// <summary>Compact duration for narrow chart columns: "45s", "12m", "3.2h".</summary>
    public static string ShortDuration(TimeSpan t) =>
        t.TotalSeconds < 60 ? $"{Math.Round(t.TotalSeconds):0}s"
        : t.TotalMinutes < 60 ? $"{Math.Round(t.TotalMinutes):0}m"
        : $"{t.TotalHours:0.#}h";

    /// <summary>"1 hit" / "42 hits".</summary>
    public static string Hits(int n) => n == 1 ? "1 hit" : $"{n.ToString("N0", CultureInfo.CurrentCulture)} hits";

    public static string When(DateTime t) => t.ToString("ddd MMM d  HH:mm:ss", CultureInfo.CurrentCulture);

    public static string FileSize(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} bytes",
        < 1024 * 1024 => $"{bytes / 1024.0:0.0} KB",
        < 1024L * 1024 * 1024 => $"{bytes / (1024.0 * 1024):0.0} MB",
        _ => $"{bytes / (1024.0 * 1024 * 1024):0.00} GB",
    };

    /// <summary>Frequency trimmed of the scanner's trailing zeros ("154.4150MHz" → "154.415 MHz").</summary>
    public static string Frequency(string f)
    {
        var t = (f ?? "").Trim();
        if (Services.Alerts.AlertPattern.TryMHz(t, out var mhz) && mhz > 0)
            return mhz.ToString("0.0000", CultureInfo.InvariantCulture).TrimEnd('0').TrimEnd('.') + " MHz";
        return t;
    }

    /// <summary>"TGID 1201" for talkgroups, the frequency for conventional channels.</summary>
    public static string FrequencyOrTgid(string frequency, string tgid) =>
        string.IsNullOrWhiteSpace(tgid) ? Frequency(frequency) : $"TGID {tgid.Trim()}";
}

/// <summary>One row of the Hits list (and the details pane).</summary>
public sealed class ActivityHitRow
{
    /// <summary>How much of a transcript the list shows before "…".</summary>
    public const int SnippetLength = 70;

    public ActivityHitRow(StoredHit stored)
    {
        Stored = stored;
        var h = stored.Hit;
        Id = stored.Id;
        WhenText = ActivityFormat.When(h.Start);
        System = h.System;
        Department = h.Department;
        Channel = h.Channel;
        FrequencyText = ActivityFormat.Frequency(h.Frequency);
        TgidText = string.IsNullOrWhiteSpace(h.Tgid) ? "" : h.Tgid.Trim();
        FrequencyOrTgid = ActivityFormat.FrequencyOrTgid(h.Frequency, h.Tgid);
        UnitText = h.UnitId is { } u ? u.ToString(CultureInfo.InvariantCulture) : "";
        DurationText = ActivityFormat.Duration(h.Duration);
        RecordingPath = h.RecordingPath;
        HasRecording = !string.IsNullOrWhiteSpace(h.RecordingPath);
        RecordedMark = HasRecording ? "♪" : "";
        Transcript = h.Transcript ?? "";
        var flat = Transcript.ReplaceLineEndings(" ").Trim();
        Snippet = flat.Length <= SnippetLength ? flat : flat[..SnippetLength].TrimEnd() + "…";
        ServiceType = h.ServiceType;
        FavoritesList = h.FavoritesList;
        ScannerName = h.ScannerName;
        StartText = h.Start.ToString("dddd, MMMM d, yyyy  HH:mm:ss", CultureInfo.CurrentCulture);
    }

    public StoredHit Stored { get; }
    public long Id { get; }
    public string WhenText { get; }
    public string StartText { get; }
    public string System { get; }
    public string Department { get; }
    public string Channel { get; }
    public string FrequencyText { get; }
    public string TgidText { get; }
    public string FrequencyOrTgid { get; }
    public string UnitText { get; }
    public string DurationText { get; }
    public string? RecordingPath { get; }
    public bool HasRecording { get; }
    public string RecordedMark { get; }
    public string Transcript { get; }
    public string Snippet { get; }
    public string ServiceType { get; }
    public string FavoritesList { get; }
    public string ScannerName { get; }
    public bool HasTranscript => Transcript.Length > 0;
}

/// <summary>
/// One bar in a chart. <see cref="Fraction"/> is 0…1 of the largest bar; the view multiplies it by
/// its own size (see <see cref="BarLength"/>), so every chart uses one scale per chart starting at zero.
/// </summary>
public sealed class ActivityBar
{
    /// <summary>Length in pixels of a full bar (horizontal) or the tallest column (vertical).</summary>
    public const double HorizontalLength = 260, VerticalLength = 120;

    public ActivityBar(string label, string detail, double value, double max, string valueText, bool vertical, string? shortText = null)
    {
        Label = label;
        Detail = detail;
        Value = value;
        ValueText = valueText;
        ShortText = value > 0 ? shortText ?? valueText : "";
        Fraction = max <= 0 ? 0 : Math.Clamp(value / max, 0, 1);
        // A non-zero value always shows at least a sliver so it isn't mistaken for zero.
        var full = vertical ? VerticalLength : HorizontalLength;
        BarLength = value > 0 ? Math.Max(2, Fraction * full) : 0;
    }

    public string Label { get; }
    public string Detail { get; }
    public double Value { get; }
    public string ValueText { get; }
    /// <summary>Compact value printed above a narrow column (empty for zero, so empty hours stay quiet).</summary>
    public string ShortText { get; }
    public double Fraction { get; }
    public double BarLength { get; }
    public string ToolTip => string.IsNullOrEmpty(Detail) ? $"{Label}: {ValueText}" : $"{Label} ({Detail}): {ValueText}";
}

/// <summary>One row of the per-system summary.</summary>
public sealed class ActivitySystemRow(SystemSummary s)
{
    public string System { get; } = string.IsNullOrWhiteSpace(s.System) ? "(no system)" : s.System;
    public string HitsText { get; } = ActivityFormat.Hits(s.Hits);
    public string AirtimeText { get; } = ActivityFormat.Duration(s.Airtime);
    public string ChannelsText { get; } = s.Channels.ToString(CultureInfo.CurrentCulture);
    public string UnitsText { get; } = s.Units.ToString(CultureInfo.CurrentCulture);
    public string LastHeardText { get; } = ActivityFormat.When(s.LastHeard);
}

/// <summary>A unit heard, with an editable name (saved by the Activity tab's "Save" button on the row).</summary>
public sealed partial class ActivityUnitRow : ObservableObject
{
    public ActivityUnitRow(UnitActivity u)
    {
        System = u.System;
        UnitId = u.UnitId;
        SavedName = u.Name ?? "";
        Name = SavedName;
        HitsText = ActivityFormat.Hits(u.Hits);
        AirtimeText = ActivityFormat.Duration(u.Airtime);
        LastHeardText = ActivityFormat.When(u.LastHeard);
    }

    public string System { get; }
    public int UnitId { get; }
    public string UnitIdText => UnitId.ToString(CultureInfo.InvariantCulture);
    public string HitsText { get; }
    public string AirtimeText { get; }
    public string LastHeardText { get; }

    /// <summary>The name as it is in the database.</summary>
    [ObservableProperty] public partial string SavedName { get; set; }

    /// <summary>The name as typed in the box.</summary>
    [ObservableProperty] public partial string Name { get; set; }

    public bool IsChanged => (Name ?? "").Trim() != SavedName;
    partial void OnNameChanged(string value) => OnPropertyChanged(nameof(IsChanged));
    partial void OnSavedNameChanged(string value) => OnPropertyChanged(nameof(IsChanged));
}

/// <summary>A trunked system in the Program tab's current favorites list that unit names can be exported to.</summary>
public sealed class ActivityTrunkChoice(TrunkSystem trunk)
{
    public TrunkSystem Trunk { get; } = trunk;
    public string Label { get; } = string.IsNullOrWhiteSpace(trunk.Name) ? "(unnamed system)" : trunk.Name;
    public override string ToString() => Label;
}

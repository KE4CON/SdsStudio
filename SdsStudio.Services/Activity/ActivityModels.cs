namespace SdsStudio.Services.Activity;

/// <summary>A hit as stored in the activity database, with its row id.</summary>
public sealed record StoredHit(long Id, Hit Hit)
{
    // Flattened accessors so UI rows can bind without a nested path.
    public DateTime Start => Hit.Start;
    public DateTime End => Hit.End;
    public TimeSpan Duration => Hit.Duration;
    public string System => Hit.System;
    public string Department => Hit.Department;
    public string Channel => Hit.Channel;
    public string Frequency => Hit.Frequency;
    public string Tgid => Hit.Tgid;
    public int? UnitId => Hit.UnitId;
    public string Source => Hit.Source;
}

/// <summary>One page of hits plus the total number matching, for paged lists.</summary>
public sealed record HitPage(IReadOnlyList<StoredHit> Items, int TotalCount, int Page, int PageSize)
{
    public int PageCount => PageSize <= 0 ? 0 : (TotalCount + PageSize - 1) / PageSize;
}

/// <summary>How "busiest" is measured.</summary>
public enum ActivityOrder { HitCount, Airtime }

/// <summary>A channel or talkgroup with its activity over a date range.</summary>
public sealed record ChannelActivity(
    string System, string Department, string Channel, string Tgid, string Frequency,
    int Hits, TimeSpan Airtime, DateTime LastHeard);

/// <summary>Activity in one hour of the day (0-23, local time of the hit).</summary>
public sealed record HourActivity(int Hour, int Hits, TimeSpan Airtime);

/// <summary>Activity on one day of the week (local time of the hit).</summary>
public sealed record DayOfWeekActivity(DayOfWeek Day, int Hits, TimeSpan Airtime);

/// <summary>Totals for one system.</summary>
public sealed record SystemSummary(
    string System, int Hits, TimeSpan Airtime, int Channels, int Units, DateTime FirstHeard, DateTime LastHeard);

/// <summary>A radio unit heard on a system, with its user-given name if any.</summary>
public sealed record UnitActivity(
    string System, int UnitId, string? Name, int Hits, TimeSpan Airtime, DateTime FirstHeard, DateTime LastHeard)
{
    public string DisplayName => string.IsNullOrEmpty(Name) ? $"UID {UnitId}" : $"{Name} ({UnitId})";
}

/// <summary>A user-given name for a unit ID on one system.</summary>
public sealed record UnitName(string System, int UnitId, string Name);

/// <summary>
/// Filters for <see cref="ActivityStore.SearchAsync"/>. Every filter is optional; null/empty means "any".
/// <see cref="From"/> is inclusive, <see cref="To"/> exclusive (local time, like <see cref="Hit.Start"/>).
/// </summary>
public sealed record HitQuery
{
    /// <summary>Case-insensitive substring matched against system, department, channel, frequency, TGID, service type, favorites list, transcript, source ("card import"), unit ID, and the unit's name.</summary>
    public string? Text { get; init; }
    public string? System { get; init; }
    public string? ScannerId { get; init; }
    public int? UnitId { get; init; }
    public DateTime? From { get; init; }
    public DateTime? To { get; init; }
    public int Page { get; init; }
    public int PageSize { get; init; } = 100;
}

namespace SdsStudio.Services.Settings;

/// <summary>Database and firmware freshness check (the Database tab's header line).</summary>
public sealed record CardCheckSettings
{
    /// <summary>The default age, in days, after which the card's HomePatrol database is flagged as old.</summary>
    public const int DefaultDatabaseWarningDays = 30;

    /// <summary>Warn (amber) when hpdb.cfg's DateModified is more than this many days old; 0 = never warn.</summary>
    public int DatabaseWarningDays { get; init; } = DefaultDatabaseWarningDays;
}

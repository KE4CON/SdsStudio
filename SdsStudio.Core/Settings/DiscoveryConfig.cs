using SdsStudio.Core.Hpd;

namespace SdsStudio.Core.Settings;

/// <summary>[ConvDiscovery] — one Conventional Discovery session.</summary>
/// <remarks>0 Reserve, 1 Name, 2 Lower, 3 Upper, 4 Modulation, 5 Step, 6 Delay, 7 Logging,
/// 8 Compare DB, 9 Duration, 10 Time-Out, 11 Auto Store.</remarks>
public sealed class ConvDiscoverySession : SettingsRecord
{
    public const string Keyword = "ConvDiscovery";
    public const int NameColumn = 1, LowerColumn = 2, UpperColumn = 3, ModulationColumn = 4, StepColumn = 5,
        DelayColumn = 6, LoggingColumn = 7, CompareDbColumn = 8, DurationColumn = 9, TimeOutColumn = 10,
        AutoStoreColumn = 11, ColumnCount = 12;

    public ConvDiscoverySession(HpdRecord record) : base(record) { }

    /// <summary>Max 32 characters.</summary>
    public string Name { get => Get(NameColumn); set => Set(NameColumn, value); }
    public long LowerHz { get => GetHz(LowerColumn); set => SetHz(LowerColumn, value); }
    public long UpperHz { get => GetHz(UpperColumn); set => SetHz(UpperColumn, value); }
    /// <summary>AUTO / AM / NFM / FM / WFM / FMB.</summary>
    public string Modulation { get => Get(ModulationColumn); set => Set(ModulationColumn, value); }
    public string Step { get => Get(StepColumn); set => Set(StepColumn, value); }
    /// <summary>5, 4, 3, 2, 1, 0 (no negative delay).</summary>
    public string Delay { get => Get(DelayColumn); set => Set(DelayColumn, value); }
    /// <summary>All / New.</summary>
    public string Logging { get => Get(LoggingColumn); set => Set(LoggingColumn, value); }
    public bool CompareDb { get => GetOnOff(CompareDbColumn); set => SetOnOff(CompareDbColumn, value); }
    /// <summary>Recording duration seconds: 0/30/60/90/120/150/180/300/600.</summary>
    public string Duration { get => Get(DurationColumn); set => Set(DurationColumn, value); }
    /// <summary>0 (Off) / 10 / 30 / 60.</summary>
    public string TimeOut { get => Get(TimeOutColumn); set => Set(TimeOutColumn, value); }
    public bool AutoStore { get => GetOnOff(AutoStoreColumn); set => SetOnOff(AutoStoreColumn, value); }
}

/// <summary>Trunking Discovery session.</summary>
/// <remarks>
/// 0 Reserve (spelled "Reverse" in the spec), 1 Name, 2 Delay, 3 Logging, 4 Compare DB, 5 Duration,
/// 6 Fav Name, 7 System Name, 8 Trunk ID, 9 System Type, 10 Site ID, 11 Site Name, 12 Time-Out, 13 Auto Store.
/// AMBIGUITY: the section heading says "DiscoveryTrunk" but the format line's keyword is
/// "TrunkDiscovery". Both are read; new sessions are written with the format-line keyword
/// <see cref="Keyword"/>. Unverified on hardware.
/// Fav Name / System Name / Trunk ID / System Type / Site ID / Site Name "are set by HomePatrol only.
/// PC-App doesn't modify" — so they are read-only here.
/// </remarks>
public sealed class TrunkDiscoverySession : SettingsRecord
{
    public const string Keyword = "TrunkDiscovery";
    public const string HeadingKeyword = "DiscoveryTrunk";
    public const int NameColumn = 1, DelayColumn = 2, LoggingColumn = 3, CompareDbColumn = 4, DurationColumn = 5,
        FavoritesListNameColumn = 6, SystemNameColumn = 7, TrunkIdColumn = 8, SystemTypeColumn = 9,
        SiteIdColumn = 10, SiteNameColumn = 11, TimeOutColumn = 12, AutoStoreColumn = 13, ColumnCount = 14;

    public TrunkDiscoverySession(HpdRecord record) : base(record) { }

    public static bool IsKeyword(string keyword) => keyword == Keyword || keyword == HeadingKeyword;

    public string Name { get => Get(NameColumn); set => Set(NameColumn, value); }
    public string Delay { get => Get(DelayColumn); set => Set(DelayColumn, value); }
    public string Logging { get => Get(LoggingColumn); set => Set(LoggingColumn, value); }
    public bool CompareDb { get => GetOnOff(CompareDbColumn); set => SetOnOff(CompareDbColumn, value); }
    public string Duration { get => Get(DurationColumn); set => Set(DurationColumn, value); }
    /// <summary>Empty when the session uses the full database.</summary>
    public string FavoritesListName => Get(FavoritesListNameColumn);
    public string SystemName => Get(SystemNameColumn);
    /// <summary>"TrunkId=xx" for the HPDB; empty for a favorites list.</summary>
    public string TrunkId => Get(TrunkIdColumn);
    public string SystemType => Get(SystemTypeColumn);
    public string SiteId => Get(SiteIdColumn);
    public string SiteName => Get(SiteNameColumn);
    public string TimeOut { get => Get(TimeOutColumn); set => Set(TimeOutColumn, value); }
    public bool AutoStore { get => GetOnOff(AutoStoreColumn); set => SetOnOff(AutoStoreColumn, value); }
}

/// <summary>
/// BCDx36HP/discvery.cfg (the spec's spelling) — Conventional and Trunking Discovery sessions.
/// Lossless in the same way as <see cref="ProfileConfig"/>.
/// </summary>
public sealed class DiscoveryConfig
{
    public const string FileName = "discvery.cfg";

    // Defaults for a session SDS Studio creates. These are app choices among the spec's allowed
    // values (the spec gives no defaults), not values taken from the spec.
    public const string DefaultDelay = "2";
    public const string DefaultLogging = "All";
    public const string DefaultDuration = "0";
    public const string DefaultTimeOut = "0";

    private DiscoveryConfig(HpdFile file) => File = file;

    public HpdFile File { get; }

    public static DiscoveryConfig Parse(string text) => new(HpdFile.Parse(text));
    public static DiscoveryConfig Load(string path) => new(HpdFile.Load(path));
    /// <summary>A new file with the standard TargetModel/FormatVersion header.</summary>
    public static DiscoveryConfig CreateNew() => new(HpdFile.CreateNew());
    public void Save(string path) => File.Save(path);
    public override string ToString() => File.ToString();

    public IReadOnlyList<ConvDiscoverySession> Conventional =>
        File.FindAll(ConvDiscoverySession.Keyword).Select(r => new ConvDiscoverySession(r)).ToList();

    public IReadOnlyList<TrunkDiscoverySession> Trunk =>
        File.Records.Where(r => TrunkDiscoverySession.IsKeyword(r.Keyword)).Select(r => new TrunkDiscoverySession(r)).ToList();

    public ConvDiscoverySession AddConventional(string name, long lowerHz, long upperHz)
    {
        var s = new ConvDiscoverySession(new HpdRecord(ConvDiscoverySession.Keyword, new[]
        {
            "", name, lowerHz.ToString(), upperHz.ToString(), "AUTO", SettingsValues.Auto, DefaultDelay,
            DefaultLogging, SettingsValues.Off, DefaultDuration, DefaultTimeOut, SettingsValues.Off,
        }));
        Insert(s.Record);
        return s;
    }

    /// <summary>
    /// Adds a trunking session. Per the spec, "When PC-App creates new Trunking Discovery, those
    /// parameters [Fav Name … Site Name] are set NULL" — the scanner fills them in.
    /// </summary>
    public TrunkDiscoverySession AddTrunk(string name)
    {
        var s = new TrunkDiscoverySession(new HpdRecord(TrunkDiscoverySession.Keyword, new[]
        {
            "", name, DefaultDelay, DefaultLogging, SettingsValues.Off, DefaultDuration,
            "", "", "", "", "", "", DefaultTimeOut, SettingsValues.Off,
        }));
        Insert(s.Record);
        return s;
    }

    public bool Remove(SettingsRecord session) => File.Records.Remove(session.Record);

    // Keep a trailing blank line (if any) last.
    private void Insert(HpdRecord record)
    {
        var at = File.Records.Count;
        while (at > 0 && File.Records[at - 1].IsBlank) at--;
        File.Records.Insert(at, record);
    }
}

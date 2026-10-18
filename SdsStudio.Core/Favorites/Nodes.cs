using SdsStudio.Core.Hpd;

namespace SdsStudio.Core.Favorites;

/// <summary>
/// A typed view over one <see cref="HpdRecord"/>. Properties read/write the record's fields by
/// column index (column layout from the SDS File Specification), so columns this code doesn't
/// know about are preserved untouched.
/// Children holds child nodes and any raw records (Rectangle, BandPlan_P25, AvoidTgids, ...)
/// in their original file order.
/// </summary>
public abstract class HpdNode
{
    protected HpdNode(HpdRecord record) => Record = record;

    public HpdRecord Record { get; }
    public List<object> Children { get; } = new();

    // Columns shared by every node type: MyId, ParentId, Name Tag, Avoid.
    public string MyId { get => Record.Get(0); set => Record.Set(0, value); }
    public string ParentId { get => Record.Get(1); set => Record.Set(1, value); }
    public virtual string Name { get => Record.Get(2); set => Record.Set(2, value); }
    public bool Avoid { get => OnOff(Record.Get(3)); set => Record.Set(3, value ? "On" : "Off"); }

    public IEnumerable<HpdRecord> RawChildren => Children.OfType<HpdRecord>();

    public IEnumerable<HpdRecord> Flatten()
    {
        yield return Record;
        foreach (var child in Children)
        {
            if (child is HpdNode n) foreach (var r in n.Flatten()) yield return r;
            else if (child is HpdRecord r) yield return r;
        }
    }

    internal static bool OnOff(string v) => string.Equals(v, "On", StringComparison.OrdinalIgnoreCase);

    public override string ToString() => $"{Record.Keyword}: {Name}";
}

public abstract class SystemNode : HpdNode
{
    protected SystemNode(HpdRecord record) : base(record) { }
    public string SystemType { get => Record.Get(5); set => Record.Set(5, value); }
    protected abstract int QuickKeyColumn { get; }
    protected abstract int NumberTagColumn { get; }
    public string QuickKey { get => Record.Get(QuickKeyColumn); set => Record.Set(QuickKeyColumn, value); }
    public string NumberTag { get => Record.Get(NumberTagColumn); set => Record.Set(NumberTagColumn, value); }
}

/// <summary>[Conventional] — a conventional system.</summary>
public sealed class ConventionalSystem : SystemNode
{
    public const string Keyword = "Conventional";
    public ConventionalSystem(HpdRecord record) : base(record) { }
    protected override int QuickKeyColumn => 6;
    protected override int NumberTagColumn => 7;
    public string HoldTime { get => Record.Get(8); set => Record.Set(8, value); }
    public IEnumerable<ChannelGroup> Groups => Children.OfType<ChannelGroup>();

    public static ConventionalSystem Create(string name) => new(new HpdRecord(Keyword, new[]
    {
        "", "", name, "Off", "", "Conventional", "Off", "Off", "0", "Off", "Off", "400", "Manual", "8",
    }));

    public ChannelGroup AddGroup(string name)
    {
        var g = ChannelGroup.Create(name);
        Children.Add(g);
        return g;
    }
}

/// <summary>[Trunk] — a trunked system.</summary>
public sealed class TrunkSystem : SystemNode
{
    public const string Keyword = "Trunk";
    public TrunkSystem(HpdRecord record) : base(record) { }
    protected override int QuickKeyColumn => 11;
    protected override int NumberTagColumn => 12;
    public bool IdSearch { get => OnOff(Record.Get(6)); set => Record.Set(6, value ? "On" : "Off"); }
    public string HoldTime { get => Record.Get(13); set => Record.Set(13, value); }
    public IEnumerable<Site> Sites => Children.OfType<Site>();
    public IEnumerable<TalkgroupGroup> Groups => Children.OfType<TalkgroupGroup>();

    public static TrunkSystem Create(string name, string systemType) => new(new HpdRecord(Keyword, new[]
    {
        "", "", name, "Off", "", systemType, "Off", "Off", "Auto", "Ignore", "Srch", "Off", "Off", "0",
        "Off", "Off", "Ignore", "On", "Off", "On", "",
    }));

    public TalkgroupGroup AddGroup(string name)
    {
        var g = TalkgroupGroup.Create(name);
        Children.Add(g);
        return g;
    }

    public Site AddSite(string name)
    {
        var s = Site.Create(name);
        // Sites conventionally precede T-Groups in Uniden files.
        var firstGroup = Children.FindIndex(c => c is TalkgroupGroup);
        if (firstGroup < 0) Children.Add(s); else Children.Insert(firstGroup, s);
        return s;
    }
}

/// <summary>[Site] — a trunked site.</summary>
public sealed class Site : HpdNode
{
    public const string Keyword = "Site";
    public Site(HpdRecord record) : base(record) { }
    public string Latitude { get => Record.Get(4); set => Record.Set(4, value); }
    public string Longitude { get => Record.Get(5); set => Record.Set(5, value); }
    public string Range { get => Record.Get(6); set => Record.Set(6, value); }
    public string Modulation { get => Record.Get(7); set => Record.Set(7, value); }
    public string LocationType { get => Record.Get(10); set => Record.Set(10, value); }
    public string QuickKey { get => Record.Get(15); set => Record.Set(15, value); }
    public string Nac { get => Record.Get(16); set => Record.Set(16, value); }
    public string Filter { get => Record.Get(17); set => Record.Set(17, value); }
    public IEnumerable<SiteFrequency> Frequencies => Children.OfType<SiteFrequency>();

    public static Site Create(string name) => new(new HpdRecord(Keyword, new[]
    {
        "", "", name, "Off", "0.000000", "0.000000", "0.0", "AUTO", "Standard", "Wide", "Circle",
        "Off", "400", "Manual", "8", "Off", "Srch", "Global",
    }));

    public SiteFrequency AddFrequency(long hz, string lcn = "0")
    {
        var f = SiteFrequency.Create(hz, lcn);
        Children.Add(f);
        return f;
    }
}

/// <summary>[T-Freq] — a frequency belonging to a trunked site.</summary>
public sealed class SiteFrequency : HpdNode
{
    public const string Keyword = "T-Freq";
    public SiteFrequency(HpdRecord record) : base(record) { }
    public override string Name { get => Frequency.FormatMHz(FrequencyHz); set { } }
    public long FrequencyHz
    {
        get => Frequency.TryParseHz(Record.Get(4), out var hz) ? hz : 0;
        set => Record.Set(4, value.ToString());
    }
    public string Lcn { get => Record.Get(5); set => Record.Set(5, value); }
    public string ColorCodeRanArea { get => Record.Get(6); set => Record.Set(6, value); }

    public static SiteFrequency Create(long hz, string lcn = "0") =>
        new(new HpdRecord(Keyword, new[] { "", "", "", "Off", hz.ToString(), lcn, "Srch" }));
}

public abstract class GroupNode : HpdNode
{
    protected GroupNode(HpdRecord record) : base(record) { }
    public string Latitude { get => Record.Get(4); set => Record.Set(4, value); }
    public string Longitude { get => Record.Get(5); set => Record.Set(5, value); }
    public string Range { get => Record.Get(6); set => Record.Set(6, value); }
    public string LocationType { get => Record.Get(7); set => Record.Set(7, value); }
    public string QuickKey { get => Record.Get(8); set => Record.Set(8, value); }
}

/// <summary>[C-Group] — a department in a conventional system.</summary>
public sealed class ChannelGroup : GroupNode
{
    public const string Keyword = "C-Group";
    public ChannelGroup(HpdRecord record) : base(record) { }
    public string Filter { get => Record.Get(9); set => Record.Set(9, value); }
    public IEnumerable<ConventionalChannel> Channels => Children.OfType<ConventionalChannel>();

    public static ChannelGroup Create(string name) => new(new HpdRecord(Keyword, new[]
    {
        "", "", name, "Off", "0.000000", "0.000000", "0.0", "Circle", "Off", "Global",
    }));

    public ConventionalChannel AddChannel(string name, long hz, string modulation = "AUTO")
    {
        var c = ConventionalChannel.Create(name, hz, modulation);
        Children.Add(c);
        return c;
    }
}

/// <summary>[T-Group] — a department in a trunked system.</summary>
public sealed class TalkgroupGroup : GroupNode
{
    public const string Keyword = "T-Group";
    public TalkgroupGroup(HpdRecord record) : base(record) { }
    public IEnumerable<Talkgroup> Talkgroups => Children.OfType<Talkgroup>();

    public static TalkgroupGroup Create(string name) => new(new HpdRecord(Keyword, new[]
    {
        "", "", name, "Off", "0.000000", "0.000000", "0.0", "Circle", "Off",
    }));

    public Talkgroup AddTalkgroup(string name, string tgid)
    {
        var t = Talkgroup.Create(name, tgid);
        Children.Add(t);
        return t;
    }
}

/// <summary>Common columns of channels (C-Freq) and talkgroups (TGID), which sit at different indexes.</summary>
public abstract class ChannelNode : HpdNode
{
    protected ChannelNode(HpdRecord record) : base(record) { }
    protected abstract int FuncTagColumn { get; }
    public string FuncTagId { get => Record.Get(FuncTagColumn); set => Record.Set(FuncTagColumn, value); }
    public string ServiceType => ServiceTypes.NameOf(FuncTagId);
    protected abstract int DelayColumn { get; }
    /// <summary>30,10,5,4,3,2,1,0,-5,-10 (seconds; negative = resume after N seconds regardless).</summary>
    public string Delay { get => Record.Get(DelayColumn); set => Record.Set(DelayColumn, value); }
    public abstract string NumberTag { get; set; }
    public abstract bool Priority { get; set; }
}

/// <summary>[C-Freq] — a conventional channel.</summary>
public sealed class ConventionalChannel : ChannelNode
{
    public const string Keyword = "C-Freq";
    public ConventionalChannel(HpdRecord record) : base(record) { }
    protected override int FuncTagColumn => 7;
    protected override int DelayColumn => 9;

    public long FrequencyHz
    {
        get => Frequency.TryParseHz(Record.Get(4), out var hz) ? hz : 0;
        set => Record.Set(4, value.ToString());
    }
    public string FrequencyMHz => Frequency.FormatMHz(FrequencyHz);
    public string Modulation { get => Record.Get(5); set => Record.Set(5, value); }
    /// <summary>Blank = all; otherwise "Tone=C100.0", "Tone=D023", "NAC=293", "ColorCode=1", "RAN=0", "Area=0".</summary>
    public string AudioOption { get => Record.Get(6); set => Record.Set(6, value); }
    public bool Attenuator { get => OnOff(Record.Get(8)); set => Record.Set(8, value ? "On" : "Off"); }
    public string VolumeOffset { get => Record.Get(10); set => Record.Set(10, value); }
    public string AlertTone { get => Record.Get(11); set => Record.Set(11, value); }
    /// <summary>Auto/1-15.</summary>
    public string AlertVolume { get => Record.Get(12); set => Record.Set(12, value); }
    /// <summary>Alert Light Color: Off/Blue/Red/Magenta/Green/Cyan/Yellow/White.</summary>
    public string AlertColor { get => Record.Get(13); set => Record.Set(13, value); }
    /// <summary>Alert Light Pattern: On/Slow Blink/Fast Blink.</summary>
    public string AlertPattern { get => Record.Get(14); set => Record.Set(14, value); }
    public override string NumberTag { get => Record.Get(15); set => Record.Set(15, value); }
    public override bool Priority { get => OnOff(Record.Get(16)); set => Record.Set(16, value ? "On" : "Off"); }

    public static ConventionalChannel Create(string name, long hz, string modulation = "AUTO") =>
        new(new HpdRecord(Keyword, new[]
        {
            "", "", name, "Off", hz.ToString(), modulation, "", ServiceTypes.Other.ToString(), "Off", "2", "0",
            "Off", "Auto", "Off", "On", "Off", "Off",
        }));
}

/// <summary>[TGID] — a talkgroup.</summary>
public sealed class Talkgroup : ChannelNode
{
    public const string Keyword = "TGID";
    public Talkgroup(HpdRecord record) : base(record) { }
    protected override int FuncTagColumn => 6;
    protected override int DelayColumn => 7;

    public string Tgid { get => Record.Get(4); set => Record.Set(4, value); }
    /// <summary>ALL / ANALOG / DIGITAL</summary>
    public string AudioType { get => Record.Get(5); set => Record.Set(5, value); }
    public string VolumeOffset { get => Record.Get(8); set => Record.Set(8, value); }
    public string AlertTone { get => Record.Get(9); set => Record.Set(9, value); }
    /// <summary>Auto/1-15.</summary>
    public string AlertVolume { get => Record.Get(10); set => Record.Set(10, value); }
    /// <summary>Alert Light Color: Off/Blue/Red/Magenta/Green/Cyan/Yellow/White.</summary>
    public string AlertColor { get => Record.Get(11); set => Record.Set(11, value); }
    /// <summary>Alert Light Pattern: On/Slow Blink/Fast Blink.</summary>
    public string AlertPattern { get => Record.Get(12); set => Record.Set(12, value); }
    public override string NumberTag { get => Record.Get(13); set => Record.Set(13, value); }
    public override bool Priority { get => OnOff(Record.Get(14)); set => Record.Set(14, value ? "On" : "Off"); }
    /// <summary>1 / 2 / Any</summary>
    public string TdmaSlot { get => Record.Get(15); set => Record.Set(15, value); }

    public static Talkgroup Create(string name, string tgid) => new(new HpdRecord(Keyword, new[]
    {
        "", "", name, "Off", tgid, "ALL", ServiceTypes.Other.ToString(), "2", "0",
        "Off", "Auto", "Off", "On", "Off", "Off", "Any",
    }));
}

using SdsStudio.Core.Hpd;

namespace SdsStudio.Core.Favorites;

/// <summary>
/// A favorites list file (favorites_lists/f_xxxxxx.hpd) as a tree:
/// systems → groups (departments) / sites → channels / talkgroups / site frequencies.
/// The hierarchy is implied by line order in the file; <see cref="ToHpdFile"/> writes it
/// back in the same order, so an unedited list round-trips exactly.
/// </summary>
public sealed class FavoritesList
{
    /// <summary>Top-level items: header records (TargetModel, FormatVersion, ...) and systems, in file order.</summary>
    public List<object> Items { get; } = new();
    public string NewLine { get; set; } = "\r\n";
    public bool EndsWithNewLine { get; set; } = true;

    public IEnumerable<SystemNode> Systems => Items.OfType<SystemNode>();
    public IEnumerable<ConventionalSystem> ConventionalSystems => Items.OfType<ConventionalSystem>();
    public IEnumerable<TrunkSystem> TrunkSystems => Items.OfType<TrunkSystem>();

    public static FavoritesList Load(string path) => FromHpdFile(HpdFile.Load(path));
    public static FavoritesList Parse(string text) => FromHpdFile(HpdFile.Parse(text));

    public static FavoritesList FromHpdFile(HpdFile file)
    {
        var list = new FavoritesList { NewLine = file.NewLine, EndsWithNewLine = file.EndsWithNewLine };
        SystemNode? system = null;
        HpdNode? container = null; // deepest node that can own children (system, site, group)

        void AddRaw(HpdRecord r)
        {
            if (container is not null) container.Children.Add(r);
            else list.Items.Add(r);
        }

        foreach (var r in file.Records)
        {
            switch (r.Keyword)
            {
                case ConventionalSystem.Keyword:
                    system = new ConventionalSystem(r); container = system; list.Items.Add(system);
                    break;
                case TrunkSystem.Keyword:
                    system = new TrunkSystem(r); container = system; list.Items.Add(system);
                    break;
                case ChannelGroup.Keyword when system is ConventionalSystem cs:
                    var cg = new ChannelGroup(r); cs.Children.Add(cg); container = cg;
                    break;
                case TalkgroupGroup.Keyword when system is TrunkSystem ts:
                    var tg = new TalkgroupGroup(r); ts.Children.Add(tg); container = tg;
                    break;
                case Site.Keyword when system is TrunkSystem ts2:
                    var site = new Site(r); ts2.Children.Add(site); container = site;
                    break;
                case ConventionalChannel.Keyword when container is ChannelGroup g:
                    g.Children.Add(new ConventionalChannel(r));
                    break;
                case Talkgroup.Keyword when container is TalkgroupGroup g2:
                    g2.Children.Add(new Talkgroup(r));
                    break;
                case SiteFrequency.Keyword when container is Site s:
                    s.Children.Add(new SiteFrequency(r));
                    break;
                default:
                    AddRaw(r); // unknown or out-of-place: kept verbatim, in position
                    break;
            }
        }
        return list;
    }

    public HpdFile ToHpdFile()
    {
        var file = new HpdFile { NewLine = NewLine, EndsWithNewLine = EndsWithNewLine };
        foreach (var item in Items)
        {
            if (item is HpdNode n) file.Records.AddRange(n.Flatten());
            else if (item is HpdRecord r) file.Records.Add(r);
        }
        return file;
    }

    public void Save(string path) => ToHpdFile().Save(path);
    public override string ToString() => ToHpdFile().ToString();

    public static FavoritesList CreateNew()
    {
        var list = new FavoritesList();
        list.Items.AddRange(HpdFile.CreateNew().Records);
        return list;
    }

    public ConventionalSystem AddConventionalSystem(string name)
    {
        var s = ConventionalSystem.Create(name);
        Items.Add(s);
        return s;
    }

    public TrunkSystem AddTrunkSystem(string name, string systemType)
    {
        var s = TrunkSystem.Create(name, systemType);
        Items.Add(s);
        return s;
    }

    public bool Remove(HpdNode node)
    {
        if (Items.Remove(node)) return true;
        foreach (var n in Items.OfType<HpdNode>())
            if (RemoveFrom(n, node)) return true;
        return false;
    }

    private static bool RemoveFrom(HpdNode parent, HpdNode node)
    {
        if (parent.Children.Remove(node)) return true;
        foreach (var child in parent.Children.OfType<HpdNode>())
            if (RemoveFrom(child, node)) return true;
        return false;
    }

    /// <summary>Every conventional channel with its system and group.</summary>
    public IEnumerable<(ConventionalSystem System, ChannelGroup Group, ConventionalChannel Channel)> AllChannels() =>
        from s in ConventionalSystems from g in s.Groups from c in g.Channels select (s, g, c);

    /// <summary>Every talkgroup with its system and group.</summary>
    public IEnumerable<(TrunkSystem System, TalkgroupGroup Group, Talkgroup Talkgroup)> AllTalkgroups() =>
        from s in TrunkSystems from g in s.Groups from t in g.Talkgroups select (s, g, t);
}

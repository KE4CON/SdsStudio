using SdsStudio.Core.Favorites;
using SdsStudio.Core.Hpd;
using SdsStudio.Core.Validation;

namespace SdsStudio.Core.Editing;

/// <summary>Result of pasting a clipboard into a list.</summary>
public sealed record PasteResult(bool Success, string Message, IReadOnlyList<HpdNode> Pasted, IReadOnlyList<ValidationIssue> Warnings)
{
    internal static PasteResult Rejected(string reason) => new(false, reason, Array.Empty<HpdNode>(), Array.Empty<ValidationIssue>());
}

/// <summary>Result of reading clipboard text back into nodes.</summary>
public sealed record ClipboardParseResult(NodeClipboard? Clipboard, IReadOnlyList<string> Errors, IReadOnlyList<ValidationIssue> Issues)
{
    public bool Success => Clipboard is not null;
}

/// <summary>
/// Copy/paste of favorites nodes. <see cref="Copy"/> takes independent deep copies, so the source
/// may change (or be in another list) afterwards; every paste inserts fresh copies, so one copy
/// can be pasted many times. Pasted copies keep every column of the original lines.
///
/// Paste rules (the favorites hierarchy of the SDS File Specification):
///   systems → the list (top level); conventional departments (C-Group) → a conventional system;
///   trunked departments (T-Group) and sites → a trunked system; channels (C-Freq) → a C-Group;
///   talkgroups (TGID) → a T-Group; site frequencies (T-Freq) → a site.
/// A paste is all-or-nothing: if any item doesn't fit the target, nothing is pasted.
///
/// <see cref="ToText"/>/<see cref="FromText"/> carry the same content through the operating
/// system clipboard as plain .hpd lines (a TargetModel/FormatVersion header followed by the
/// copied subtrees' lines), so copy/paste works between app windows.
/// </summary>
public sealed class NodeClipboard
{
    private readonly List<HpdNode> _items;

    private NodeClipboard(List<HpdNode> items) => _items = items;

    /// <summary>The copied subtrees (private copies — never inserted directly).</summary>
    public IReadOnlyList<HpdNode> Items => _items;
    public bool IsEmpty => _items.Count == 0;

    /// <summary>"2 channels, 1 talkgroup".</summary>
    public string Summary => NodeTree.Summarize(_items);

    /// <summary>
    /// Copies the given nodes. A node that is inside another selected node is skipped (it is
    /// already copied as part of its parent's subtree). Items are ordered by level — loose
    /// channels/talkgroups/site frequencies first, then departments and sites, then systems —
    /// keeping selection order within each level. In .hpd text a channel line directly after a
    /// department line belongs to that department, so this order is what keeps
    /// <see cref="ToText"/> unambiguous when a selection mixes levels.
    /// </summary>
    public static NodeClipboard Copy(IEnumerable<HpdNode> nodes)
    {
        var selected = nodes.Distinct().ToList();
        var nested = new HashSet<HpdNode>(selected.SelectMany(NodeTree.Descendants));
        return new NodeClipboard(selected
            .Where(n => !nested.Contains(n))
            .OrderBy(Level) // stable
            .Select(NodeCloner.CloneNode)
            .ToList());
    }

    private static int Level(HpdNode n) => n switch
    {
        SystemNode => 2,
        GroupNode or Site => 1,
        _ => 0,
    };

    public static NodeClipboard Copy(params HpdNode[] nodes) => Copy((IEnumerable<HpdNode>)nodes);

    // ---------------------------------------------------------------- paste

    /// <summary>Null when every item can go into <paramref name="target"/>; otherwise the reason it can't.</summary>
    public string? WhyCannotPaste(FavoritesList list, object target)
    {
        if (IsEmpty) return "The clipboard is empty.";
        if (target is HpdNode t && !NodeTree.Contains(list, t)) return "The paste target is not in this favorites list.";
        if (target is not (FavoritesList or HpdNode)) return "Paste into a favorites list or one of its systems, departments or sites.";
        if (target is FavoritesList fl && !ReferenceEquals(fl, list)) return "The paste target is a different favorites list.";
        foreach (var item in _items)
            if (Reject(item, target) is { } reason) return reason;
        return null;
    }

    public bool CanPaste(FavoritesList list, object target) => WhyCannotPaste(list, target) is null;

    /// <summary>
    /// Pastes fresh copies of every item into <paramref name="target"/> (the list itself, or a
    /// system/department/site in it). <paramref name="index"/> is a position in the target's
    /// children (or the list's items); when omitted, items go to the end — except sites in a
    /// trunked system, which go after the last existing site (sites precede T-Groups in Uniden
    /// files).
    /// </summary>
    public PasteResult Paste(FavoritesList list, object target, int? index = null)
    {
        if (WhyCannotPaste(list, target) is { } reason) return PasteResult.Rejected(reason);

        var copies = _items.Select(NodeCloner.CloneNode).ToList();
        if (target is FavoritesList)
        {
            var at = Math.Clamp(index ?? list.Items.Count, 0, list.Items.Count);
            list.Items.InsertRange(at, copies);
        }
        else
        {
            var parent = (HpdNode)target;
            var at = index is { } i ? Math.Clamp(i, 0, parent.Children.Count) : (int?)null;
            foreach (var copy in copies)
            {
                var pos = at ?? DefaultPosition(parent, copy);
                parent.Children.Insert(pos, copy);
                if (at is not null) at++;
            }
        }

        var warnings = TgidWarnings(list, target, copies);
        var where = target is FavoritesList ? "the list" : $"'{((HpdNode)target).Name}'";
        return new PasteResult(true, $"Pasted {NodeTree.Summarize(copies)} into {where}.", copies, warnings);
    }

    private static int DefaultPosition(HpdNode parent, HpdNode copy)
    {
        if (parent is TrunkSystem && copy is Site)
        {
            var lastSite = parent.Children.FindLastIndex(c => c is Site);
            if (lastSite >= 0) return lastSite + 1;
            var firstGroup = parent.Children.FindIndex(c => c is TalkgroupGroup);
            if (firstGroup >= 0) return firstGroup;
        }
        return parent.Children.Count;
    }

    private static string? Reject(HpdNode item, object target) => item switch
    {
        SystemNode when target is not FavoritesList =>
            "Systems can only be pasted at the top level of a favorites list.",
        ChannelGroup when target is not ConventionalSystem =>
            "A conventional department (C-Group) can only be pasted into a conventional system.",
        TalkgroupGroup when target is not TrunkSystem =>
            "A trunked department (T-Group) can only be pasted into a trunked system.",
        Site when target is not TrunkSystem =>
            "Sites can only be pasted into a trunked system.",
        ConventionalChannel when target is not ChannelGroup =>
            "Channels can only be pasted into a conventional department (C-Group).",
        Talkgroup when target is not TalkgroupGroup =>
            "Talkgroups can only be pasted into a trunked department (T-Group).",
        SiteFrequency when target is not Site =>
            "Site frequencies can only be pasted into a site.",
        SystemNode or ChannelGroup or TalkgroupGroup or Site or ConventionalChannel or Talkgroup or SiteFrequency => null,
        _ => $"Cannot paste a {item.GetType().Name}.",
    };

    /// <summary>Talkgroups whose TGID isn't valid for the target system's type (warning only).</summary>
    private static IReadOnlyList<ValidationIssue> TgidWarnings(FavoritesList list, object target, IEnumerable<HpdNode> copies)
    {
        TrunkSystem? system = target as TrunkSystem;
        if (system is null && target is HpdNode n && NodeTree.TryFindParent(list, n, out _, out var sys)) system = sys as TrunkSystem;
        if (system is null) return Array.Empty<ValidationIssue>();

        var talkgroups = copies.SelectMany(c => c is Talkgroup t ? new[] { t } : NodeTree.Descendants(c).OfType<Talkgroup>());
        return talkgroups
            .Where(t => !TgidFormat.IsValid(system.SystemType, t.Tgid))
            .Select(t => new ValidationIssue(Severity.Warning, $"{system.Name} / {t.Name}",
                $"TGID '{t.Tgid}' is not valid for a {system.SystemType} system.", t))
            .ToList();
    }

    // ---------------------------------------------------------------- text form

    /// <summary>The copied subtrees as .hpd lines, with the standard favorites header.</summary>
    public string ToText(string newLine = "\r\n")
    {
        var file = HpdFile.CreateNew();
        file.NewLine = newLine;
        foreach (var item in _items) file.Records.AddRange(item.Flatten());
        return file.ToString();
    }

    /// <summary>
    /// Reads clipboard text back into nodes. Structure errors (a line that belongs to nothing,
    /// no items at all) and value errors from <see cref="Validator"/> make the result fail —
    /// text from outside the app is checked before it can reach a list. Warnings are reported
    /// but don't block. CRLF and LF text are both accepted; the TargetModel/FormatVersion
    /// header is optional, and blank lines at the very start or end (often added by other
    /// programs' clipboards) are ignored.
    /// </summary>
    public static ClipboardParseResult FromText(string? text)
    {
        var errors = new List<string>();
        var records = HpdFile.Parse(text ?? "").Records;
        int start = 0, end = records.Count;
        while (start < end && records[start].IsBlank) start++;
        while (end > start && records[end - 1].IsBlank) end--;

        var roots = new List<HpdNode>();
        SystemNode? system = null;
        HpdNode? container = null;

        void Root(HpdNode n, HpdNode? newContainer)
        {
            roots.Add(n);
            system = n as SystemNode;
            container = newContainer;
        }

        for (int i = start; i < end; i++)
        {
            var r = records[i];
            var line = i + 1;
            if (roots.Count == 0 && NodeTree.IsHeader(r)) continue;

            switch (r.Keyword)
            {
                case ConventionalSystem.Keyword: { var n = new ConventionalSystem(r); Root(n, n); break; }
                case TrunkSystem.Keyword: { var n = new TrunkSystem(r); Root(n, n); break; }

                // Inside a system the rules match FavoritesList.FromHpdFile exactly; with no system
                // above it, a department or site starts a new top-level item.
                case ChannelGroup.Keyword when system is ConventionalSystem cs:
                    { var g = new ChannelGroup(r); cs.Children.Add(g); container = g; break; }
                case ChannelGroup.Keyword when system is null:
                    { var g = new ChannelGroup(r); Root(g, g); break; }
                case TalkgroupGroup.Keyword when system is TrunkSystem ts:
                    { var g = new TalkgroupGroup(r); ts.Children.Add(g); container = g; break; }
                case TalkgroupGroup.Keyword when system is null:
                    { var g = new TalkgroupGroup(r); Root(g, g); break; }
                case Site.Keyword when system is TrunkSystem ts2:
                    { var s = new Site(r); ts2.Children.Add(s); container = s; break; }
                case Site.Keyword when system is null:
                    { var s = new Site(r); Root(s, s); break; }

                case ConventionalChannel.Keyword when container is ChannelGroup g:
                    g.Children.Add(new ConventionalChannel(r)); break;
                case ConventionalChannel.Keyword when system is null:
                    Root(new ConventionalChannel(r), null); break;
                case Talkgroup.Keyword when container is TalkgroupGroup g2:
                    g2.Children.Add(new Talkgroup(r)); break;
                case Talkgroup.Keyword when system is null:
                    Root(new Talkgroup(r), null); break;
                case SiteFrequency.Keyword when container is Site s2:
                    s2.Children.Add(new SiteFrequency(r)); break;
                case SiteFrequency.Keyword when system is null:
                    Root(new SiteFrequency(r), null); break;

                default:
                    if (container is not null) container.Children.Add(r); // kept verbatim, in position
                    else errors.Add(roots.Count == 0
                        ? $"Line {line}: '{r.Keyword}' comes before any system, department, site, channel or talkgroup."
                        : $"Line {line}: '{r.Keyword}' does not belong to the channel or talkgroup above it.");
                    break;
            }
        }

        if (roots.Count == 0 && errors.Count == 0)
            errors.Add("The clipboard text has no systems, departments, sites, channels or talkgroups.");

        var issues = ValidateFragment(roots);
        var ok = errors.Count == 0 && issues.All(i => i.Severity != Severity.Error);
        return new ClipboardParseResult(ok ? new NodeClipboard(roots) : null, errors, issues);
    }

    /// <summary>
    /// Runs the normal list <see cref="Validator"/> over the fragment by hanging loose
    /// departments/channels/sites under throw-away containers, then keeps only the issues
    /// about the fragment's own nodes. TGIDs are checked against their real system only on
    /// paste (the scratch trunked system has no type), see <see cref="Paste"/>.
    /// </summary>
    private const string ScratchName = "(clipboard)";

    private static IReadOnlyList<ValidationIssue> ValidateFragment(IReadOnlyList<HpdNode> roots)
    {
        if (roots.Count == 0) return Array.Empty<ValidationIssue>();
        var scratch = new FavoritesList();
        var conv = new ConventionalSystem(new HpdRecord(ConventionalSystem.Keyword));
        var convGroup = new ChannelGroup(new HpdRecord(ChannelGroup.Keyword));
        var trunk = new TrunkSystem(new HpdRecord(TrunkSystem.Keyword));
        var trunkGroup = new TalkgroupGroup(new HpdRecord(TalkgroupGroup.Keyword));
        var trunkSite = new Site(new HpdRecord(Site.Keyword));
        foreach (var n in new HpdNode[] { conv, convGroup, trunk, trunkGroup, trunkSite }) n.Name = ScratchName;
        conv.Children.Add(convGroup);
        trunk.Children.Add(trunkSite);
        trunk.Children.Add(trunkGroup);
        scratch.Items.Add(conv);
        scratch.Items.Add(trunk);

        foreach (var root in roots)
        {
            switch (root)
            {
                case SystemNode s: scratch.Items.Add(s); break;
                case ChannelGroup g: conv.Children.Add(g); break;
                case ConventionalChannel c: convGroup.Children.Add(c); break;
                case TalkgroupGroup g: trunk.Children.Add(g); break;
                case Site s: trunk.Children.Add(s); break;
                case Talkgroup t: trunkGroup.Children.Add(t); break;
                case SiteFrequency f: trunkSite.Children.Add(f); break;
            }
        }

        var own = new HashSet<HpdNode>(roots.Concat(roots.SelectMany(NodeTree.Descendants)));
        return Validator.Validate(scratch).Where(i => i.Node is not null && own.Contains(i.Node)).ToList();
    }
}

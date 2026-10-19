using SdsStudio.Core.Diff;
using SdsStudio.Core.Favorites;
using SdsStudio.Core.Hpd;
using SdsStudio.Core.Settings;
using SdsStudio.Core.Validation;

namespace SdsStudio.Core.Sync;

/// <summary>What a sync does to one favorites list on the target card.</summary>
public enum SyncAction
{
    /// <summary>On the source, not on the target: copied across as a new list.</summary>
    Add,
    /// <summary>On both, different: the target's copy is replaced with the source's.</summary>
    Update,
    /// <summary>Only on the target, and "remove lists that aren't on the source" is on: deleted.</summary>
    Remove,
    /// <summary>On both and identical: nothing to do.</summary>
    Unchanged,
    /// <summary>Only on the target, and removing extras is off: left alone.</summary>
    Keep,
}

/// <summary>Which optional profile.cfg sections to copy as well. All off by default.</summary>
public sealed record SyncOptions
{
    /// <summary>Delete target lists that the source doesn't have. Off by default.</summary>
    public bool DeleteExtraLists { get; init; }
    /// <summary>Copy the custom search ranges (profile.cfg LimitSearch records).</summary>
    public bool CopyCustomSearches { get; init; }
    /// <summary>Copy the fire tone-out channels (profile.cfg ToneOut records).</summary>
    public bool CopyToneOuts { get; init; }
    /// <summary>Copy the Close Call settings (profile.cfg CloseCall record).</summary>
    public bool CopyCloseCall { get; init; }

    public bool CopiesAnySettings => CopyCustomSearches || CopyToneOuts || CopyCloseCall;
}

/// <summary>One list's line in the preview.</summary>
public sealed record SyncListPlan(SyncAction Action, string Name, string? SourceFile, string? TargetFile,
    IReadOnlyList<ListChange> Changes, IReadOnlyList<string> Notes)
{
    public int Added => Changes.Count(c => c.Kind == ChangeKind.Added);
    public int Removed => Changes.Count(c => c.Kind == ChangeKind.Removed);
    public int Changed => Changes.Count(c => c.Kind == ChangeKind.Changed);

    public string ActionText => Action switch
    {
        SyncAction.Add => "Add",
        SyncAction.Update => "Update",
        SyncAction.Remove => "Remove",
        SyncAction.Unchanged => "Unchanged",
        _ => "Keep",
    };

    /// <summary>e.g. "3 added, 1 removed, 2 changed" or "Not on the source; left as it is".</summary>
    public string ChangeText
    {
        get
        {
            var core = Action switch
            {
                SyncAction.Add => Added == 0 ? "New on this card (an empty list)" : $"New on this card ({Added} {(Added == 1 ? "item" : "items")})",
                SyncAction.Remove => "Not on the source; will be deleted",
                SyncAction.Keep => "Not on the source; left as it is",
                SyncAction.Unchanged => "Already the same",
                _ => Changes.Count == 0 ? "" : $"{Added} added, {Removed} removed, {Changed} changed",
            };
            var all = new[] { core }.Concat(Notes).Where(s => s.Length > 0);
            return string.Join(". ", all);
        }
    }
}

/// <summary>One optional settings section's line in the preview.</summary>
public sealed record SyncSettingsPlan(string Section, string Keyword, bool Changes, int SourceRecords, int TargetRecords, string Note)
{
    public string ActionText => Changes ? "Update" : "Unchanged";
}

/// <summary>Everything a sync would do, plus the validation that decides whether it may.</summary>
public sealed record SyncPreview(
    string SourcePath, string TargetPath, ScannerModel SourceModel, ScannerModel TargetModel, SyncOptions Options,
    IReadOnlyList<SyncListPlan> Lists, IReadOnlyList<SyncSettingsPlan> Settings, IReadOnlyList<ValidationIssue> Issues)
{
    /// <summary>Validation errors block the sync (as they block Save to card).</summary>
    public bool IsBlocked => Issues.Any(i => i.Severity == Severity.Error);

    public bool HasChanges =>
        Lists.Any(l => l.Action is SyncAction.Add or SyncAction.Update or SyncAction.Remove) || Settings.Any(s => s.Changes);

    public string Summary
    {
        get
        {
            int add = Count(SyncAction.Add), upd = Count(SyncAction.Update), rem = Count(SyncAction.Remove),
                same = Count(SyncAction.Unchanged), keep = Count(SyncAction.Keep), set = Settings.Count(s => s.Changes);
            var s = $"{add} to add, {upd} to update, {rem} to remove, {same} unchanged"
                    + (keep > 0 ? $", {keep} kept (only on the target)" : "")
                    + (set > 0 ? $"; {set} settings {(set == 1 ? "section" : "sections")} to copy" : "") + ".";
            return s;
        }
    }

    private int Count(SyncAction a) => Lists.Count(l => l.Action == a);
}

/// <summary>What a sync did.</summary>
public sealed record SyncResult(SyncPreview Preview, bool Applied, string? BackupPath, string? ProfileBackupPath,
    IReadOnlyList<string> FilesWritten, IReadOnlyList<string> FilesRemoved, string Message);

/// <summary>
/// Card-to-card sync: keep ONE set of favorites lists and write it to both radios (e.g. the SDS100
/// handheld's card and the SDS200 base's card). <see cref="Preview"/> compares the source card's
/// favorites (f_list.cfg plus every list file) with the target's; <see cref="Apply"/> writes the
/// difference to the target with the card-write discipline (target backed up first, files copied
/// byte-for-byte, app_data.cfg deleted afterwards).
///
/// MODEL DIFFERENCES. Favorites list files are the same format on both models (header
/// "TargetModel BCDx36HP"), and every favorites value has the same range on both (File Spec:
/// C-Freq/TGID "Volume Offset -3..3", "Alert Volume Auto/1-15"), so list files copy unchanged. The
/// model-specific values all live in profile.cfg — GlobalSetting Volume "0-29 (Mobile) / 0-15
/// (Handy)" and Squelch "0-19 (Mobile) / 0-15 (Handy)", Backlight columns marked "Only SDS100" or
/// "Only SDS200", Battery (Handy only), plus owner info, location, display and clock — which is why
/// profile.cfg is per-radio and is NEVER copied as a whole. Only three self-contained sections may
/// be copied, each opt-in: custom search ranges (LimitSearch), fire tone-outs (ToneOut) and Close
/// Call (CloseCall record only; the Close Call MODE lives in GlobalSetting beside volume/squelch and
/// is not copied). Those are validated with <see cref="SettingsValidator"/> against the TARGET
/// card's model.
///
/// MATCHING. Lists are matched by their display name (case-insensitive; a repeated name matches
/// the same-numbered repeat on the other card), not by file name: each card numbers its own files
/// (f_000001.hpd...), and an updated list keeps the TARGET's file name.
///
/// F_LIST.CFG DECISION — which [F-List] columns sync and which are kept per radio:
///   Synced from the source (they describe the list itself, so both radios should agree):
///     UserName (the list's name), Quick key, NumberTag.
///   Kept as they are on the target (they are "what this radio is scanning right now", changed on
///   the radio itself, and a handheld in the car and a base at home are rarely set the same way):
///     LocationControl, Monitor (list on/off), Startup keys 0-9 and the 100 S-Qkey_00..99 system
///     quick-key on/off columns, plus any columns past those and the list's position in f_list.cfg.
///   A list NEW to the target takes all of its columns from the source (the target has no state for
///   it yet), with the target's own new file name. Records other than [F-List] in the target's
///   f_list.cfg are untouched. A favorites-list quick key used twice on the resulting target is
///   reported as a warning (the radio's own handling of the clash is unverified).
/// </summary>
public static class CardSync
{
    /// <summary>The sections <see cref="SyncOptions"/> can copy, in profile.cfg keyword form.</summary>
    public static readonly IReadOnlyList<(string Section, string Keyword)> CopyableSettings = new[]
    {
        ("Custom searches", CustomSearchRange.Keyword),
        ("Fire tone-outs", ToneOutChannel.Keyword),
        ("Close Call", CloseCallSettings.Keyword),
    };

    public static SyncPreview Preview(SdCard source, SdCard target, SyncOptions? options = null) =>
        Plan(source, target, options ?? new SyncOptions()).Preview;

    /// <summary>
    /// Re-plans (so it acts on the cards as they are now, not as they were when a preview was
    /// shown) and, unless validation errors block it, writes the result to the target.
    /// </summary>
    public static SyncResult Apply(SdCard source, SdCard target, SyncOptions? options = null)
    {
        var plan = Plan(source, target, options ?? new SyncOptions());
        var p = plan.Preview;
        if (p.IsBlocked)
            return new SyncResult(p, false, null, null, Array.Empty<string>(), Array.Empty<string>(),
                "Nothing was written — fix the errors listed first.");
        if (!p.HasChanges)
            return new SyncResult(p, false, null, null, Array.Empty<string>(), Array.Empty<string>(),
                "Nothing to do — the target card already matches.");

        var session = SdCard.Open(target.DataRoot); // a fresh session object, so its backup is a new one
        var backup = session.TakeBackup();
        Directory.CreateDirectory(session.FavoritesFolder);
        var written = new List<string>();
        var removed = new List<string>();

        foreach (var l in p.Lists)
        {
            switch (l.Action)
            {
                case SyncAction.Add or SyncAction.Update:
                    // Byte-for-byte copy: the source file is what the user built; never rebuild it.
                    File.Copy(Path.Combine(source.FavoritesFolder, l.SourceFile!), Path.Combine(session.FavoritesFolder, l.TargetFile!), overwrite: true);
                    written.Add(l.TargetFile!);
                    break;
                case SyncAction.Remove:
                    var path = Path.Combine(session.FavoritesFolder, l.TargetFile!);
                    if (File.Exists(path)) { File.Delete(path); removed.Add(l.TargetFile!); }
                    break;
            }
        }
        if (plan.IndexChanged)
        {
            session.SaveIndex(plan.TargetIndex); // backup already taken; deletes app_data.cfg
            written.Add("f_list.cfg");
        }
        string? profileBackup = null;
        if (plan.TargetProfile is { } profile && p.Settings.Any(s => s.Changes))
        {
            session.SaveProfile(profile); // backs up profile.cfg first; deletes app_data.cfg
            profileBackup = session.SettingsBackupPaths.TryGetValue(ProfileConfig.FileName, out var pb) ? pb : null;
            written.Add(ProfileConfig.FileName);
        }
        session.InvalidateResumeState();
        return new SyncResult(p, true, backup, profileBackup, written, removed,
            $"Copied to the target card: {p.Summary}" + (backup is null ? "" : $" The target's previous lists are backed up in {backup}."));
    }

    // ------------------------------------------------------------------ planning

    private sealed record PlanResult(SyncPreview Preview, FavoritesIndex TargetIndex, bool IndexChanged, ProfileConfig? TargetProfile);

    private static PlanResult Plan(SdCard source, SdCard target, SyncOptions options)
    {
        var issues = new List<ValidationIssue>();
        var sourceModel = source.ReadScannerModel();
        var targetModel = target.ReadScannerModel();
        if (source.IsSameCardAs(target))
            issues.Add(new(Severity.Error, "(cards)", "The source and target are the same card. Pick the other radio's card as the target."));
        if (targetModel == ScannerModel.Unknown)
            issues.Add(new(Severity.Info, "(target)", "The target card's model couldn't be read (no profile.cfg ProductName or scanner.inf); settings are checked against the wider SDS200 limits."));

        if (sourceModel != ScannerModel.Unknown && targetModel != ScannerModel.Unknown && sourceModel != targetModel)
            issues.Add(new(Severity.Info, "(cards)",
                $"Copying from an {sourceModel} card to an {targetModel} card. Favorites lists are the same format on both; the {targetModel}'s own settings (profile.cfg) are kept"
                + (options.CopiesAnySettings ? " except the sections you chose to copy." : ".")));

        var sourceIndex = source.LoadIndex();
        var targetIndex = target.LoadIndex(); // load-then-modify: everything not synced stays as the target has it
        var originalIndexText = targetIndex.File.ToString();

        var sourceEntries = sourceIndex.Entries;
        var targetEntries = targetIndex.Entries;
        var targetByKey = KeyByName(targetEntries);
        var matchedTargets = new HashSet<FavoritesListEntry>(ReferenceEqualityComparer.Instance);
        var used = UsedFileNames(target, targetEntries);
        var plans = new List<SyncListPlan>();

        foreach (var (key, se) in KeyByName(sourceEntries))
        {
            var sourcePath = Path.Combine(source.FavoritesFolder, se.FileName);
            if (!File.Exists(sourcePath))
            {
                issues.Add(new(Severity.Error, $"[{se.UserName}]", $"Listed in the source's f_list.cfg but {se.FileName} is missing, so it can't be copied."));
                continue;
            }
            var sourceList = FavoritesList.Load(sourcePath);
            foreach (var i in Validator.Validate(sourceList).Where(i => i.Severity != Severity.Info))
                issues.Add(i with { Path = $"[{se.UserName}] {i.Path}" });

            if (targetByKey.FirstOrDefault(t => t.Key == key) is { Value: { } te })
            {
                matchedTargets.Add(te);
                var notes = new List<string>();
                if (te.UserName != se.UserName) notes.Add($"Renamed '{te.UserName}' → '{se.UserName}'");
                if (te.QuickKey != se.QuickKey) notes.Add($"List quick key {te.QuickKey} → {se.QuickKey}");
                if (te.NumberTag != se.NumberTag) notes.Add($"List number tag {te.NumberTag} → {se.NumberTag}");
                te.UserName = se.UserName;
                te.QuickKey = se.QuickKey;
                te.NumberTag = se.NumberTag;

                var targetPath = Path.Combine(target.FavoritesFolder, te.FileName);
                IReadOnlyList<ListChange> changes = Array.Empty<ListChange>();
                var fileDiffers = true;
                if (File.Exists(targetPath))
                {
                    fileDiffers = !File.ReadAllBytes(sourcePath).AsSpan().SequenceEqual(File.ReadAllBytes(targetPath));
                    if (fileDiffers)
                    {
                        changes = ListDiff.Compare(FavoritesList.Load(targetPath), sourceList);
                        if (changes.Count == 0) notes.Add("Files differ only in lines SDS Studio doesn't compare (headers, layout or unknown records)");
                    }
                }
                else notes.Add($"{te.FileName} was missing on the target");
                var action = fileDiffers || notes.Count > 0 ? SyncAction.Update : SyncAction.Unchanged;
                plans.Add(new SyncListPlan(action, se.UserName, se.FileName, te.FileName, changes, notes));
            }
            else
            {
                var newName = NextFree(used);
                var record = se.Record.Clone();
                var entry = new FavoritesListEntry(record) { FileName = newName };
                targetIndex.File.Records.Add(entry.Record);
                plans.Add(new SyncListPlan(SyncAction.Add, se.UserName, se.FileName, newName,
                    ListDiff.Compare(FavoritesList.CreateNew(), sourceList), Array.Empty<string>()));
            }
        }

        foreach (var te in targetEntries.Where(e => !matchedTargets.Contains(e)))
        {
            if (options.DeleteExtraLists)
            {
                targetIndex.File.Records.Remove(te.Record);
                plans.Add(new SyncListPlan(SyncAction.Remove, te.UserName, null, te.FileName, Array.Empty<ListChange>(), Array.Empty<string>()));
            }
            else plans.Add(new SyncListPlan(SyncAction.Keep, te.UserName, null, te.FileName, Array.Empty<ListChange>(), Array.Empty<string>()));
        }

        foreach (var dup in targetIndex.Entries.Where(e => IsKey(e.QuickKey)).GroupBy(e => e.QuickKey).Where(g => g.Count() > 1))
            issues.Add(new(Severity.Warning, "f_list.cfg",
                $"Favorites-list quick key {dup.Key} would be used by {string.Join(" and ", dup.Select(e => $"'{e.UserName}'"))} on the target."));

        var (settingsPlans, targetProfile) = PlanSettings(source, target, targetModel, options, issues);
        var indexChanged = !string.Equals(targetIndex.File.ToString(), originalIndexText, StringComparison.Ordinal);
        var preview = new SyncPreview(source.DataRoot, target.DataRoot, sourceModel, targetModel, options,
            plans, settingsPlans, issues.OrderByDescending(i => i.Severity).ToList());
        return new PlanResult(preview, targetIndex, indexChanged, targetProfile);
    }

    private static bool IsKey(string v) => v.Length > 0 && !v.Equals("Off", StringComparison.OrdinalIgnoreCase);

    /// <summary>(name key, entry) pairs: lower-cased name plus its occurrence number, so repeats match in order.</summary>
    private static List<KeyValuePair<string, FavoritesListEntry>> KeyByName(IEnumerable<FavoritesListEntry> entries)
    {
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        var result = new List<KeyValuePair<string, FavoritesListEntry>>();
        foreach (var e in entries)
        {
            var name = e.UserName.Trim().ToUpperInvariant();
            var n = seen.GetValueOrDefault(name) + 1;
            seen[name] = n;
            result.Add(new($"{name}\u0001{n}", e));
        }
        return result;
    }

    private static HashSet<string> UsedFileNames(SdCard card, IEnumerable<FavoritesListEntry> entries)
    {
        var used = new HashSet<string>(entries.Select(e => e.FileName), StringComparer.OrdinalIgnoreCase);
        if (Directory.Exists(card.FavoritesFolder))
            foreach (var f in Directory.GetFiles(card.FavoritesFolder)) used.Add(Path.GetFileName(f));
        return used;
    }

    /// <summary>The next f_xxxxxx.hpd name not used on the target (the same numbering as <see cref="SdCard.NextListFileName"/>).</summary>
    private static string NextFree(HashSet<string> used)
    {
        for (int n = 1; n <= 999_999; n++)
        {
            var name = $"f_{n:000000}.hpd";
            if (!used.Contains(name) && !used.Contains($"favorites_{n:000000}.hpd")) { used.Add(name); return name; }
        }
        throw new InvalidOperationException("No free favorites list file names on the target card.");
    }

    private static (IReadOnlyList<SyncSettingsPlan>, ProfileConfig?) PlanSettings(SdCard source, SdCard target, ScannerModel targetModel,
        SyncOptions options, List<ValidationIssue> issues)
    {
        if (!options.CopiesAnySettings) return (Array.Empty<SyncSettingsPlan>(), null);
        var sp = source.LoadProfile();
        var tp = target.LoadProfile(); // load-then-modify: only the chosen sections change
        if (sp is null || tp is null)
        {
            issues.Add(new(Severity.Error, ProfileConfig.FileName,
                $"The {(sp is null ? "source" : "target")} card has no profile.cfg, so its settings can't be copied. Turn the settings options off to copy only the favorites lists."));
            return (Array.Empty<SyncSettingsPlan>(), null);
        }

        var plans = new List<SyncSettingsPlan>();
        var keywords = new List<string>();
        void Section(bool on, string section, string keyword)
        {
            if (!on) return;
            var from = sp.File.FindAll(keyword).ToList();
            var to = tp.File.FindAll(keyword).ToList();
            if (from.Concat(to).Any(r => r.Fields.Any(f => f.Contains('\r') || f.Contains('\n'))))
            {
                issues.Add(new(Severity.Error, keyword, $"A {keyword} line has an unusual line ending, so it isn't safe to copy automatically."));
                return;
            }
            var same = from.Select(r => r.ToLine()).SequenceEqual(to.Select(r => r.ToLine()), StringComparer.Ordinal);
            var note = from.Count == 0 ? "None on the source; the target's would be removed" : "";
            if (from.Count == 0 && to.Count > 0)
            {
                // Copying "nothing" would wipe the target's section — never do that silently.
                issues.Add(new(Severity.Warning, keyword, $"The source card has no {section.ToLowerInvariant()}, so the target's are left as they are."));
                plans.Add(new SyncSettingsPlan(section, keyword, false, 0, to.Count, "None on the source; the target's are kept"));
                return;
            }
            if (!same) ReplaceSection(tp.File, keyword, from);
            keywords.Add(keyword);
            plans.Add(new SyncSettingsPlan(section, keyword, !same, from.Count, to.Count, note));
        }
        Section(options.CopyCustomSearches, "Custom searches", CustomSearchRange.Keyword);
        Section(options.CopyToneOuts, "Fire tone-outs", ToneOutChannel.Keyword);
        Section(options.CopyCloseCall, "Close Call", CloseCallSettings.Keyword);

        // Validated against the TARGET's model; only the copied sections can block.
        foreach (var i in SettingsValidator.Validate(tp, targetModel)
                     .Where(i => i.Severity != Severity.Info && keywords.Any(k => i.Path.StartsWith(k, StringComparison.Ordinal))))
            issues.Add(i with { Path = $"[{ProfileConfig.FileName}] {i.Path}" });
        return (plans, tp);
    }

    /// <summary>
    /// Replaces every <paramref name="keyword"/> record in <paramref name="file"/> with clones of
    /// <paramref name="records"/>, placed where the first old one was (or at the end when the
    /// target had none — that placement is unverified on hardware).
    /// </summary>
    private static void ReplaceSection(HpdFile file, string keyword, IReadOnlyList<HpdRecord> records)
    {
        var at = file.Records.FindIndex(r => r.Keyword == keyword);
        file.Records.RemoveAll(r => r.Keyword == keyword);
        if (at < 0 || at > file.Records.Count)
        {
            // Before any trailing blank lines, so the file's ending is unchanged.
            at = file.Records.Count;
            while (at > 0 && file.Records[at - 1].IsBlank) at--;
        }
        file.Records.InsertRange(at, records.Select(r => r.Clone()));
    }
}

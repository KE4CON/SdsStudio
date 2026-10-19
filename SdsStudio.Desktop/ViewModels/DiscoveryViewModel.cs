using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SdsStudio.Core;
using SdsStudio.Core.CardFolders;
using SdsStudio.Core.Favorites;
using SdsStudio.Core.Import;

namespace SdsStudio.Desktop.ViewModels;

/// <summary>One discovery run in the "Discovery run" box.</summary>
public sealed record DiscoveryRunChoice(DiscoveryRunInfo Info)
{
    public string Label => $"{(Info.Kind == DiscoveryKind.Conventional ? "Conventional" : "Trunk")} · {Info.Label}";
    public override string ToString() => Label;
}

/// <summary>Where "Add to favorites list" puts the selected items: an existing department, or a new one.</summary>
/// <param name="SystemIndex">Index among the list's systems of the run's kind; -1 = a new "Discovery" system.</param>
/// <param name="GroupIndex">Index among that system's departments; -1 = a new department.</param>
public sealed record DiscoveryTarget(string Label, int SystemIndex, int GroupIndex)
{
    public bool IsNewDepartment => GroupIndex < 0;
    public override string ToString() => Label;
}

/// <summary>One recording of the selected item.</summary>
public sealed record DiscoveryRecordingRow(DiscoveryRecording Recording)
{
    public string Label => (Recording.Time is { } t ? t.ToString("MM/dd/yyyy HH:mm:ss", CultureInfo.InvariantCulture) + "   " : "") + Recording.FileName;
}

/// <summary>One found channel or talkgroup, ready to show.</summary>
public sealed class DiscoveryItemRow
{
    public DiscoveryItemRow(DiscoveryItem item) => Item = item;
    public DiscoveryItem Item { get; }

    public string WhatText => Item.Kind == DiscoveryKind.Conventional
        ? Item.FrequencyHz is { } hz ? Frequency.FormatMHz(hz) : "?"
        : Item.Tgid;
    public string ModeText => Item.Kind == DiscoveryKind.Conventional
        ? JoinNonEmpty(Item.Modulation, Item.Tone.Kind == DiscoveryToneKind.None ? "" : Item.Tone.Display)
        : JoinNonEmpty(Item.AudioMode, Item.DigitalCode);
    public string HitsText => Item.Hits?.ToString(CultureInfo.InvariantCulture) ?? "—";
    public string LastHeardText => Item.LastHeard?.ToString("MM/dd HH:mm:ss", CultureInfo.InvariantCulture) ?? "—";
    public string NameText => Item.Name;
    public string KnownText => Item.Known switch { true => "Known", false => "New", _ => "" } + (Item.Avoid == true ? ", avoided" : "");
    public string RecordedMark => Item.Recordings.Count > 0 ? $"♪{Item.Recordings.Count}" : "";

    public string DetailText
    {
        get
        {
            var lines = new List<string> { Item.Display };
            if (Item.Kind == DiscoveryKind.Conventional)
            {
                lines.Add($"Modulation: {Or(Item.Modulation)}");
                lines.Add($"Tone / code: {Item.Tone.Display}");
                if (Item.Type.Length > 0) lines.Add($"Type: {(Item.Type == "S" ? "site (trunk) frequency" : Item.Type == "C" ? "conventional frequency" : Item.Type)}");
            }
            else
            {
                lines.Add($"Audio: {Or(Item.AudioMode)}");
                if (Item.DigitalCode.Length > 0) lines.Add($"NAC / Color Code / RAN: {Item.DigitalCode}");
                if (Item.TdmaSlot.Length > 0) lines.Add($"TDMA slot: {Item.TdmaSlot}");
                if (Item.UnitIds.Count > 0) lines.Add($"Unit IDs: {string.Join(", ", Item.UnitIds.Take(12))}{(Item.UnitIds.Count > 12 ? ", …" : "")}");
            }
            if (Item.Name.Length > 0) lines.Add($"Name in the database: {Item.Name}");
            lines.Add($"Hits: {HitsText}" + (Item.SummaryDurationSeconds is { } d ? $" · duration {d} s" : ""));
            if (Item.FirstHeard is { } f) lines.Add($"First heard: {f.ToString("MM/dd/yyyy HH:mm:ss", CultureInfo.InvariantCulture)}");
            if (Item.LastHeard is { } l) lines.Add($"Last heard: {l.ToString("MM/dd/yyyy HH:mm:ss", CultureInfo.InvariantCulture)}");
            if (KnownText.Length > 0) lines.Add($"Status: {KnownText}");
            lines.Add($"Read from: {string.Join(", ", Item.Sources)}" + (Item.FolderName.Length > 0 ? $" (folder {Item.FolderName})" : ""));
            return string.Join(Environment.NewLine, lines);
        }
    }

    private static string Or(string s) => s.Length > 0 ? s : "not logged";
    private static string JoinNonEmpty(params string[] parts) => string.Join(" · ", parts.Where(p => p.Length > 0));
}

/// <summary>
/// The Discovery window (Program tab → "Discovery…"): browse the scanner's own discovery results
/// on the card, play their recordings, and add chosen channels / talkgroups to a department of the
/// open favorites list. All file reading is in <see cref="DiscoveryReader"/> and all list changes in
/// <see cref="DiscoveryFavorites"/>; the change goes through the Program tab's undo history when it
/// can (<see cref="AppServices.ListEditor"/>). The card is only read.
/// </summary>
public partial class DiscoveryViewModel : ViewModelBase
{
    public const string NewSystemName = "Discovery";
    public const string NoCardMessage = "Open your SD card on the Program tab first — discovery results are read from the card.";
    public const string NoRunsMessage =
        "This card has no discovery results (BCDx36HP/discovery/Conventional or /Trunk is empty or missing). " +
        "Run Discovery on the scanner, then open the card again.";
    public const string NoListMessage = "No favorites list is open. Pick a list on the Program tab to add found items to it.";

    private readonly AppServices _app;
    private readonly ActivityRecordingPlayer _player;
    private CancellationTokenSource? _loadCts;
    private DiscoveryRun? _run;

    public DiscoveryViewModel(AppServices app, ActivityRecordingPlayer? player = null)
    {
        _app = app;
        _player = player ?? new ActivityRecordingPlayer();
        _app.PropertyChanged += OnAppPropertyChanged;
        _app.ListEdited += OnListEdited;
        LoadRuns();
    }

    // ------------------------------------------------------------------ runs

    public ObservableCollection<DiscoveryRunChoice> Runs { get; } = new();
    [ObservableProperty] public partial DiscoveryRunChoice? SelectedRun { get; set; }
    [ObservableProperty] public partial string RunSummary { get; set; } = "";
    [ObservableProperty] public partial bool IsBusy { get; set; }
    [ObservableProperty] public partial string Status { get; set; } = "";
    public bool HasRuns => Runs.Count > 0;

    /// <summary>The most recent run load (tests await it).</summary>
    public Task LoadTask { get; private set; } = Task.CompletedTask;

    /// <summary>Everything the reader could not use in this run, plus notes — "what was read and what was skipped".</summary>
    public ObservableCollection<ImportReportRow> ReadIssues { get; } = new();
    [ObservableProperty] public partial string ReadSummary { get; set; } = "";
    public bool HasReadIssues => ReadIssues.Count > 0;

    [RelayCommand]
    public void LoadRuns()
    {
        var keep = SelectedRun?.Info.FolderPath;
        Runs.Clear();
        if (_app.Card is not { } card) { Status = NoCardMessage; ClearRun(); OnPropertyChanged(nameof(HasRuns)); return; }
        try
        {
            foreach (var r in DiscoveryReader.FindRuns(card.DataRoot)) Runs.Add(new DiscoveryRunChoice(r));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status = $"Couldn't read the card's discovery folder: {ex.Message}";
        }
        OnPropertyChanged(nameof(HasRuns));
        if (Runs.Count == 0) { Status = NoRunsMessage; ClearRun(); return; }
        SelectedRun = Runs.FirstOrDefault(r => r.Info.FolderPath == keep) ?? Runs[0];
    }

    partial void OnSelectedRunChanged(DiscoveryRunChoice? value) => LoadTask = LoadRunAsync(value);

    private async Task LoadRunAsync(DiscoveryRunChoice? choice)
    {
        _loadCts?.Cancel();
        var cts = _loadCts = new CancellationTokenSource();
        ClearRun();
        if (choice is null) return;
        IsBusy = true;
        try
        {
            var run = await Task.Run(() => DiscoveryReader.ReadRun(choice.Info, cts.Token), cts.Token);
            if (cts.IsCancellationRequested) return;
            ShowRun(run);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested) { /* another run was picked */ }
        catch (Exception ex)
        {
            // The reader records bad content itself; anything reaching here is unexpected — show it, never crash.
            Status = $"Couldn't read {choice.Info.FolderName}: {ex.Message}";
        }
        finally { if (ReferenceEquals(_loadCts, cts)) IsBusy = false; }
    }

    private void ShowRun(DiscoveryRun run)
    {
        _run = run;
        OnPropertyChanged(nameof(IsTrunkRun));
        OnPropertyChanged(nameof(ItemColumnTitle));
        foreach (var item in run.Items) Items.Add(new DiscoveryItemRow(item));
        var what = run.Info.Kind == DiscoveryKind.Conventional ? ("channel", "channels") : ("talkgroup", "talkgroups");
        var settings = run.Settings?.Describe() is { Length: > 0 } d ? d + " · " : "";
        RunSummary = $"{settings}{Plural(run.Items.Count, what.Item1, what.Item2)} found";
        var sources = new List<string>();
        sources.Add(run.HasSummary ? $"summary.log ({Plural(run.SummaryLines, "line", "lines")} used)" : "no summary.log");
        sources.Add(run.HasDetail ? $"detail.log ({Plural(run.DetailLines, "line", "lines")} used)" : "no detail.log");
        sources.Add(Plural(run.ChannelFolders, "channel folder", "channel folders"));
        var skipped = run.Report.Skipped.Count();
        ReadSummary = $"Read {string.Join(", ", sources)}. {Plural(skipped, "line or folder", "lines or folders")} skipped" +
                      (run.Report.Issues.Count > skipped ? $", {Plural(run.Report.Issues.Count - skipped, "note", "notes")}." : ".");
        foreach (var issue in run.Report.Issues
                     .OrderBy(i => i.Kind switch { ImportIssueKind.Skipped => 0, ImportIssueKind.Warning => 1, _ => 2 })
                     .ThenBy(i => i.Line ?? 0))
            ReadIssues.Add(ImportReportViewModel.ToRow(issue));
        OnPropertyChanged(nameof(HasReadIssues));
        LoadTargets();
        Status = run.Items.Count == 0
            ? "Nothing was found in this run."
            : "Pick one or more rows (Ctrl+click or Shift+click for several), choose where they go, then click \"Add to favorites list\".";
    }

    private void ClearRun()
    {
        _run = null;
        Items.Clear();
        SetSelection(Array.Empty<DiscoveryItemRow>());
        ReadIssues.Clear();
        ReadSummary = "";
        RunSummary = "";
        OnPropertyChanged(nameof(HasReadIssues));
        Targets.Clear();
        SelectedTarget = null;
    }

    // ------------------------------------------------------------------ items + selection

    public ObservableCollection<DiscoveryItemRow> Items { get; } = new();
    public IReadOnlyList<DiscoveryItemRow> SelectedItems { get; private set; } = Array.Empty<DiscoveryItemRow>();
    [ObservableProperty] public partial DiscoveryItemRow? FocusedItem { get; set; }
    public ObservableCollection<DiscoveryRecordingRow> Recordings { get; } = new();
    [ObservableProperty] public partial DiscoveryRecordingRow? SelectedRecording { get; set; }
    [ObservableProperty] public partial string SelectionText { get; set; } = "Nothing selected.";
    [ObservableProperty] public partial bool IsPlaying { get; set; }
    public bool HasSelection => SelectedItems.Count > 0;
    public bool HasFocusedItem => FocusedItem is not null;
    public bool HasRecordings => Recordings.Count > 0;
    public bool IsTrunkRun => _run?.Info.Kind == DiscoveryKind.Trunk;
    public string ItemColumnTitle => IsTrunkRun ? "TGID" : "Frequency (MHz)";

    /// <summary>The view calls this from the list's SelectionChanged (multi-select).</summary>
    public void SetSelection(IReadOnlyList<DiscoveryItemRow> rows)
    {
        SelectedItems = rows;
        FocusedItem = rows.Count == 1 ? rows[0] : rows.LastOrDefault();
        SelectionText = rows.Count switch
        {
            0 => "Nothing selected.",
            1 => "1 item selected.",
            _ => $"{rows.Count} items selected.",
        };
        OnPropertyChanged(nameof(HasSelection));
        AddToFavoritesCommand.NotifyCanExecuteChanged();
    }

    partial void OnFocusedItemChanged(DiscoveryItemRow? value)
    {
        Recordings.Clear();
        if (value is not null) foreach (var r in value.Item.Recordings) Recordings.Add(new DiscoveryRecordingRow(r));
        SelectedRecording = Recordings.LastOrDefault();
        OnPropertyChanged(nameof(HasFocusedItem));
        OnPropertyChanged(nameof(HasRecordings));
    }

    [RelayCommand]
    public async Task PlayAsync()
    {
        if ((SelectedRecording ?? Recordings.LastOrDefault()) is not { } rec) { Status = "This item has no recording."; return; }
        var path = rec.Recording.Path;
        if (!File.Exists(path)) { Status = $"The recording file is missing: {path}"; return; }
        Status = $"Playing {rec.Recording.FileName}…";
        IsPlaying = true;
        try
        {
            await _player.PlayAsync(path, _app.Settings.Load().Audio.OutputDevice);
            Status = "Playback finished.";
        }
        catch (Exception ex)
        {
            // The scanner's WAV encoding isn't in the spec; anything but 16-bit PCM is refused by WavReader.
            Status = $"Couldn't play {rec.Recording.FileName}: {ex.Message}";
        }
        finally { IsPlaying = false; }
    }

    [RelayCommand]
    public void Stop()
    {
        _player.Stop();
        IsPlaying = false;
        Status = "Playback stopped.";
    }

    // ------------------------------------------------------------------ add to favorites

    public ObservableCollection<DiscoveryTarget> Targets { get; } = new();
    [ObservableProperty] public partial DiscoveryTarget? SelectedTarget { get; set; }
    [ObservableProperty] public partial string NewDepartmentName { get; set; } = "";
    /// <summary>Set after an add; shown under the buttons.</summary>
    [ObservableProperty] public partial ImportReportViewModel? AddReport { get; set; }
    public bool ShowNewDepartmentName => SelectedTarget?.IsNewDepartment == true;
    public bool HasList => _app.CurrentList is not null;
    public string TargetListText => _app.CurrentEntry is { } e ? $"Adds to favorites list: {e.UserName}" : HasList ? "Adds to the open favorites list" : NoListMessage;

    partial void OnSelectedTargetChanged(DiscoveryTarget? value)
    {
        OnPropertyChanged(nameof(ShowNewDepartmentName));
        AddToFavoritesCommand.NotifyCanExecuteChanged();
    }

    private bool CanAdd() => HasSelection && SelectedTarget is not null && HasList;

    /// <summary>Rebuilds the target choices for the current run's kind from the open list.</summary>
    public void LoadTargets()
    {
        var keep = SelectedTarget;
        Targets.Clear();
        OnPropertyChanged(nameof(HasList));
        OnPropertyChanged(nameof(TargetListText));
        if (_app.CurrentList is not { } list || _run is null) { SelectedTarget = null; return; }
        var defaultName = _run.Info.SessionName.Length > 0 ? $"Discovery {_run.Info.SessionName}" : "Discovery";
        if (string.IsNullOrWhiteSpace(NewDepartmentName)) NewDepartmentName = defaultName;

        if (_run.Info.Kind == DiscoveryKind.Conventional)
        {
            var systems = list.ConventionalSystems.ToList();
            for (int s = 0; s < systems.Count; s++)
            {
                var groups = systems[s].Groups.ToList();
                for (int g = 0; g < groups.Count; g++) Targets.Add(new DiscoveryTarget($"{systems[s].Name} → {groups[g].Name}", s, g));
                Targets.Add(new DiscoveryTarget($"{systems[s].Name} → ＋ new department", s, -1));
            }
            Targets.Add(new DiscoveryTarget($"＋ new conventional system \"{NewSystemName}\" → new department", -1, -1));
        }
        else
        {
            var systems = list.TrunkSystems.ToList();
            for (int s = 0; s < systems.Count; s++)
            {
                var groups = systems[s].Groups.ToList();
                for (int g = 0; g < groups.Count; g++) Targets.Add(new DiscoveryTarget($"{systems[s].Name} → {groups[g].Name}", s, g));
                Targets.Add(new DiscoveryTarget($"{systems[s].Name} → ＋ new department", s, -1));
            }
        }

        // Keep the user's choice; otherwise prefer the system the trunk run scanned.
        SelectedTarget = Targets.FirstOrDefault(t => t == keep)
            ?? (_run.Settings?.SystemName is { Length: > 0 } sys
                ? Targets.FirstOrDefault(t => t.Label.StartsWith(sys + " → ", StringComparison.OrdinalIgnoreCase) && !t.IsNewDepartment)
                : null)
            ?? Targets.FirstOrDefault();
        if (Targets.Count == 0 && _run.Info.Kind == DiscoveryKind.Trunk)
            Status = "The open favorites list has no trunked system to add talkgroups to. Add the system first " +
                     "(for example from the Database tab), then come back here.";
    }

    [RelayCommand(CanExecute = nameof(CanAdd))]
    public void AddToFavorites()
    {
        if (_app.CurrentList is not { } list) { Status = NoListMessage; return; }
        if (SelectedTarget is not { } target || _run is null) { Status = "Choose where the items go first."; return; }
        var items = SelectedItems.Select(r => r.Item).ToList();
        if (items.Count == 0) { Status = "Select one or more rows first."; return; }
        var deptName = string.IsNullOrWhiteSpace(NewDepartmentName) ? "Discovery" : NewDepartmentName.Trim();
        if (target.IsNewDepartment && deptName.Length > 64) deptName = deptName[..64];

        ImportReport? report = null;
        void Apply(FavoritesList l) => report = AddTo(l, target, deptName, items);
        var description = $"Add {Plural(items.Count, "discovered item", "discovered items")}";
        bool changed;
        if (_app.ListEditor is { } edit)
        {
            changed = edit(description, Apply);
            if (report is null) { Status = "The change failed and was rolled back — see the Program tab's status line."; return; }
        }
        else
        {
            var before = list.ToString();
            Apply(list);
            changed = !string.Equals(before, list.ToString(), StringComparison.Ordinal);
            if (changed) _app.NotifyListEdited(this);
        }

        AddReport = new ImportReportViewModel(report!, _run.Info.Label);
        Status = changed
            ? $"Added {Plural(report!.Added, "item", "items")}. Review them on the Program tab (Undo there takes them back out), then click Save to card."
            : "Nothing was added — see the report below for why.";
        LoadTargets();
    }

    /// <summary>Resolves the target in <paramref name="list"/> (by position — node objects change on undo) and adds.</summary>
    private static ImportReport AddTo(FavoritesList list, DiscoveryTarget target, string newDepartment, IReadOnlyList<DiscoveryItem> items)
    {
        if (items[0].Kind == DiscoveryKind.Conventional)
        {
            var system = target.SystemIndex >= 0 ? list.ConventionalSystems.ElementAt(target.SystemIndex) : list.AddConventionalSystem(NewSystemName);
            var group = target.IsNewDepartment ? system.AddGroup(newDepartment) : system.Groups.ElementAt(target.GroupIndex);
            return DiscoveryFavorites.AddChannels(group, items);
        }
        var trunk = list.TrunkSystems.ElementAt(target.SystemIndex);
        var tgroup = target.IsNewDepartment ? trunk.AddGroup(newDepartment) : trunk.Groups.ElementAt(target.GroupIndex);
        return DiscoveryFavorites.AddTalkgroups(tgroup, items);
    }

    // ------------------------------------------------------------------ shared state

    private void OnAppPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppServices.Card)) LoadRuns();
        else if (e.PropertyName is nameof(AppServices.CurrentList) or nameof(AppServices.CurrentEntry)) LoadTargets();
    }

    private void OnListEdited(object? sender) { if (sender != this) LoadTargets(); }

    /// <summary>Called when the window closes: stop playback and stop listening to the app.</summary>
    public void Detach()
    {
        _player.Stop();
        _loadCts?.Cancel();
        _app.PropertyChanged -= OnAppPropertyChanged;
        _app.ListEdited -= OnListEdited;
    }

    private static string Plural(int n, string one, string many) => $"{n} {(n == 1 ? one : many)}";
}

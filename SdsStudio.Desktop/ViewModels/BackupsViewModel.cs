using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SdsStudio.Core;
using SdsStudio.Core.Backups;

namespace SdsStudio.Desktop.ViewModels;

/// <summary>One backup in the list (newest first).</summary>
public sealed record BackupRow(CardBackup Backup)
{
    public string TakenText => Backup.Taken.ToString("ddd yyyy-MM-dd  HH:mm:ss", CultureInfo.CurrentCulture)
                               + (Backup.Sequence > 1 ? $"  (#{Backup.Sequence})" : "");
    public string KindText => Backup.KindText;
    public string ContentsText => Backup.ContentsText;
    public string ListsText => Backup.Lists.Count == 0 ? "" : string.Join(", ", Backup.Lists.Select(l => l.Name));
    public bool HasLists => ListsText.Length > 0;
}

/// <summary>One favorites list in the selected backup, compared with the card now.</summary>
public sealed record BackupListRow(BackupListDiff Diff)
{
    public string StateText => Diff.StateText;
    public string Name => Diff.Name;
    public string FileName => Diff.FileName;
    public string ChangeText => Diff.ChangeText;
    public IReadOnlyList<string> Changes => Diff.Changes.Select(c => c.ToString()).ToList();
    public bool HasChanges => Diff.Changes.Count > 0;
    public bool IsChanged => Diff.State is BackupListState.Changed or BackupListState.OnlyInBackup;
    public bool IsSame => Diff.State == BackupListState.Same;
    /// <summary>Only a list that is in the backup can be restored on its own.</summary>
    public bool CanRestore => Diff.State != BackupListState.OnlyOnCard;
}

/// <summary>
/// "Backups…" window: lists SDS Studio's backups of the open card, shows what differs from the card
/// now, and restores a whole backup or one list. The listing, comparison and restore are
/// <see cref="CardBackups"/>; this view-model adds the confirmation, the Program tab's
/// unsaved-changes prompt (<see cref="ProgramViewModel.ResolvePendingChangesAsync"/>) before a
/// restore, and reloads the card in the app afterwards.
/// </summary>
public partial class BackupsViewModel : ViewModelBase
{
    private readonly ProgramViewModel _program;
    private readonly Func<PendingChangesSummary, Task<PendingChangesChoice>> _askUnsaved;
    private readonly Func<string, string, Task<bool>> _confirm;
    private readonly Func<bool> _scannerSettingsDirty;

    /// <param name="askUnsaved">Shows the unsaved-changes prompt (Save / Don't save / Cancel).</param>
    /// <param name="confirm">Shows a Restore / Cancel question (heading, message); true = go ahead.</param>
    /// <param name="scannerSettingsDirty">True when the Scanner Settings tab has unsaved edits.</param>
    public BackupsViewModel(ProgramViewModel program, Func<PendingChangesSummary, Task<PendingChangesChoice>> askUnsaved,
        Func<string, string, Task<bool>> confirm, Func<bool>? scannerSettingsDirty = null)
    {
        _program = program;
        _askUnsaved = askUnsaved;
        _confirm = confirm;
        _scannerSettingsDirty = scannerSettingsDirty ?? (() => false);
        Load();
    }

    public ObservableCollection<BackupRow> Backups { get; } = new();
    public ObservableCollection<BackupListRow> Lists { get; } = new();

    [ObservableProperty] public partial string CardText { get; set; } = "";
    [ObservableProperty] public partial BackupRow? SelectedBackup { get; set; }
    [ObservableProperty] public partial BackupListRow? SelectedList { get; set; }
    [ObservableProperty] public partial string DiffSummary { get; set; } = "";
    [ObservableProperty] public partial string Status { get; set; } = "";
    [ObservableProperty] public partial string Report { get; set; } = "";
    [ObservableProperty] public partial bool CanRestoreBackup { get; set; }
    [ObservableProperty] public partial bool CanRestoreList { get; set; }
    public bool HasReport => Report.Length > 0;
    public bool HasBackups => Backups.Count > 0;
    partial void OnReportChanged(string value) => OnPropertyChanged(nameof(HasReport));

    public const string NoCardMessage = "No card is open. Open your SD card on the Program tab first.";

    /// <summary>Re-reads the backup folder (keeps the selection by name when it is still there).</summary>
    [RelayCommand]
    public void Load()
    {
        var keep = SelectedBackup?.Backup.Name;
        Backups.Clear();
        if (_program.OpenCard is not { } card)
        {
            CardText = "";
            Status = NoCardMessage;
            OnPropertyChanged(nameof(HasBackups));
            Select(null);
            return;
        }
        CardText = $"Backups of {card.DataRoot}, kept in {card.BackupRoot}";
        try
        {
            foreach (var b in CardBackups.List(card)) Backups.Add(new BackupRow(b));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status = $"Couldn't read the backups folder: {ex.Message}";
        }
        OnPropertyChanged(nameof(HasBackups));
        if (Backups.Count == 0) Status = "No backups yet. SDS Studio makes one every time it writes to this card.";
        SelectedBackup = Backups.FirstOrDefault(b => b.Backup.Name == keep) ?? Backups.FirstOrDefault();
        if (SelectedBackup is null) Select(null);
    }

    partial void OnSelectedBackupChanged(BackupRow? value) => Select(value);
    partial void OnSelectedListChanged(BackupListRow? value) => CanRestoreList = value is { CanRestore: true } && SelectedBackup is not null;

    private void Select(BackupRow? row)
    {
        Lists.Clear();
        SelectedList = null;
        DiffSummary = "";
        CanRestoreBackup = false;
        CanRestoreList = false;
        if (row is null || _program.OpenCard is not { } card) return;
        BackupDiff diff;
        try { diff = CardBackups.Compare(card, row.Backup); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DiffSummary = $"Couldn't compare this backup with the card: {ex.Message}";
            return;
        }
        foreach (var l in diff.Lists) Lists.Add(new BackupListRow(l));
        DiffSummary = diff.Summary;
        CanRestoreBackup = !diff.IsSameAsCard;
        SelectedList = Lists.FirstOrDefault(l => l.IsChanged);
    }

    /// <summary>"Restore this backup".</summary>
    [RelayCommand]
    public async Task RestoreBackupAsync()
    {
        if (SelectedBackup?.Backup is not { } backup) return;
        var what = backup.Kind == BackupKind.FavoritesLists
            ? $"Put every favorites list back the way it was at {backup.Taken:g}? Lists made since then are removed from the card."
            : $"Put {(backup.Kind == BackupKind.Profile ? "the scanner settings (profile.cfg)" : "the Discovery sessions (discvery.cfg)")} back the way they were at {backup.Taken:g}?";
        await RunRestoreAsync(backup, null, "Restore this backup?", what);
    }

    /// <summary>"Restore just this list".</summary>
    [RelayCommand]
    public async Task RestoreListAsync()
    {
        if (SelectedBackup?.Backup is not { } backup || SelectedList is not { CanRestore: true } list) return;
        await RunRestoreAsync(backup, list.FileName, "Restore just this list?",
            $"Put the favorites list \"{list.Name}\" ({list.FileName}) back the way it was at {backup.Taken:g}? Your other lists are not changed.");
    }

    private async Task RunRestoreAsync(CardBackup backup, string? listFile, string heading, string question)
    {
        if (_program.OpenCard is null) { Status = NoCardMessage; return; }
        if (backup.Kind != BackupKind.FavoritesLists && _scannerSettingsDirty())
        {
            Status = "The Scanner Settings tab has unsaved changes. Save or undo them there first, then restore.";
            return;
        }
        // Restoring replaces what the Program tab has open: settle unsaved edits first (the same prompt as opening another card).
        switch (await _program.ResolvePendingChangesAsync(_askUnsaved))
        {
            case PendingChangesOutcome.Cancelled:
                Status = "Restore cancelled — nothing was changed.";
                return;
            case PendingChangesOutcome.SaveBlocked:
                Status = "Restore not done — your changes couldn't be saved. " + _program.Status;
                return;
        }
        if (!await _confirm(heading, question + " The card as it is now is backed up first, so you can undo this from this window."))
        {
            Status = "Restore cancelled — nothing was changed.";
            return;
        }
        var card = _program.OpenCard!;
        RestoreResult result;
        try { result = listFile is null ? CardBackups.Restore(card, backup) : CardBackups.RestoreList(card, backup, listFile); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            Status = $"Not restored: {ex.Message}";
            return;
        }
        _program.ReloadCard();
        Load();
        Report = result.Summary;
        Status = "Restored. The Program tab now shows the card as restored.";
    }
}

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SdsStudio.Core;
using SdsStudio.Core.Settings;
using SdsStudio.Core.Sync;
using SdsStudio.Core.Validation;

namespace SdsStudio.Desktop.ViewModels;

/// <summary>One row of the "Copy to another card" preview: a favorites list or a settings section.</summary>
public sealed record SyncPreviewRow(string Action, string Name, string Files, string Detail, IReadOnlyList<string> Changes)
{
    public bool IsAdd => Action == "Add";
    public bool IsUpdate => Action == "Update";
    public bool IsRemove => Action == "Remove";
    public bool IsQuiet => Action is "Unchanged" or "Keep";
    public bool HasChanges => Changes.Count > 0;
}

/// <summary>
/// "Copy to another card…" window: keep one set of favorites lists and write it to the other
/// radio's card. The comparison and the writing live in <see cref="CardSync"/>; this view-model
/// gathers the cards and options, shows the preview, and refuses to write over unsaved edits in
/// the Program tab.
/// </summary>
public partial class CardSyncViewModel : ViewModelBase
{
    private readonly ProgramViewModel _program;
    private readonly Func<bool> _scannerSettingsDirty;
    private SyncPreview? _preview;

    /// <param name="scannerSettingsDirty">True when the Scanner Settings tab has unsaved edits (only matters when settings are copied onto the open card).</param>
    public CardSyncViewModel(ProgramViewModel program, Func<bool>? scannerSettingsDirty = null)
    {
        _program = program;
        _scannerSettingsDirty = scannerSettingsDirty ?? (() => false);
        SourcePath = program.OpenCard?.DataRoot ?? "";
    }

    public ObservableCollection<SyncPreviewRow> Rows { get; } = new();
    public ObservableCollection<ValidationIssue> Issues { get; } = new();

    /// <summary>The card copied FROM (defaults to the card open in the Program tab).</summary>
    [ObservableProperty] public partial string SourcePath { get; set; } = "";
    /// <summary>The other radio's card, copied TO.</summary>
    [ObservableProperty] public partial string TargetPath { get; set; } = "";
    /// <summary>"Remove lists that aren't on the source" — off by default.</summary>
    [ObservableProperty] public partial bool DeleteExtraLists { get; set; }
    [ObservableProperty] public partial bool CopyCustomSearches { get; set; }
    [ObservableProperty] public partial bool CopyToneOuts { get; set; }
    [ObservableProperty] public partial bool CopyCloseCall { get; set; }

    [ObservableProperty] public partial string SourceText { get; set; } = "";
    [ObservableProperty] public partial string TargetText { get; set; } = "";
    [ObservableProperty] public partial string Summary { get; set; } = "";
    [ObservableProperty] public partial string Status { get; set; } = "Choose the other radio's card as the target.";
    [ObservableProperty] public partial bool HasPreview { get; set; }
    [ObservableProperty] public partial bool CanApply { get; set; }
    /// <summary>Set after Apply: what was written, removed and backed up.</summary>
    [ObservableProperty] public partial string Report { get; set; } = "";
    public bool HasReport => Report.Length > 0;
    partial void OnReportChanged(string value) => OnPropertyChanged(nameof(HasReport));

    partial void OnSourcePathChanged(string value) => Refresh();
    partial void OnTargetPathChanged(string value) => Refresh();
    partial void OnDeleteExtraListsChanged(bool value) => Refresh();
    partial void OnCopyCustomSearchesChanged(bool value) => Refresh();
    partial void OnCopyToneOutsChanged(bool value) => Refresh();
    partial void OnCopyCloseCallChanged(bool value) => Refresh();

    public SyncOptions Options => new()
    {
        DeleteExtraLists = DeleteExtraLists,
        CopyCustomSearches = CopyCustomSearches,
        CopyToneOuts = CopyToneOuts,
        CopyCloseCall = CopyCloseCall,
    };

    /// <summary>Message shown when the target is the Program tab's card and it has unsaved edits.</summary>
    public const string UnsavedTargetMessage =
        "The target card is the one open in the Program tab, and it has unsaved changes. Copying now would write over them. "
        + "Save them (Save to card) or undo them first, then come back and copy.";

    public const string UnsavedSettingsMessage =
        "The target card is open in SDS Studio and the Scanner Settings tab has unsaved changes. Save or undo them there first, "
        + "or turn the settings options off.";

    [RelayCommand]
    public void Refresh()
    {
        Rows.Clear();
        Issues.Clear();
        _preview = null;
        HasPreview = false;
        CanApply = false;
        Summary = "";
        SourceText = TargetText = "";
        if (!TryOpen(SourcePath, "source", out var source) || !TryOpen(TargetPath, "target", out var target)) return;

        SourceText = Describe(source!);
        TargetText = Describe(target!);
        try { _preview = CardSync.Preview(source!, target!, Options); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status = $"Couldn't read the cards: {ex.Message}";
            return;
        }
        foreach (var l in _preview.Lists)
            Rows.Add(new SyncPreviewRow(l.ActionText, l.Name, FilesText(l), l.ChangeText, l.Changes.Select(c => c.ToString()).ToList()));
        foreach (var s in _preview.Settings)
            Rows.Add(new SyncPreviewRow(s.ActionText, $"{s.Section} (scanner setting)", ProfileConfig.FileName,
                $"{s.SourceRecords} on the source, {s.TargetRecords} on the target" + (s.Note.Length > 0 ? ". " + s.Note : ""), Array.Empty<string>()));
        foreach (var i in _preview.Issues) Issues.Add(i);
        if (_program.IsOpenCard(source!) && _program.PendingChanges().HasChanges)
            Issues.Insert(0, new ValidationIssue(Severity.Warning, "(source)",
                "The source is the card open in the Program tab and has unsaved changes. Only what is saved on the card is copied — Save to card first to include them."));
        HasPreview = true;
        Summary = _preview.Summary;

        if (Refusal(target!) is { } refusal) { Status = refusal; return; }
        if (_preview.IsBlocked) { Status = "Can't copy yet — fix the errors listed below first."; return; }
        if (!_preview.HasChanges) { Status = "Nothing to copy — the target card already matches."; return; }
        CanApply = true;
        Status = "Check the list below, then press Apply. The target card is backed up first.";
    }

    /// <summary>Why writing to <paramref name="target"/> must be refused right now, or null.</summary>
    private string? Refusal(SdCard target)
    {
        if (_program.HasUnsavedChangesOn(target)) return UnsavedTargetMessage;
        if (Options.CopiesAnySettings && _program.IsOpenCard(target) && _scannerSettingsDirty()) return UnsavedSettingsMessage;
        return null;
    }

    [RelayCommand]
    public void Apply()
    {
        if (!TryOpen(SourcePath, "source", out var source) || !TryOpen(TargetPath, "target", out var target)) return;
        if (Refusal(target!) is { } refusal) { Status = refusal; CanApply = false; return; }
        SyncResult result;
        try { result = CardSync.Apply(source!, target!, Options); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status = $"Not finished — couldn't write to the target card: {ex.Message} The backup taken before writing is in {target!.BackupRoot}.";
            return;
        }
        if (result.Applied && _program.IsOpenCard(target!)) _program.ReloadCard();

        var lines = new List<string> { result.Message };
        if (result.FilesWritten.Count > 0) lines.Add("Written: " + string.Join(", ", result.FilesWritten));
        if (result.FilesRemoved.Count > 0) lines.Add("Removed: " + string.Join(", ", result.FilesRemoved));
        if (result.ProfileBackupPath is { } pb) lines.Add($"The target's previous profile.cfg is backed up as {pb}.");
        if (result.Applied) lines.Add("To undo it, open the target card on the Program tab and press Backups… there.");
        var report = string.Join(Environment.NewLine, lines);
        Refresh(); // show the cards as they are now (everything should read Unchanged)
        Report = report;
        Status = result.Applied ? "Done. The target card now has the source's favorites lists." : result.Message;
    }

    private bool TryOpen(string path, string role, out SdCard? card)
    {
        card = null;
        if (string.IsNullOrWhiteSpace(path))
        {
            Status = role == "target" ? "Choose the other radio's card as the target." : "Choose the card to copy from.";
            return false;
        }
        if (SdCard.TryOpen(path.Trim(), out card)) return true;
        Status = $"No BCDx36HP data in {path}. Pick the {role} SD card's root folder (or its BCDx36HP folder).";
        return false;
    }

    private static string Describe(SdCard card)
    {
        var model = card.ReadScannerModel();
        var lists = card.LoadIndex().Entries.Count;
        return $"{(model == ScannerModel.Unknown ? "Model unknown" : model.ToString())} — {lists} favorites {(lists == 1 ? "list" : "lists")} — {card.DataRoot}";
    }

    private static string FilesText(SyncListPlan l) => l.Action switch
    {
        SyncAction.Add => $"{l.TargetFile} (new)",
        SyncAction.Update or SyncAction.Unchanged => l.TargetFile ?? "",
        _ => l.TargetFile ?? "",
    };
}

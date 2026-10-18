using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SdsStudio.Core;
using SdsStudio.Core.Editing;
using SdsStudio.Core.Favorites;

namespace SdsStudio.Desktop.ViewModels;

/// <summary>A setting the Bulk Edit panel can change, with which kinds of item have it.</summary>
public sealed record BulkFieldOption(BulkField Field, string Label, string AppliesTo)
{
    public override string ToString() => Label;
}

/// <summary>One line of the per-item result list.</summary>
public sealed record BulkResultRow(string StatusText, string Message, bool IsChanged, bool IsSkipped);

/// <summary>
/// The Bulk Edit panel: sets one channel/talkgroup setting on every selected item through
/// <see cref="BulkEditor"/>. The value is typed (or picked from the spec's allowed values);
/// BulkEditor checks it against the SDS File Specification and refuses anything else, and the
/// refusal is shown as-is. The Program tab runs each apply as one undoable step.
/// </summary>
public partial class BulkEditViewModel : ObservableObject
{
    private readonly Func<BulkField, string, BulkEditResult?> _apply;
    private IReadOnlyList<ChannelNode> _targets = Array.Empty<ChannelNode>();

    /// <param name="apply">Applies the field/value to the current selection; null when nothing is selected.</param>
    public BulkEditViewModel(Func<BulkField, string, BulkEditResult?> apply)
    {
        _apply = apply;
        Fields = Enum.GetValues<BulkField>().Select(f => new BulkFieldOption(f, BulkEditor.Label(f), AppliesTo(f))).ToList();
        SelectedField = Fields.First(f => f.Field == BulkField.Delay);
    }

    public IReadOnlyList<BulkFieldOption> Fields { get; }

    /// <summary>Suggestions for the Value box: the spec's allowed values (service types by name).</summary>
    public ObservableCollection<string> Suggestions { get; } = new();

    public ObservableCollection<BulkResultRow> Results { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AllowedText))]
    public partial BulkFieldOption SelectedField { get; set; }

    partial void OnSelectedFieldChanged(BulkFieldOption value)
    {
        Suggestions.Clear();
        foreach (var s in SuggestionsFor(value.Field)) Suggestions.Add(s);
        Value = "";
        ClearResult();
    }

    [ObservableProperty] public partial string Value { get; set; } = "";
    [ObservableProperty] public partial string TargetSummary { get; set; } = "";
    [ObservableProperty] public partial string? Error { get; set; }
    [ObservableProperty] public partial bool HasError { get; set; }
    [ObservableProperty] public partial string ResultSummary { get; set; } = "";
    [ObservableProperty] public partial bool HasResult { get; set; }

    public string AllowedText => SelectedField.Field == BulkField.ServiceType
        ? $"Applies to {SelectedField.AppliesTo}. Type a service type name or number from the spec's Service Type sheet (for example Law Dispatch or 2)."
        : $"Applies to {SelectedField.AppliesTo}. Allowed values: {string.Join(", ", BulkEditor.AllowedValues(SelectedField.Field))}.";

    /// <summary>Called by the Program tab whenever the channel selection changes.</summary>
    public void SetTargets(IReadOnlyList<ChannelNode> targets)
    {
        if (targets.SequenceEqual(_targets)) return;
        _targets = targets;
        TargetSummary = targets.Count == 0 ? "Nothing selected." : $"Changes {NodeTree.Summarize(targets)}.";
        ClearResult();
    }

    [RelayCommand]
    private void Apply()
    {
        ClearResult();
        var result = _apply(SelectedField.Field, Value);
        if (result is null)
        {
            ShowError("Select two or more channels or talkgroups first (Ctrl-click or Shift-click in the list).");
            return;
        }
        HasResult = true;
        if (!result.ValueAccepted)
        {
            // Every item carries the same refusal, so it is shown once (not once per item).
            ShowError(result.Error ?? "That value is not allowed.");
            ResultSummary = $"Nothing was changed ({NodeTree.Summarize(result.Items.Select(i => i.Node))} left as they were).";
            return;
        }
        var label = result.FieldLabel;
        var parts = new List<string> { $"{result.ChangedCount} changed" };
        if (result.UnchangedCount > 0) parts.Add($"{result.UnchangedCount} already had {label} {result.Value}");
        if (result.NotApplicableCount > 0) parts.Add($"{result.NotApplicableCount} skipped (no {label} setting)");
        ResultSummary = (result.ChangedCount > 0 ? $"{result.Description}: " : "Nothing changed: ") + string.Join(", ", parts) + ".";
        foreach (var i in result.Items)
        {
            Results.Add(i.Status switch
            {
                BulkItemStatus.Changed => new BulkResultRow("Changed", i.Message, true, false),
                BulkItemStatus.Unchanged => new BulkResultRow("Already set", i.Message, false, false),
                BulkItemStatus.NotApplicable => new BulkResultRow("Skipped", i.Message, false, true),
                _ => new BulkResultRow("Not changed", i.Message, false, true),
            });
        }
    }

    private void ShowError(string message)
    {
        Error = message;
        HasError = true;
    }

    private void ClearResult()
    {
        Error = null;
        HasError = false;
        HasResult = false;
        ResultSummary = "";
        Results.Clear();
    }

    private static string AppliesTo(BulkField f) => f switch
    {
        BulkField.Attenuator or BulkField.Modulation => "channels only (talkgroups are skipped)",
        BulkField.AudioType or BulkField.TdmaSlot => "talkgroups only (channels are skipped)",
        _ => "channels and talkgroups",
    };

    private static IEnumerable<string> SuggestionsFor(BulkField f) => f == BulkField.ServiceType
        ? BulkEditor.AllowedValues(f).Select(id => ServiceTypes.NameOf(id))
        : BulkEditor.AllowedValues(f);
}

using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SdsStudio.Core;
using SdsStudio.Core.Hpd;
using SdsStudio.Core.Settings;
using SdsStudio.Core.Validation;

namespace SdsStudio.Desktop.ViewModels;

/// <summary>Which editor a <see cref="SettingFieldViewModel"/> shows.</summary>
public enum SettingFieldKind { Choice, Toggle, Text, ReadOnly }

/// <summary>
/// One editable scanner setting. It reads and writes through a typed Core property (e.g.
/// <c>GlobalSettings.Volume</c>) via the getter/setter it is given, so an edit changes exactly the
/// one column that property owns and nothing else. The record + column pair is used only to look up
/// the matching <see cref="SettingsValidator"/> rule, so the field can show its own error inline.
/// Nothing is written until the user actually changes the value (no write-on-load).
/// </summary>
public partial class SettingFieldViewModel : ObservableObject
{
    private readonly Func<string> _get;
    private readonly Action<string>? _set;
    private readonly Func<string, string> _toDisplay;
    private readonly Func<string, (bool Ok, string Raw, string? Error)>? _fromDisplay;
    private readonly HpdRecord? _record;
    private readonly int _column;
    private readonly Action _changed;
    private string _text;

    private SettingFieldViewModel(SettingFieldKind kind, string label, string tooltip, Func<string> get, Action<string>? set,
        Action changed, HpdRecord? record, int column, IReadOnlyList<string>? options = null,
        Func<string, string>? toDisplay = null, Func<string, (bool, string, string?)>? fromDisplay = null)
    {
        Kind = kind;
        Label = label;
        Tooltip = tooltip;
        _get = get;
        _set = set;
        _changed = changed;
        _record = record;
        _column = column;
        _toDisplay = toDisplay ?? (s => s);
        _fromDisplay = fromDisplay;
        Options = options ?? Array.Empty<string>();
        _text = _toDisplay(get());
        // Show a value the file holds even when it is not one of the allowed choices (the validator
        // then flags it) — otherwise the ComboBox would show blank and hide the problem.
        var raw = get();
        if (kind == SettingFieldKind.Choice && raw.Length > 0 && !Options.Contains(raw, StringComparer.OrdinalIgnoreCase))
            Options = Options.Append(raw).ToArray();
    }

    public SettingFieldKind Kind { get; }
    public string Label { get; }
    public string Tooltip { get; }
    public IReadOnlyList<string> Options { get; }

    /// <summary>"SDS100 only" / "SDS200 only" — shown beside the label for model-specific settings.</summary>
    public string? ModelNote { get; private set; }
    public bool HasModelNote => !string.IsNullOrEmpty(ModelNote);

    /// <summary>Width used when the field is drawn as a table cell.</summary>
    public double Width { get; private set; } = 110;

    /// <summary>Hint shown inside an empty text box (e.g. "MHz").</summary>
    public string Placeholder { get; private set; } = "";

    /// <summary>Fluent setup used while building a section (before any binding exists).</summary>
    public SettingFieldViewModel With(double? width = null, string? placeholder = null, string? modelNote = null)
    {
        if (width is { } w) Width = w;
        if (placeholder is not null) Placeholder = placeholder;
        if (modelNote is not null) ModelNote = modelNote;
        return this;
    }

    public bool IsChoice => Kind == SettingFieldKind.Choice;
    public bool IsToggle => Kind == SettingFieldKind.Toggle;
    public bool IsText => Kind is SettingFieldKind.Text or SettingFieldKind.ReadOnly;
    public bool IsEditableText => Kind == SettingFieldKind.Text;
    public bool IsReadOnly => Kind == SettingFieldKind.ReadOnly;

    /// <summary>The raw file value (for tests and diagnostics).</summary>
    public string RawValue => _get();

    // ------------------------------------------------------------------ editors

    public string? SelectedOption
    {
        get
        {
            var raw = _get();
            return Options.FirstOrDefault(o => string.Equals(o, raw, StringComparison.OrdinalIgnoreCase)) ?? (raw.Length > 0 ? raw : null);
        }
        set
        {
            // Null comes from the ComboBox while it is being torn down; a case-only difference
            // ("AUTO" vs "Auto") is the same value — neither is a user edit.
            if (value is null || _set is null || string.Equals(value, _get(), StringComparison.OrdinalIgnoreCase)) return;
            _set(value);
            OnPropertyChanged();
            _changed();
        }
    }

    public bool IsOn
    {
        get => string.Equals(_get(), SettingsValues.On, StringComparison.OrdinalIgnoreCase);
        set
        {
            if (_set is null || value == IsOn) return;
            _set(value ? SettingsValues.On : SettingsValues.Off);
            OnPropertyChanged();
            _changed();
        }
    }

    public string Text
    {
        get => _text;
        set
        {
            if (_text == value || _set is null || IsReadOnly) return;
            _text = value;
            OnPropertyChanged();
            if (_fromDisplay is null)
            {
                InputError = null;
                if (value != _get()) _set(value);
            }
            else
            {
                var (ok, raw, error) = _fromDisplay(value);
                InputError = ok ? null : error;
                if (ok && raw != _get()) _set(raw);
            }
            _changed();
        }
    }

    // ------------------------------------------------------------------ validation

    /// <summary>The user's text could not be converted (e.g. "abc" in a MHz box); nothing was written.</summary>
    [ObservableProperty] public partial string? InputError { get; private set; }

    /// <summary>The validator's complaint about the value now in the file, if any.</summary>
    [ObservableProperty] public partial string? RuleError { get; private set; }

    public string? Error => InputError ?? RuleError;
    public bool HasError => Error is not null;

    /// <summary>Tooltip text: the plain-English meaning, plus the current problem if there is one.</summary>
    public string TipText => Error is null ? Tooltip : $"{Tooltip}\n\nProblem: {Error}";

    partial void OnInputErrorChanged(string? value) => ErrorChanged();
    partial void OnRuleErrorChanged(string? value) => ErrorChanged();

    private void ErrorChanged()
    {
        OnPropertyChanged(nameof(Error));
        OnPropertyChanged(nameof(HasError));
        OnPropertyChanged(nameof(TipText));
    }

    /// <summary>Label column width in a form (set by the owning group).</summary>
    public double LabelWidth { get; internal set; } = 230;

    /// <summary>Re-runs this column's <see cref="SettingsValidator"/> rule against the file value.</summary>
    public void Revalidate(ScannerModel model)
    {
        if (_record is null || _column < 0) { RuleError = null; return; }
        var v = _record.Get(_column);
        RuleError = v.Length == 0 ? null
            : SettingsValidator.RulesFor(_record.Keyword).Where(r => r.Column == _column)
                .Select(r => r.Check(v, model)).FirstOrDefault(c => c is not null)?.Message;
    }

    // ------------------------------------------------------------------ factories

    public static SettingFieldViewModel Choice(string label, string tip, Func<string> get, Action<string> set,
        IReadOnlyList<string> options, Action changed, HpdRecord? record = null, int column = -1) =>
        new(SettingFieldKind.Choice, label, tip, get, set, changed, record, column, options);

    public static SettingFieldViewModel Toggle(string label, string tip, Func<bool> get, Action<bool> set,
        Action changed, HpdRecord? record = null, int column = -1) =>
        new(SettingFieldKind.Toggle, label, tip,
            () => get() ? SettingsValues.On : SettingsValues.Off,
            v => set(string.Equals(v, SettingsValues.On, StringComparison.OrdinalIgnoreCase)),
            changed, record, column);

    /// <summary>A toggle over a raw On/Off column (keeps an unknown value visible as Off without rewriting it).</summary>
    public static SettingFieldViewModel RawToggle(string label, string tip, Func<string> get, Action<string> set,
        Action changed, HpdRecord? record = null, int column = -1) =>
        new(SettingFieldKind.Toggle, label, tip, get, set, changed, record, column);

    public static SettingFieldViewModel Entry(string label, string tip, Func<string> get, Action<string> set,
        Action changed, HpdRecord? record = null, int column = -1) =>
        new(SettingFieldKind.Text, label, tip, get, set, changed, record, column);

    /// <summary>A text field whose display form differs from the file form (MHz vs Hz, Hz vs tenths).</summary>
    public static SettingFieldViewModel Converted(string label, string tip, Func<string> get, Action<string> set,
        Func<string, string> toDisplay, Func<string, (bool, string, string?)> fromDisplay,
        Action changed, HpdRecord? record = null, int column = -1) =>
        new(SettingFieldKind.Text, label, tip, get, set, changed, record, column, null, toDisplay, fromDisplay);

    public static SettingFieldViewModel ReadOnly(string label, string tip, Func<string> get) =>
        new(SettingFieldKind.ReadOnly, label, tip, get, null, () => { }, null, -1);

    // ------------------------------------------------------------------ unit conversions

    /// <summary>Hz in the file ↔ MHz on screen. Empty input is refused (use <see cref="MHzOptional"/> for clearable slots).</summary>
    public static (Func<string, string> ToDisplay, Func<string, (bool, string, string?)> FromDisplay) MHz { get; } = (
        raw => long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var hz) && hz > 0 ? Frequency.FormatMHz(hz) : raw,
        text => Frequency.TryParseUserInput(text, out var hz)
            ? (true, hz.ToString(CultureInfo.InvariantCulture), null)
            : (false, "", "Enter a frequency in MHz, e.g. 154.4150"));

    /// <summary>Like <see cref="MHz"/>, but an empty box (or 0) means "unused" and clears the slot.</summary>
    public static (Func<string, string> ToDisplay, Func<string, (bool, string, string?)> FromDisplay) MHzOptional { get; } = (
        raw => long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var hz) && hz > 0 ? Frequency.FormatMHz(hz) : "",
        text => string.IsNullOrWhiteSpace(text) ? (true, "", null)
            : Frequency.TryParseUserInput(text, out var hz) ? (true, hz.ToString(CultureInfo.InvariantCulture), null)
            : (false, "", "Enter a frequency in MHz, e.g. 154.4150, or leave blank"));

    /// <summary>Tone in 0.1 Hz units in the file ↔ Hz on screen (1032.5). 0 = unused.</summary>
    public static (Func<string, string> ToDisplay, Func<string, (bool, string, string?)> FromDisplay) ToneHz { get; } = (
        raw => int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var t) ? (t / 10m).ToString("0.0", CultureInfo.InvariantCulture) : raw,
        text => decimal.TryParse(string.IsNullOrWhiteSpace(text) ? "0" : text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var hz) && hz >= 0
            ? (true, ((int)Math.Round(hz * 10m, MidpointRounding.AwayFromZero)).ToString(CultureInfo.InvariantCulture), null)
            : (false, "", "Enter the tone in Hz, e.g. 1032.5 (0 = not used)"));
}

/// <summary>A titled group of fields, drawn as a form in <see cref="Columns"/> columns.</summary>
public sealed class SettingsGroupViewModel
{
    public SettingsGroupViewModel(string header, IEnumerable<SettingFieldViewModel> fields, int columns = 1, string? note = null,
        double? labelWidth = null)
    {
        Header = header;
        Fields = fields.ToList();
        Columns = columns;
        foreach (var f in Fields) f.LabelWidth = labelWidth ?? (columns == 1 ? 230 : 150);
        Note = note;
    }

    public string Header { get; }
    public string? Note { get; }
    public bool HasNote => !string.IsNullOrEmpty(Note);
    public IReadOnlyList<SettingFieldViewModel> Fields { get; }
    public int Columns { get; }
    public bool IsSingleColumn => Columns <= 1;
}

/// <summary>A table column heading (label, width, tooltip).</summary>
public sealed record SettingsColumn(string Label, double Width, string Tooltip);

/// <summary>One row of a settings table (a custom search range, a tone-out channel, a discovery session...).</summary>
public sealed class SettingsRowViewModel
{
    public SettingsRowViewModel(object model, IEnumerable<SettingFieldViewModel> cells, SettingsTableViewModel table)
    {
        Model = model;
        Cells = cells.ToList();
        Table = table;
    }

    /// <summary>The Core object behind the row (e.g. a <see cref="ToneOutChannel"/>).</summary>
    public object Model { get; }
    public IReadOnlyList<SettingFieldViewModel> Cells { get; }
    public SettingsTableViewModel Table { get; }
}

/// <summary>
/// A list of like records with Add/Remove. The owner supplies how to build rows and how to add and
/// remove the underlying records; the table enforces the limit.
/// </summary>
public partial class SettingsTableViewModel : ObservableObject
{
    private readonly Func<IEnumerable<object>> _items;
    private readonly Func<object, SettingsTableViewModel, IEnumerable<SettingFieldViewModel>> _cells;
    private readonly Func<object?>? _add;
    private readonly Func<object, bool>? _remove;
    private readonly Action _changed;

    public SettingsTableViewModel(string header, IReadOnlyList<SettingsColumn> columns,
        Func<IEnumerable<object>> items, Func<object, SettingsTableViewModel, IEnumerable<SettingFieldViewModel>> cells,
        Func<object?>? add, Func<object, bool>? remove, int? max, string itemName, Action changed, string? note = null)
    {
        Header = header;
        ColumnHeaders = columns;
        _items = items;
        _cells = cells;
        _add = add;
        _remove = remove;
        Max = max;
        ItemName = itemName;
        _changed = changed;
        Note = note;
        Rebuild();
    }

    public string Header { get; }
    public string? Note { get; }
    public bool HasNote => !string.IsNullOrEmpty(Note);
    public IReadOnlyList<SettingsColumn> ColumnHeaders { get; }
    public int? Max { get; }
    public string ItemName { get; }
    public ObservableCollection<SettingsRowViewModel> Rows { get; } = new();

    public bool CanAddOrRemove => _add is not null;
    public string AddText => $"+ Add {ItemName}";
    public bool CanRemove => _remove is not null;
    public bool CanAdd => _add is not null && (Max is null || Rows.Count < Max);
    public string CountText => Max is null ? $"{Rows.Count} {ItemName}(s)" : $"{Rows.Count} of {Max} {ItemName}s";

    public IEnumerable<SettingFieldViewModel> AllFields => Rows.SelectMany(r => r.Cells);

    public void Rebuild()
    {
        Rows.Clear();
        foreach (var item in _items()) Rows.Add(new SettingsRowViewModel(item, _cells(item, this), this));
        OnPropertyChanged(nameof(CanAdd));
        OnPropertyChanged(nameof(CountText));
    }

    [RelayCommand]
    public void Add()
    {
        if (!CanAdd || _add is null) return;
        if (_add() is null) return;
        Rebuild();
        _changed();
    }

    [RelayCommand]
    public void Remove(SettingsRowViewModel? row)
    {
        if (row is null || _remove is null) return;
        if (!_remove(row.Model)) return;
        Rebuild();
        _changed();
    }
}

/// <summary>One entry in the section list on the left of the Scanner Settings tab.</summary>
public sealed class SettingsSectionViewModel
{
    public SettingsSectionViewModel(string title, string description)
    {
        Title = title;
        Description = description;
    }

    public string Title { get; }
    public string Description { get; }

    /// <summary>"Check these on your scanner after saving." for sections whose spec layout is ambiguous.</summary>
    public string? Caution { get; init; }
    public bool HasCaution => !string.IsNullOrEmpty(Caution);

    /// <summary>Shown instead of the editors when the section has nothing to edit (e.g. record missing).</summary>
    public string? EmptyText { get; set; }
    public bool HasEmptyText => !string.IsNullOrEmpty(EmptyText);

    public List<SettingsGroupViewModel> Groups { get; } = new();
    public List<SettingsTableViewModel> Tables { get; } = new();

    public IEnumerable<SettingFieldViewModel> AllFields =>
        Groups.SelectMany(g => g.Fields).Concat(Tables.SelectMany(t => t.AllFields));

    public override string ToString() => Title;
}

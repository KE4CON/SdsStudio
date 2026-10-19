using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using SdsStudio.Core.Import;
using SdsStudio.Services.Activity;
using SdsStudio.Services.Documents;

namespace SdsStudio.Desktop.ViewModels;

/// <summary>One block 7 row in the window's preview.</summary>
public sealed record Ics214PreviewRow(string DateTime, string Activity);

/// <summary>
/// "Export ICS 214…" window (Activity tab): the hits matching the Activity tab's current filter become
/// the Activity Log's block 7 rows; the form's other blocks are typed in here. Saves a CSV, a
/// printable HTML page laid out like the FEMA form, or (when LibreOffice is installed) a PDF.
/// Rows and layout come from <see cref="Ics214"/> (Core); reading the hits from <see cref="Ics214Export"/> (Services).
/// </summary>
public partial class Ics214ExportViewModel : ViewModelBase
{
    /// <summary>The preview shows at most this many rows (the saved file has them all).</summary>
    public const int PreviewLimit = 300;

    private readonly ActivityStore _store;
    private readonly HitQuery _query;
    private readonly DateTime _now;
    private IReadOnlyList<Ics214Hit> _hits = Array.Empty<Ics214Hit>();
    private IReadOnlyList<Ics214Entry> _entries = Array.Empty<Ics214Entry>();
    private bool _loaded;

    public Ics214ExportViewModel(ActivityStore store, HitQuery query, string filterDescription, DateTime? now = null, bool? pdfAvailable = null)
    {
        _store = store;
        _query = query;
        _now = now ?? System.DateTime.Now;
        FilterDescription = filterDescription;
        var from = query.From ?? _now.Date;
        var to = query.To ?? _now;
        var period = new Ics214Header().WithOperationalPeriod(from, to);
        OperationalPeriodDateFrom = period.OperationalPeriodDateFrom;
        OperationalPeriodTimeFrom = period.OperationalPeriodTimeFrom;
        OperationalPeriodDateTo = period.OperationalPeriodDateTo;
        OperationalPeriodTimeTo = period.OperationalPeriodTimeTo;
        PreparedDateTime = Ics214.FormatDate(_now) + " " + Ics214.FormatTime(_now);
        CanSavePdf = pdfAvailable ?? LibreOfficePdf.IsAvailable;
    }

    /// <summary>Which hits are used, in words (from the Activity tab's filter).</summary>
    public string FilterDescription { get; }

    [ObservableProperty] public partial string IncidentName { get; set; } = "";
    [ObservableProperty] public partial string OperationalPeriodDateFrom { get; set; } = "";
    [ObservableProperty] public partial string OperationalPeriodTimeFrom { get; set; } = "";
    [ObservableProperty] public partial string OperationalPeriodDateTo { get; set; } = "";
    [ObservableProperty] public partial string OperationalPeriodTimeTo { get; set; } = "";
    /// <summary>Block 3 (unit or resource designator).</summary>
    [ObservableProperty] public partial string UnitName { get; set; } = "";
    [ObservableProperty] public partial string IcsPosition { get; set; } = Ics214Header.DefaultIcsPosition;
    [ObservableProperty] public partial string HomeAgency { get; set; } = "";
    /// <summary>Block 6, one "Name, ICS Position, Home Agency" per line.</summary>
    [ObservableProperty] public partial string ResourcesText { get; set; } = "";
    [ObservableProperty] public partial string PreparedByName { get; set; } = "";
    [ObservableProperty] public partial string PreparedByPosition { get; set; } = Ics214Header.DefaultIcsPosition;
    [ObservableProperty] public partial string PreparedDateTime { get; set; } = "";

    [ObservableProperty] public partial bool IncludeTranscripts { get; set; } = true;
    /// <summary>0 = one row per hit.</summary>
    [ObservableProperty] public partial decimal? CollapseMinutes { get; set; } = 0;

    [ObservableProperty] public partial string Status { get; set; } = "";
    [ObservableProperty] public partial string CountText { get; set; } = "Reading the activity log…";
    [ObservableProperty] public partial bool IsBusy { get; set; }
    public bool CanSavePdf { get; }
    public string PdfTip => CanSavePdf
        ? "Makes a PDF of the printable form with LibreOffice."
        : "LibreOffice isn't installed, so a PDF can't be made here. Save the printable form and use your browser's Print → Save as PDF.";

    public ObservableCollection<Ics214PreviewRow> Preview { get; } = new();
    public bool HasRows => _entries.Count > 0;

    // Changing Position fills in "Position/Title" too while they still match.
    partial void OnIcsPositionChanged(string oldValue, string newValue)
    {
        if (PreparedByPosition == oldValue) PreparedByPosition = newValue;
    }

    partial void OnIncludeTranscriptsChanged(bool value) => Rebuild();
    partial void OnCollapseMinutesChanged(decimal? value) => Rebuild();

    public Ics214Options Options => new()
    {
        IncludeTranscripts = IncludeTranscripts,
        CollapseMinutes = (int)Math.Clamp(CollapseMinutes ?? 0, 0, 24 * 60),
    };

    /// <summary>Reads the hits once; changing the options only rebuilds the rows.</summary>
    public async Task LoadAsync(CancellationToken ct = default)
    {
        IsBusy = true;
        try
        {
            var hits = await Ics214Export.LoadHitsAsync(_store, _query, ct);
            _hits = hits.Select(Ics214Export.ToIcs214Hit).ToList();
            _loaded = true;
            Rebuild();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Status = $"Couldn't read the activity database: {ex.Message}";
            CountText = "";
        }
        finally { IsBusy = false; }
    }

    private void Rebuild()
    {
        if (!_loaded) return;
        _entries = Ics214.BuildEntries(_hits, Options);
        var header = BuildHeader();
        var withDate = Ics214.SpansDays(_entries, header);
        Preview.Clear();
        foreach (var e in _entries.Take(PreviewLimit)) Preview.Add(new Ics214PreviewRow(Ics214.DateTimeText(e.Time, withDate), e.Activity));
        var pages = Ics214.Paginate(_entries).Count;
        CountText = _hits.Count == 0
            ? "No hits match the Activity tab's filter — the form will have an empty activity log."
            : $"{_hits.Count} hit{(_hits.Count == 1 ? "" : "s")} → {_entries.Count} activity row{(_entries.Count == 1 ? "" : "s")}, {pages} page{(pages == 1 ? "" : "s")}" +
              (_entries.Count > PreviewLimit ? $" (the first {PreviewLimit} are shown here)" : "") + ".";
        OnPropertyChanged(nameof(HasRows));
    }

    public Ics214Header BuildHeader() => new()
    {
        IncidentName = IncidentName.Trim(),
        OperationalPeriodDateFrom = OperationalPeriodDateFrom.Trim(),
        OperationalPeriodTimeFrom = OperationalPeriodTimeFrom.Trim(),
        OperationalPeriodDateTo = OperationalPeriodDateTo.Trim(),
        OperationalPeriodTimeTo = OperationalPeriodTimeTo.Trim(),
        Name = UnitName.Trim(),
        IcsPosition = IcsPosition.Trim(),
        HomeAgency = HomeAgency.Trim(),
        ResourcesAssigned = Ics214.ParseResources(ResourcesText),
        PreparedByName = PreparedByName.Trim(),
        PreparedByPositionTitle = PreparedByPosition.Trim(),
        PreparedDateTime = PreparedDateTime.Trim(),
    };

    public IReadOnlyList<Ics214Entry> Entries => _entries;

    /// <summary>File name offered in the save box: "ICS-214 Fox River Flood".</summary>
    public string SuggestedName => string.IsNullOrWhiteSpace(IncidentName) ? "ICS-214" : "ICS-214 " + string.Join("_", IncidentName.Trim().Split(Path.GetInvalidFileNameChars()));

    public Task<bool> SaveCsvAsync(string path, CancellationToken ct = default) =>
        WriteAsync(path, Ics214.ExportCsv(BuildHeader(), _entries), "ICS 214 CSV", ct);

    public Task<bool> SaveHtmlAsync(string path, CancellationToken ct = default) =>
        WriteAsync(path, Ics214.ExportHtml(BuildHeader(), _entries), "printable ICS 214", ct);

    public async Task<bool> SavePdfAsync(string path, CancellationToken ct = default)
    {
        IsBusy = true;
        Status = "Making the PDF with LibreOffice…";
        try
        {
            var result = await LibreOfficePdf.ConvertHtmlTextAsync(Ics214.ExportHtml(BuildHeader(), _entries), path, ct: ct);
            Status = result.Ok ? $"Saved the ICS 214 PDF ({_entries.Count} activity rows) to {path}." : result.Error!;
            return result.Ok;
        }
        finally { IsBusy = false; }
    }

    private async Task<bool> WriteAsync(string path, string text, string what, CancellationToken ct)
    {
        try
        {
            await File.WriteAllTextAsync(path, text, new System.Text.UTF8Encoding(false), ct);
            Status = $"Saved the {what} ({_entries.Count} activity rows) to {path}.";
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            Status = $"Couldn't save {Path.GetFileName(path)}: {ex.Message}";
            return false;
        }
    }
}

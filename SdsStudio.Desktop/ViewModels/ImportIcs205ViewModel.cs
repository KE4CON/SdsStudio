using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SdsStudio.Core.Import;

namespace SdsStudio.Desktop.ViewModels;

/// <summary>
/// "Import ICS 205" window: reads an ICS 205 (Incident Radio Communications Plan) CSV into the
/// favorites list open in the Program tab. Each Zone/Group becomes a department of the named
/// conventional system; the rules live in <see cref="Ics205"/>.
/// </summary>
public partial class ImportIcs205ViewModel : ViewModelBase
{
    public const string DefaultSystemName = Ics205.DefaultSystemName;

    private readonly AppServices _app;

    public ImportIcs205ViewModel(AppServices app) => _app = app;

    [ObservableProperty] public partial string FilePath { get; set; } = "";
    [ObservableProperty] public partial string SystemName { get; set; } = DefaultSystemName;
    /// <summary>Department for rows whose Zone/Grp column is blank.</summary>
    [ObservableProperty] public partial string DefaultDepartment { get; set; } = new Ics205ImportOptions().DefaultDepartment;
    [ObservableProperty] public partial string Status { get; set; } = "";
    [ObservableProperty] public partial bool IsBusy { get; set; }
    [ObservableProperty] public partial ImportReportViewModel? Report { get; set; }

    public bool HasList => _app.CurrentList is not null;
    public string TargetListText => _app.CurrentEntry is { } e ? $"Into favorites list: {e.UserName}" :
        HasList ? "Into the favorites list open in the Program tab" : ImportChirpViewModel.NoListMessage;

    [RelayCommand]
    public async Task ImportAsync(CancellationToken ct)
    {
        var list = _app.CurrentList;
        if (list is null) { Status = ImportChirpViewModel.NoListMessage; return; }
        if (string.IsNullOrWhiteSpace(FilePath)) { Status = "Choose the ICS 205 .csv file first (Browse…)."; return; }

        string csv;
        IsBusy = true;
        try { csv = await File.ReadAllTextAsync(FilePath, ct); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            Status = $"Couldn't read {Path.GetFileName(FilePath)}: {ex.Message}";
            return;
        }
        finally { IsBusy = false; }

        var system = string.IsNullOrWhiteSpace(SystemName) ? DefaultSystemName : SystemName.Trim();
        var options = new Ics205ImportOptions
        {
            DefaultDepartment = string.IsNullOrWhiteSpace(DefaultDepartment) ? new Ics205ImportOptions().DefaultDepartment : DefaultDepartment.Trim(),
        };
        var before = list.ToString();
        var report = Ics205.Import(list, system, csv, options);
        // Announce only a real change: the announcement clears the Program tab's undo history.
        if (!string.Equals(list.ToString(), before, StringComparison.Ordinal)) _app.NotifyListEdited(this);
        Report = new ImportReportViewModel(report, Path.GetFileName(FilePath));
        Status = report.Added > 0
            ? $"Done. The channels are in the \"{system}\" system, one department per Zone/Group. Review them on the Program tab, then Save to card."
            : "Nothing was added — see the report below for why.";
    }
}

/// <summary>One choice in the export window's "Which channels" drop-down.</summary>
public sealed record Ics205SystemChoice(string Label, SdsStudio.Core.Favorites.ConventionalSystem? System)
{
    public override string ToString() => Label;
}

/// <summary>
/// "Export ICS 205" window (Program tab → Export ▾): writes the current list's conventional channels
/// as an ICS 205 CSV, or as a printable HTML page laid out like the FEMA form with the header blocks
/// (incident name, operational period, prepared by) filled in. Formats come from <see cref="Ics205"/>.
/// Lives beside the import view-model because both handle the same form.
/// </summary>
public partial class Ics205ExportViewModel : ViewModelBase
{
    public const string AllSystemsLabel = "All conventional systems";

    private readonly AppServices _app;

    public Ics205ExportViewModel(AppServices app, DateTime? now = null)
    {
        _app = app;
        var t = now ?? DateTime.Now;
        DatePrepared = t.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        TimePrepared = t.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        OperationalPeriodDateFrom = DatePrepared;
        OperationalPeriodDateTo = DatePrepared;
        var choices = new List<Ics205SystemChoice> { new(AllSystemsLabel, null) };
        if (app.CurrentList is { } list)
            choices.AddRange(list.ConventionalSystems.Select(s => new Ics205SystemChoice(s.Name, s)));
        SystemChoices = choices;
        SelectedSystem = choices[0];
    }

    public IReadOnlyList<Ics205SystemChoice> SystemChoices { get; }
    [ObservableProperty] public partial Ics205SystemChoice? SelectedSystem { get; set; }

    [ObservableProperty] public partial string IncidentName { get; set; } = "";
    [ObservableProperty] public partial string DatePrepared { get; set; } = "";
    [ObservableProperty] public partial string TimePrepared { get; set; } = "";
    [ObservableProperty] public partial string OperationalPeriodDateFrom { get; set; } = "";
    [ObservableProperty] public partial string OperationalPeriodDateTo { get; set; } = "";
    [ObservableProperty] public partial string OperationalPeriodTimeFrom { get; set; } = "";
    [ObservableProperty] public partial string OperationalPeriodTimeTo { get; set; } = "";
    [ObservableProperty] public partial string PreparedByName { get; set; } = "";
    [ObservableProperty] public partial string SpecialInstructions { get; set; } = "";
    [ObservableProperty] public partial string Status { get; set; } = "";

    public bool HasList => _app.CurrentList is not null;

    /// <summary>How many channels the current choice will write.</summary>
    public int ChannelCount => _app.CurrentList is { } l ? Ics205.RowsFrom(l, SelectedSystem?.System).Count : 0;

    partial void OnSelectedSystemChanged(Ics205SystemChoice? value) => OnPropertyChanged(nameof(ChannelCount));

    public Ics205Header BuildHeader() => new()
    {
        IncidentName = IncidentName.Trim(),
        DatePrepared = DatePrepared.Trim(),
        TimePrepared = TimePrepared.Trim(),
        OperationalPeriodDateFrom = OperationalPeriodDateFrom.Trim(),
        OperationalPeriodDateTo = OperationalPeriodDateTo.Trim(),
        OperationalPeriodTimeFrom = OperationalPeriodTimeFrom.Trim(),
        OperationalPeriodTimeTo = OperationalPeriodTimeTo.Trim(),
        PreparedByName = PreparedByName.Trim(),
        PreparedDateTime = $"{DatePrepared.Trim()} {TimePrepared.Trim()}".Trim(),
        SpecialInstructions = SpecialInstructions.Trim(),
    };

    public Task<bool> ExportCsvAsync(string path, CancellationToken ct = default) =>
        WriteAsync(path, l => Ics205.ExportCsv(l, SelectedSystem?.System), "ICS 205 CSV", ct);

    public Task<bool> ExportHtmlAsync(string path, CancellationToken ct = default) =>
        WriteAsync(path, l => Ics205.ExportHtml(l, BuildHeader(), SelectedSystem?.System), "printable ICS 205 page", ct);

    private async Task<bool> WriteAsync(string path, Func<SdsStudio.Core.Favorites.FavoritesList, string> render, string what, CancellationToken ct)
    {
        if (_app.CurrentList is not { } list) { Status = ImportChirpViewModel.NoListMessage; return false; }
        try
        {
            await File.WriteAllTextAsync(path, render(list), new System.Text.UTF8Encoding(false), ct);
            Status = $"Saved the {what} ({ChannelCount} channels) to {path}.";
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            Status = $"Couldn't save {Path.GetFileName(path)}: {ex.Message}";
            return false;
        }
    }
}

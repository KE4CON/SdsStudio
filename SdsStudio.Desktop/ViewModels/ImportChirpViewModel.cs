using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SdsStudio.Core;
using SdsStudio.Core.Import;

namespace SdsStudio.Desktop.ViewModels;

/// <summary>
/// "Import from CHIRP" window: reads a CHIRP CSV export into the favorites list open in the Program
/// tab (<see cref="AppServices.CurrentList"/>), under a system and department the user names. The
/// conversion rules live in <see cref="ChirpCsvImporter"/>; this view-model only gathers the choices,
/// reads the file, and shows the <see cref="ImportReport"/>.
/// </summary>
public partial class ImportChirpViewModel : ViewModelBase
{
    public const string DefaultSystemName = ChirpCsvImporter.DefaultSystemName;
    public const string DefaultServiceType = "Ham";

    private readonly AppServices _app;
    private bool _departmentEdited;
    private bool _settingDepartment;

    public ImportChirpViewModel(AppServices app)
    {
        _app = app;
        var defaults = new ChirpImportOptions();
        TreatEncodeToneAsSquelch = defaults.TreatEncodeToneAsSquelch;
        SkipBecomesAvoid = defaults.SkipBecomesAvoid;
        ServiceType = ServiceTypes.NameOf(defaults.FuncTagId);
    }

    public IReadOnlyList<string> ServiceTypeOptions { get; } = ServiceTypes.All.Values.ToArray();

    /// <summary>The CHIRP .csv file to read.</summary>
    [ObservableProperty] public partial string FilePath { get; set; } = "";
    [ObservableProperty] public partial string SystemName { get; set; } = DefaultSystemName;
    /// <summary>Defaults to the file's name (without .csv) until the user types their own.</summary>
    [ObservableProperty] public partial string DepartmentName { get; set; } = "";
    [ObservableProperty] public partial bool TreatEncodeToneAsSquelch { get; set; }
    [ObservableProperty] public partial bool SkipBecomesAvoid { get; set; }
    [ObservableProperty] public partial string ServiceType { get; set; } = DefaultServiceType;
    [ObservableProperty] public partial string Status { get; set; } = "";
    [ObservableProperty] public partial bool IsBusy { get; set; }
    /// <summary>Set after an import; the window shows it before closing.</summary>
    [ObservableProperty] public partial ImportReportViewModel? Report { get; set; }

    public bool HasList => _app.CurrentList is not null;
    public string TargetListText => _app.CurrentEntry is { } e ? $"Into favorites list: {e.UserName}" :
        HasList ? "Into the favorites list open in the Program tab" : NoListMessage;

    public const string NoListMessage =
        "No favorites list is open. Open your SD card on the Program tab and pick a list (or make a new one) first.";

    partial void OnFilePathChanged(string value)
    {
        if (_departmentEdited || string.IsNullOrWhiteSpace(value)) return;
        _settingDepartment = true;
        DepartmentName = Path.GetFileNameWithoutExtension(value);
        _settingDepartment = false;
    }

    partial void OnDepartmentNameChanged(string value)
    {
        if (!_settingDepartment) _departmentEdited = value.Length > 0;
    }

    public ChirpImportOptions BuildOptions() => new()
    {
        TreatEncodeToneAsSquelch = TreatEncodeToneAsSquelch,
        SkipBecomesAvoid = SkipBecomesAvoid,
        FuncTagId = ServiceTypes.IdOf(ServiceType) ?? ChirpImportOptions.HamServiceType.ToString(CultureInfo.InvariantCulture),
    };

    [RelayCommand]
    public async Task ImportAsync(CancellationToken ct)
    {
        var list = _app.CurrentList;
        if (list is null) { Status = NoListMessage; return; }
        if (string.IsNullOrWhiteSpace(FilePath)) { Status = "Choose the CHIRP .csv file first (Browse…)."; return; }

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
        var dept = string.IsNullOrWhiteSpace(DepartmentName) ? Path.GetFileNameWithoutExtension(FilePath) : DepartmentName.Trim();
        var before = list.ToString();
        var report = ChirpCsvImporter.Import(list, system, dept, csv, BuildOptions());
        // Announce only a real change: the announcement clears the Program tab's undo history.
        if (!string.Equals(list.ToString(), before, StringComparison.Ordinal)) _app.NotifyListEdited(this);
        Report = new ImportReportViewModel(report, Path.GetFileName(FilePath));
        Status = report.Added > 0
            ? $"Done. The channels are in \"{system}\" → \"{dept}\". Review them on the Program tab, then Save to card."
            : "Nothing was added — see the report below for why.";
    }
}

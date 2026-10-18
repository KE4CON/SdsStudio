using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SdsStudio.Core.Favorites;
using SdsStudio.Core.Import;
using SdsStudio.Services.RadioReference;

namespace SdsStudio.Desktop.ViewModels;

/// <summary>A trunked system in the county list, with the user's pick.</summary>
public partial class RrSystemPick : ObservableObject
{
    public RrSystemPick(RrTrsSummary system)
    {
        System = system;
        var map = RrSystemTypes.Map(system.Type, system.Flavor);
        CanImport = map.Kind != RrSystemKind.Unsupported;
        Detail = string.Join(" · ", new[] { map.Description, system.City }.Where(s => !string.IsNullOrWhiteSpace(s)))
                 + (CanImport ? "" : " — the SDS100/SDS200 can't follow this type");
    }

    public RrTrsSummary System { get; }
    public string Title => System.Name;
    public string Detail { get; }
    /// <summary>False when the scanner can't follow this system type (it is listed, but can't be picked).</summary>
    public bool CanImport { get; }
    [ObservableProperty] public partial bool IsSelected { get; set; }
}

/// <summary>A conventional subcategory (e.g. "Sheriff") under a county category, with the user's pick.</summary>
public partial class RrSubcategoryPick : ObservableObject
{
    public RrSubcategoryPick(RrCategory category, RrSubcategory subcategory)
    {
        Category = category;
        Subcategory = subcategory;
    }

    public RrCategory Category { get; }
    public RrSubcategory Subcategory { get; }
    public string Title => Subcategory.Name;
    [ObservableProperty] public partial bool IsSelected { get; set; }
}

/// <summary>A county category ("Linn County", "Cedar Rapids") and its subcategories.</summary>
public sealed record RrCategoryGroup(string Name, IReadOnlyList<RrSubcategoryPick> Items);

/// <summary>
/// "Import from RadioReference" window. Steps: sign in (username, password, app key) → ZIP code →
/// pick trunked systems and conventional subcategories for that county → Import into the favorites
/// list open in the Program tab. Every call is async and cancellable; failures come back from
/// <see cref="RadioReferenceClient"/> as <see cref="RrResult{T}"/> and are shown in plain words.
///
/// Credentials: the username is saved in settings.json; the password and app key go to secrets.json
/// only when "Remember on this computer" is on — otherwise they are used for this window and then
/// forgotten (and any copy saved earlier is removed).
/// </summary>
public partial class ImportRadioReferenceViewModel : ViewModelBase
{
    public const string AppKeyUrl = "https://www.radioreference.com/account/api";
    public const string PremiumNote =
        "RadioReference only lets programs download its database for accounts with an active Premium Subscription.";

    private static readonly HttpClient SharedHttp = new() { Timeout = TimeSpan.FromSeconds(60) };

    private readonly AppServices _app;
    private readonly HttpClient _http;
    private readonly Func<Action, Task> _runOnUiThread;
    private CancellationTokenSource? _cts;

    /// <param name="handler">Tests pass a fake handler; the app uses one shared HTTPS client.</param>
    /// <param name="runOnUiThread">
    /// Runs the step that changes the favorites list (<see cref="AppServices.CurrentList"/>, bound to the
    /// Program tab) on the UI thread. Defaults to <see cref="Dispatcher.UIThread"/>; tests inject their own.
    /// </param>
    public ImportRadioReferenceViewModel(AppServices app, HttpMessageHandler? handler = null, Func<Action, Task>? runOnUiThread = null)
    {
        _app = app;
        _runOnUiThread = runOnUiThread ?? RunOnUiThread;
        _http = handler is null ? SharedHttp : new HttpClient(handler, disposeHandler: false);
        var s = app.Settings.Load().RadioReference;
        var secrets = app.Settings.LoadSecrets();
        Username = s.Username;
        IncludeEncrypted = s.IncludeEncrypted;
        Password = secrets.RadioReferencePassword ?? "";
        AppKey = secrets.RadioReferenceAppKey ?? "";
        RememberCredentials = !string.IsNullOrEmpty(secrets.RadioReferencePassword) || !string.IsNullOrEmpty(secrets.RadioReferenceAppKey);
    }

    [ObservableProperty] public partial string Username { get; set; } = "";
    [ObservableProperty] public partial string Password { get; set; } = "";
    [ObservableProperty] public partial string AppKey { get; set; } = "";
    [ObservableProperty] public partial bool RememberCredentials { get; set; }
    [ObservableProperty] public partial string ZipCode { get; set; } = "";
    [ObservableProperty] public partial bool IncludeEncrypted { get; set; }
    [ObservableProperty] public partial bool ApplyLocations { get; set; } = true;

    [ObservableProperty] public partial bool IsBusy { get; set; }
    [ObservableProperty] public partial string BusyText { get; set; } = "";
    [ObservableProperty] public partial string Status { get; set; } = "";
    [ObservableProperty] public partial bool StatusIsError { get; set; }

    [ObservableProperty] public partial string CountyTitle { get; set; } = "";
    /// <summary>Name of the conventional system the chosen subcategories go into (defaults to the county).</summary>
    [ObservableProperty] public partial string ConventionalSystemName { get; set; } = "";
    public ObservableCollection<RrSystemPick> Systems { get; } = new();
    public ObservableCollection<RrCategoryGroup> Categories { get; } = new();
    public bool HasCounty => CountyTitle.Length > 0;

    [ObservableProperty] public partial ImportReportViewModel? Report { get; set; }

    public bool HasList => _app.CurrentList is not null;
    public string TargetListText => _app.CurrentEntry is { } e ? $"Into favorites list: {e.UserName}" :
        HasList ? "Into the favorites list open in the Program tab" : ImportChirpViewModel.NoListMessage;

    partial void OnCountyTitleChanged(string value) => OnPropertyChanged(nameof(HasCounty));

    /// <summary>
    /// Turns an <see cref="RrErrorKind"/> into what the user should do about it. The client's own
    /// message (never containing credentials) is kept as detail where it helps.
    /// </summary>
    public static string FriendlyError(RrErrorKind kind, string detail) => kind switch
    {
        RrErrorKind.Authentication =>
            "RadioReference rejected the username or password — use your username, not your email. " +
            "Also check the app key, and that your Premium Subscription is active.",
        RrErrorKind.InvalidInput => detail,
        RrErrorKind.Network => $"Couldn't reach RadioReference — check your internet connection and try again. ({detail})",
        RrErrorKind.Timeout => "RadioReference didn't answer in time. Try again in a minute.",
        RrErrorKind.Cancelled => "Cancelled — nothing was changed.",
        RrErrorKind.Fault => $"RadioReference refused the request: {detail}",
        RrErrorKind.Http or RrErrorKind.Parse => $"RadioReference sent an unexpected reply (it may be down for maintenance). {detail}",
        _ => detail,
    };

    /// <summary>Inline when already on the UI thread (or when no Avalonia app is running, e.g. tests); otherwise dispatched and awaited.</summary>
    private static Task RunOnUiThread(Action action)
    {
        if (Avalonia.Application.Current is null || Dispatcher.UIThread.CheckAccess())
        {
            action();
            return Task.CompletedTask;
        }
        return Dispatcher.UIThread.InvokeAsync(action).GetTask();
    }

    /// <summary>Applies a downloaded import to <paramref name="list"/> on the UI thread.</summary>
    private async Task<ImportReport> ApplyOnUiThreadAsync(RrPreparedImport prepared, FavoritesList list)
    {
        ImportReport? report = null;
        await _runOnUiThread(() => report = prepared.ApplyTo(list));
        return report ?? throw new InvalidOperationException("The UI-thread runner did not run the import.");
    }

    private RadioReferenceClient NewClient() =>
        new(_http, new RadioReferenceCredentials(Username.Trim(), Password, AppKey.Trim()));

    /// <summary>Saves the username (and the password/app key only if Remember is on; otherwise removes any saved copy).</summary>
    public void SaveCredentialChoices()
    {
        var user = Username.Trim();
        var enc = IncludeEncrypted;
        _app.Settings.Update(s => s with { RadioReference = s.RadioReference with { Username = user, IncludeEncrypted = enc } });
        var remember = RememberCredentials;
        var pw = Password;
        var key = AppKey.Trim();
        _app.Settings.UpdateSecrets(s => remember
            ? s with { RadioReferencePassword = pw, RadioReferenceAppKey = key }
            : s with { RadioReferencePassword = null, RadioReferenceAppKey = null });
    }

    private CancellationToken Begin(string busy)
    {
        _cts?.Dispose();
        _cts = new CancellationTokenSource();
        IsBusy = true;
        BusyText = busy;
        Status = "";
        StatusIsError = false;
        return _cts.Token;
    }

    private void End() { IsBusy = false; BusyText = ""; }

    private void Fail(RrErrorKind kind, string message) { Status = FriendlyError(kind, message); StatusIsError = true; }

    [RelayCommand]
    public void Cancel() => _cts?.Cancel();

    /// <summary>ZIP code → county → its trunked systems and conventional categories.</summary>
    [RelayCommand]
    public async Task LookUpAsync()
    {
        if (IsBusy) return;
        var zipText = ZipCode.Trim();
        if (zipText.Length != 5 || !zipText.All(char.IsAsciiDigit) || !int.TryParse(zipText, out var zip))
        {
            Status = "Enter a five-digit U.S. ZIP code, for example 60098.";
            StatusIsError = true;
            return;
        }
        SaveCredentialChoices();
        var ct = Begin($"Looking up ZIP code {zipText}…");
        try
        {
            var client = NewClient();
            var zipInfo = await client.GetZipcodeInfoAsync(zip, ct);
            if (!zipInfo.Success) { Fail(zipInfo.Error, zipInfo.Message); return; }
            BusyText = "Downloading the county's systems…";
            var county = await client.GetCountyInfoAsync(zipInfo.Value!.CountyId, ct);
            if (!county.Success) { Fail(county.Error, county.Message); return; }
            ShowCounty(county.Value!, zipInfo.Value.City);
        }
        finally { End(); }
    }

    /// <summary>Fills the pick lists from a county (public so the dialog can be previewed without a network).</summary>
    public void ShowCounty(RrCountyInfo county, string city = "")
    {
        Systems.Clear();
        foreach (var s in county.TrunkedSystems.OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase))
            Systems.Add(new RrSystemPick(s));
        Categories.Clear();
        foreach (var c in county.Categories)
            Categories.Add(new RrCategoryGroup(c.Name, c.Subcategories.Select(sc => new RrSubcategoryPick(c, sc)).ToList()));
        var name = county.Name.Length > 0 && !county.Name.EndsWith("County", StringComparison.OrdinalIgnoreCase)
            ? county.Name + " County" : county.Name;
        CountyTitle = city.Length > 0 ? $"{name} (ZIP {ZipCode.Trim()}, {city})" : name;
        ConventionalSystemName = name;
        Status = $"{county.TrunkedSystems.Count} trunked systems and {county.Categories.Sum(c => c.Subcategories.Count)} " +
                 "conventional categories. Choose the ones you want, then Import.";
        StatusIsError = false;
    }

    /// <summary>Downloads every chosen system/subcategory and adds them to the current list.</summary>
    [RelayCommand]
    public async Task ImportAsync()
    {
        if (IsBusy) return;
        var list = _app.CurrentList;
        if (list is null) { Status = ImportChirpViewModel.NoListMessage; StatusIsError = true; return; }
        var systems = Systems.Where(s => s.IsSelected && s.CanImport).ToList();
        var subs = Categories.SelectMany(c => c.Items).Where(i => i.IsSelected).Select(i => i.Subcategory).ToList();
        if (systems.Count == 0 && subs.Count == 0)
        {
            Status = "Nothing is selected. Click Select beside each system or category you want.";
            StatusIsError = true;
            return;
        }

        SaveCredentialChoices();
        var ct = Begin("Importing…");
        var options = new RrImportOptions { IncludeEncrypted = IncludeEncrypted, ApplyLocations = ApplyLocations };
        var importer = new RadioReferenceImporter(NewClient());
        var parts = new List<(string, ImportReport)>();
        try
        {
            foreach (var pick in systems)
            {
                BusyText = $"Downloading {pick.Title}…";
                // Download everything first (off the UI thread — the importer uses ConfigureAwait(false)),
                // then change the list on the UI thread: a failure part-way leaves this system out
                // entirely (earlier systems stay imported).
                var r = await importer.FetchTrunkedSystemAsync(pick.System.SystemId, options, ct);
                if (!r.Success) { Fail(r.Error, r.Message); return; }
                parts.Add((pick.Title, await ApplyOnUiThreadAsync(r.Value!, list)));
            }
            if (subs.Count > 0)
            {
                var sysName = string.IsNullOrWhiteSpace(ConventionalSystemName) ? "RadioReference" : ConventionalSystemName.Trim();
                BusyText = $"Downloading {subs.Count} conventional categories…";
                var r = await importer.FetchSubcategoriesAsync(sysName, subs, options, ct);
                if (!r.Success) { Fail(r.Error, r.Message); return; }
                parts.Add((sysName, await ApplyOnUiThreadAsync(r.Value!, list)));
            }
            Status = "Done. Review the new systems on the Program tab, then Save to card.";
        }
        finally
        {
            End();
            if (parts.Count > 0)
            {
                _app.NotifyListEdited(this);
                Report = new ImportReportViewModel(ImportReportViewModel.Combine(parts), "RadioReference");
            }
        }
    }
}

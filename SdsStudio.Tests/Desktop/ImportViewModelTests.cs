using System.Net;
using SdsStudio.Core.Favorites;
using SdsStudio.Core.Import;
using SdsStudio.Desktop;
using SdsStudio.Desktop.ViewModels;
using SdsStudio.Services.Activity;
using SdsStudio.Services.RadioReference;
using SdsStudio.Services.Settings;
using SdsStudio.Tests.Services;

namespace SdsStudio.Tests.Desktop;

/// <summary>
/// An <see cref="AppServices"/> on a temp settings folder whose activity database is also in that
/// folder, so tests never touch the real app-data folder.
/// </summary>
internal sealed class TempApp : IAsyncDisposable
{
    private TempApp(string dir, AppServices app) { Dir = dir; App = app; }

    public string Dir { get; }
    public AppServices App { get; }
    public SettingsStore Store => App.Settings;

    public static TempApp Create(Func<AppSettings, AppSettings>? seed = null, Func<AppSecrets, AppSecrets>? secrets = null)
    {
        var dir = Path.Combine(Path.GetTempPath(), "SdsStudioTests", Guid.NewGuid().ToString("N"));
        var store = new SettingsStore(dir);
        store.Update(s => (seed?.Invoke(s) ?? s) with
        {
            Activity = new ActivitySettings { DatabasePath = Path.Combine(dir, "activity.db") },
        });
        if (secrets is not null) store.UpdateSecrets(secrets);
        return new TempApp(dir, new AppServices(store));
    }

    /// <summary>Opens a fresh empty favorites list as if the Program tab had one selected.</summary>
    public FavoritesList OpenEmptyList() => App.CurrentList = FavoritesList.CreateNew();

    public static string Fixture(params string[] parts) =>
        Path.Combine(new[] { AppContext.BaseDirectory, "Fixtures" }.Concat(parts).ToArray());

    public async ValueTask DisposeAsync()
    {
        await App.DisposeAsync();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(Dir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}

public class ImportReportViewModelTests
{
    [Fact]
    public void Summary_and_rows_list_skips_first_with_line_numbers()
    {
        var r = new ImportReport();
        r.CountAdded(3);
        r.Note(2, "no N/W given");
        r.Warn(4, "reverse tone");
        r.Skip(9, "bad frequency");
        r.Skip(5, "out of range");
        var vm = new ImportReportViewModel(r, "radios.csv");

        Assert.Equal("3 channels/talkgroups added, 2 rows skipped, 1 warning, 1 note — from radios.csv.", vm.Summary);
        Assert.Equal(new[] { "Skipped (line 5): out of range", "Skipped (line 9): bad frequency",
                             "Warning (line 4): reverse tone", "Note (line 2): no N/W given" },
                     vm.Rows.Select(x => x.ToString()));
        Assert.True(vm.Rows[0].IsSkipped);
        Assert.True(vm.Rows[2].IsWarning);
        Assert.StartsWith(vm.Summary, vm.ToText());
    }

    [Fact]
    public void Row_without_line_number_has_empty_line_text()
    {
        var r = new ImportReport();
        r.Warn(null, "Hytera XPT is unverified");
        var row = new ImportReportViewModel(r).Rows.Single();
        Assert.Equal("", row.LineText);
        Assert.Equal("Warning: Hytera XPT is unverified", row.ToString());
    }

    [Fact]
    public void Singular_summary_and_clean_report()
    {
        var r = new ImportReport();
        r.CountAdded();
        var vm = new ImportReportViewModel(r);
        Assert.Equal("1 channel/talkgroup added, 0 rows skipped, 0 warnings.", vm.Summary);
        Assert.False(vm.HasRows);
        Assert.False(vm.NothingAdded);
    }

    [Fact]
    public void Combine_adds_counts_and_prefixes_each_part()
    {
        var a = new ImportReport(); a.CountAdded(2); a.Skip(null, "encrypted");
        var b = new ImportReport(); b.CountAdded(5); b.Warn(3, "no tone");
        var all = ImportReportViewModel.Combine(new[] { ("SARA", a), ("Linn County", b) });
        Assert.Equal(7, all.Added);
        Assert.Equal("[SARA] encrypted", all.Skipped.Single().Message);
        Assert.Equal((3, "[Linn County] no tone"), (all.Warnings.Single().Line!.Value, all.Warnings.Single().Message));
    }
}

public class ImportChirpViewModelTests
{
    [Fact]
    public async Task Refuses_politely_without_an_open_list()
    {
        await using var t = TempApp.Create();
        var vm = new ImportChirpViewModel(t.App) { FilePath = TempApp.Fixture("Import", "chirp_sample.csv") };
        Assert.False(vm.HasList);
        await vm.ImportAsync(CancellationToken.None);
        Assert.Equal(ImportChirpViewModel.NoListMessage, vm.Status);
        Assert.Null(vm.Report);
        Assert.False(t.App.IsDirty);
    }

    [Fact]
    public async Task Imports_fixture_into_current_list_and_shows_report()
    {
        await using var t = TempApp.Create();
        var list = t.OpenEmptyList();
        object? editedBy = null;
        t.App.ListEdited += s => editedBy = s;

        var vm = new ImportChirpViewModel(t.App) { FilePath = TempApp.Fixture("Import", "chirp_sample.csv") };
        Assert.Equal("chirp_sample", vm.DepartmentName); // defaults to the file name
        await vm.ImportAsync(CancellationToken.None);

        var sys = list.ConventionalSystems.Single();
        Assert.Equal(ImportChirpViewModel.DefaultSystemName, sys.Name);
        var dept = sys.Groups.Single();
        Assert.Equal("chirp_sample", dept.Name);
        var ch = dept.Channels.ToDictionary(c => c.Name);
        Assert.Equal(3, ch.Count);
        Assert.Equal("Tone=C88.5", ch["W9ABC"].AudioOption);       // TSQL → receive tone
        Assert.Equal("", ch["K9XYZ"].AudioOption);                 // "Tone" is transmit-only → open
        Assert.True(ch["SIMPLEX"].Avoid);                          // Skip = S → Avoid
        Assert.Equal("13", ch["W9ABC"].FuncTagId);                 // Ham

        Assert.Same(vm, editedBy);
        Assert.True(t.App.IsDirty);
        var report = vm.Report!;
        Assert.Equal(3, report.Report.Added);
        Assert.Equal(new[] { 5, 6 }, report.Rows.Where(r => r.IsSkipped).Select(r => r.LineNumber()).ToArray());
        Assert.StartsWith("Done.", vm.Status);
    }

    [Fact]
    public async Task Options_are_passed_through()
    {
        await using var t = TempApp.Create();
        var list = t.OpenEmptyList();
        var vm = new ImportChirpViewModel(t.App)
        {
            FilePath = TempApp.Fixture("Import", "chirp_sample.csv"),
            SystemName = "Repeaters", DepartmentName = "McHenry",
            TreatEncodeToneAsSquelch = true, SkipBecomesAvoid = false, ServiceType = "Interop",
        };
        Assert.Equal(new ChirpImportOptions { TreatEncodeToneAsSquelch = true, SkipBecomesAvoid = false, FuncTagId = "11" }, vm.BuildOptions());
        await vm.ImportAsync(CancellationToken.None);
        var ch = list.ConventionalSystems.Single(s => s.Name == "Repeaters").Groups.Single(g => g.Name == "McHenry").Channels.ToDictionary(c => c.Name);
        Assert.Equal("Tone=C103.5", ch["K9XYZ"].AudioOption);
        Assert.False(ch["SIMPLEX"].Avoid);
        Assert.Equal("11", ch["SIMPLEX"].FuncTagId);
    }

    // Regression: a CHIRP import that added nothing still announced a list change (clearing the
    // Program tab's undo history) and left an empty system/department behind.
    [Fact]
    public async Task Import_that_adds_nothing_does_not_announce_a_change()
    {
        await using var t = TempApp.Create();
        var list = t.OpenEmptyList();
        var before = list.ToString();
        var edits = 0;
        t.App.ListEdited += _ => edits++;
        var notChirp = Path.Combine(t.Dir, "not_chirp.csv");
        File.WriteAllText(notChirp, "Name,Phone\r\nJim,555-0100\r\n");

        var vm = new ImportChirpViewModel(t.App) { FilePath = notChirp };
        await vm.ImportAsync(CancellationToken.None);

        Assert.Equal(0, edits);
        Assert.False(t.App.IsDirty);
        Assert.Equal(before, list.ToString());          // no empty "CHIRP Import" system left behind
        Assert.Equal(0, vm.Report!.Report.Added);       // the report still explains why
        Assert.StartsWith("Nothing was added", vm.Status);
    }

    [Fact]
    public async Task Typed_department_name_is_not_overwritten_by_a_new_file()
    {
        await using var t = TempApp.Create();
        var vm = new ImportChirpViewModel(t.App) { DepartmentName = "Mine" };
        vm.FilePath = "/tmp/other.csv";
        Assert.Equal("Mine", vm.DepartmentName);
    }

    [Fact]
    public async Task Unreadable_file_is_a_status_message_not_a_crash()
    {
        await using var t = TempApp.Create();
        t.OpenEmptyList();
        var vm = new ImportChirpViewModel(t.App) { FilePath = Path.Combine(t.Dir, "missing.csv") };
        await vm.ImportAsync(CancellationToken.None);
        Assert.StartsWith("Couldn't read missing.csv", vm.Status);
        Assert.Null(vm.Report);
        Assert.False(t.App.IsDirty);
    }
}

internal static class ReportRowTestExtensions
{
    /// <summary>The 1-based line number from a row's "line N" text.</summary>
    public static int LineNumber(this ImportReportRow row) => int.Parse(row.LineText["line ".Length..]);
}

public class ImportIcs205ViewModelTests
{
    [Fact]
    public async Task Imports_rows_one_department_per_zone_and_reports_talkgroup_rows()
    {
        await using var t = TempApp.Create();
        var list = t.OpenEmptyList();
        var vm = new ImportIcs205ViewModel(t.App) { FilePath = TempApp.Fixture("Import", "ics205_sample.csv"), SystemName = "River Flood" };
        await vm.ImportAsync(CancellationToken.None);

        var sys = list.ConventionalSystems.Single();
        Assert.Equal("River Flood", sys.Name);
        Assert.Equal(new[] { "Command", "Tac" }, sys.Groups.Select(g => g.Name));
        Assert.Equal(2, vm.Report!.Report.Added);
        var skip = vm.Report.Rows.Single(r => r.IsSkipped);
        Assert.Equal("line 4", skip.LineText);
        Assert.Contains("trunked", skip.Message);
        Assert.True(t.App.IsDirty);
    }

    [Fact]
    public async Task Import_of_only_talkgroup_rows_does_not_announce_a_change()
    {
        await using var t = TempApp.Create();
        var list = t.OpenEmptyList();
        var before = list.ToString();
        var edits = 0;
        t.App.ListEdited += _ => edits++;
        var csvPath = Path.Combine(t.Dir, "talkgroups_only.csv");
        File.WriteAllText(csvPath,
            "Zone Grp.,Ch #,Function,Channel Name/Trunked Radio System Talkgroup,Assignment,RX Freq N or W,RX Tone/NAC,TX Freq N or W,TX Tone/NAC,Mode,Remarks\r\n" +
            "Command,1,Command,FIRE CMD,Command,STARCOM21,,,,D,talkgroup\r\n");

        var vm = new ImportIcs205ViewModel(t.App) { FilePath = csvPath };
        await vm.ImportAsync(CancellationToken.None);

        Assert.Equal(0, vm.Report!.Report.Added);
        Assert.Single(vm.Report.Rows, r => r.IsSkipped);
        Assert.Equal(0, edits);
        Assert.False(t.App.IsDirty);
        Assert.Equal(before, list.ToString());
    }

    [Fact]
    public async Task Refuses_without_list()
    {
        await using var t = TempApp.Create();
        var vm = new ImportIcs205ViewModel(t.App) { FilePath = TempApp.Fixture("Import", "ics205_sample.csv") };
        await vm.ImportAsync(CancellationToken.None);
        Assert.Equal(ImportChirpViewModel.NoListMessage, vm.Status);
    }

    [Fact]
    public async Task Export_writes_csv_and_html_with_header_fields()
    {
        await using var t = TempApp.Create();
        t.App.CurrentList = FavoritesList.Load(TempApp.Fixture("sample_favorites.hpd"));
        var vm = new Ics205ExportViewModel(t.App, new DateTime(2026, 10, 18, 14, 30, 0))
        {
            IncidentName = "Fox River Flood", PreparedByName = "Jim, KE4CON",
            OperationalPeriodTimeFrom = "07:00", OperationalPeriodTimeTo = "19:00",
        };
        Assert.Equal("2026-10-18", vm.DatePrepared);
        Assert.Equal("14:30", vm.TimePrepared);
        Assert.Equal(Ics205ExportViewModel.AllSystemsLabel, vm.SystemChoices[0].Label);
        Assert.True(vm.ChannelCount > 0);

        var csvPath = Path.Combine(t.Dir, "plan.csv");
        var htmlPath = Path.Combine(t.Dir, "plan.html");
        Assert.True(await vm.ExportCsvAsync(csvPath));
        Assert.True(await vm.ExportHtmlAsync(htmlPath));

        Assert.StartsWith("Zone/Grp,Ch #,", File.ReadAllText(csvPath));
        var html = File.ReadAllText(htmlPath);
        Assert.Contains("Fox River Flood", html);
        Assert.Contains("Jim, KE4CON", html);
        Assert.Contains("07:00", html);
        Assert.Equal("2026-10-18 14:30", vm.BuildHeader().PreparedDateTime);
        Assert.Contains("plan.html", vm.Status);
    }
}

public class ImportRadioReferenceViewModelTests
{
    private static readonly Dictionary<string, string> AllFixtures = new()
    {
        ["getZipcodeInfo"] = "zipcode_info.xml",
        ["getCountyInfo"] = "county_info.xml",
        ["getTrsDetails"] = "trs_details_p25.xml",
        ["getTrsSites"] = "trs_sites_p25.xml",
        ["getTrsTalkgroupCats"] = "trs_talkgroup_cats_p25.xml",
        ["getTrsTalkgroups"] = "trs_talkgroups_p25.xml",
        ["getMode"] = "modes.xml",
        ["getSubcatFreqs"] = "subcat_freqs.xml",
    };

    private static ImportRadioReferenceViewModel Vm(TempApp t, FakeRrHandler h) => new(t.App, h)
    {
        Username = "ke4con", Password = "s3cret-Pa55", AppKey = "app-key-1234", ZipCode = "52401",
    };

    [Fact]
    public async Task Zip_lookup_fills_systems_and_categories()
    {
        await using var t = TempApp.Create();
        var h = FakeRrHandler.FromFixtures(AllFixtures);
        var vm = Vm(t, h);
        await vm.LookUpAsync();

        Assert.False(vm.StatusIsError, vm.Status);
        Assert.True(vm.HasCounty);
        Assert.StartsWith("Linn County", vm.CountyTitle);
        Assert.Equal("Linn County", vm.ConventionalSystemName);
        Assert.Contains(vm.Systems, s => s.System.SystemId == 6673 && s.CanImport);
        Assert.Equal(2, vm.Categories.Count);
        Assert.Equal(new[] { "getZipcodeInfo", "getCountyInfo" }, h.Requests.Select(r => r.Action.Trim('"').Split('#').Last()));
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public async Task Import_trunked_system_and_subcategory_into_current_list()
    {
        await using var t = TempApp.Create();
        var list = t.OpenEmptyList();
        var vm = Vm(t, FakeRrHandler.FromFixtures(AllFixtures));
        await vm.LookUpAsync();
        vm.Systems.Single(s => s.System.SystemId == 6673).IsSelected = true;
        vm.Categories[0].Items[0].IsSelected = true;
        await vm.ImportAsync();

        Assert.False(vm.StatusIsError, vm.Status);
        Assert.Single(list.TrunkSystems);
        Assert.Equal("Linn County", list.ConventionalSystems.Single().Name);
        Assert.NotNull(vm.Report);
        Assert.True(vm.Report!.Report.Added > 0);
        Assert.All(vm.Report.Rows, r => Assert.StartsWith("[", r.Message)); // every row says which part it came from
        Assert.True(t.App.IsDirty);
    }

    // Regression: the importer changed AppServices.CurrentList after ConfigureAwait(false) awaits,
    // i.e. on a thread-pool thread, while the Program tab is bound to it. Now the downloads run first
    // and each list change runs through the UI-thread runner.
    [Fact]
    public async Task Import_changes_the_list_only_inside_the_ui_thread_runner()
    {
        await using var t = TempApp.Create();
        var list = t.OpenEmptyList();
        var seenBefore = new List<int>();
        int Count() => list.TrunkSystems.Count() + list.ConventionalSystems.Count();
        Task Runner(Action apply)
        {
            seenBefore.Add(Count());
            apply();
            return Task.CompletedTask;
        }
        var vm = new ImportRadioReferenceViewModel(t.App, FakeRrHandler.FromFixtures(AllFixtures), Runner)
        {
            Username = "ke4con", Password = "s3cret-Pa55", AppKey = "app-key-1234", ZipCode = "52401",
        };
        await vm.LookUpAsync();
        vm.Systems.Single(s => s.System.SystemId == 6673).IsSelected = true;
        vm.Categories[0].Items[0].IsSelected = true;

        await vm.ImportAsync();

        Assert.False(vm.StatusIsError, vm.Status);
        Assert.Equal(new[] { 0, 1 }, seenBefore);  // nothing was added before each runner call
        Assert.Equal(2, Count());
    }

    [Fact]
    public async Task Import_refuses_without_list_and_without_selection()
    {
        await using var t = TempApp.Create();
        var h = FakeRrHandler.FromFixtures(AllFixtures);
        var vm = Vm(t, h);
        await vm.LookUpAsync();
        var calls = h.Requests.Count;

        await vm.ImportAsync();
        Assert.Equal(ImportChirpViewModel.NoListMessage, vm.Status);

        t.OpenEmptyList();
        await vm.ImportAsync();
        Assert.StartsWith("Nothing is selected", vm.Status);
        Assert.Equal(calls, h.Requests.Count); // no network calls for either refusal
    }

    [Fact]
    public async Task Bad_login_is_explained_in_plain_words()
    {
        await using var t = TempApp.Create();
        var fault = File.ReadAllBytes(RadioReferenceTests.Fixture("fault_auth.xml"));
        var vm = Vm(t, new FakeRrHandler(_ => FakeRrHandler.Xml(fault, HttpStatusCode.InternalServerError)));
        await vm.LookUpAsync();
        Assert.True(vm.StatusIsError);
        Assert.StartsWith("RadioReference rejected the username or password — use your username, not your email", vm.Status);
        Assert.DoesNotContain("s3cret", vm.Status);
        Assert.False(vm.HasCounty);
    }

    [Fact]
    public async Task Bad_zip_is_caught_before_any_call()
    {
        await using var t = TempApp.Create();
        var h = FakeRrHandler.FromFixtures(AllFixtures);
        var vm = Vm(t, h);
        vm.ZipCode = "6009";
        await vm.LookUpAsync();
        Assert.True(vm.StatusIsError);
        Assert.Empty(h.Requests);
    }

    [Theory]
    [InlineData(RrErrorKind.Network, "Couldn't reach RadioReference")]
    [InlineData(RrErrorKind.Timeout, "RadioReference didn't answer in time")]
    [InlineData(RrErrorKind.Cancelled, "Cancelled — nothing was changed.")]
    [InlineData(RrErrorKind.Parse, "RadioReference sent an unexpected reply")]
    [InlineData(RrErrorKind.InvalidInput, "detail text")]
    public void Friendly_errors(RrErrorKind kind, string expectedStart) =>
        Assert.StartsWith(expectedStart, ImportRadioReferenceViewModel.FriendlyError(kind, "detail text"));

    [Fact]
    public async Task Cancel_during_lookup_reports_cancelled()
    {
        await using var t = TempApp.Create();
        ImportRadioReferenceViewModel? vm = null;
        var h = new FakeRrHandler(_ =>
        {
            vm!.Cancel(); // the user clicks Cancel while the first request is in flight
            throw new TaskCanceledException();
        });
        vm = Vm(t, h);
        await vm.LookUpAsync();
        Assert.Equal("Cancelled — nothing was changed.", vm.Status);
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public async Task Remember_saves_secrets_and_username_and_off_removes_them()
    {
        await using var t = TempApp.Create();
        var vm = Vm(t, FakeRrHandler.FromFixtures(AllFixtures));
        vm.RememberCredentials = true;
        vm.SaveCredentialChoices();
        Assert.Equal("ke4con", t.Store.Load().RadioReference.Username);
        Assert.Equal(("s3cret-Pa55", "app-key-1234"), (t.Store.LoadSecrets().RadioReferencePassword, t.Store.LoadSecrets().RadioReferenceAppKey));
        Assert.DoesNotContain("s3cret", File.ReadAllText(t.Store.SettingsPath));

        // A new window picks them up again...
        var again = new ImportRadioReferenceViewModel(t.App, FakeRrHandler.FromFixtures(AllFixtures));
        Assert.True(again.RememberCredentials);
        Assert.Equal(("ke4con", "s3cret-Pa55", "app-key-1234"), (again.Username, again.Password, again.AppKey));

        // ...and turning Remember off forgets them on the next use.
        again.RememberCredentials = false;
        again.SaveCredentialChoices();
        Assert.Null(t.Store.LoadSecrets().RadioReferencePassword);
        Assert.Null(t.Store.LoadSecrets().RadioReferenceAppKey);
        Assert.Equal("ke4con", t.Store.Load().RadioReference.Username);
    }
}

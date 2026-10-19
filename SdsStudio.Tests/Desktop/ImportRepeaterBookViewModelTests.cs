using System.Net;
using SdsStudio.Core.Import.RepeaterBook;
using SdsStudio.Desktop.ViewModels;
using SdsStudio.Services.RepeaterBook;
using SdsStudio.Tests.Services;

namespace SdsStudio.Tests.Desktop;

public class ImportRepeaterBookViewModelTests
{
    private const string Token = RepeaterBookTests.Token;

    private static ImportRepeaterBookViewModel Vm(TempApp t, FakeRbHandler h, Func<Action, Task>? runner = null, RbBackoff? backoff = null) =>
        new(t.App, h, runner, backoff ?? new RbBackoff(new ManualClock()))
        {
            Token = Token, SelectedState = RepeaterBookTests.Illinois, County = "McHenry",
        };

    [Fact]
    public async Task Search_lists_on_air_repeaters_and_selects_the_importable_ones()
    {
        await using var t = TempApp.Create();
        var h = FakeRbHandler.Fixture("export_mchenry.json");
        var vm = Vm(t, h);
        await vm.SearchAsync();

        Assert.False(vm.StatusIsError, vm.Status);
        Assert.Equal(9, vm.Results.Count);                    // the Off-air one is filtered out
        Assert.Equal(8, vm.SelectedCount);                    // the D-STAR one can't be picked
        var dstar = vm.Results.Single(r => r.Title.StartsWith("N3CALL"));
        Assert.False(dstar.CanImport);
        Assert.Contains("D-STAR only", dstar.SkipReason);
        Assert.Contains("CTCSS 91.5 Hz (output tone)", vm.Results.Single(r => r.Title.StartsWith("N0CALL")).Detail);
        Assert.StartsWith("Illinois, McHenry County", vm.ResultsTitle);
        Assert.Single(h.Requests);
    }

    [Fact]
    public async Task Changing_filters_refilters_without_another_request()
    {
        await using var t = TempApp.Create();
        var h = FakeRbHandler.Fixture("export_mchenry.json");
        var vm = Vm(t, h);
        await vm.SearchAsync();

        vm.Bands.Single(b => b.Value == RbBand.TwoMeters).IsSelected = true;
        Assert.Equal(new[] { "N0CALL Synthville", "N3CALL Testburg" }, vm.Results.Select(r => r.Title).OrderBy(x => x));
        foreach (var m in vm.Modes) m.IsSelected = m.Value == RbMode.Dmr;
        vm.Bands.Single(b => b.Value == RbBand.TwoMeters).IsSelected = false;
        Assert.Contains(vm.Results, r => r.Title.StartsWith("N2CALL"));
        Assert.DoesNotContain(vm.Results, r => r.Title.StartsWith("N0CALL"));
        vm.OnAirOnly = false;
        Assert.Single(h.Requests);
    }

    // Same discipline as the RadioReference fix: the favorites list (bound to the Program tab) is
    // changed only inside the UI-thread runner.
    [Fact]
    public async Task Import_changes_the_list_only_inside_the_ui_thread_runner_and_shows_attribution()
    {
        await using var t = TempApp.Create();
        var list = t.OpenEmptyList();
        var countsBefore = new List<int>();
        Task Runner(Action apply)
        {
            countsBefore.Add(list.ConventionalSystems.Count());
            apply();
            return Task.CompletedTask;
        }
        var vm = Vm(t, FakeRbHandler.Fixture("export_mchenry.json"), Runner);
        await vm.SearchAsync();
        await vm.ImportAsync();

        Assert.Equal(new[] { 0 }, countsBefore);
        Assert.False(vm.StatusIsError, vm.Status);
        var sys = Assert.Single(list.ConventionalSystems);
        Assert.Equal("Ham Repeaters", sys.Name);
        Assert.Equal(8, list.AllChannels().Count());
        Assert.True(t.App.IsDirty);
        Assert.NotNull(vm.Report);
        Assert.Equal(RepeaterBookAttribution.Line, vm.Report!.Attribution);
        Assert.DoesNotContain(vm.Report.Rows, r => r.Message == RepeaterBookAttribution.Line); // shown once, as the header
        Assert.Contains(vm.Report.Rows, r => r.IsSkipped && r.Message.Contains("N3CALL"));
        Assert.Contains("from RepeaterBook", vm.Report.Summary);
    }

    [Fact]
    public async Task Import_only_what_is_selected_into_one_named_department()
    {
        await using var t = TempApp.Create();
        var list = t.OpenEmptyList();
        var vm = Vm(t, FakeRbHandler.Fixture("export_mchenry.json"));
        await vm.SearchAsync();
        vm.SelectNone();
        vm.Results.Single(r => r.Title.StartsWith("N0CALL")).IsSelected = true;
        vm.Grouping = 2;
        vm.DepartmentName = "Local 2m";
        await vm.ImportAsync();

        var ch = Assert.Single(list.AllChannels());
        Assert.Equal("Local 2m", ch.Group.Name);
        Assert.Equal("N0CALL Synthville", ch.Channel.Name);
    }

    [Fact]
    public async Task Refuses_without_token_list_or_selection()
    {
        await using var t = TempApp.Create();
        var h = FakeRbHandler.Fixture("export_mchenry.json");
        var vm = Vm(t, h);
        vm.Token = "";
        await vm.SearchAsync();
        Assert.True(vm.StatusIsError);
        Assert.StartsWith("Paste your RepeaterBook token first", vm.Status);
        Assert.Empty(h.Requests);

        vm.Token = Token;
        await vm.SearchAsync();
        await vm.ImportAsync();
        Assert.Equal(ImportChirpViewModel.NoListMessage, vm.Status);
        t.OpenEmptyList();
        vm.SelectNone();
        await vm.ImportAsync();
        Assert.StartsWith("Nothing is selected", vm.Status);
    }

    [Fact]
    public async Task Rate_limit_is_explained_and_blocks_the_next_search()
    {
        await using var t = TempApp.Create();
        var h = new FakeRbHandler(_ => FakeRbHandler.Json("", HttpStatusCode.TooManyRequests));
        var vm = Vm(t, h);
        await vm.SearchAsync();
        Assert.True(vm.StatusIsError);
        Assert.Contains("too many requests", vm.Status);
        await vm.SearchAsync();
        Assert.Single(h.Requests);
    }

    [Fact]
    public async Task Bad_token_is_explained()
    {
        await using var t = TempApp.Create();
        var vm = Vm(t, FakeRbHandler.Fixture("error_auth_invalid.json", HttpStatusCode.Unauthorized));
        await vm.SearchAsync();
        Assert.StartsWith("RepeaterBook didn't accept the token", vm.Status);
        Assert.DoesNotContain("TESTTOKEN", vm.Status);
    }

    [Fact]
    public async Task Remember_saves_the_token_to_secrets_and_off_removes_it()
    {
        await using var t = TempApp.Create();
        var vm = Vm(t, FakeRbHandler.Fixture("empty.json"));
        vm.RememberToken = true;
        await vm.SearchAsync();
        Assert.Equal(Token, t.Store.LoadSecrets().RepeaterBookToken);
        Assert.Equal(("IL", "McHenry"), (t.Store.Load().RepeaterBook.State, t.Store.Load().RepeaterBook.County));

        var again = new ImportRepeaterBookViewModel(t.App, FakeRbHandler.Fixture("empty.json"));
        Assert.Equal(Token, again.Token);
        Assert.True(again.RememberToken);
        Assert.Equal("IL", again.SelectedState?.Code);

        again.RememberToken = false;
        again.SaveChoices();
        Assert.Null(t.Store.LoadSecrets().RepeaterBookToken);
    }

    [Fact]
    public async Task Zip_search_needs_a_card()
    {
        await using var t = TempApp.Create();
        var h = FakeRbHandler.Fixture("empty.json");
        var vm = Vm(t, h);
        vm.SearchMode = 2;
        vm.ZipCode = "60098";
        await vm.SearchAsync();
        Assert.StartsWith("Open an SD card first", vm.Status);
        Assert.Empty(h.Requests);
    }
}

/// <summary>`sds import-repeaterbook` end to end, through the CLI's test seams (no network).</summary>
[Collection(CliRepeaterBookCollection.Name)]
public class CliImportRepeaterBookTests
{
    [Fact]
    public async Task Imports_into_a_hpd_with_backup_attribution_and_no_token_in_the_output()
    {
        var dir = Path.Combine(Path.GetTempPath(), "SdsStudioTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var original = Console.Out;
        var output = new StringWriter();
        try
        {
            new SdsStudio.Services.Settings.SettingsStore(dir).UpdateSecrets(s => s with { RepeaterBookToken = RepeaterBookTests.Token });
            var h = FakeRbHandler.Fixture("export_mchenry.json");
            Cli.RepeaterBookHandler = h;
            Cli.SettingsFolder = dir;
            Cli.RepeaterBookBackoff = new RbBackoff(new ManualClock());
            var hpd = Path.Combine(dir, "f_000001.hpd");
            Console.SetOut(output);

            var code = await Cli.RunAsync(new[] { "import-repeaterbook", hpd, "--state", "IL", "--county", "McHenry", "--band", "2m,70cm", "--token-from-settings" });

            Console.SetOut(original);
            var text = output.ToString();
            Assert.Equal(0, code);
            Assert.Contains(RepeaterBookAttribution.Line, text);
            Assert.DoesNotContain("TESTTOKEN", text);
            Assert.Equal(RepeaterBookTests.Token, h.Requests.Single().Headers.GetValues(RepeaterBookClient.TokenHeader).Single());
            var list = SdsStudio.Core.Favorites.FavoritesList.Load(hpd);
            Assert.Equal(6, list.AllChannels().Count()); // 2 m: N0CALL (N3CALL is D-STAR, skipped); 70 cm: N1, N2, N4, N7, N8CALL
        }
        finally
        {
            Console.SetOut(original);
            Cli.RepeaterBookHandler = null;
            Cli.SettingsFolder = null;
            Cli.RepeaterBookBackoff = null;
            try { Directory.Delete(dir, recursive: true); } catch (IOException) { }
        }
    }

    [Fact]
    public async Task Refuses_a_token_on_the_command_line()
    {
        var original = Console.Error;
        var err = new StringWriter();
        Console.SetError(err);
        try
        {
            var code = await Cli.RunAsync(new[] { "import-repeaterbook", "x.hpd", "--state", "IL", "--county", "McHenry", "--token", "rbuapp_x" });
            Assert.Equal(2, code);
            Assert.Contains("never typed on the command line", err.ToString());
        }
        finally { Console.SetError(original); }
    }
}

[CollectionDefinition(Name, DisableParallelization = true)]
public class CliRepeaterBookCollection
{
    public const string Name = "CLI RepeaterBook (static test seams, console redirection)";
}

public class ImportRepeaterBookSelectionTests
{
    [Fact]
    public async Task Deselected_repeaters_stay_deselected_when_a_filter_changes()
    {
        await using var t = TempApp.Create();
        var vm = new ImportRepeaterBookViewModel(t.App, FakeRbHandler.Fixture("export_mchenry.json"), backoff: new RbBackoff(new ManualClock()))
        {
            Token = RepeaterBookTests.Token, SelectedState = RepeaterBookTests.Illinois, County = "McHenry",
        };
        await vm.SearchAsync();
        vm.Results.Single(r => r.Title.StartsWith("N0CALL")).IsSelected = false;
        vm.OnAirOnly = false;
        Assert.False(vm.Results.Single(r => r.Title.StartsWith("N0CALL")).IsSelected);
        Assert.True(vm.Results.Single(r => r.Title.StartsWith("N1CALL")).IsSelected);
    }
}

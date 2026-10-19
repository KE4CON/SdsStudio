using SdsStudio.Core.Editing;
using SdsStudio.Core.Favorites;
using SdsStudio.Core.Hpdb;
using SdsStudio.Desktop.ViewModels;
using SdsStudio.Services.Activity;
using SdsStudio.Tests.Core;
using SdsStudio.Tests.Services;

namespace SdsStudio.Tests.Desktop;

/// <summary>The "Check against database…" window's view-model: check, apply through the undo history, ignore.</summary>
public sealed class DbChangesViewModelTests : IDisposable
{
    private readonly SyntheticHpdb _db = new();

    public void Dispose() => _db.Dispose();

    private (DbChangesViewModel Vm, EditHistory History, FavoritesList List) Make(TempApp t)
    {
        var list = FavoritesList.Parse(HpdbChangesTests.FavoritesText());
        t.App.CurrentList = list;
        var history = new EditHistory(list);
        var vm = new DbChangesViewModel(t.App, (d, change) => history.Do(d, change), _db.Open);
        return (vm, history, list);
    }

    [Fact]
    public async Task Check_groups_rows_by_system_and_counts_them()
    {
        await using var t = TempApp.Create();
        var (vm, _, _) = Make(t);
        await vm.CheckAsync();
        Assert.Equal(new[] { "Alpha County", "Two-State Network", "My Own Stuff" }, vm.Groups.Select(g => g.Name));
        Assert.Equal("5 renamed  ·  5 gone  ·  4 new  ·  1 service type changed  ·  2 notes", vm.Summary);
        Assert.Equal(9, vm.ApplicableCount);
        Assert.True(vm.CanApplyAll);
        Assert.Equal("HomePatrol database dated 10/04/2026 08:00:00", vm.DatabaseText);
        var row = vm.Groups[1].Rows.First(r => r.Change.Kind == DbChangeKind.ChannelRenamed);
        Assert.Equal("Renamed", row.KindText);
        Assert.Equal("Law  ›  Sheriff Tac (TGID 1002)", row.Where);
    }

    [Fact]
    public async Task Apply_one_row_is_an_undoable_step_and_the_list_is_checked_again()
    {
        await using var t = TempApp.Create();
        var (vm, history, list) = Make(t);
        var before = list.ToString();
        await vm.CheckAsync();
        var row = vm.Groups.SelectMany(g => g.Rows).Single(r => r.Change.Kind == DbChangeKind.ChannelRenamed && r.Change.Item.StartsWith("Sheriff Tac"));

        await vm.ApplyCommand.ExecuteAsync(row);

        Assert.Contains(list.AllTalkgroups(), x => x.Talkgroup.Name == "Sheriff Tac 2");
        Assert.Equal("Rename \"Sheriff Tac\" to \"Sheriff Tac 2\"", history.UndoDescription);
        Assert.Equal(8, vm.ApplicableCount); // re-checked: that row is gone
        Assert.Contains("done (1 change)", vm.Status);
        history.Undo();
        Assert.Equal(before, list.ToString());
    }

    [Fact]
    public async Task Apply_all_follows_the_Show_box_and_ignored_rows_stay_out()
    {
        await using var t = TempApp.Create();
        var (vm, history, list) = Make(t);
        await vm.CheckAsync();
        var east = vm.Groups.SelectMany(g => g.Rows).Single(r => r.Change.Item == "East Site");
        vm.IgnoreCommand.Execute(east);
        Assert.True(vm.HasIgnored);
        Assert.DoesNotContain(vm.Groups.SelectMany(g => g.Rows), r => r.Change.Item == "East Site");
        Assert.Contains("1 ignored", vm.Summary);

        vm.ShowIndex = 1; // Renamed only
        Assert.All(vm.Groups.SelectMany(g => g.Rows), r => Assert.True(r.IsRenamed));
        await vm.ApplyAllCommand.ExecuteAsync(null);
        Assert.Equal("Apply 5 database changes", history.UndoDescription);
        Assert.DoesNotContain(list.TrunkSystems.Single().Sites, s => s.Name == "East Site");

        vm.ShowIndex = 0;
        await vm.ApplyAllCommand.ExecuteAsync(null); // the 3 additions still showing; East Site stays ignored
        Assert.Equal("Apply 3 database changes", history.UndoDescription);
        Assert.DoesNotContain(list.TrunkSystems.Single().Sites, s => s.Name == "East Site");
        Assert.Equal(0, vm.ApplicableCount);

        vm.ShowIgnoredCommand.Execute(null);
        Assert.Equal(1, vm.ApplicableCount);
    }

    [Fact]
    public async Task From_the_Program_tab_apply_is_undoable_there_and_the_tree_is_redrawn()
    {
        await using var t = TempApp.Create();
        var root = Path.Combine(t.Dir, "card");
        var data = Path.Combine(root, SdsStudio.Core.SdCard.DataFolderName);
        Directory.CreateDirectory(Path.Combine(data, "HPDB"));
        foreach (var f in Directory.GetFiles(_db.Folder)) File.Copy(f, Path.Combine(data, "HPDB", Path.GetFileName(f)));
        Directory.CreateDirectory(Path.Combine(data, "favorites_lists"));
        File.Copy(HpdFileTests.Fixture("f_list.cfg"), Path.Combine(data, "favorites_lists", "f_list.cfg"));
        File.WriteAllText(Path.Combine(data, "favorites_lists", "f_000001.hpd"), HpdbChangesTests.FavoritesText(), SdsStudio.Core.Hpd.HpdFile.FileEncoding);
        var program = new ProgramViewModel(t.App);
        program.LoadCard(root);
        Assert.False(program.CanUndo);

        var vm = new DbChangesViewModel(t.App, program.RunUndoableEdit); // the card's own HPDB
        await vm.CheckAsync();
        Assert.Equal(9, vm.ApplicableCount);
        await vm.ApplyAllCommand.ExecuteAsync(null);

        string[] Names() => program.Tree.SelectMany(n => n.Descendants()).Select(n => n.Node.Name).ToArray();
        Assert.Contains("Public Works - Roads", Names());
        Assert.Contains("East Site", Names());
        Assert.True(program.CanUndo);
        Assert.True(program.IsDirty);
        Assert.Equal("Undo: Apply 9 database changes (Ctrl+Z)", program.UndoTip);

        program.UndoCommand.Execute(null);
        Assert.Contains("Roads", Names());
        Assert.DoesNotContain("East Site", Names());
        Assert.Equal(HpdbChangesTests.FavoritesText(), t.App.CurrentList!.ToString());
    }

    [Fact]
    public async Task No_list_or_no_database_is_explained()
    {
        await using var t = TempApp.Create();
        var vm = new DbChangesViewModel(t.App, (_, _) => false);
        await vm.CheckAsync();
        Assert.Contains("Open a favorites list", vm.Status);

        t.App.CurrentList = FavoritesList.CreateNew();
        await vm.CheckAsync();
        Assert.Contains("Couldn't read the card's database", vm.Status);
    }
}

/// <summary>The "Export ICS 214…" window's view-model.</summary>
public class Ics214ExportViewModelTests
{
    private static readonly DateTime Day = H.Monday;

    private static async Task<TempDb> Store()
    {
        var db = new TempDb();
        await db.Store.InsertManyAsync(new[]
        {
            H.Make(Day.AddHours(14), 42) with { Transcript = "Unit 14 on scene" },
            H.Make(Day.AddHours(14).AddMinutes(2), 10),
            H.Make(Day.AddHours(15), 5, channel: "Sheriff Tac", tgid: "1002"),
        });
        return db;
    }

    private static Ics214ExportViewModel Make(TempDb db) =>
        new(db.Store, new HitQuery { From = Day, To = Day.AddDays(1) }, "Today (Oct 12 – Oct 12), all systems",
            now: Day.AddHours(16), pdfAvailable: false);

    [Fact]
    public async Task Defaults_come_from_the_activity_filter()
    {
        using var db = await Store();
        var vm = Make(db);
        Assert.Equal(("10/12/2026", "00:00", "10/12/2026", "23:59"),
            (vm.OperationalPeriodDateFrom, vm.OperationalPeriodTimeFrom, vm.OperationalPeriodDateTo, vm.OperationalPeriodTimeTo));
        Assert.Equal("Radio Operator", vm.IcsPosition);
        Assert.Equal("Radio Operator", vm.PreparedByPosition);
        Assert.Equal("10/12/2026 16:00", vm.PreparedDateTime);
        Assert.True(vm.IncludeTranscripts);
        Assert.False(vm.CanSavePdf);
        Assert.Contains("LibreOffice isn't installed", vm.PdfTip);

        vm.IcsPosition = "Net Control";
        Assert.Equal("Net Control", vm.PreparedByPosition); // follows while they match
        vm.PreparedByPosition = "COML";
        vm.IcsPosition = "Radio Operator";
        Assert.Equal("COML", vm.PreparedByPosition);
    }

    [Fact]
    public async Task Preview_follows_the_options()
    {
        using var db = await Store();
        var vm = Make(db);
        await vm.LoadAsync();
        Assert.Equal(3, vm.Preview.Count);
        Assert.Equal(new Ics214PreviewRow("14:00", "Sample P25 Sheriff Dispatch — TGID 1001 — 0:42: \"Unit 14 on scene\""), vm.Preview[0]);
        Assert.Equal("3 hits → 3 activity rows, 1 page.", vm.CountText);

        vm.IncludeTranscripts = false;
        Assert.Equal("Sample P25 Sheriff Dispatch — TGID 1001 — 0:42", vm.Preview[0].Activity);

        vm.CollapseMinutes = 5;
        Assert.Equal(2, vm.Preview.Count);
        Assert.Contains("2 transmissions 14:00–14:02", vm.Preview[0].Activity);
        Assert.Equal("3 hits → 2 activity rows, 1 page.", vm.CountText);
    }

    [Fact]
    public async Task Saves_csv_and_printable_form_with_the_typed_blocks()
    {
        using var db = await Store();
        var vm = Make(db);
        await vm.LoadAsync();
        vm.IncidentName = "Fox River Flood";
        vm.UnitName = "Communications Unit";
        vm.HomeAgency = "Sample County ARES";
        vm.ResourcesText = "J. Smith, Radio Operator, ARES";
        vm.PreparedByName = "Jim Smith, KE4CON";
        Assert.Equal("ICS-214 Fox River Flood", vm.SuggestedName);

        var html = Path.Combine(db.Folder, "log.html");
        Assert.True(await vm.SaveHtmlAsync(html));
        var text = await File.ReadAllTextAsync(html);
        foreach (var s in new[] { "Fox River Flood", "Communications Unit", "Sample County ARES", "J. Smith", "Jim Smith, KE4CON", "Radio Operator", "TGID 1002" })
            Assert.Contains(s, text);
        Assert.Contains("Saved the printable ICS 214 (3 activity rows)", vm.Status);

        var csv = Path.Combine(db.Folder, "log.csv");
        Assert.True(await vm.SaveCsvAsync(csv));
        Assert.Contains("1. Incident Name:,Fox River Flood", await File.ReadAllTextAsync(csv));

        Assert.False(await vm.SaveCsvAsync(Path.Combine(db.Folder, "no-such-folder", "x.csv")));
        Assert.Contains("Couldn't save x.csv", vm.Status);
    }
}

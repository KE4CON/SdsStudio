using SdsStudio.Core;
using SdsStudio.Core.Hpdb;
using Xunit.Abstractions;

namespace SdsStudio.Tests.Core;

/// <summary>
/// "What changed in the database" on a COPY of a real card (see <see cref="RealCardTests"/> for the
/// SDSSTUDIO_REAL_CARD gate). Runs the report on every favorites list against the card's own HPDB,
/// asserts it completes and finds each multi-state system in s_000000.hpd, and logs the counts:
///
///   SDSSTUDIO_REAL_CARD=/path/to/card-copy dotnet test --filter RealCardDbChangesTests --logger "console;verbosity=detailed"
///
/// Only reads; the counts depend on the card, so they are logged, not asserted.
/// </summary>
public class RealCardDbChangesTests(ITestOutputHelper output)
{
    private const string EnvVar = "SDSSTUDIO_REAL_CARD";

    [Fact]
    public void Report_runs_on_every_list_against_the_cards_database()
    {
        if (Environment.GetEnvironmentVariable(EnvVar) is not { Length: > 0 } path) return;
        var card = SdCard.Open(path);
        if (!card.HasHpdb) return;
        var checker = new HpdbChanges(card.OpenHpdb());
        foreach (var entry in card.LoadIndex().Entries)
        {
            var list = card.LoadList(entry);
            var before = list.ToString();
            var started = DateTime.UtcNow;
            var report = checker.Check(list);
            var took = DateTime.UtcNow - started;

            Assert.Equal(list.Systems.Count(), report.Systems.Count);
            Assert.Equal(before, list.ToString()); // checking never changes the list
            foreach (var s in report.Systems.Where(s => s.Match is { } m && m.StateIds.Count > 1))
                Assert.Equal(HpdbCatalog.MultipleStatesId, s.Match!.StateFileId);

            output.WriteLine($"{entry.FileName} ({entry.UserName}) vs HPDB {report.DatabaseDate}: {report.Summary}; " +
                             $"{report.Applicable} can be applied; {took.TotalSeconds:0.0} s");
            foreach (var s in report.Systems)
                output.WriteLine($"  {s.Name.Trim()} — {s.MatchNote} — renamed {s.Changes.Count(c => c.Category == DbChangeCategory.Renamed)}, " +
                                 $"gone {s.Changes.Count(c => c.Category == DbChangeCategory.Gone)}, new {s.Changes.Count(c => c.Category == DbChangeCategory.New)}");
        }
    }
}

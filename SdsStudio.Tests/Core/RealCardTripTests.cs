using System.Globalization;
using SdsStudio.Core;
using SdsStudio.Core.Trip;
using Xunit.Abstractions;

namespace SdsStudio.Tests.Core;

/// <summary>
/// Trip planner against a COPY of a real card (same gate as <see cref="RealCardTests"/>: runs only
/// when SDSSTUDIO_REAL_CARD is set; otherwise passes at once). Read-only — no travel list is written.
///
///   SDSSTUDIO_REAL_CARD=/path/to/card-copy dotnet test --filter RealCardTripTests
/// </summary>
public class RealCardTripTests(ITestOutputHelper output)
{
    private const string EnvVar = "SDSSTUDIO_REAL_CARD";

    private static SdCard? Card =>
        Environment.GetEnvironmentVariable(EnvVar) is { Length: > 0 } path ? SdCard.Open(path) : null;

    [Fact]
    public void Woodstock_IL_to_Madison_WI_finds_STARCOM21_and_WISCOM()
    {
        if (Card is not { } card) return;
        var zips = card.LoadZipTable();
        Assert.NotNull(zips);
        var stops = TripStops.SplitList("60098,53703").Select(s => TripStops.TryParse(s, zips, out var e) ?? throw new Xunit.Sdk.XunitException(e)).ToList();
        Assert.Equal(new[] { "IL", "WI" }, stops.Select(s => s.StateCode));

        var plan = TripPlanner.Plan(card.OpenHpdb(), stops.Select(s => s.Point).ToList(), new TripPlanOptions(), new ZipStateIndex(zips!));

        Assert.Equal(new[] { "IL", "WI" }, plan.SearchedStates.Select(s => s.ShortName).OrderBy(s => s));
        Assert.Equal(new[] { "IL", "WI" }, plan.Legs.Select(l => l.StateCode));
        Assert.Contains(plan.Hits, h => h.Name.StartsWith("STARCOM21", StringComparison.Ordinal));
        Assert.Contains(plan.Hits, h => h.Name == "WISCOM");
        Assert.True(plan.Hits.Zip(plan.Hits.Skip(1)).All(p => p.First.FirstMile <= p.Second.FirstMile));
        // STARCOM21 is in the multi-state file, not Illinois' own.
        Assert.Equal(0, plan.Hits.First(h => h.Name.StartsWith("STARCOM21", StringComparison.Ordinal)).System.StateFileId);

        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"60098 -> 53703: {plan.LengthMiles:0.0} mi, {plan.Samples.Count} samples, {plan.Hits.Count} systems, " +
            $"{plan.Hits.Sum(h => h.Items.Count)} departments/sites in reach"));
        foreach (var leg in plan.Legs)
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  leg {leg.Label}: mile {leg.StartMile:0.0}-{leg.EndMile:0.0}"));
        foreach (var g in plan.Groups())
            output.WriteLine($"  group {g.Label}: {g.Hits.Count} systems");
        foreach (var name in new[] { "STARCOM21 Statewide Illinois", "WISCOM" })
            if (plan.Hits.FirstOrDefault(h => h.Name == name) is { } h)
                output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"  {name}: mile {h.FirstMile:0}-{h.LastMile:0}, {h.Items.Count} in reach, {h.UnlocatedDepartments.Count} unlocated departments"));

        // A travel list built from every hit must pass validation (built in memory only — never written).
        var (list, copy) = TravelList.Build(plan.Hits.Select(h => h.ToSelection()));
        var errors = global::SdsStudio.Core.Validation.Validator.Validate(list)
            .Where(i => i.Severity == global::SdsStudio.Core.Validation.Severity.Error).ToList();
        output.WriteLine($"  travel list (not written): {copy.AddedSystems.Count} systems, {errors.Count} validation errors");
        Assert.True(errors.Count == 0, string.Join("; ", errors.Take(5)));
    }
}

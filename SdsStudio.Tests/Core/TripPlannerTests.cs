using SdsStudio.Core.Geo;
using SdsStudio.Core.Hpdb;
using SdsStudio.Core.Trip;

namespace SdsStudio.Tests.Core;

public class TripRouteTests
{
    private static readonly GeoPoint A = new(40, -90), B = new(40, -88), C = new(41, -88);

    [Fact]
    public void Samples_are_evenly_spaced_and_include_both_ends()
    {
        var length = TripRoute.LengthMiles(new[] { A, B });
        var samples = TripRoute.Sample(new[] { A, B }, 2);
        Assert.Equal(0, samples[0].Mile);
        Assert.Equal(A, samples[0].Point);
        Assert.Equal(length, samples[^1].Mile, 6);
        Assert.Equal(B.Latitude, samples[^1].Point.Latitude, 6);
        Assert.Equal(B.Longitude, samples[^1].Point.Longitude, 6);
        for (var i = 1; i < samples.Count - 1; i++)
        {
            Assert.Equal(2.0 * i, samples[i].Mile, 6);
            // Each sample really is that far along the great circle.
            Assert.Equal(samples[i].Mile, Geodesy.DistanceMiles(A, samples[i].Point), 3);
        }
        Assert.True(samples[^1].Mile - samples[^2].Mile <= 2 + 1e-9);
    }

    [Fact]
    public void Route_length_is_the_sum_of_its_great_circle_legs()
    {
        var expected = Geodesy.DistanceMiles(A, B) + Geodesy.DistanceMiles(B, C);
        Assert.Equal(expected, TripRoute.LengthMiles(new[] { A, B, C }), 9);
        Assert.InRange(Geodesy.DistanceMiles(A, B), 105, 107); // 2° of longitude at 40° N ≈ 106 mi
    }

    [Fact]
    public void A_corner_vertex_is_kept_so_the_turn_is_not_cut()
    {
        // A→B is ≈ 106.0 mi: with a 6-mile step the last sample before B is at 102, B is ≈ 4 past it (≥ half a step), so it's kept.
        var samples = TripRoute.Sample(new[] { A, B, C }, 6);
        Assert.Contains(samples, s => s.Point == B);
        var atCorner = samples.Single(s => s.Point == B);
        Assert.Equal(Geodesy.DistanceMiles(A, B), atCorner.Mile, 6);
        // Miles keep increasing through the corner.
        Assert.True(samples.Zip(samples.Skip(1)).All(p => p.Second.Mile > p.First.Mile));

        // With a 5-mile step B is only ≈ 1 mile past the sample at 105, so it's skipped — but a sample is still within half a step of it.
        var coarse = TripRoute.Sample(new[] { A, B, C }, 5);
        Assert.DoesNotContain(coarse, s => s.Point == B);
        Assert.True(coarse.Min(s => Geodesy.DistanceMiles(s.Point, B)) <= 2.5);
    }

    [Fact]
    public void One_point_route_gives_one_sample_and_a_bad_step_is_refused()
    {
        Assert.Single(TripRoute.Sample(new[] { A }, 2));
        Assert.Empty(TripRoute.Sample(Array.Empty<GeoPoint>(), 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => TripRoute.Sample(new[] { A, B }, 0));
    }

    [Fact]
    public void Intermediate_point_is_on_the_great_circle()
    {
        var mid = TripRoute.Intermediate(new GeoPoint(0, 0), new GeoPoint(0, 10), 0.5);
        Assert.Equal(0, mid.Latitude, 9);
        Assert.Equal(5, mid.Longitude, 9);
        var m = TripRoute.Intermediate(A, B, 0.25);
        Assert.Equal(Geodesy.DistanceMiles(A, B) / 4, Geodesy.DistanceMiles(A, m), 6);
    }

    [Fact]
    public void Simplify_thins_a_dense_track_but_keeps_its_ends()
    {
        var dense = Enumerable.Range(0, 1001).Select(i => new GeoPoint(40, -90 + i * 0.002)).ToList(); // ~0.1 mi apart
        var thin = TripRoute.Simplify(dense, 1);
        Assert.Equal(dense[0], thin[0]);
        Assert.Equal(dense[^1], thin[^1]);
        Assert.InRange(thin.Count, 100, 120);
        Assert.Equal(TripRoute.LengthMiles(dense), TripRoute.LengthMiles(thin), 1);
    }
}

public class TripStopsTests
{
    private static ZipTable Zips() => ZipTable.Parse(ZipTableFixture.Build(ZipTableFixture.Sample));

    [Fact]
    public void Splits_zip_lists_and_keeps_lat_lon_pairs_together()
    {
        Assert.Equal(new[] { "60098", "53703" }, TripStops.SplitList("60098,53703"));
        Assert.Equal(new[] { "60098", "42.9,-89.1", "53703" }, TripStops.SplitList("60098, 42.9,-89.1, 53703"));
        Assert.Equal(new[] { "42.3,-88.4", "43.07,-89.38" }, TripStops.SplitList("42.3,-88.4;43.07,-89.38"));
        Assert.Equal(new[] { "K1A 0B1", "60098-1234" }, TripStops.SplitList("K1A 0B1, 60098-1234"));
    }

    [Fact]
    public void Zip_stop_uses_the_card_table_and_carries_its_state()
    {
        var stop = TripStops.TryParse("11111", Zips(), out var error)!;
        Assert.Null(error);
        Assert.Equal("TL", stop.StateCode);
        Assert.Equal(40.0, stop.Point.Latitude, 5);
        Assert.Equal("11111 (TL)", stop.Label);
        Assert.True(stop.IsPostalCode);
    }

    [Fact]
    public void Lat_lon_stop_needs_no_table()
    {
        var stop = TripStops.TryParse(" 42.3148, -88.4481 ", null, out _)!;
        Assert.Equal(new GeoPoint(42.3148, -88.4481), stop.Point);
        Assert.Null(stop.StateCode);
        Assert.NotNull(TripStops.TryParse("42.3148 -88.4481", null, out _));
    }

    [Theory]
    [InlineData("99999", true, "isn't in the scanner's ZIP table")]
    [InlineData("11111", false, "no ZIP table")]
    [InlineData("95,-88", true, "isn't a ZIP code or a latitude,longitude")]
    [InlineData("", true, "Type a ZIP code")]
    public void Bad_stops_explain_themselves(string text, bool withTable, string expected)
    {
        Assert.Null(TripStops.TryParse(text, withTable ? Zips() : null, out var error));
        Assert.Contains(expected, error);
    }
}

public class GpxReaderTests
{
    private const string Track11 = """
        <?xml version="1.0" encoding="UTF-8"?>
        <gpx version="1.1" creator="test" xmlns="http://www.topografix.com/GPX/1/1">
          <metadata><name>Woodstock to Madison</name></metadata>
          <wpt lat="42.0" lon="-88.0"><name>Ignored when a track exists</name></wpt>
          <trk>
            <name>Track name</name>
            <trkseg>
              <trkpt lat="42.3148" lon="-88.4481"><ele>280</ele><time>2026-10-18T12:00:00Z</time></trkpt>
              <trkpt lat="42.5" lon="-88.6" />
            </trkseg>
            <trkseg>
              <trkpt lat="42.8" lon="-89.0"></trkpt>
              <trkpt lat="43.0731" lon="-89.4012"/>
            </trkseg>
          </trk>
        </gpx>
        """;

    [Fact]
    public void Reads_every_track_segment_in_order_with_the_gpx_1_1_namespace()
    {
        var gpx = GpxReader.Parse(Track11);
        Assert.Equal(4, gpx.TrackPoints.Count);
        Assert.Equal(new GeoPoint(42.3148, -88.4481), gpx.TrackPoints[0]);
        Assert.Equal(new GeoPoint(43.0731, -89.4012), gpx.TrackPoints[^1]);
        Assert.Single(gpx.Waypoints);
        Assert.Equal("Woodstock to Madison", gpx.Name);
        Assert.Same(gpx.TrackPoints, gpx.BestPath);
    }

    [Fact]
    public void Route_points_are_used_when_there_is_no_track_gpx_1_0()
    {
        var gpx = GpxReader.Parse("""
            <gpx version="1.0" xmlns="http://www.topografix.com/GPX/1/0">
              <rte><name>Planned</name><rtept lat="40" lon="-90"/><rtept lat="40" lon="-88"/></rte>
            </gpx>
            """);
        Assert.Empty(gpx.TrackPoints);
        Assert.Equal(2, gpx.BestPath.Count);
        Assert.Equal("Planned", gpx.Name);
    }

    [Fact]
    public void Waypoints_alone_make_a_path_and_no_namespace_is_fine()
    {
        var gpx = GpxReader.Parse("<gpx><wpt lat='40' lon='-90'/><wpt lat='41' lon='-89'/><wpt lat='42' lon='-88'/></gpx>");
        Assert.Equal(3, gpx.BestPath.Count);
        Assert.Null(gpx.Name);
    }

    [Theory]
    [InlineData("<gpx><trk><trkseg><trkpt lat='95' lon='-88'/></trkseg></trk></gpx>", "invalid lat/lon")]
    [InlineData("<gpx><wpt lon='-88'/></gpx>", "invalid lat/lon")]
    [InlineData("<kml><Placemark/></kml>", "Not a GPX file")]
    [InlineData("<gpx><trk>", "isn't valid XML")]
    [InlineData("<?xml version='1.0'?><!DOCTYPE gpx [<!ENTITY x 'y'>]><gpx/>", "isn't valid XML")]
    public void Bad_files_are_refused_with_a_reason(string xml, string expected)
    {
        var ex = Assert.Throws<InvalidDataException>(() => GpxReader.Parse(xml));
        Assert.Contains(expected, ex.Message);
    }

    [Fact]
    public void Loads_from_a_file()
    {
        var path = Path.Combine(Path.GetTempPath(), "sds-gpx-" + Guid.NewGuid().ToString("N") + ".gpx");
        File.WriteAllText(path, Track11);
        try { Assert.Equal(4, GpxReader.Load(path).TrackPoints.Count); }
        finally { File.Delete(path); }
    }
}

public sealed class TripPlannerTests : IDisposable
{
    private readonly TripFixture _f = new();

    public void Dispose() => _f.Dispose();

    private TripPlan Plan(double corridor = 10, bool withZips = true) =>
        TripPlanner.Plan(_f.Card.OpenHpdb(), new[] { TripFixture.Start, TripFixture.End },
            new TripPlanOptions { CorridorMiles = corridor }, withZips ? new ZipStateIndex(_f.Zips) : null);

    private static string[] Names(TripPlan p) => p.Hits.Select(h => h.Name).ToArray();

    [Fact]
    public void Systems_come_back_in_the_order_you_reach_them()
    {
        var plan = Plan();
        Assert.Equal(new[] { "West County", "West Trunk", "Two-State Net", "East County" }, Names(plan));
        Assert.True(plan.Hits.Zip(plan.Hits.Skip(1)).All(p => p.First.FirstMile <= p.Second.FirstMile));

        var west = plan.Hits[0];
        Assert.Equal(0, west.FirstMile);                         // West Fire is in reach from the start
        var trunk = plan.Hits[1];
        Assert.InRange(trunk.FirstMile, 18, 22);                 // centre ≈ mile 31.8, reach 12 mi
        Assert.InRange(trunk.LastMile, 42, 46);
        var east = plan.Hits[3];
        Assert.InRange(east.FirstMile, 71, 75);                  // centre ≈ mile 84.9
        Assert.InRange(east.LastMile, 95, 99);                   // out of reach again ≈ 12 mi after it
        Assert.True(plan.LengthMiles > east.LastMile);
    }

    [Fact]
    public void Only_matching_departments_and_sites_are_hits()
    {
        var west = Plan().Hits.Single(h => h.Name == "West County");
        Assert.Equal(new[] { "West Fire" }, west.Items.Select(i => i.Name));
        Assert.Equal("Department", west.Items[0].Kind);
        Assert.InRange(west.NearestMiles, 0, 1.1); // centre is on the route; nearest 2-mile sample is ≤ 1 mile away
    }

    [Fact]
    public void Corridor_width_decides_what_is_in_reach()
    {
        string[] Items(TripPlan p) => p.Hits.Single(h => h.Name == "West County").Items.Select(i => i.Name).ToArray();
        Assert.Equal(new[] { "West Fire" }, Items(Plan(10)));
        Assert.Equal(new[] { "West Fire", "Edge Point" }, Items(Plan(15)));               // point ≈ 12 mi off the route
        Assert.Equal(new[] { "West Fire", "West Strip", "Edge Point" }, Items(Plan(20)));  // rectangle ≈ 17 mi off
        Assert.DoesNotContain("West Far Away", Items(Plan(20)));                           // 69 mi off
        // A zero-width corridor still finds what the route passes right through.
        Assert.Contains("West Trunk", Names(Plan(0)));
    }

    [Fact]
    public void Only_the_states_the_route_passes_through_are_searched()
    {
        var plan = Plan();
        Assert.Equal(new[] { "Eastland", "Westland" }, plan.SearchedStates.Select(s => s.Name));
        Assert.True(plan.UsedZipTable);
        Assert.DoesNotContain("Far Trunk", Names(plan));   // its site is on the route, but Farland isn't
        Assert.DoesNotContain("Other Multi", Names(plan)); // multi-state file, but only lists Farland
        Assert.Contains("Two-State Net", Names(plan));     // multi-state file, lists Westland and Eastland
    }

    [Fact]
    public void Without_a_zip_table_every_state_file_is_searched()
    {
        var plan = Plan(withZips: false);
        Assert.False(plan.UsedZipTable);
        Assert.Equal(3, plan.SearchedStates.Count);
        Assert.Contains("Far Trunk", Names(plan));
        Assert.Contains("Other Multi", Names(plan));
        Assert.Empty(plan.Legs);
        // Grouped by state file instead, multi-state systems on their own.
        var groups = plan.Groups();
        Assert.Contains(groups, g => g.Label == TripPlan.MultipleStatesLabel && g.Hits.Any(h => h.Name == "Two-State Net"));
        Assert.Contains(groups, g => g.Label == "Farland");
    }

    [Fact]
    public void The_state_line_splits_the_route_into_legs_and_groups()
    {
        var plan = Plan();
        Assert.Equal(new[] { "WL", "EL" }, plan.Legs.Select(l => l.StateCode));
        Assert.Equal("Westland", plan.Legs[0].Label);
        Assert.Equal(0, plan.Legs[0].StartMile);
        Assert.InRange(plan.Legs[0].EndMile, 51, 55);           // nearest-ZIP boundary at -89.0 ≈ mile 53
        Assert.Equal(plan.Legs[0].EndMile, plan.Legs[1].StartMile);
        Assert.Equal(plan.LengthMiles, plan.Legs[1].EndMile, 6);

        var groups = plan.Groups();
        Assert.Equal(new[] { "Westland", "Eastland" }, groups.Select(g => g.Label));
        // Two-State Net is first heard at ≈ mile 41, still in Westland.
        Assert.Equal(new[] { "West County", "West Trunk", "Two-State Net" }, groups[0].Hits.Select(h => h.Name));
        Assert.Equal(new[] { "East County" }, groups[1].Hits.Select(h => h.Name));
        Assert.Same(plan.Legs[1], plan.LegAt(plan.LengthMiles));
    }

    [Fact]
    public void A_route_back_into_a_state_makes_a_second_leg()
    {
        var plan = TripPlanner.Plan(_f.Card.OpenHpdb(), new[] { TripFixture.Start, TripFixture.End, TripFixture.Start },
            new TripPlanOptions(), new ZipStateIndex(_f.Zips));
        Assert.Equal(new[] { "WL", "EL", "WL" }, plan.Legs.Select(l => l.StateCode));
    }

    [Fact]
    public void Selection_takes_the_parts_in_reach_plus_departments_with_no_location()
    {
        var trunk = Plan().Hits.Single(h => h.Name == "West Trunk");
        Assert.Equal(new[] { "West North" }, trunk.Items.Select(i => i.Name));
        Assert.Equal(new[] { "West Talk" }, trunk.UnlocatedDepartments.Select(d => d.Name));
        Assert.Equal(new[] { "West North", "West Talk" }, trunk.ToSelection().Items!.Select(n => n.Name));
        Assert.Equal(new[] { "West North" }, trunk.ToSelection(includeUnlocatedDepartments: false).Items!.Select(n => n.Name));
    }

    [Fact]
    public void Auto_sample_step_follows_the_corridor()
    {
        Assert.Equal(2, new TripPlanOptions { CorridorMiles = 10 }.EffectiveStepMiles);
        Assert.Equal(0.5, new TripPlanOptions { CorridorMiles = 0 }.EffectiveStepMiles);
        Assert.Equal(1.5, new TripPlanOptions { CorridorMiles = 3 }.EffectiveStepMiles);
        Assert.Equal(4, new TripPlanOptions { SampleStepMiles = 4 }.EffectiveStepMiles);
    }

    [Fact]
    public void An_empty_route_is_refused()
    {
        Assert.Throws<ArgumentException>(() => TripPlanner.Plan(_f.Card.OpenHpdb(), Array.Empty<GeoPoint>()));
    }
}

public class ZipStateIndexTests
{
    [Fact]
    public void Finds_nearest_and_nearby_codes()
    {
        var idx = new ZipStateIndex(ZipTable.Parse(ZipTableFixture.Build(
            ("WL", "10001", 40.0, -90.0), ("WL", "10002", 40.0, -89.4), ("EL", "20001", 40.0, -88.6))));
        Assert.Equal(3, idx.Count);
        Assert.Equal("10002", idx.Nearest(new GeoPoint(40.05, -89.3))!.Code);
        Assert.Equal("EL", idx.Nearest(new GeoPoint(40, -88.9))!.StateCode);
        Assert.Null(idx.Nearest(new GeoPoint(10, 10)));
        Assert.Equal(new[] { "10002", "20001" }, idx.Within(new GeoPoint(40, -89), 25).Select(e => e.Code).OrderBy(c => c));
    }
}

using SdsStudio.Core.Geo;

namespace SdsStudio.Tests.Core;

public class WebMercatorTests
{
    [Theory]
    [InlineData(0, 0, 3)]
    [InlineData(42.315, -88.448, 10)]
    [InlineData(-33.8688, 151.2093, 14)]
    [InlineData(85.0, -179.9, 5)]
    [InlineData(-85.0, 179.9, 18)]
    [InlineData(64.8378, -147.7164, 7.5)] // fractional zoom
    public void World_pixel_projection_round_trips(double lat, double lon, double zoom)
    {
        var (x, y) = WebMercator.ToWorldPixels(new GeoPoint(lat, lon), zoom);
        var back = WebMercator.FromWorldPixels(x, y, zoom);
        Assert.Equal(lat, back.Latitude, 9);
        Assert.Equal(lon, back.Longitude, 9);
    }

    [Fact]
    public void Origin_is_center_of_world()
    {
        var (x, y) = WebMercator.ToWorldPixels(new GeoPoint(0, 0), 2);
        Assert.Equal(512, x, 9);
        Assert.Equal(512, y, 9);
        Assert.Equal(new TileId(1, 1, 1), WebMercator.TileAt(new GeoPoint(0, 0), 1));
    }

    // Worked examples from wiki.openstreetmap.org/wiki/Slippy_map_tilenames
    [Fact]
    public void Osm_wiki_Hachiko_statue_zoom_18()
    {
        var t = WebMercator.TileAt(new GeoPoint(35.6590699, 139.7006793), 18);
        Assert.Equal(new TileId(18, 232798, 103246), t);
        // The wiki's fractional tile coordinates: 232798.930207 / 103246.410442.
        var (x, y) = WebMercator.ToWorldPixels(new GeoPoint(35.6590699, 139.7006793), 18);
        Assert.Equal(232798.930207, x / WebMercator.TileSize, 5);
        Assert.Equal(103246.410442, y / WebMercator.TileSize, 5);
    }

    [Fact]
    public void Osm_wiki_Brandenburg_gate_zoom_17_and_back()
    {
        var t = WebMercator.TileAt(new GeoPoint(52.51628011262304, 13.37771496361961), 17);
        Assert.Equal(new TileId(17, 70406, 42987), t);
        var nw = WebMercator.TileNorthWest(t);
        Assert.Equal(13.375854492, nw.Longitude, 8);
        Assert.Equal(52.517892228, nw.Latitude, 8);
        // Bounding box south edge = NW corner of the tile below.
        Assert.Equal(52.516220864, WebMercator.TileNorthWest(t with { Y = t.Y + 1 }).Latitude, 8);
    }

    [Fact]
    public void Osm_wiki_scala_example_zoom_17()
    {
        Assert.Equal(new TileId(17, 65544, 43582), WebMercator.TileAt(new GeoPoint(51.51202, 0.02435), 17));
    }

    [Fact]
    public void Tile_zero_covers_the_mercator_world()
    {
        var nw = WebMercator.TileNorthWest(new TileId(0, 0, 0));
        Assert.Equal(WebMercator.MaxLatitude, nw.Latitude, 9);
        Assert.Equal(-180, nw.Longitude, 9);
        Assert.Equal(new TileId(4, 15, 15), WebMercator.TileAt(new GeoPoint(-89.9, 179.999), 4)); // clamped to last tile
    }

    [Theory]
    [InlineData(190, -170)]
    [InlineData(-190, 170)]
    [InlineData(540, -180)]
    [InlineData(-88.4, -88.4)]
    public void Longitude_wraps(double input, double expected) =>
        Assert.Equal(expected, WebMercator.WrapLongitude(input), 9);

    [Fact]
    public void Miles_per_pixel_halves_per_zoom_and_shrinks_with_latitude()
    {
        var eq = WebMercator.MilesPerPixel(0, 10);
        Assert.Equal(eq / 2, WebMercator.MilesPerPixel(0, 11), 12);
        Assert.Equal(eq * 0.5, WebMercator.MilesPerPixel(60, 10), 9); // cos 60° = 0.5
        // Equator, zoom 0: circumference / 256 px.
        Assert.Equal(2 * Math.PI * Geodesy.EarthRadiusMiles / 256, WebMercator.MilesPerPixel(0, 0), 9);
    }
}

public class GeodesyTests
{
    [Fact]
    public void Distance_one_degree_of_latitude_is_about_69_miles()
    {
        var d = Geodesy.DistanceMiles(new GeoPoint(42, -88), new GeoPoint(43, -88));
        Assert.Equal(Geodesy.EarthRadiusMiles * Math.PI / 180, d, 6);
        Assert.InRange(d, 69.0, 69.2);
    }

    [Fact]
    public void Destination_and_distance_agree()
    {
        var start = new GeoPoint(42.315, -88.448);
        foreach (var bearing in new[] { 0.0, 45, 90, 137, 180, 271 })
        {
            var end = Geodesy.Destination(start, bearing, 25);
            Assert.Equal(25, Geodesy.DistanceMiles(start, end), 6);
            Assert.Equal(bearing, MapHitTester.BearingDegrees(start, end), 3);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(42.3)]
    [InlineData(64.8)]
    [InlineData(-45)]
    [InlineData(80)]
    public void Circle_points_are_all_at_the_radius(double lat)
    {
        var c = new GeoPoint(lat, 10);
        var ring = Geodesy.CirclePolygon(c, 15.5, 36);
        Assert.Equal(36, ring.Count);
        foreach (var p in ring) Assert.Equal(15.5, Geodesy.DistanceMiles(c, p), 6);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(42.3)]
    [InlineData(60)]
    [InlineData(75)]
    public void Circle_is_wider_in_degrees_of_longitude_at_high_latitude(double lat)
    {
        const double r = 20;
        var c = new GeoPoint(lat, -100);
        var ring = Geodesy.CirclePolygon(c, r, 4); // N, E, S, W
        var dLatDeg = ring[0].Latitude - lat;
        var dLonDeg = ring[1].Longitude - c.Longitude;
        var expectedLatDeg = r / Geodesy.EarthRadiusMiles * 180 / Math.PI;
        Assert.Equal(expectedLatDeg, dLatDeg, 9);
        // East-west half-width in degrees ≈ north-south / cos(lat) (exact for small radii).
        Assert.Equal(expectedLatDeg / Math.Cos(lat * Math.PI / 180), dLonDeg, lat >= 70 ? 3 : 4);
    }

    [Fact]
    public void Circle_on_screen_is_round_at_the_markers_latitude()
    {
        // In Mercator, a small great-circle circle projects to (nearly) a true screen circle:
        // N/S and E/W screen radii match. That is what makes the drawn radius trustworthy.
        var view = new MapViewport { Width = 800, Height = 600, Zoom = 10, Center = new GeoPoint(64.8, -147.7) };
        var c = view.Center;
        var sc = view.ToScreen(c);
        var n = view.ToScreen(Geodesy.Destination(c, 0, 10));
        var e = view.ToScreen(Geodesy.Destination(c, 90, 10));
        Assert.Equal(sc.DistanceTo(n), sc.DistanceTo(e), 0); // within 0.5 px
        // And the pixel radius equals miles / miles-per-pixel.
        Assert.Equal(10 / view.MilesPerPixel, sc.DistanceTo(e), 0);
    }
}

public class MapViewportTests
{
    private static MapViewport View() => new() { Width = 800, Height = 600, Zoom = 9, Center = new GeoPoint(42.3, -88.4) };

    [Fact]
    public void Center_maps_to_middle_of_screen_and_back()
    {
        var v = View();
        var s = v.ToScreen(v.Center);
        Assert.Equal(400, s.X, 9);
        Assert.Equal(300, s.Y, 9);
        var g = v.ToGeo(new ScreenPoint(123, 456));
        var back = v.ToScreen(g);
        Assert.Equal(123, back.X, 6);
        Assert.Equal(456, back.Y, 6);
    }

    [Fact]
    public void Pan_moves_content_with_the_drag()
    {
        var v = View();
        var p = new GeoPoint(42.5, -88.1);
        var before = v.ToScreen(p);
        v.PanBy(30, -20);
        var after = v.ToScreen(p);
        Assert.Equal(before.X + 30, after.X, 6);
        Assert.Equal(before.Y - 20, after.Y, 6);
    }

    [Fact]
    public void Zoom_at_keeps_point_under_cursor()
    {
        var v = View();
        var anchor = new ScreenPoint(650, 120);
        var geo = v.ToGeo(anchor);
        v.ZoomAt(anchor, 12.5);
        Assert.Equal(12.5, v.Zoom);
        var s = v.ToScreen(geo);
        Assert.Equal(anchor.X, s.X, 6);
        Assert.Equal(anchor.Y, s.Y, 6);
    }

    [Fact]
    public void Zoom_is_clamped()
    {
        var v = View();
        v.Zoom = 25;
        Assert.Equal(WebMercator.MaxZoom, v.Zoom);
        v.Zoom = -3;
        Assert.Equal(0, v.Zoom);
    }

    [Fact]
    public void Visible_tiles_cover_the_view_exactly()
    {
        var v = View();
        var tiles = v.VisibleTiles().ToList();
        Assert.All(tiles, t => Assert.Equal(9, t.Tile.Zoom));
        // Every screen corner is inside some tile; no tile lies entirely off-screen.
        foreach (var (x, y) in new[] { (0.0, 0.0), (799.9, 0.0), (0.0, 599.9), (799.9, 599.9) })
            Assert.Contains(tiles, t => x >= t.ScreenX && x < t.ScreenX + t.Size && y >= t.ScreenY && y < t.ScreenY + t.Size);
        Assert.All(tiles, t => Assert.True(t.ScreenX < 800 && t.ScreenX + t.Size > 0 && t.ScreenY < 600 && t.ScreenY + t.Size > 0));
        // At integer zoom, the tile under the center matches TileAt.
        var center = WebMercator.TileAt(v.Center, 9);
        Assert.Contains(tiles, t => t.Tile == center && 400 >= t.ScreenX && 400 < t.ScreenX + t.Size);
    }

    [Fact]
    public void Visible_tiles_wrap_at_the_antimeridian_and_skip_rows_outside_world()
    {
        var v = new MapViewport { Width = 1024, Height = 1024, Zoom = 1, Center = new GeoPoint(0, 180) };
        var tiles = v.VisibleTiles().ToList();
        Assert.All(tiles, t => Assert.InRange(t.Tile.X, 0, 1));
        Assert.All(tiles, t => Assert.InRange(t.Tile.Y, 0, 1));
    }

    [Fact]
    public void Fractional_zoom_scales_tiles()
    {
        var v = View();
        v.Zoom = 9.4;
        var t = v.VisibleTiles().First();
        Assert.Equal(9, t.Tile.Zoom);
        Assert.Equal(256 * Math.Pow(2, 0.4), t.Size, 9);
    }

    [Fact]
    public void Fit_bounds_contains_the_box()
    {
        var v = View();
        var box = new GeoRect(42.6, -88.8, 42.0, -88.0);
        v.FitBounds(box, 20);
        var nw = v.ToScreen(new GeoPoint(box.North, box.West));
        var se = v.ToScreen(new GeoPoint(box.South, box.East));
        Assert.InRange(nw.X, 0, 800); Assert.InRange(se.X, 0, 800);
        Assert.InRange(nw.Y, 0, 600); Assert.InRange(se.Y, 0, 600);
        Assert.True(se.X - nw.X > 200, "fit should zoom in reasonably far");
    }
}

public class MapHitTesterTests
{
    private static readonly MapViewport View = new() { Width = 800, Height = 600, Zoom = 10, Center = new GeoPoint(42.3, -88.4) };

    private static MapFeature Circle(string key, GeoPoint c, double r) => new(key, key, c, r, Array.Empty<GeoRect>(), 0xFF0000FF);

    [Fact]
    public void Marker_hit_within_tolerance()
    {
        var f = Circle("a", new GeoPoint(42.3, -88.4), 10);
        var s = View.ToScreen(f.Center!.Value);
        var hit = MapHitTester.HitTest(View, [f], new ScreenPoint(s.X + 3, s.Y - 3));
        Assert.Equal(MapHitPart.Marker, hit?.Part);
        Assert.Same(f, hit?.Feature);
    }

    [Fact]
    public void Circle_edge_hit_east_and_north()
    {
        var f = Circle("a", new GeoPoint(42.3, -88.4), 10);
        foreach (var bearing in new[] { 0.0, 90, 225 })
        {
            var edge = View.ToScreen(Geodesy.Destination(f.Center!.Value, bearing, 10));
            var hit = MapHitTester.HitTest(View, [f], new ScreenPoint(edge.X + 2, edge.Y));
            Assert.Equal(MapHitPart.CircleEdge, hit?.Part);
        }
    }

    [Fact]
    public void Interior_prefers_the_smaller_circle()
    {
        var big = Circle("big", new GeoPoint(42.3, -88.4), 30);
        var small = Circle("small", new GeoPoint(42.32, -88.35), 5);
        // A point inside both, away from markers and edges.
        var p = View.ToScreen(Geodesy.Destination(small.Center!.Value, 200, 2.5));
        var hit = MapHitTester.HitTest(View, [big, small], p);
        Assert.Equal(MapHitPart.CircleInterior, hit?.Part);
        Assert.Equal("small", hit?.Feature.Key);
    }

    [Fact]
    public void Rectangle_hit_and_miss()
    {
        var rect = new MapFeature("r", "r", null, 0, [GeoRect.FromCorners(new GeoPoint(42.5, -88.7), new GeoPoint(42.1, -88.2))], 0xFF00FF00);
        Assert.Equal(MapHitPart.Rectangle, MapHitTester.HitTest(View, [rect], View.ToScreen(new GeoPoint(42.2, -88.5)))?.Part);
        Assert.Null(MapHitTester.HitTest(View, [rect], View.ToScreen(new GeoPoint(42.2, -88.1))));
    }

    [Fact]
    public void Empty_space_is_a_miss()
    {
        var f = Circle("a", new GeoPoint(42.3, -88.4), 1);
        Assert.Null(MapHitTester.HitTest(View, [f], new ScreenPoint(5, 5)));
    }
}

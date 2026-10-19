using SdsStudio.Core.Import;

namespace SdsStudio.Tests.Core;

/// <summary>
/// ICS 214 Activity Log: hit → block 7 wording, collapsing repeats, the form's blocks in the printable
/// page (labels exactly as printed on FEMA's ICS 214 v3.1), paging and CSV.
/// </summary>
public class Ics214Tests
{
    private static readonly DateTime T = new(2026, 10, 18, 14, 2, 0);

    private static Ics214Hit Hit(DateTime start, int seconds, string channel = "Fire Dispatch", string freq = "0154.4150MHz",
        string tgid = "", string system = "Sample County", string dept = "Fire", string? transcript = null) =>
        new(start, TimeSpan.FromSeconds(seconds), system, dept, channel, freq, tgid, transcript);

    // ---------------------------------------------------------------- field mapping

    [Fact]
    public void Conventional_hit_becomes_label_frequency_and_length()
    {
        var e = Ics214.BuildEntries(new[] { Hit(T, 42) }).Single();
        Assert.Equal(T, e.Time);
        Assert.Equal("Sample County Fire Dispatch — 154.4150 — 0:42", e.Activity);
        Assert.Equal(1, e.HitCount);
    }

    [Fact]
    public void Talkgroup_hit_shows_tgid_instead_of_the_frequency()
    {
        var e = Ics214.BuildEntries(new[] { Hit(T, 75, "Sheriff Dispatch", "0851.0125MHz", "1001", "Sample P25", "Law") }).Single();
        Assert.Equal("Sample P25 Sheriff Dispatch — TGID 1001 — 1:15", e.Activity);
    }

    [Fact]
    public void Transcript_is_added_only_when_asked()
    {
        var hit = Hit(T, 5, transcript: "Engine 21 respond,\nMain Street.");
        Assert.Equal("Sample County Fire Dispatch — 154.4150 — 0:05: \"Engine 21 respond, Main Street.\"",
            Ics214.BuildEntries(new[] { hit }).Single().Activity);
        Assert.Equal("Sample County Fire Dispatch — 154.4150 — 0:05",
            Ics214.BuildEntries(new[] { hit }, new Ics214Options { IncludeTranscripts = false }).Single().Activity);
    }

    [Theory]
    [InlineData("McHenry", "Fire: Dispatch", "", "McHenry Fire: Dispatch")]
    [InlineData("McHenry", "McHenry Fire Dispatch", "", "McHenry Fire Dispatch")] // no doubled system name
    [InlineData("McHenry", "", "Fire", "McHenry Fire")]                           // no channel name: the department
    [InlineData("", "", "", "Unknown channel")]
    public void Label_combines_system_and_channel(string system, string channel, string dept, string expected) =>
        Assert.Equal(expected, Ics214.Label(new Ics214Hit(T, TimeSpan.Zero, system, dept, channel, "", "")));

    [Theory]
    [InlineData("0154.4150MHz", "154.4150")]
    [InlineData("769.24375", "769.24375")]
    [InlineData("", "")]
    [InlineData("n/a", "n/a")]
    public void Frequency_uses_the_forms_four_decimals(string raw, string expected) =>
        Assert.Equal(expected, Ics214.FrequencyText(raw));

    [Theory]
    [InlineData(0, "0:00")]
    [InlineData(42, "0:42")]
    [InlineData(725, "12:05")]
    [InlineData(3723, "1:02:03")]
    public void Clock_formats_lengths(int seconds, string expected) => Assert.Equal(expected, Ics214.Clock(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void Rows_are_oldest_first()
    {
        var rows = Ics214.BuildEntries(new[] { Hit(T.AddMinutes(10), 3, "B"), Hit(T, 3, "A") });
        Assert.Equal(new[] { T, T.AddMinutes(10) }, rows.Select(r => r.Time));
    }

    // ---------------------------------------------------------------- collapsing

    [Fact]
    public void Repeats_within_the_window_collapse_into_one_row()
    {
        var hits = new[]
        {
            Hit(T, 10, transcript: "one"), Hit(T.AddMinutes(3), 20, transcript: "two"),
            Hit(T.AddMinutes(4), 5, "Fire Tac 2", "0154.2800MHz"),       // another channel in between
            Hit(T.AddMinutes(7), 12),                                      // still within 5 min of the previous Fire Dispatch hit
            Hit(T.AddMinutes(20), 8),                                      // a gap: new row
        };
        var rows = Ics214.BuildEntries(hits, new Ics214Options { CollapseMinutes = 5 });
        Assert.Equal(3, rows.Count);
        Assert.Equal("Sample County Fire Dispatch — 154.4150 — 3 transmissions 14:02–14:09, 0:42 total: \"one / two\"", rows[0].Activity);
        Assert.Equal(3, rows[0].HitCount);
        Assert.Equal("Sample County Fire Tac 2 — 154.2800 — 0:05", rows[1].Activity);
        Assert.Equal(T.AddMinutes(20), rows[2].Time);
        Assert.Equal(1, rows[2].HitCount);
    }

    [Fact]
    public void Collapse_off_keeps_one_row_per_hit()
    {
        var hits = Enumerable.Range(0, 4).Select(i => Hit(T.AddSeconds(i * 30), 5)).ToList();
        Assert.Equal(4, Ics214.BuildEntries(hits, new Ics214Options { CollapseMinutes = 0 }).Count);
        Assert.Single(Ics214.BuildEntries(hits, new Ics214Options { CollapseMinutes = 1 }));
    }

    [Fact]
    public void Same_name_on_different_talkgroups_does_not_collapse()
    {
        var hits = new[] { Hit(T, 5, "Ops", "", "100"), Hit(T.AddMinutes(1), 5, "Ops", "", "200") };
        Assert.Equal(2, Ics214.BuildEntries(hits, new Ics214Options { CollapseMinutes = 10 }).Count);
    }

    // ---------------------------------------------------------------- header fields

    [Fact]
    public void Operational_period_from_a_filter_range_ends_on_the_last_minute()
    {
        var h = new Ics214Header().WithOperationalPeriod(new DateTime(2026, 10, 12), new DateTime(2026, 10, 19));
        Assert.Equal("10/12/2026", h.OperationalPeriodDateFrom);
        Assert.Equal("00:00", h.OperationalPeriodTimeFrom);
        Assert.Equal("10/18/2026", h.OperationalPeriodDateTo);
        Assert.Equal("23:59", h.OperationalPeriodTimeTo);
        Assert.Equal("Radio Operator", h.IcsPosition);
    }

    [Fact]
    public void Date_is_added_to_rows_when_the_period_covers_more_than_one_day()
    {
        var rows = Ics214.BuildEntries(new[] { Hit(T, 5), Hit(T.AddDays(1), 5) });
        Assert.True(Ics214.SpansDays(rows));
        Assert.Equal("10/18/2026 14:02", Ics214.DateTimeText(rows[0].Time, true));
        var one = Ics214.BuildEntries(new[] { Hit(T, 5) });
        Assert.False(Ics214.SpansDays(one, new Ics214Header().WithOperationalPeriod(T.Date, T.Date.AddDays(1))));
        Assert.True(Ics214.SpansDays(one, new Ics214Header().WithOperationalPeriod(T.Date, T.Date.AddDays(2))));
        Assert.Equal("14:02", Ics214.DateTimeText(T, false));
    }

    [Fact]
    public void Resources_are_read_one_per_line()
    {
        var r = Ics214.ParseResources("J. Smith, Radio Operator, Sample County ARES\n\n\"Doe, Jane\",Net Control\r\nK. Lee");
        Assert.Equal(3, r.Count);
        Assert.Equal(new Ics214Resource("J. Smith", "Radio Operator", "Sample County ARES"), r[0]);
        Assert.Equal(new Ics214Resource("Doe, Jane", "Net Control", ""), r[1]);
        Assert.Equal(new Ics214Resource("K. Lee", "", ""), r[2]);
    }

    // ---------------------------------------------------------------- HTML

    private static Ics214Header Header() => new Ics214Header
    {
        IncidentName = "Fox River <Flood> 2026",
        Name = "Communications Unit",
        IcsPosition = "Radio Operator",
        HomeAgency = "Sample County ARES",
        ResourcesAssigned = new[] { new Ics214Resource("J. Smith", "Radio Operator", "ARES") },
        PreparedByName = "Jim Smith, KE4CON",
        PreparedByPositionTitle = "Radio Operator",
        PreparedDateTime = "10/18/2026 19:00",
    }.WithOperationalPeriod(new DateTime(2026, 10, 18, 7, 0, 0), new DateTime(2026, 10, 18, 19, 0, 0));

    [Fact]
    public void Html_has_every_block_of_the_form()
    {
        var html = Ics214.ExportHtml(Header(), Ics214.BuildEntries(new[] { Hit(T, 42) }));
        foreach (var label in new[]
        {
            "ACTIVITY LOG (ICS 214)", "1. Incident Name:", "2. Operational Period:", "Date From:", "Date To:", "Time From:", "Time To:",
            "3. Name:", "4. ICS Position:", "5. Home Agency</span> (and Unit):", "6. Resources Assigned:",
            ">Name<", ">ICS Position<", ">Home Agency (and Unit)<", "7. Activity Log:", ">Date/Time<", ">Notable Activities<",
            "8. Prepared by:", "Name:", "Position/Title:", "Signature:", "ICS 214, Page 1", "Date/Time:",
        })
            Assert.Contains(label, html);
        // Values are filled in and encoded.
        Assert.Contains("Fox River &lt;Flood&gt; 2026", html);
        Assert.Contains("Date From: 10/18/2026", html);
        Assert.Contains("Time From: 07:00", html);
        Assert.Contains("Time To: 18:59", html);
        Assert.Contains("Communications Unit", html);
        Assert.Contains("Sample County ARES", html);
        Assert.Contains("Jim Smith, KE4CON", html);
        Assert.Contains(">14:02<", html);
        Assert.Contains("Sample County Fire Dispatch — 154.4150 — 0:42", html);
        Assert.DoesNotContain("Page 2", html);
    }

    [Fact]
    public void Html_pads_the_form_rows_and_continues_on_page_two()
    {
        var hits = Enumerable.Range(0, Ics214.FirstPageActivityRows + 5).Select(i => Hit(T.AddMinutes(i), 5));
        var html = Ics214.ExportHtml(Header(), Ics214.BuildEntries(hits));
        Assert.Contains("ICS 214, Page 2", html);
        Assert.Contains("7. Activity Log</span> (continuation)", html);
        Assert.Equal(2, CountOf(html, "1. Incident Name:")); // blocks 1-2 repeat on the continuation page
        Assert.Equal(1, CountOf(html, "6. Resources Assigned:"));
        Assert.Equal(2, CountOf(html, "8. Prepared by:"));
        // 8 resource rows + 24 + 36 activity rows on two pages.
        Assert.Equal(Ics214.ResourceRows + Ics214.FirstPageActivityRows + Ics214.ContinuationActivityRows, CountOf(html, "<tr class=\"row\""));
        Assert.Contains("page-break-before: always", html);
    }

    [Fact]
    public void Empty_log_still_prints_page_one()
    {
        var html = Ics214.ExportHtml(new Ics214Header(), Array.Empty<Ics214Entry>());
        Assert.Contains("ICS 214, Page 1", html);
        Assert.Equal(Ics214.ResourceRows + Ics214.FirstPageActivityRows, CountOf(html, "<tr class=\"row\""));
    }

    [Fact]
    public void Long_rows_count_as_several_printed_rows_when_paging()
    {
        var longText = new string('x', Ics214.CharactersPerRow * 3);
        var entries = Enumerable.Range(0, 10).Select(i => new Ics214Entry(T.AddMinutes(i), longText)).ToList();
        var pages = Ics214.Paginate(entries);
        Assert.Equal(new[] { 8, 2 }, pages.Select(p => p.Count)); // 8 × 3 = 24 rows fill page 1
    }

    // ---------------------------------------------------------------- CSV

    [Fact]
    public void Csv_has_the_blocks_then_the_log()
    {
        var csv = Ics214.ExportCsv(Header(), Ics214.BuildEntries(new[] { Hit(T, 42, transcript: "say \"again\", over") }));
        var lines = csv.Split("\r\n");
        Assert.Equal("ACTIVITY LOG (ICS 214)", lines[0]);
        Assert.Contains("1. Incident Name:,Fox River <Flood> 2026", lines);
        Assert.Contains("4. ICS Position:,Radio Operator", lines);
        Assert.Contains("6. Resources Assigned:,J. Smith,Radio Operator,ARES", lines);
        Assert.Contains("8. Prepared by: Name,\"Jim Smith, KE4CON\"", lines);
        var log = Array.IndexOf(lines, "Date/Time,Notable Activities");
        Assert.True(log > 0);
        Assert.Equal("14:02,\"Sample County Fire Dispatch — 154.4150 — 0:42: \"\"say \"\"again\"\", over\"\"\"", lines[log + 1]);
    }

    private static int CountOf(string text, string what)
    {
        int n = 0, i = 0;
        while ((i = text.IndexOf(what, i, StringComparison.Ordinal)) >= 0) { n++; i += what.Length; }
        return n;
    }
}

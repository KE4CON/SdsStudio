using SdsStudio.Core.Favorites;
using SdsStudio.Core.Hpd;

namespace SdsStudio.Tests.Core;

public class HpdFileTests
{
    internal static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    [Fact]
    public void Unmodified_file_round_trips_byte_for_byte()
    {
        var original = File.ReadAllBytes(Fixture("sample_favorites.hpd"));
        var text = HpdFile.FileEncoding.GetString(original);
        var roundTrip = HpdFile.FileEncoding.GetBytes(HpdFile.Parse(text).ToString());
        Assert.Equal(original, roundTrip);
    }

    [Fact]
    public void Favorites_tree_round_trips_byte_for_byte()
    {
        var text = File.ReadAllText(Fixture("sample_favorites.hpd"), HpdFile.FileEncoding);
        Assert.Equal(text, FavoritesList.Parse(text).ToString());
    }

    [Theory]
    [InlineData("A\tb\r\nC\t\t\r\n")]      // CRLF, trailing empty fields
    [InlineData("A\tb\nC")]                 // LF, no final newline
    [InlineData("")]                        // empty file
    [InlineData("A\r\n\r\nB\r\n")]          // blank line in the middle
    public void Edge_cases_round_trip(string text) => Assert.Equal(text, HpdFile.Parse(text).ToString());

    // Regression: Parse used to pick CRLF from anywhere in the text and then strip
    // NewLine.Length chars when the text ended in '\n' — a final bare-LF line lost two chars.
    [Theory]
    [InlineData("A\tx\r\nB\tdata\n")]       // CRLF file, last line ends in a bare LF
    [InlineData("A\r\nB\nC\r\n")]           // bare LF inside a CRLF file
    [InlineData("A\nB\r\nC\n")]              // LF file containing a CRLF
    [InlineData("A\r\nB\r")]                 // trailing CR, no LF
    public void Mixed_line_endings_round_trip_losslessly(string text)
    {
        var f = HpdFile.Parse(text);
        Assert.Equal(text, f.ToString());
        Assert.Equal(HpdFile.FileEncoding.GetBytes(text), HpdFile.FileEncoding.GetBytes(f.ToString()));
    }

    [Fact]
    public void Crlf_file_with_final_bare_lf_keeps_last_line_data()
    {
        var f = HpdFile.Parse("A\tx\r\nB\tdata\n");
        Assert.Equal("data\n", f.Records[^1].Get(0)); // the bare LF is content in CRLF mode
        Assert.Equal("\r\n", f.NewLine);
        Assert.False(f.EndsWithNewLine);
    }

    [Fact]
    public void Header_is_read()
    {
        var f = HpdFile.Load(Fixture("sample_favorites.hpd"));
        Assert.Equal("BCDx36HP", f.TargetModel);
        Assert.Equal("1.00", f.FormatVersion);
    }

    [Fact]
    public void Record_set_beyond_end_pads_with_empty_fields()
    {
        var r = HpdRecord.Parse("C-Freq\ta");
        r.Set(3, "x");
        Assert.Equal("C-Freq\ta\t\t\tx", r.ToLine());
    }
}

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

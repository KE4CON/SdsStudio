using System.Buffers.Binary;
using System.Text;
using SdsStudio.Core;
using SdsStudio.Core.Geo;

namespace SdsStudio.Tests.Core;

/// <summary>
/// Builds a SYNTHETIC scanner ZIP table in the layout read off a real SDS200 card (see ZipTable's
/// remarks). Coordinates are encoded with the same 1/600000-degree, +90/+360 offsets, so these tests
/// pin the decoding without shipping Uniden's file.
/// </summary>
internal static class ZipTableFixture
{
    public static byte[] Build(params (string State, string Code, double Lat, double Lon)[] rows)
    {
        var ms = new MemoryStream();
        ms.Write(Encoding.ASCII.GetBytes("START_ZIP_TABLE\0"));
        foreach (var (state, code, lat, lon) in rows)
        {
            var rec = new byte[16];
            Encoding.ASCII.GetBytes(state).CopyTo(rec, 0);
            if (code.Length == 5)
                Encoding.ASCII.GetBytes(code).CopyTo(rec, 2); // rec[7] stays 0
            else
            {
                Encoding.ASCII.GetBytes(code).CopyTo(rec, 2); // Canadian FSA, rec[5] stays 0
                Encoding.ASCII.GetBytes("78").CopyTo(rec, 6);
            }
            BinaryPrimitives.WriteUInt32BigEndian(rec.AsSpan(8), (uint)Math.Round((lat + 90) * 600_000));
            BinaryPrimitives.WriteUInt32BigEndian(rec.AsSpan(12), (uint)Math.Round((lon + 360) * 600_000));
            ms.Write(rec);
        }
        ms.Write(new byte[16]);
        ms.Write(Encoding.ASCII.GetBytes("END_ZIP_TABLE\0"));
        return ms.ToArray();
    }

    public static readonly (string, string, double, double)[] Sample =
    {
        ("TL", "11111", 40.0, -90.0),
        ("SS", "22222", 41.5, -88.25),
        ("NL", "A0E", 47.15, -55.3),
    };
}

public class ZipTableTests
{
    [Fact]
    public void Decodes_us_and_canadian_records()
    {
        var t = ZipTable.Parse(ZipTableFixture.Build(ZipTableFixture.Sample));
        Assert.Equal(3, t.Count);
        var tl = t.Find("11111")!;
        Assert.Equal("TL", tl.StateCode);
        Assert.Equal(40.0, tl.Location.Latitude, 5);
        Assert.Equal(-90.0, tl.Location.Longitude, 5);
        var nl = t.Find("a0e 1x0")!; // a full Canadian postal code, any case/spacing
        Assert.Equal("NL", nl.StateCode);
        Assert.Equal(47.15, nl.Location.Latitude, 5);
        Assert.Equal(-55.3, nl.Location.Longitude, 5);
    }

    [Theory]
    [InlineData("22222")]
    [InlineData(" 22222 ")]
    [InlineData("22222-1234")]
    public void Zip_plus_four_and_spaces_are_accepted(string code) =>
        Assert.Equal("SS", ZipTable.Parse(ZipTableFixture.Build(ZipTableFixture.Sample)).Find(code)!.StateCode);

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("99999")]
    [InlineData("12")]
    public void Unknown_or_short_codes_are_not_found(string? code) =>
        Assert.Null(ZipTable.Parse(ZipTableFixture.Build(ZipTableFixture.Sample)).Find(code));

    [Fact]
    public void Rejects_a_file_that_is_not_a_zip_table()
    {
        Assert.Throws<InvalidDataException>(() => ZipTable.Parse(Encoding.ASCII.GetBytes("START_CITY_TABLE\0garbage.......")));
        Assert.Throws<InvalidDataException>(() => ZipTable.Parse(Array.Empty<byte>()));
    }

    [Fact]
    public void Card_finds_the_table_in_its_firmware_folder()
    {
        var root = Path.Combine(Path.GetTempPath(), "sds-zip-" + Guid.NewGuid().ToString("N"));
        try
        {
            var card = SdCard.CreateEmpty(root);
            Assert.Null(card.LoadZipTable());
            Directory.CreateDirectory(card.FirmwareFolder);
            File.WriteAllBytes(Path.Combine(card.FirmwareFolder, "ZipTable_V1_00_00.dat"), ZipTableFixture.Build(ZipTableFixture.Sample));
            Assert.Equal(3, card.LoadZipTable()!.Count);
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch (IOException) { }
        }
    }

    /// <summary>Phase 4: the owner's real card (see RealCardTests for how to point at a copy).</summary>
    [Fact]
    public void Real_card_zip_table_matches_known_zip_centers()
    {
        if (Environment.GetEnvironmentVariable("SDSSTUDIO_REAL_CARD") is not { Length: > 0 } path) return;
        var table = SdCard.Open(path).LoadZipTable();
        if (table is null) return;
        // Independent reference points (public ZIP centroids), each must land within ~2 miles.
        (string Zip, string State, double Lat, double Lon)[] known =
        {
            ("60098", "IL", 42.32, -88.45), // Woodstock IL
            ("90210", "CA", 34.09, -118.41),
            ("10001", "NY", 40.75, -74.00),
            ("98101", "WA", 47.61, -122.33),
        };
        foreach (var k in known)
        {
            var e = table.Find(k.Zip)!;
            Assert.Equal(k.State, e.StateCode);
            Assert.True(Geodesy.DistanceMiles(e.Location, new GeoPoint(k.Lat, k.Lon)) < 2, $"{k.Zip} decoded to {e.Location}");
        }
    }
}

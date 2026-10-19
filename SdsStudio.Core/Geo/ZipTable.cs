using System.Buffers.Binary;
using System.Text;

namespace SdsStudio.Core.Geo;

/// <summary>One postal-code entry: the two-letter state/province code and the code's center point.</summary>
public sealed record ZipEntry(string StateCode, string Code, GeoPoint Location);

/// <summary>
/// Reads the scanner's own ZIP / postal-code table (BCDx36HP/firmware/ZipTable_Vx_xx_xx.dat), the
/// table the radio uses when you set its location by ZIP code. Read straight off the user's card;
/// SDS Studio never bundles or redistributes it.
///
/// The File Specification lists the file but does not describe its format. The layout below was
/// worked out from a real SDS200 card (ZipTable_V1_00_00.dat, 693,758 bytes) on 2026-10-18 and
/// checked against known ZIP centers (60098 Woodstock IL, 90210, 10001, 98101 — all within a mile):
///
///   "START_ZIP_TABLE\0"                                  16-byte header
///   US record, 16 bytes:  state[2] zip[5] 0x00  lat:u32be lon:u32be
///   Canada record, 16 bytes: province[2] fsa[3] 0x00 ?[2]  lat:u32be lon:u32be
///   16 zero bytes, then "END_ZIP_TABLE\0"
///
/// Coordinates are unsigned 1/600000-degree units (1/10000 of a minute) offset so they never go
/// negative: latitude = v / 600000 − 90, longitude = v / 600000 − 360. The two Canadian bytes after
/// the FSA are ASCII digits whose meaning is unknown; they are ignored.
/// </summary>
public sealed class ZipTable
{
    public const string FilePrefix = "ZipTable_";
    public const string FileExtension = ".dat";
    public const string StartMarker = "START_ZIP_TABLE";
    public const string EndMarker = "END_ZIP_TABLE";
    private const int RecordSize = 16;
    private const double UnitsPerDegree = 600_000;
    private const double LatitudeOffset = 90, LongitudeOffset = 360;

    private readonly Dictionary<string, ZipEntry> _byCode;

    private ZipTable(Dictionary<string, ZipEntry> byCode) => _byCode = byCode;

    /// <summary>Number of codes read (US ZIPs plus Canadian forward sortation areas).</summary>
    public int Count => _byCode.Count;

    /// <summary>Every code in the table (no particular order) — e.g. for "which state is this point in" lookups.</summary>
    public IReadOnlyCollection<ZipEntry> Entries => _byCode.Values;

    /// <summary>
    /// Looks up a US ZIP (first five digits; "60098-1234" works) or a Canadian postal code (first three
    /// characters, e.g. "K1A 0B1" → "K1A"). Null when the code isn't in the table.
    /// </summary>
    public ZipEntry? Find(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;
        var c = code.Trim().ToUpperInvariant();
        if (c.Length >= 5 && c.Take(5).All(char.IsAsciiDigit)) return _byCode.GetValueOrDefault(c[..5]);
        c = c.Replace(" ", "");
        return c.Length >= 3 ? _byCode.GetValueOrDefault(c[..3]) : null;
    }

    /// <summary>The newest ZipTable_*.dat in a card's firmware folder, or null.</summary>
    public static string? FindFile(string firmwareFolder) =>
        Directory.Exists(firmwareFolder)
            ? Directory.EnumerateFiles(firmwareFolder, FilePrefix + "*" + FileExtension)
                .OrderByDescending(p => Path.GetFileName(p), StringComparer.OrdinalIgnoreCase).FirstOrDefault()
            : null;

    public static ZipTable Load(string path) => Parse(File.ReadAllBytes(path));

    public static ZipTable Parse(ReadOnlySpan<byte> data)
    {
        var start = Encoding.ASCII.GetBytes(StartMarker + "\0");
        if (data.Length < RecordSize || !data[..start.Length].SequenceEqual(start))
            throw new InvalidDataException($"Not a scanner ZIP table: it does not start with {StartMarker}.");

        var byCode = new Dictionary<string, ZipEntry>(StringComparer.Ordinal);
        for (var o = RecordSize; o + RecordSize <= data.Length; o += RecordSize)
        {
            var r = data.Slice(o, RecordSize);
            if (r[0] == 0) break; // the all-zero record before END_ZIP_TABLE
            if (!IsUpper(r[0]) || !IsUpper(r[1])) throw new InvalidDataException($"Unexpected ZIP table record at byte {o}.");
            var state = Encoding.ASCII.GetString(r[..2]);
            string code;
            if (r[7] == 0 && AllDigits(r.Slice(2, 5))) code = Encoding.ASCII.GetString(r.Slice(2, 5)); // US
            else if (r[5] == 0) code = Encoding.ASCII.GetString(r.Slice(2, 3));                           // Canada FSA
            else throw new InvalidDataException($"Unexpected ZIP table record at byte {o}.");
            var lat = BinaryPrimitives.ReadUInt32BigEndian(r.Slice(8, 4)) / UnitsPerDegree - LatitudeOffset;
            var lon = BinaryPrimitives.ReadUInt32BigEndian(r.Slice(12, 4)) / UnitsPerDegree - LongitudeOffset;
            byCode.TryAdd(code, new ZipEntry(state, code, new GeoPoint(Math.Round(lat, 6), Math.Round(lon, 6))));
        }
        return new ZipTable(byCode);

        static bool IsUpper(byte b) => b is >= (byte)'A' and <= (byte)'Z';
        static bool AllDigits(ReadOnlySpan<byte> s)
        {
            foreach (var b in s) if (b is < (byte)'0' or > (byte)'9') return false;
            return true;
        }
    }
}

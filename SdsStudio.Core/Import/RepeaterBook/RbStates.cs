namespace SdsStudio.Core.Import.RepeaterBook;

/// <summary>A U.S. state or territory as RepeaterBook's <c>state_id</c> query parameter names it.</summary>
public sealed record RbState(string Fips, string Code, string Name)
{
    public override string ToString() => $"{Name} ({Code})";
}

/// <summary>
/// RepeaterBook's <c>state_id</c> values. The API page (repeaterbook.com/wiki/doku.php?id=api, read
/// 2026-10-18) says only "state_id - State / Province", lists "State ID (FIPS)" under Available Data,
/// and gives the example <c>state_id=51</c> (Virginia's FIPS code).
///
/// Values: the two-digit codes from the U.S. Census Bureau's state reference file
/// (www2.census.gov/geo/docs/reference/state.txt, fetched 2026-10-18), limited to the 54 places
/// RepeaterBook's own state picker links to (repeaterbook.com/repeaters/index.php, which links
/// <c>index2.php?state_id=01&amp;country_code=US</c> … <c>state_id=78</c> — zero-padded, matching the
/// Census form). The two lists were compared by script: all 54 RepeaterBook ids are Census codes;
/// American Samoa (60), Northern Mariana Islands (69) and Minor Outlying Islands (74) are on the
/// Census list but not offered by RepeaterBook. Canadian provinces are not included (their ids
/// are not documented on the API page).
/// </summary>
public static class RbStates
{
    public static readonly IReadOnlyList<RbState> All = new RbState[]
    {
        new("01", "AL", "Alabama"),
        new("02", "AK", "Alaska"),
        new("04", "AZ", "Arizona"),
        new("05", "AR", "Arkansas"),
        new("06", "CA", "California"),
        new("08", "CO", "Colorado"),
        new("09", "CT", "Connecticut"),
        new("10", "DE", "Delaware"),
        new("11", "DC", "District of Columbia"),
        new("12", "FL", "Florida"),
        new("13", "GA", "Georgia"),
        new("15", "HI", "Hawaii"),
        new("16", "ID", "Idaho"),
        new("17", "IL", "Illinois"),
        new("18", "IN", "Indiana"),
        new("19", "IA", "Iowa"),
        new("20", "KS", "Kansas"),
        new("21", "KY", "Kentucky"),
        new("22", "LA", "Louisiana"),
        new("23", "ME", "Maine"),
        new("24", "MD", "Maryland"),
        new("25", "MA", "Massachusetts"),
        new("26", "MI", "Michigan"),
        new("27", "MN", "Minnesota"),
        new("28", "MS", "Mississippi"),
        new("29", "MO", "Missouri"),
        new("30", "MT", "Montana"),
        new("31", "NE", "Nebraska"),
        new("32", "NV", "Nevada"),
        new("33", "NH", "New Hampshire"),
        new("34", "NJ", "New Jersey"),
        new("35", "NM", "New Mexico"),
        new("36", "NY", "New York"),
        new("37", "NC", "North Carolina"),
        new("38", "ND", "North Dakota"),
        new("39", "OH", "Ohio"),
        new("40", "OK", "Oklahoma"),
        new("41", "OR", "Oregon"),
        new("42", "PA", "Pennsylvania"),
        new("44", "RI", "Rhode Island"),
        new("45", "SC", "South Carolina"),
        new("46", "SD", "South Dakota"),
        new("47", "TN", "Tennessee"),
        new("48", "TX", "Texas"),
        new("49", "UT", "Utah"),
        new("50", "VT", "Vermont"),
        new("51", "VA", "Virginia"),
        new("53", "WA", "Washington"),
        new("54", "WV", "West Virginia"),
        new("55", "WI", "Wisconsin"),
        new("56", "WY", "Wyoming"),
        new("66", "GU", "Guam"),
        new("72", "PR", "Puerto Rico"),
        new("78", "VI", "U.S. Virgin Islands"),
    };

    /// <summary>Finds a state by two-letter code ("IL"), FIPS code ("17" or "7" for "07"), or full name ("Illinois").</summary>
    public static RbState? Find(string? text)
    {
        var t = (text ?? "").Trim();
        if (t.Length == 0) return null;
        if (t.All(char.IsAsciiDigit) && t.Length <= 2) t = t.PadLeft(2, '0');
        return All.FirstOrDefault(s =>
            s.Code.Equals(t, StringComparison.OrdinalIgnoreCase) || s.Fips == t ||
            s.Name.Equals(t, StringComparison.OrdinalIgnoreCase));
    }
}

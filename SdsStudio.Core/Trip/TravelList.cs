using System.Text;
using SdsStudio.Core.Favorites;
using SdsStudio.Core.Hpdb;
using SdsStudio.Core.Validation;

namespace SdsStudio.Core.Trip;

public sealed record TravelListResult(FavoritesListEntry Entry, FavoritesList List, HpdbCopyResult Copy, IReadOnlyList<ValidationIssue> Warnings);

/// <summary>
/// Makes a NEW favorites list on the card from trip-planner picks ("Trip - Woodstock to Madison").
///
///  - The systems are copied with the Database tab's own code (<see cref="HpdbFavorites.CopyToFavorites(FavoritesList, IEnumerable{HpdbSelection}, HpdbCopyOptions?)"/>),
///    so each department and site keeps its HPDB latitude, longitude, range and rectangles.
///  - The new [F-List] line has LocationControl On ("On(=Yes)", File Specification, favorites_list
///    config) so the radio scans only what is near its current position — that is what the copied
///    locations are for. Monitor is On, as for any new list.
///  - It is written through <see cref="SdCard.CreateList(string, FavoritesList?, bool)"/>: favorites_lists
///    is backed up first and app_data.cfg is deleted afterwards.
///  - Validation errors refuse the write (the card is untouched); warnings are returned.
///
/// Location control only works while the radio knows where it is: from a GPS receiver, or from a
/// location / ZIP code set by hand on the radio, updated along the way.
/// </summary>
public static class TravelList
{
    /// <summary>The same name limit the validator applies to every other name.</summary>
    public const int MaxNameLength = Validator.MaxNameLength;

    /// <summary>"Trip - 60098 to 53703". ASCII only: the File Specification says "Encode=ASCII".</summary>
    public static string DefaultName(string from, string to) => CleanName($"Trip - {from} to {to}");

    /// <summary>
    /// Trims the name and swaps the dashes and quotes a keyboard or word processor puts in (— – ‘ ’ “ ”)
    /// for their ASCII forms, since card files are ASCII.
    /// </summary>
    public static string CleanName(string name)
    {
        var sb = new StringBuilder(name.Trim());
        sb.Replace('—', '-').Replace('–', '-').Replace('‘', '\'').Replace('’', '\'')
          .Replace('“', '"').Replace('”', '"');
        return sb.ToString();
    }

    /// <summary>Null when the (cleaned) name can be used; otherwise what's wrong with it.</summary>
    public static string? CheckName(string name)
    {
        var n = CleanName(name);
        if (n.Length == 0) return "Give the travel list a name, for example \"Trip - Woodstock to Madison\".";
        if (n.Length > MaxNameLength) return $"The name is {n.Length} characters; the most is {MaxNameLength}.";
        if (n.Any(c => c is '\t' or '\r' or '\n')) return "The name can't contain tabs or line breaks.";
        if (n.Any(c => c > '~' || c < ' ')) return "Use plain letters, numbers and punctuation only — the scanner's files are ASCII.";
        return null;
    }

    /// <summary>A new, unsaved list holding copies of the selections.</summary>
    public static (FavoritesList List, HpdbCopyResult Copy) Build(IEnumerable<HpdbSelection> selections)
    {
        var list = FavoritesList.CreateNew();
        var copy = HpdbFavorites.CopyToFavorites(list, selections, new HpdbCopyOptions { MergeIntoExistingSystem = false });
        return (list, copy);
    }

    /// <summary>Builds the list and writes it to the card as a new favorites list. See the class remarks.</summary>
    /// <exception cref="ArgumentException">The name is unusable, or nothing was picked.</exception>
    /// <exception cref="InvalidOperationException">The copied list has validation errors; nothing was written.</exception>
    public static TravelListResult Create(SdCard card, string name, IEnumerable<HpdbSelection> selections)
    {
        if (CheckName(name) is { } problem) throw new ArgumentException(problem, nameof(name));
        var picked = selections.ToList();
        if (picked.Count == 0) throw new ArgumentException("Nothing is picked for the travel list.", nameof(selections));

        var (list, copy) = Build(picked);
        var issues = Validator.Validate(list);
        var errors = issues.Where(i => i.Severity == Severity.Error).ToList();
        if (errors.Count > 0)
            throw new InvalidOperationException("The travel list was not written — the copied systems have errors: " +
                                                string.Join("; ", errors.Take(5).Select(e => e.ToString())));

        var entry = card.CreateList(CleanName(name), list, locationControl: true);
        return new TravelListResult(entry, list, copy, issues.Where(i => i.Severity != Severity.Error).ToList());
    }
}

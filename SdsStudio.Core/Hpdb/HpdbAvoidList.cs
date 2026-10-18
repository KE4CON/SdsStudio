using SdsStudio.Core.Hpd;

namespace SdsStudio.Core.Hpdb;

public enum HpdbAvoidLevel { System, Department, Site, Channel }

/// <summary>
/// One [Avoid] record. Spec formats (sheet "*.avoid"):
///   1. Avoid StateId SystemId DeptId ChannelId — channel (conventional frequency / TGID)
///   2. Avoid StateId SystemId DeptId           — department
///   3. Avoid StateId SystemId SiteId           — site
///   4. Avoid StateId SystemId                  — system
/// The spec lists the columns by name only. Formats 2 and 3 have the same column count, so a third
/// value of the form "SiteId=xx" is read as a site and anything else as a department. The ids are
/// kept as written and compared verbatim with MyId columns — assumed to use the same "xxId=xx" form.
/// </summary>
public sealed record HpdbAvoid(HpdbAvoidLevel Level, string StateId, string SystemId, string? DepartmentOrSiteId, string? ChannelId, HpdRecord Record);

/// <summary>
/// A state's avoid file (HPDB/s_xxxxxx.avd). The spec: "In HPDB, avoid parameter is always Off. It
/// is managed by *.avoid file." Read-only here; copying to a favorites list does not carry avoids.
/// </summary>
public sealed class HpdbAvoidList
{
    public const string AvoidKeyword = "Avoid";

    public static readonly HpdbAvoidList Empty = new(new HpdFile { EndsWithNewLine = false });

    private readonly HashSet<string> _keys = new(StringComparer.Ordinal);

    private HpdbAvoidList(HpdFile file)
    {
        File = file;
        var entries = new List<HpdbAvoid>();
        foreach (var r in file.Records.Where(r => r.Keyword == AvoidKeyword))
        {
            // Trailing empty columns do not make a longer format.
            var n = r.Fields.Count;
            while (n > 0 && r.Fields[n - 1].Length == 0) n--;
            HpdbAvoid? e = n switch
            {
                >= 4 => new(HpdbAvoidLevel.Channel, r.Get(0), r.Get(1), r.Get(2), r.Get(3), r),
                3 => new(LevelFor(r.Get(2)), r.Get(0), r.Get(1), r.Get(2), null, r),
                2 => new(HpdbAvoidLevel.System, r.Get(0), r.Get(1), null, null, r),
                _ => null,
            };
            if (e is null) continue;
            entries.Add(e);
            _keys.Add(Key(e.SystemId, e.DepartmentOrSiteId, e.ChannelId));
        }
        Entries = entries;
    }

    private static HpdbAvoidLevel LevelFor(string third) =>
        HpdbId.TryParse(third, out var id) && id.Kind == HpdbId.Site ? HpdbAvoidLevel.Site : HpdbAvoidLevel.Department;

    public HpdFile File { get; }
    public IReadOnlyList<HpdbAvoid> Entries { get; }

    public static HpdbAvoidList Load(string path, CancellationToken cancellationToken = default) =>
        new(HpdStreamReader.Load(path, cancellationToken));

    public static HpdbAvoidList Parse(string text) => new(HpdStreamReader.Read(new StringReader(text)));

    /// <summary>True when the whole system is avoided.</summary>
    public bool IsAvoided(HpdbSystem system) => _keys.Contains(Key(system.Node.MyId, null, null));

    /// <summary>True when a department or site of <paramref name="system"/> (or the system itself) is avoided.</summary>
    public bool IsAvoided(HpdbSystem system, Favorites.HpdNode departmentOrSite) =>
        IsAvoided(system) || _keys.Contains(Key(system.Node.MyId, departmentOrSite.MyId, null));

    private static string Key(string system, string? dept, string? channel) => $"{system}\u0001{dept}\u0001{channel}";
}

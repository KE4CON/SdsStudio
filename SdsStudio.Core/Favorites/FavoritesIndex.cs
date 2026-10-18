using SdsStudio.Core.Hpd;

namespace SdsStudio.Core.Favorites;

/// <summary>One [F-List] line of favorites_lists/f_list.cfg: a list's display name, file and keys.</summary>
public sealed class FavoritesListEntry
{
    public const string Keyword = "F-List";
    public FavoritesListEntry(HpdRecord record) => Record = record;
    public HpdRecord Record { get; }

    public string UserName { get => Record.Get(0); set => Record.Set(0, value); }
    public string FileName { get => Record.Get(1); set => Record.Set(1, value); }
    public bool LocationControl { get => HpdNode.OnOff(Record.Get(2)); set => Record.Set(2, value ? "On" : "Off"); }
    public bool Monitor { get => HpdNode.OnOff(Record.Get(3)); set => Record.Set(3, value ? "On" : "Off"); }
    public string QuickKey { get => Record.Get(4); set => Record.Set(4, value); }
    public string NumberTag { get => Record.Get(5); set => Record.Set(5, value); }

    public static FavoritesListEntry Create(string userName, string fileName, string quickKey = "Off")
    {
        var fields = new List<string> { userName, fileName, "Off", "On", quickKey, "Off" };
        fields.AddRange(Enumerable.Repeat("Off", 10));   // Startup keys 0-9
        fields.AddRange(Enumerable.Repeat("On", 100));   // System quick keys S-Qkey_00..99
        return new FavoritesListEntry(new HpdRecord(Keyword, fields));
    }

    public override string ToString() => $"{UserName} ({FileName})";
}

/// <summary>favorites_lists/f_list.cfg — the index of favorites lists on the card.</summary>
public sealed class FavoritesIndex
{
    public FavoritesIndex(HpdFile file) => File = file;
    public HpdFile File { get; }

    public IReadOnlyList<FavoritesListEntry> Entries =>
        File.FindAll(FavoritesListEntry.Keyword).Select(r => new FavoritesListEntry(r)).ToList();

    public static FavoritesIndex Load(string path) => new(HpdFile.Load(path));
    public static FavoritesIndex CreateNew() => new(HpdFile.CreateNew());
    public void Save(string path) => File.Save(path);

    public FavoritesListEntry Add(string userName, string fileName)
    {
        var e = FavoritesListEntry.Create(userName, fileName);
        File.Records.Add(e.Record);
        return e;
    }

    public bool Remove(string fileName)
    {
        var r = File.FindAll(FavoritesListEntry.Keyword)
            .FirstOrDefault(x => string.Equals(x.Get(1), fileName, StringComparison.OrdinalIgnoreCase));
        return r is not null && File.Records.Remove(r);
    }
}

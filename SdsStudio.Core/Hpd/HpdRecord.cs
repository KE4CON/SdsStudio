namespace SdsStudio.Core.Hpd;

/// <summary>
/// One line ("sentence") of a Uniden HomePatrol-format data file (.hpd / .cfg).
/// Per the SDS File Specification: one line = one command, parameters separated by TAB.
/// Fields are kept as raw strings so that unknown/reserved columns survive a round trip.
/// </summary>
public sealed class HpdRecord
{
    public HpdRecord(string keyword, IEnumerable<string>? fields = null)
    {
        Keyword = keyword;
        Fields = fields?.ToList() ?? new List<string>();
    }

    /// <summary>The command word, e.g. "Conventional", "C-Freq", "TGID". Empty for a blank line.</summary>
    public string Keyword { get; set; }

    /// <summary>Parameters after the keyword (index 0 = first parameter after the keyword).</summary>
    public List<string> Fields { get; }

    public bool IsBlank => Keyword.Length == 0 && Fields.Count == 0;

    public string Get(int index) => index < Fields.Count ? Fields[index] : string.Empty;

    public void Set(int index, string value)
    {
        while (Fields.Count <= index) Fields.Add(string.Empty);
        Fields[index] = value;
    }

    public static HpdRecord Parse(string line)
    {
        if (line.Length == 0) return new HpdRecord(string.Empty);
        var parts = line.Split('\t');
        return new HpdRecord(parts[0], parts.Skip(1));
    }

    public string ToLine() => Fields.Count == 0 ? Keyword : Keyword + "\t" + string.Join('\t', Fields);

    public HpdRecord Clone() => new(Keyword, Fields);

    public override string ToString() => ToLine().Replace('\t', '|');
}

using System.Text;

namespace SdsStudio.Core.Hpd;

/// <summary>
/// A whole HomePatrol-format file as an ordered list of records.
/// Loading then saving an unmodified file reproduces it byte-for-byte
/// (line endings, trailing newline and empty trailing fields are preserved).
/// </summary>
public sealed class HpdFile
{
    // The spec says files are ASCII. Latin-1 maps every byte 1:1 to a char,
    // so even unexpected bytes survive a load/save cycle unchanged.
    public static readonly Encoding FileEncoding = Encoding.Latin1;

    public List<HpdRecord> Records { get; } = new();
    public string NewLine { get; set; } = "\r\n";
    public bool EndsWithNewLine { get; set; } = true;

    public string? TargetModel => Find("TargetModel")?.Get(0);
    public string? FormatVersion => Find("FormatVersion")?.Get(0);

    public HpdRecord? Find(string keyword) => Records.FirstOrDefault(r => r.Keyword == keyword);
    public IEnumerable<HpdRecord> FindAll(string keyword) => Records.Where(r => r.Keyword == keyword);

    public static HpdFile Parse(string text)
    {
        var file = new HpdFile
        {
            NewLine = text.Contains("\r\n") ? "\r\n" : text.Contains('\n') ? "\n" : "\r\n",
        };
        if (text.Length == 0) { file.EndsWithNewLine = false; return file; }

        file.EndsWithNewLine = text.EndsWith('\n');
        var body = file.EndsWithNewLine ? text[..^(file.NewLine.Length)] : text;
        foreach (var line in body.Split(file.NewLine))
            file.Records.Add(HpdRecord.Parse(line));
        return file;
    }

    public static HpdFile Load(string path) => Parse(File.ReadAllText(path, FileEncoding));

    public override string ToString()
    {
        var sb = new StringBuilder();
        for (int i = 0; i < Records.Count; i++)
        {
            sb.Append(Records[i].ToLine());
            if (i < Records.Count - 1 || EndsWithNewLine) sb.Append(NewLine);
        }
        return sb.ToString();
    }

    public void Save(string path) => File.WriteAllText(path, ToString(), FileEncoding);

    /// <summary>A new file with the standard header lines.</summary>
    public static HpdFile CreateNew(string targetModel = "BCDx36HP", string formatVersion = "1.00")
    {
        var f = new HpdFile();
        f.Records.Add(new HpdRecord("TargetModel", new[] { targetModel }));
        f.Records.Add(new HpdRecord("FormatVersion", new[] { formatVersion }));
        return f;
    }
}

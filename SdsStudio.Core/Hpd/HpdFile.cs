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

    /// <summary>
    /// Parses file text. Shares <see cref="Read"/>'s line splitting, so it is lossless for every
    /// mix of line endings (e.g. a CRLF file whose last line ends in a bare LF).
    /// </summary>
    public static HpdFile Parse(string text) => Read(new StringReader(text));

    /// <summary>
    /// Reads HomePatrol-format text line by line, streaming through a buffer. Lossless: the
    /// line-ending style is taken from the first line terminator. In CRLF mode a bare LF stays
    /// inside the line; in LF mode a CR stays at the end of the line's last field. Either way
    /// <see cref="ToString"/> reproduces the original text exactly.
    /// </summary>
    public static HpdFile Read(TextReader reader, CancellationToken cancellationToken = default)
    {
        var file = new HpdFile { EndsWithNewLine = false };
        var buffer = new char[ReadBufferSize];
        var line = new StringBuilder(256);
        bool? crlf = null;   // decided at the first '\n'
        bool lastWasTerminator = false;
        int read;
        while ((read = reader.Read(buffer, 0, buffer.Length)) > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (int i = 0; i < read; i++)
            {
                var ch = buffer[i];
                if (ch != '\n') { line.Append(ch); lastWasTerminator = false; continue; }

                crlf ??= line.Length > 0 && line[^1] == '\r';
                if (crlf == true)
                {
                    if (line.Length > 0 && line[^1] == '\r')
                    {
                        line.Length--;
                        file.Records.Add(HpdRecord.Parse(line.ToString()));
                        line.Clear();
                        lastWasTerminator = true;
                    }
                    else
                    {
                        line.Append(ch); // bare LF inside a CRLF file: content, not a terminator
                        lastWasTerminator = false;
                    }
                }
                else
                {
                    file.Records.Add(HpdRecord.Parse(line.ToString()));
                    line.Clear();
                    lastWasTerminator = true;
                }
            }
        }

        file.NewLine = crlf == false ? "\n" : "\r\n";
        // Text after the last terminator is a final line with no newline after it.
        file.EndsWithNewLine = lastWasTerminator;
        if (line.Length > 0) file.Records.Add(HpdRecord.Parse(line.ToString()));
        return file;
    }

    private const int ReadBufferSize = 64 * 1024;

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

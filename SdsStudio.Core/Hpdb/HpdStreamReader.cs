using SdsStudio.Core.Hpd;

namespace SdsStudio.Core.Hpdb;

/// <summary>
/// Reads a HomePatrol-format file into an <see cref="HpdFile"/> by streaming it through a buffer,
/// instead of reading the whole file into one string first (<see cref="HpdFile.Load"/>). HPDB state
/// files can be tens of megabytes, so this avoids holding the file text and the parsed records in
/// memory at the same time.
///
/// Lossless: the line-ending style is taken from the first line terminator. In CRLF mode a bare LF
/// stays inside the line; in LF mode a CR stays at the end of the line's last field. Either way
/// <see cref="HpdFile.ToString"/> reproduces the original text exactly.
/// </summary>
public static class HpdStreamReader
{
    private const int BufferSize = 64 * 1024;

    public static HpdFile Load(string path, CancellationToken cancellationToken = default)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, FileOptions.SequentialScan);
        // detectEncodingFromByteOrderMarks: false — every byte must map 1:1 (see HpdFile.FileEncoding).
        using var reader = new StreamReader(stream, HpdFile.FileEncoding, detectEncodingFromByteOrderMarks: false, BufferSize);
        return Read(reader, cancellationToken);
    }

    public static Task<HpdFile> LoadAsync(string path, CancellationToken cancellationToken = default) =>
        Task.Run(() => Load(path, cancellationToken), cancellationToken);

    /// <summary>Delegates to <see cref="HpdFile.Read"/> — one line-splitting algorithm for both paths.</summary>
    public static HpdFile Read(TextReader reader, CancellationToken cancellationToken = default) =>
        HpdFile.Read(reader, cancellationToken);
}

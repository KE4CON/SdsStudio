namespace SdsStudio.Core.CardFolders;

/// <summary>Which card folder a recording came from.</summary>
public enum CardRecordingKind
{
    /// <summary>audio/user_rec/&lt;hex time stamp&gt;/ — recordings the user started (spec: "User Rec").</summary>
    User,
    /// <summary>audio/inner_rec/ — the scanner's own replay recordings (spec RecordingOption "Replay Duration").</summary>
    Replay,
    /// <summary>alert/ — recordings in the alert folder (the spec gives the folder, not what fills it).</summary>
    Alert,
}

/// <summary>A .wav file on the card, with the start time its name (or its folder's name) gives.</summary>
/// <param name="RelativePath">Path below BCDx36HP with '/' separators, e.g. "audio/user_rec/4D786CAC/2018-11-24_13-37-24.wav".</param>
/// <param name="FolderTime">user_rec only: the decoded hexadecimal folder name (the session's start).</param>
/// <param name="Problem">Why the time could not be read from the name, when it couldn't.</param>
public sealed record CardRecording(CardRecordingKind Kind, string Path, string RelativePath, DateTime? Start, DateTime? FolderTime, string? Problem)
{
    public string FileName => System.IO.Path.GetFileName(Path);
}

/// <summary>
/// Finds the scanner's own recordings on the card (SDS File Specification v2.00 directory image):
/// <code>
///   BCDx36HP/audio/inner_rec/YYYY-MM-DD_hh-mm-ss.wav
///   BCDx36HP/audio/user_rec/XXXXXXXX/YYYY-MM-DD_hh-mm-ss.wav   (XXXXXXXX = hexadecimal time stamp)
///   BCDx36HP/alert/YYYY-MM-DD_hh-mm-ss.wav
/// </code>
/// The file name is the recording's start time; when it can't be read, a user_rec file falls back
/// to its folder's time stamp, and the problem is recorded. Read-only.
/// </summary>
public static class CardRecordings
{
    public static IReadOnlyList<CardRecording> Find(string dataRoot)
    {
        var list = new List<CardRecording>();
        var audio = CardPaths.FindFolder(dataRoot, CardPaths.AudioFolder);

        foreach (var f in CardPaths.FilesWithExtension(CardPaths.FindFolder(audio, CardPaths.InnerRecFolder), CardPaths.WavExtension))
            list.Add(Make(CardRecordingKind.Replay, dataRoot, f, null, null));

        foreach (var dir in CardPaths.SubFolders(CardPaths.FindFolder(audio, CardPaths.UserRecFolder)))
        {
            var folderName = Path.GetFileName(dir);
            var folderTime = CardTimeNames.DecodeHexTimestamp(folderName);
            var folderProblem = folderTime is null ? $"its folder name \"{folderName}\" is not a hexadecimal time stamp" : null;
            foreach (var f in CardPaths.FilesWithExtension(dir, CardPaths.WavExtension))
                list.Add(Make(CardRecordingKind.User, dataRoot, f, folderTime, folderProblem));
        }

        foreach (var f in CardPaths.FilesWithExtension(CardPaths.FindFolder(dataRoot, CardPaths.AlertFolder), CardPaths.WavExtension))
            list.Add(Make(CardRecordingKind.Alert, dataRoot, f, null, null));

        return list;
    }

    private static CardRecording Make(CardRecordingKind kind, string dataRoot, string path, DateTime? folderTime, string? folderProblem)
    {
        var rel = Path.GetRelativePath(dataRoot, path).Replace('\\', '/');
        if (CardTimeNames.TryParseRecordingName(Path.GetFileName(path), out var start))
            return new CardRecording(kind, path, rel, start, folderTime, null);
        var problem = "its name is not YYYY-MM-DD_hh-mm-ss.wav";
        if (folderTime is not null) return new CardRecording(kind, path, rel, folderTime, folderTime, problem + "; the folder's time stamp was used");
        return new CardRecording(kind, path, rel, null, null, folderProblem is null ? problem : $"{problem} and {folderProblem}");
    }
}

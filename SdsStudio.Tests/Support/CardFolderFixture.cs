using SdsStudio.Core;

namespace SdsStudio.Tests;

/// <summary>
/// A temp copy of Fixtures/CardFolders — a synthetic card built from the File Specification's
/// examples (discovery runs, activity logs, user/inner/alert recordings, scanner.inf, a small HPDB
/// and the sample favorites list). No real card data. Deleted afterwards.
/// </summary>
public sealed class CardFolderFixture : IDisposable
{
    /// <summary>Folders that are empty in the fixture (git keeps no empty folders, so they are made here).</summary>
    public static readonly string[] EmptyFolders =
    {
        "discovery/Conventional/Session0001_Run0001/25000000_AM_None",
        "discovery/Conventional/Session0001_Run0001/154415000_NFM_D023",
        "discovery/Conventional/Session0001_Run0001/notafrequency",
        "discovery/Trunk/Session0002_Run0001/65535_A",
    };

    public static string Source => Path.Combine(AppContext.BaseDirectory, "Fixtures", "CardFolders");

    public CardFolderFixture()
    {
        Root = Path.Combine(Path.GetTempPath(), "sdsstudio-tests", "card-" + Guid.NewGuid().ToString("N"));
        Copy(Source, Root);
        foreach (var rel in EmptyFolders) Directory.CreateDirectory(Path.Combine(DataRoot, rel));
        Card = SdCard.Open(Root);
    }

    /// <summary>The card root (holds BCDx36HP).</summary>
    public string Root { get; }
    public string DataRoot => Path.Combine(Root, SdCard.DataFolderName);
    public SdCard Card { get; }

    public string PathOf(string relative) => Path.Combine(DataRoot, relative.Replace('/', Path.DirectorySeparatorChar));

    private static void Copy(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)));
        foreach (var d in Directory.GetDirectories(from)) Copy(d, Path.Combine(to, Path.GetFileName(d)));
    }

    public void Dispose()
    {
        try { Directory.Delete(Root, recursive: true); } catch (IOException) { /* temp cleanup is best-effort */ }
    }
}

namespace SdsStudio.Tests.Core;

/// <summary>
/// The guide picture of "Check against database…" (docs/internal/screenshots/db-changes.png) is taken on a
/// copy of the made-up database and favorites list these tests use. capture.py cannot run test code, so the
/// files are kept in docs/screenshots/scene-data/db-changes-card/; this test fails if they drift from the
/// test data (set SDSSTUDIO_WRITE_SCENE_DATA=1 to rewrite them after changing the test data).
/// </summary>
public sealed class ScreenshotSceneDataTests
{
    private static string SceneCard => Path.Combine(RepoRoot(), "docs", "screenshots", "scene-data", "db-changes-card");

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "SdsStudio.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }

    [Fact]
    public void Db_changes_picture_card_matches_the_test_database_and_list()
    {
        using var db = new SyntheticHpdb();
        var expected = Directory.GetFiles(db.Folder).ToDictionary(
            f => Path.Combine("BCDx36HP", "HPDB", Path.GetFileName(f)), File.ReadAllText);
        expected[Path.Combine("BCDx36HP", "favorites_lists", "f_000001.hpd")] = HpdbChangesTests.FavoritesText();

        if (Environment.GetEnvironmentVariable("SDSSTUDIO_WRITE_SCENE_DATA") == "1")
            foreach (var (rel, text) in expected)
            {
                var path = Path.Combine(SceneCard, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, text);
            }

        foreach (var (rel, text) in expected)
            Assert.Equal(text, File.ReadAllText(Path.Combine(SceneCard, rel)));
        var onDisk = Directory.GetFiles(Path.Combine(SceneCard, "BCDx36HP", "HPDB")).Length;
        Assert.Equal(expected.Count - 1, onDisk);
    }
}

using SdsStudio.Core;
using SdsStudio.Core.Backups;
using SdsStudio.Core.Settings;
using SdsStudio.Core.Sync;
using SdsStudio.Core.Validation;

namespace SdsStudio.Tests.Core;

/// <summary>
/// Card-to-card sync and backup/restore against a COPY of a real card, gated like
/// <see cref="RealCardTests"/> (SDSSTUDIO_REAL_CARD; returns at once when unset). Only
/// favorites_lists and profile.cfg are copied, into a temp folder that is deleted afterwards —
/// the real card is only read, and none of its data is written into the repository.
/// </summary>
public sealed class RealCardSyncTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "sds_realsync_" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); }

    private static SdCard? Real =>
        Environment.GetEnvironmentVariable("SDSSTUDIO_REAL_CARD") is { Length: > 0 } path ? SdCard.Open(path) : null;

    private SdCard CopyOf(SdCard real, string folder)
    {
        var card = SdCard.CreateEmpty(Path.Combine(_root, folder));
        foreach (var f in Directory.GetFiles(real.FavoritesFolder))
            File.Copy(f, Path.Combine(card.FavoritesFolder, Path.GetFileName(f)), overwrite: true);
        if (File.Exists(real.ProfilePath)) File.Copy(real.ProfilePath, card.ProfilePath);
        return card;
    }

    [Fact]
    public void Real_lists_sync_to_an_empty_SDS100_card_byte_for_byte_and_round_trip()
    {
        if (Real is not { } real) return;
        var source = CopyOf(real, "source");
        var target = SdCard.CreateEmpty(Path.Combine(_root, "target"));
        File.Copy(HpdFileTests.Fixture("profile.cfg"), target.ProfilePath); // a synthetic SDS100 profile

        var options = new SyncOptions { CopyCustomSearches = true, CopyToneOuts = true, CopyCloseCall = true };
        var p = CardSync.Preview(source, target, options);
        Assert.False(p.IsBlocked, string.Join("; ", p.Issues.Where(i => i.Severity == Severity.Error)));
        Assert.Equal(ScannerModel.SDS100, p.TargetModel);
        Assert.All(p.Lists, l => Assert.Equal(SyncAction.Add, l.Action));

        var r = CardSync.Apply(source, target, options);
        Assert.True(r.Applied);
        foreach (var l in p.Lists)
            Assert.Equal(File.ReadAllBytes(Path.Combine(source.FavoritesFolder, l.SourceFile!)),
                         File.ReadAllBytes(Path.Combine(target.FavoritesFolder, l.TargetFile!)));
        var tp = target.LoadProfile()!;
        Assert.Equal("SDS100", tp.ProductName);                    // the target's own profile is kept...
        Assert.Equal(source.LoadProfile()!.ToneOuts.Count, tp.ToneOuts.Count); // ...with the chosen sections copied
        Assert.DoesNotContain(SettingsValidator.Validate(tp, ScannerModel.SDS100),
            i => i.Severity == Severity.Error && (i.Path.StartsWith("ToneOut") || i.Path.StartsWith("LimitSearch") || i.Path.StartsWith("CloseCall")));

        Assert.False(CardSync.Preview(source, target, options).HasChanges);
        Assert.False(CardSync.Preview(target, source, options).HasChanges);
    }

    [Fact]
    public void Real_lists_back_up_and_restore_byte_for_byte()
    {
        if (Real is not { } real) return;
        var card = CopyOf(real, "card");
        var original = Directory.GetFiles(card.FavoritesFolder).ToDictionary(f => Path.GetFileName(f), File.ReadAllBytes);
        var backup = CardBackups.Find(card, Path.GetFileName(SdCard.Open(card.DataRoot).TakeBackup()!))!;
        Assert.True(CardBackups.Compare(card, backup).IsSameAsCard);

        foreach (var f in Directory.GetFiles(card.FavoritesFolder, "*.hpd")) File.Delete(f);
        Assert.False(CardBackups.Compare(card, backup).IsSameAsCard);
        CardBackups.Restore(card, backup);

        foreach (var (name, bytes) in original) Assert.Equal(bytes, File.ReadAllBytes(Path.Combine(card.FavoritesFolder, name)));
    }
}

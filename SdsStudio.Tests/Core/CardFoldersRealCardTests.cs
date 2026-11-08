using SdsStudio.Core;
using SdsStudio.Core.CardFolders;
using SdsStudio.Core.Settings;

namespace SdsStudio.Tests.Core;

/// <summary>
/// Card-folder checks against a COPY of Jim's real SDS200 card (gated like <see cref="RealCardTests"/>:
/// they run only when SDSSTUDIO_REAL_CARD points at the folder holding BCDx36HP). Read-only. The
/// expected values are Jim's card as copied on 2026-11-08 (firmware 1.27.00; the 2026-10-18 copy had
/// 1.26.01, same HPDB date) — update them when the card is refreshed.
/// </summary>
public class CardFoldersRealCardTests
{
    private const string EnvVar = "SDSSTUDIO_REAL_CARD";

    private static SdCard? Card =>
        Environment.GetEnvironmentVariable(EnvVar) is { Length: > 0 } path ? SdCard.Open(path) : null;

    [Fact]
    public void Real_card_info_has_the_known_database_date_and_firmware()
    {
        if (Card is not { } card) return;
        var info = CardInfo.Read(card);
        Assert.Equal(ScannerModel.SDS200, info.Model);
        Assert.Equal("10/04/2026 08:00:00", info.HpdbDateText);
        Assert.Equal(new DateTime(2026, 10, 4), info.HpdbDate!.Value.Date);
        Assert.Equal("1.27.00", info.Firmware);
        Assert.Equal("1.00.00", info.ZipVersionDisplay);
        Assert.Equal("1.00.00", info.CityVersionDisplay);
        Assert.NotEmpty(info.Esn);
        Assert.True(info.FavoritesListCount > 0);
    }

    [Fact]
    public void Real_card_with_empty_or_missing_result_folders_reads_as_nothing_found()
    {
        if (Card is not { } card) return;
        // Jim's card has discovery, activity_log, audio and alert, all empty (the copy may lack them).
        Assert.Empty(DiscoveryReader.FindRuns(card.DataRoot));
        Assert.Empty(ActivityLogReader.FindFiles(card.DataRoot));
        Assert.Empty(CardRecordings.Find(card.DataRoot));
    }
}

using SdsStudio.Core;
using SdsStudio.Core.Hpd;
using SdsStudio.Core.Settings;
using SdsStudio.Core.Validation;

namespace SdsStudio.Tests.Core;

/// <summary>
/// Phase 4 checks against a COPY of a real scanner card. They run only when the environment
/// variable SDSSTUDIO_REAL_CARD points at the folder holding BCDx36HP; otherwise each test returns
/// at once (and passes), so CI and other machines are unaffected. Real card data is never committed:
/// the favorites lists are the owner's and the HPDB is Uniden's (CLAUDE.md forbids redistributing it).
///
///   SDSSTUDIO_REAL_CARD=/path/to/card-copy dotnet test --filter RealCardTests
///
/// The tests only read. Point them at a copy, never the card itself.
/// </summary>
public class RealCardTests
{
    private const string EnvVar = "SDSSTUDIO_REAL_CARD";

    private static SdCard? Card =>
        Environment.GetEnvironmentVariable(EnvVar) is { Length: > 0 } path ? SdCard.Open(path) : null;

    [Fact]
    public void Every_card_text_file_round_trips_byte_for_byte()
    {
        if (Card is not { } card) return;
        var files = Directory.EnumerateFiles(card.DataRoot, "*", SearchOption.AllDirectories)
            .Where(p => Path.GetExtension(p) is ".hpd" or ".cfg" or ".avd" or ".inf")
            .ToList();
        Assert.NotEmpty(files);
        foreach (var path in files)
        {
            var original = File.ReadAllBytes(path);
            var back = HpdFile.FileEncoding.GetBytes(HpdFile.Load(path).ToString());
            Assert.True(original.AsSpan().SequenceEqual(back), $"{path} did not round-trip byte-for-byte");
        }
    }

    [Fact]
    public void Favorites_lists_load_and_have_no_validation_errors()
    {
        if (Card is not { } card) return;
        var index = card.LoadIndex();
        Assert.NotEmpty(index.Entries);
        foreach (var entry in index.Entries)
        {
            var list = card.LoadList(entry);
            var errors = Validator.Validate(list).Where(i => i.Severity == Severity.Error).ToList();
            Assert.True(errors.Count == 0, $"{entry.FileName}: " + string.Join("; ", errors));
        }
    }

    [Fact]
    public void Profile_and_discovery_load_with_no_validation_errors()
    {
        if (Card is not { } card) return;
        if (card.LoadProfile() is { } profile)
            Assert.DoesNotContain(SettingsValidator.Validate(profile), i => i.Severity == Severity.Error);
        if (card.LoadDiscovery() is { } discovery)
            Assert.DoesNotContain(SettingsValidator.Validate(discovery), i => i.Severity == Severity.Error);
    }

    [Fact]
    public void Database_state_files_are_numbered_by_state_id()
    {
        if (Card is not { HasHpdb: true } card) return;
        var catalog = card.OpenHpdb();
        foreach (var state in catalog.SelectableStates.Where(s => catalog.HasStateFile(s.Id)).Take(5))
        {
            var systems = catalog.LoadState(state.Id)!.Systems;
            Assert.All(systems, s => Assert.Equal($"StateId={state.Id}", s.Node.ParentId));
        }
    }
}

using SdsStudio.Desktop;

namespace SdsStudio.Tests.Desktop;

public class StartupArgsTests
{
    [Fact]
    public void Card_path_is_the_first_plain_argument()
        => Assert.Equal("/cards/sds200", StartupArgs.CardPath(new[] { "--live", "192.168.1.50", "/cards/sds200" }));

    [Fact]
    public void No_card_path_when_there_are_only_switches()
        => Assert.Null(StartupArgs.CardPath(new[] { "--tab", "Activity", "--scroll-end" }));

    [Fact]
    public void A_repeated_switch_value_is_never_taken_for_the_card_path()
    {
        // Found 2026-12-13: only the first --set value was skipped, so the second was opened as the card.
        var args = new[]
        {
            "--screenshot", "out.png", "--settings-folder", "/tmp/s", "--set", "IncidentName=Fox River Flood",
            "--set", "PreparedByName=Jim, KE4CON", "/tmp/Scanner card",
        };
        Assert.Equal("/tmp/Scanner card", StartupArgs.CardPath(args));
    }
}

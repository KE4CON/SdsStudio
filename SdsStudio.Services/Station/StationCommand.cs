using System.Globalization;

using SdsStudio.Protocol;

namespace SdsStudio.Services.Station;

/// <summary>
/// A control request for one station scanner, as sent by the web page / API:
/// <c>{"action":"hold","level":"department"}</c>. Hosts build these; <see cref="StationHost"/> turns
/// them into <see cref="ScannerClient"/> calls (hosts never speak the wire protocol themselves).
/// </summary>
public sealed record StationCommand
{
    /// <summary>hold | release | avoid | unavoid | scan | next | previous | key | jump — see <see cref="StationActions"/>.</summary>
    public string Action { get; init; } = "";
    /// <summary>For hold/release/avoid/unavoid/next/previous: channel (default) | department | system.</summary>
    public string? Level { get; init; }
    /// <summary>For avoid: true = permanent avoid, false/null = temporary (cleared when the scanner is turned off).</summary>
    public bool? Permanent { get; init; }
    /// <summary>For key: a <see cref="ScannerKey"/> name, e.g. "Avoid", "KnobPush", "D5".</summary>
    public string? Key { get; init; }
    /// <summary>For key: press (default) | long | hold | release.</summary>
    public string? Mode { get; init; }
    /// <summary>For jump (JNT): favorites list number tag 0-99, system number tag 0-99, channel number tag 0-999.</summary>
    public int? FavoritesTag { get; init; }
    public int? SystemTag { get; init; }
    public int? ChannelTag { get; init; }
}

public static class StationActions
{
    public const string Hold = "hold", Release = "release", Avoid = "avoid", Unavoid = "unavoid", Scan = "scan", Next = "next",
        Previous = "previous", Key = "key", Jump = "jump";

    public static readonly IReadOnlyList<string> All = [Hold, Release, Avoid, Unavoid, Scan, Next, Previous, Key, Jump];
}

public static class StationLevels
{
    public const string Channel = "channel", Department = "department", System = "system";
}

public enum CommandOutcome
{
    Ok,
    /// <summary>The request itself is wrong (unknown action, bad key name, nothing on screen to hold…).</summary>
    Invalid,
    /// <summary>The scanner isn't connected right now.</summary>
    NotConnected,
    /// <summary>The scanner refused it (NG/ERR) or didn't answer.</summary>
    Failed,
    UnknownScanner,
}

public sealed record CommandResult(CommandOutcome Outcome, string Message)
{
    public bool Ok => Outcome == CommandOutcome.Ok;
    public static CommandResult Success(string message) => new(CommandOutcome.Ok, message);
    public static CommandResult Invalid(string message) => new(CommandOutcome.Invalid, message);
}

/// <summary>
/// Maps a <see cref="StationCommand"/> plus the scanner's current GSI state onto the HLD / AVD /
/// NXT / PRV / JPM / KEY / JNT calls in the Remote Command Specification v1.02 (sheet
/// "tkd and 1st,2nd opt" gives which index and parent index each target keyword takes).
/// Public so every host routes through it: <see cref="StationHost"/>, and the <c>sds</c> CLI's
/// scan/release (which must release holds the same way the Live tab does).
/// </summary>
public static class CommandRouter
{
    /// <summary>"CC Hits Channel" target keyword (spec sheet "tkd and 1st,2nd opt"); not in <see cref="Target"/>.</summary>
    internal const string CcHitsChannelTarget = "CCHIT";
    /// <summary>NXT/PRV "slide count" (spec range 1-8). The station always moves one step.</summary>
    private const int StepCount = 1;
    /// <summary>AFREQ frequencies are in 100 Hz units: the spec's example avoids 406.0 MHz as "4060000".</summary>
    private const decimal AvoidFrequencyUnitsPerMHz = 10_000m;
    private const int MaxListOrSystemTag = 99, MaxChannelTag = 999;

    /// <summary>Where the target for a level lives in the current GSI reply.</summary>
    private sealed record Spot(string Target, string Index, string HoldParent, string? Description);

    public static async Task<CommandResult> ExecuteAsync(ScannerClient client, ScannerInfo? info, StationCommand cmd, CancellationToken ct)
    {
        var action = (cmd.Action ?? "").Trim().ToLowerInvariant();
        switch (action)
        {
            case StationActions.Scan:
            {
                // JPM,SCN_MODE alone does NOT clear holds (Jim's SDS200, 1.27.00, 2026-11-29: system and
                // department stayed Hold="On" after it), so release each held level first.
                var released = info is null ? 0 : await ReleaseAllHoldsAsync(client, info, ct);
                await client.ScanAsync(ct);
                return CommandResult.Success(released > 0 ? "Released the hold — scanning." : "Scanning.");
            }

            case StationActions.Key:
            {
                if (!Enum.TryParse<ScannerKey>(cmd.Key ?? "", ignoreCase: true, out var key) || !Enum.IsDefined(key))
                    return CommandResult.Invalid($"Unknown key '{cmd.Key}'. Keys: {string.Join(", ", Enum.GetNames<ScannerKey>())}.");
                KeyMode? mode = (cmd.Mode ?? "press").Trim().ToLowerInvariant() switch
                {
                    "press" or "" => KeyMode.Press, "long" => KeyMode.LongPress, "hold" => KeyMode.Hold, "release" => KeyMode.Release, _ => null,
                };
                if (mode is null) return CommandResult.Invalid($"Unknown key mode '{cmd.Mode}'. Use press, long, hold or release.");
                await client.PressKeyAsync(key, mode.Value, ct);
                return CommandResult.Success($"Pressed {key}.");
            }

            case StationActions.Jump:
            {
                if (cmd.FavoritesTag is not { } fl || cmd.SystemTag is not { } sys || cmd.ChannelTag is not { } ch)
                    return CommandResult.Invalid("jump needs favoritesTag, systemTag and channelTag.");
                if (fl is < 0 or > MaxListOrSystemTag || sys is < 0 or > MaxListOrSystemTag || ch is < 0 or > MaxChannelTag)
                    return CommandResult.Invalid($"Number tags: list 0-{MaxListOrSystemTag}, system 0-{MaxListOrSystemTag}, channel 0-{MaxChannelTag}.");
                await client.JumpNumberTagAsync(fl, sys, ch, ct);
                return CommandResult.Success($"Jumped to {fl}-{sys}-{ch}.");
            }

            case StationActions.Hold or StationActions.Release or StationActions.Next or StationActions.Previous or StationActions.Avoid or StationActions.Unavoid:
                return await TargetedAsync(client, info, action, (cmd.Level ?? StationLevels.Channel).Trim().ToLowerInvariant(), cmd.Permanent == true, ct);

            default:
                return CommandResult.Invalid($"Unknown action '{cmd.Action}'. Actions: {string.Join(", ", StationActions.All)}.");
        }
    }

    private static async Task<CommandResult> TargetedAsync(ScannerClient client, ScannerInfo? info, string action, string level, bool permanent, CancellationToken ct)
    {
        if (info is null) return CommandResult.Invalid("No status from the scanner yet — try again in a moment.");
        if (level is not (StationLevels.Channel or StationLevels.Department or StationLevels.System))
            return CommandResult.Invalid($"Unknown level '{level}'. Use channel, department or system.");

        var isAvoid = action is StationActions.Avoid or StationActions.Unavoid;
        var spot = Locate(info, level, isAvoid, out var problem);
        if (spot is null) return CommandResult.Invalid(problem);
        var what = spot.Description is { Length: > 0 } d ? $"{level} '{d}'" : level;

        switch (action)
        {
            case StationActions.Hold:
                await client.HoldAsync(spot.Target, spot.Index, spot.HoldParent, ct);
                return CommandResult.Success($"Holding {what}.");
            case StationActions.Release:
                // HLD is an on/off switch: sent again for the held item, it releases it (confirmed on Jim's
                // SDS200, 1.27.00, 2026-11-29). Only sent when GSI says that level is held, so a release
                // can never put a hold ON.
                if (HeldElement(info, level) is not { Hold: true })
                    return CommandResult.Success($"The {level} isn't held.");
                await client.HoldAsync(spot.Target, spot.Index, spot.HoldParent, ct);
                return CommandResult.Success($"Released {what}.");
            case StationActions.Next:
                await client.NextAsync(spot.Target, spot.Index, spot.HoldParent, StepCount, ct);
                return CommandResult.Success($"Next {level}.");
            case StationActions.Previous:
                await client.PreviousAsync(spot.Target, spot.Index, spot.HoldParent, StepCount, ct);
                return CommandResult.Success($"Previous {level}.");
            case StationActions.Unavoid:
                await client.AvoidAsync(spot.Target, spot.Index, "", AvoidMode.Stop, ct);
                return CommandResult.Success($"Stopped avoiding {what}.");
            default:
                // AVD's 2nd option is [none] for SYS/DEPT/CFREQ/TGID/AFREQ (spec table).
                await client.AvoidAsync(spot.Target, spot.Index, "", permanent ? AvoidMode.Permanent : AvoidMode.Temporary, ct);
                return CommandResult.Success($"{(permanent ? "Avoiding" : "Temporarily avoiding")} {what}.");
        }
    }

    private static InfoElement? HeldElement(ScannerInfo info, string level) => level switch
    {
        StationLevels.System => info.System,
        StationLevels.Department => info.Department,
        _ => info.Channel,
    };

    /// <summary>
    /// Releases every level GSI reports as held, innermost first (channel, department, system).
    /// Returns how many were released. Levels the station can't target in this mode are skipped.
    /// </summary>
    private static async Task<int> ReleaseAllHoldsAsync(ScannerClient client, ScannerInfo info, CancellationToken ct)
    {
        var released = 0;
        foreach (var level in new[] { StationLevels.Channel, StationLevels.Department, StationLevels.System })
        {
            if (HeldElement(info, level) is not { Hold: true }) continue;
            if (Locate(info, level, forAvoid: false, out _) is not { } spot) continue;
            await client.HoldAsync(spot.Target, spot.Index, spot.HoldParent, ct);
            released++;
        }
        return released;
    }

    private static Spot? Locate(ScannerInfo info, string level, bool forAvoid, out string problem)
    {
        problem = "";
        switch (level)
        {
            case StationLevels.System:
                if (info.System is not { Index.Length: > 0 } s) { problem = "No system on the scanner's screen."; return null; }
                return new Spot(Target.System, s.Index, "", s.Name);

            case StationLevels.Department:
                if (info.Department is not { Index.Length: > 0 } dpt) { problem = "No department on the scanner's screen."; return null; }
                // HLD/NXT/PRV DEPT take the parent system index as the 2nd option.
                return new Spot(Target.Department, dpt.Index, info.System?.Index ?? "", dpt.Name);

            default:
                if (info.Channel is not { } ch) { problem = "No channel on the scanner's screen."; return null; }
                var name = info.ChannelLabel;
                switch (ch.Element)
                {
                    case "ConvFrequency": return Indexed(Target.ConventionalFrequency, ch, name, out problem);
                    // ID Scan TGID (Chan Index). ID Search would need STGID + TGID + site index; the GSI
                    // element doesn't say which, so ID-Search holds may be refused by the scanner (unverified).
                    case "TGID": return Indexed(Target.Tgid, ch, name, out problem);
                    case "CcHitsChannel": return Indexed(CcHitsChannelTarget, ch, name, out problem);
                    case "WxChannel" when !forAvoid: return Indexed(Target.Weather, ch, name, out problem);
                    case "ToneOutChannel" when !forAvoid: return Indexed(Target.ToneOut, ch, name, out problem);
                    case "SrchFrequency" when forAvoid:
                        // Search / Close Call frequencies are avoided with AFREQ (spec Note 1).
                        if (!TryAvoidFrequencyUnits(info.Frequency, out var units)) { problem = $"Can't read the frequency '{info.Frequency}'."; return null; }
                        return new Spot(Target.AvoidedFrequency, units, "", info.Frequency);
                    default:
                        problem = $"That isn't available from the station in this mode ({info.Mode}). Use the scanner's own keys.";
                        return null;
                }
        }
    }

    private static Spot? Indexed(string target, InfoElement ch, string name, out string problem)
    {
        problem = ch.Index.Length > 0 ? "" : "The scanner didn't report an index for this channel.";
        return ch.Index.Length > 0 ? new Spot(target, ch.Index, "", name) : null;
    }

    /// <summary>"154.4150MHz" → "1544150" (100 Hz units).</summary>
    internal static bool TryAvoidFrequencyUnits(string frequency, out string units)
    {
        units = "";
        var s = frequency.Trim();
        if (s.EndsWith("MHz", StringComparison.OrdinalIgnoreCase)) s = s[..^3].Trim();
        if (!decimal.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var mhz) || mhz <= 0) return false;
        units = decimal.Round(mhz * AvoidFrequencyUnitsPerMHz).ToString("0", CultureInfo.InvariantCulture);
        return true;
    }
}

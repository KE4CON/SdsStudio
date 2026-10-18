using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SdsStudio.Services;
using SdsStudio.Services.RigLink;

namespace SdsStudio.Desktop.ViewModels;

/// <summary>
/// Rig link panel: tune a ham rig (through Hamlib's rigctld) to a hit, or have it follow the scanner.
/// Remembered in <see cref="Services.Settings.RigLinkSettings"/>.
/// </summary>
public partial class LiveRigLinkViewModel : ViewModelBase
{
    private readonly LiveViewModel _owner;
    private RigLinkService? _service;

    internal LiveRigLinkViewModel(LiveViewModel owner)
    {
        _owner = owner;
        if (owner.App is { } app)
        {
            var r = app.Settings.Load().RigLink;
            Host = r.Host;
            PortText = r.Port.ToString(CultureInfo.InvariantCulture);
            FollowScanner = r.FollowScanner;
        }
    }

    [ObservableProperty] public partial string Host { get; set; } = "127.0.0.1";
    [ObservableProperty] public partial string PortText { get; set; } = RigctldClient.DefaultPort.ToString(CultureInfo.InvariantCulture);
    [ObservableProperty] public partial bool IsEnabled { get; set; }
    [ObservableProperty] public partial bool FollowScanner { get; set; }
    [ObservableProperty] public partial string LastResult { get; set; } = "Rig link is off.";

    internal void OnSessionReplaced()
    {
        // The new LiveSession has no rig link yet; switch it back on with the same settings.
        Unhook();
        if (IsEnabled) _ = EnableAsync();
    }

    [RelayCommand]
    private async Task ToggleEnabled()
    {
        if (IsEnabled) await DisableAsync();
        else await EnableAsync();
        OnPropertyChanged(nameof(IsEnabled)); // re-sync the toggle even when enabling failed
    }

    [RelayCommand]
    private void ToggleFollow()
    {
        FollowScanner = !FollowScanner;
        if (_service is not null) _service.FollowScanner = FollowScanner;
        Save();
        _owner.SetStatus(FollowScanner ? "The rig will follow each transmission the scanner hears." : "The rig no longer follows the scanner.");
    }

    [RelayCommand]
    private async Task TuneNow()
    {
        if (_service is null) { LastResult = "Turn the rig link on first."; return; }
        if (_owner.LastInfo is not { } info) { LastResult = "No scanner status yet — connect first."; return; }
        var r = await _service.TuneToScannerInfoAsync(info);
        if (!r.Success) LastResult = $"Couldn't tune: {r.Error}";
    }

    internal async Task TuneToHitAsync(Hit hit)
    {
        if (_service is null) { _owner.SetStatus("Turn the rig link on first (Rig link panel)."); return; }
        var r = await _service.TuneToHitAsync(hit);
        if (!r.Success) LastResult = $"Couldn't tune to {hit.Channel}: {r.Error}";
    }

    private bool TryPort(out int port) =>
        int.TryParse(PortText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out port) && port is > 0 and <= 65535;

    private void Save()
    {
        if (_owner.App is not { } app) return;
        var port = TryPort(out var p) ? p : RigctldClient.DefaultPort;
        try
        {
            app.Settings.Update(s => s with { RigLink = s.RigLink with { Host = Host.Trim(), Port = port, FollowScanner = FollowScanner } });
        }
        catch (Exception ex) { _owner.SetStatus($"Couldn't save rig link settings: {ex.Message}"); }
    }

    private async Task EnableAsync()
    {
        var session = _owner.Session;
        if (session is null) return;
        if (Host.Trim().Length == 0) { LastResult = "Type the computer running rigctld (127.0.0.1 if it's this one)."; return; }
        if (!TryPort(out var port)) { LastResult = "The port must be a number from 1 to 65535 (rigctld's default is 4532)."; return; }
        Save();
        Unhook();
        try
        {
            await session.EnableRigLinkAsync(new Services.Settings.RigLinkSettings { Host = Host.Trim(), Port = port, FollowScanner = FollowScanner });
        }
        catch (Exception ex) { LastResult = $"Couldn't start the rig link: {ex.Message}"; IsEnabled = false; return; }
        _service = session.RigLink;
        if (_service is null) { IsEnabled = false; LastResult = "Rig link didn't start."; return; }
        _service.Tuned += OnTuned;
        IsEnabled = true;
        LastResult = $"Rig link on — rigctld at {Host.Trim()}:{port}. Nothing tuned yet.";
    }

    private async Task DisableAsync()
    {
        Unhook();
        if (_owner.Session is { } session) await session.DisableRigLinkAsync();
        IsEnabled = false;
        LastResult = "Rig link is off.";
    }

    private void Unhook()
    {
        if (_service is not null) _service.Tuned -= OnTuned;
        _service = null;
    }

    private void OnTuned(long hz, RigResult r) => _owner.Post(() =>
        LastResult = r.Success
            ? $"{DateTime.Now:HH:mm:ss}  Tuned to {hz / 1_000_000.0:0.0000} MHz"
            : $"{DateTime.Now:HH:mm:ss}  Couldn't tune to {hz / 1_000_000.0:0.0000} MHz: {r.Error}");
}

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SdsStudio.Services.Audio;
using SdsStudio.Services.Settings;

namespace SdsStudio.Desktop.ViewModels;

/// <summary>
/// SDS200 network audio panel: listen, volume, mute, and "record each transmission". Settings are
/// remembered in <see cref="AudioSettings"/>; the stream itself is <see cref="LiveSession"/>'s
/// <c>ScannerAudioPlayer</c>.
/// </summary>
public partial class LiveAudioViewModel : ViewModelBase
{
    private readonly LiveViewModel _owner;
    private ScannerAudioPlayer? _player;

    internal LiveAudioViewModel(LiveViewModel owner)
    {
        _owner = owner;
        if (owner.App is { } app)
        {
            var s = app.Settings.Load();
            Volume = Math.Clamp(s.Audio.Volume, 0, ScannerAudioPlayer.MaxVolume);
            IsMuted = s.Audio.Muted;
            RecordEach = s.Audio.RecordingEnabled;
            ScannerHost = s.Audio.ScannerHost.Length > 0 ? s.Audio.ScannerHost : s.Connection.Host;
            RecordingsFolder = s.Audio.EffectiveRecordingsFolder;
        }
    }

    public double MaxVolume => ScannerAudioPlayer.MaxVolume;

    [ObservableProperty] public partial bool IsListening { get; set; }
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(VolumeText))] public partial double Volume { get; set; } = 1.0;
    [ObservableProperty] public partial bool IsMuted { get; set; }
    [ObservableProperty] public partial bool RecordEach { get; set; }
    [ObservableProperty] public partial string ScannerHost { get; set; } = "";
    [ObservableProperty] public partial string StatusText { get; set; } = "Not listening.";
    [ObservableProperty] public partial string RecordingsFolder { get; set; } = "";
    /// <summary>False when the connected scanner is an SDS100 (no network audio).</summary>
    [ObservableProperty] public partial bool IsAvailable { get; set; } = true;
    [ObservableProperty] public partial string UnavailableText { get; set; } = NoNetworkPort;
    /// <summary>True while connected through a station: the sound comes from there, so no scanner address is needed.</summary>
    [ObservableProperty] public partial bool ViaStation { get; set; }

    private const string NoNetworkPort = "The connected scanner is an SDS100 — it can't send audio over the network.";
    private const string NoStationAudio = "The station has no sound for this scanner. Only an SDS200 with a network cable can send it, and the station's settings must allow it.";

    public string VolumeText => $"{Math.Round(Volume * 100)}%";

    internal void OnModelKnown(string model)
    {
        if (ViaStation) return;   // the station has already said whether it has sound
        // Only the SDS200 has an Ethernet port; an SDS100 over USB has no network audio.
        IsAvailable = !(model.Contains("SDS100", StringComparison.OrdinalIgnoreCase));
    }

    internal void OnConnectedToStation(bool audioAvailable)
    {
        ViaStation = true;
        UnavailableText = NoStationAudio;
        IsAvailable = audioAvailable;
    }

    internal void OnConnected(ConnectionSettings c)
    {
        if (c.UseNetwork && string.IsNullOrWhiteSpace(ScannerHost)) ScannerHost = c.Host;
    }

    internal void OnDisconnected()
    {
        // LiveSession.DisconnectAsync stops audio too.
        Unhook();
        IsListening = false;
        StatusText = "Not listening.";
        ViaStation = false;
        UnavailableText = NoNetworkPort;
        IsAvailable = true;
    }

    internal void OnSessionReplaced() => OnDisconnected();

    partial void OnVolumeChanged(double value)
    {
        if (_player is not null) _player.Volume = value;
        Save(a => a with { Volume = value });
    }

    partial void OnIsMutedChanged(bool value)
    {
        if (_player is not null) _player.IsMuted = value;
        Save(a => a with { Muted = value });
    }

    private void Save(Func<AudioSettings, AudioSettings> change)
    {
        try { _owner.App?.Settings.Update(s => s with { Audio = change(s.Audio) }); }
        catch (Exception ex) { _owner.SetStatus($"Couldn't save audio settings: {ex.Message}"); }
    }

    [RelayCommand]
    private async Task ToggleListen()
    {
        if (IsListening) await StopAsync();
        else await StartAsync();
        OnPropertyChanged(nameof(IsListening)); // re-sync the toggle even when the state didn't change
    }

    [RelayCommand]
    private async Task ToggleRecord()
    {
        RecordEach = !RecordEach;
        Save(a => a with { RecordingEnabled = RecordEach });
        // The recorder is built when listening starts, so restart the stream to apply the change.
        if (IsListening) await StartAsync();
        else _owner.SetStatus(RecordEach ? "Each transmission will be recorded while you listen." : "Recording turned off.");
        OnPropertyChanged(nameof(RecordEach));
    }

    private async Task StartAsync()
    {
        var session = _owner.Session;
        if (session is null || _owner.App is not { } app) return;
        var host = ScannerHost.Trim();
        if (!ViaStation)
        {
            if (_owner.UseStation) { StatusText = "Press Connect first. The sound comes through the station."; return; }
            if (host.Length == 0) host = app.Settings.Load().Connection.Host;
            if (host.Length == 0) { StatusText = "Type the SDS200's IP address first."; return; }
            ScannerHost = host;
        }

        var saved = app.Settings.Update(s => s with
        {
            Audio = s.Audio with { ScannerHost = host, Volume = Volume, Muted = IsMuted, RecordingEnabled = RecordEach },
        });
        Unhook();
        try
        {
            await session.StartAudioAsync(saved.Audio);
        }
        catch (Exception ex)
        {
            StatusText = $"Couldn't start audio: {ex.Message}";
            IsListening = false;
            return;
        }
        _player = session.Audio;
        if (_player is null) { IsListening = false; StatusText = session.Problem ?? "Audio didn't start."; return; }
        _player.StatusChanged += OnPlayerStatus;
        IsListening = true;
        StatusText = Describe(_player.Status);
        if (RecordEach && session.Recorder is null)
            _owner.SetStatus("Recording needs a scanner connection (Connect first) — listening only.");
    }

    private async Task StopAsync()
    {
        Unhook();
        if (_owner.Session is { } session) await session.StopAudioAsync();
        IsListening = false;
        StatusText = "Not listening.";
    }

    private void Unhook()
    {
        if (_player is not null) _player.StatusChanged -= OnPlayerStatus;
        _player = null;
    }

    private void OnPlayerStatus(AudioPlayerStatus s) => _owner.Post(() => StatusText = Describe(s));

    internal static string Describe(AudioPlayerStatus s)
    {
        var text = s.State switch
        {
            AudioPlayerState.Playing => "Listening",
            AudioPlayerState.Connecting => "Connecting to the scanner's audio…",
            AudioPlayerState.Reconnecting => "Audio lost — trying again…",
            _ => "Not listening",
        };
        if (s.Message is { Length: > 0 } m && !string.Equals(m, s.State.ToString(), StringComparison.OrdinalIgnoreCase)) text += $" — {m}";
        if (s.LastError is { Length: > 0 } e) text += $" ({e})";
        if (s.OutputError is { Length: > 0 } o) text += $" Speaker problem: {o}";
        return text;
    }
}

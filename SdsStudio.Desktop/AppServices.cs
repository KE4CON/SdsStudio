using CommunityToolkit.Mvvm.ComponentModel;
using SdsStudio.Core;
using SdsStudio.Core.Favorites;
using SdsStudio.Services.Live;
using SdsStudio.Services.Maps;
using SdsStudio.Services.Settings;

namespace SdsStudio.Desktop;

/// <summary>
/// The desktop app's composition root: one instance, created at startup and passed to every tab's
/// view-model. Holds the settings store, the shared live session, the map tile store, and the
/// "current card / current favorites list" that several tabs work on together (Program, Map,
/// Database, Import). View-models read and change shared state ONLY through this object, so tabs
/// stay in sync without referencing each other.
/// </summary>
public sealed partial class AppServices : ObservableObject, IAsyncDisposable
{
    public AppServices(SettingsStore? store = null)
    {
        Settings = store ?? new SettingsStore();
        var settings = Settings.Load();
        Live = new LiveSession(settings, Settings.LoadSecrets());
        Tiles = new TileStore(settings.Map, TileStore.DefaultCacheDirectory);
    }

    public SettingsStore Settings { get; }
    public LiveSession Live { get; private set; }
    public TileStore Tiles { get; }

    /// <summary>The open SD card (or copy), if any.</summary>
    [ObservableProperty] public partial SdCard? Card { get; set; }

    /// <summary>The favorites-list entry selected in the Program tab.</summary>
    [ObservableProperty] public partial FavoritesListEntry? CurrentEntry { get; set; }

    /// <summary>The favorites list being edited (the Program tab's in-memory copy).</summary>
    [ObservableProperty] public partial FavoritesList? CurrentList { get; set; }

    /// <summary>True when <see cref="CurrentList"/> has unsaved edits (any tab may set it).</summary>
    [ObservableProperty] public partial bool IsDirty { get; set; }

    /// <summary>Raised when a tab edits the current list in place (e.g. Map moves a site) so other tabs refresh.</summary>
    public event Action<object?>? ListEdited;

    public void NotifyListEdited(object? sender)
    {
        IsDirty = true;
        ListEdited?.Invoke(sender);
    }

    /// <summary>
    /// Rebuilds the live session after settings change (alerts/MQTT/activity path). Disconnects the
    /// scanner — callers should reconnect if it was connected.
    /// </summary>
    public async Task ReloadLiveSessionAsync()
    {
        var old = Live;
        Live = new LiveSession(Settings.Load(), Settings.LoadSecrets());
        OnPropertyChanged(nameof(Live));
        await old.DisposeAsync();
        await Live.LoadAlertRulesAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await Live.DisposeAsync();
        Tiles.Dispose();
    }
}

using CommunityToolkit.Mvvm.ComponentModel;
using SdsStudio.Core;
using SdsStudio.Core.Favorites;
using SdsStudio.Services.Live;
using SdsStudio.Services.Maps;
using SdsStudio.Services.Settings;
using SdsStudio.Services.Station;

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
    private readonly StationHostOptions? _hostOptions;

    /// <param name="hostOptions">Polling/reconnect tuning for the live session; tests pass a fake
    /// TransportFactory here. Null (the app) uses the station defaults.</param>
    public AppServices(SettingsStore? store = null, StationHostOptions? hostOptions = null)
    {
        Settings = store ?? new SettingsStore();
        _hostOptions = hostOptions;
        var settings = Settings.Load();
        Live = new LiveSession(settings, Settings.LoadSecrets(), hostOptions: _hostOptions);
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

    /// <summary>
    /// Runs a change on <see cref="CurrentList"/> as one undoable step of the Program tab's edit history
    /// (set by the Program tab; null in tests without it). Returns true when the list changed. Windows
    /// that add to the list (Discovery) use this so the change can be undone with Ctrl+Z; without it they
    /// fall back to <see cref="NotifyListEdited"/>.
    /// </summary>
    public Func<string, Action<FavoritesList>, bool>? ListEditor { get; set; }

    /// <summary>Raised when a tab edits the current list in place (e.g. Map moves a site) so other tabs refresh.</summary>
    public event Action<object?>? ListEdited;

    public void NotifyListEdited(object? sender)
    {
        IsDirty = true;
        ListEdited?.Invoke(sender);
    }

    /// <summary>
    /// Raised after a tab writes a NEW favorites list straight to the card (the Trip planner's
    /// "Create travel list…"), so the Program tab re-reads f_list.cfg and shows it. Saving the Program
    /// tab's older in-memory copy of f_list.cfg would otherwise drop the new list from the index.
    /// </summary>
    public event Action<Core.Favorites.FavoritesListEntry>? ListCreatedOnCard;

    public void NotifyListCreatedOnCard(Core.Favorites.FavoritesListEntry entry) => ListCreatedOnCard?.Invoke(entry);

    /// <summary>
    /// Rebuilds the live session after settings change (alerts/MQTT/activity path). Disconnects the
    /// scanner — callers should reconnect if it was connected.
    /// </summary>
    public async Task ReloadLiveSessionAsync()
    {
        var old = Live;
        Live = new LiveSession(Settings.Load(), Settings.LoadSecrets(), hostOptions: _hostOptions);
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

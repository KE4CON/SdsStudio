namespace SdsStudio.Desktop.ViewModels;

/// <summary>The window's view-model: one child view-model per tab, all sharing <see cref="AppServices"/>.</summary>
public partial class MainViewModel : ViewModelBase
{
    public MainViewModel(AppServices app)
    {
        App = app;
        Program = new ProgramViewModel(app);
        Database = new DatabaseViewModel(app);
        Map = new MapViewModel(app.Tiles, new TripViewModel(app));
        ScannerSettings = new ScannerSettingsViewModel(app);
        Live = new LiveViewModel(app);
        Activity = new ActivityViewModel(app);
        Alerts = new AlertsViewModel(app);
        Updates = new UpdateBannerViewModel(app);
        Preferences = new PreferencesViewModel(app, Updates);

        // The map shows whichever favorites list the Program tab has open, and its edits mark it dirty.
        app.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(AppServices.CurrentList)) Map.Load(app.CurrentList); };
        app.ListEdited += sender => { if (sender != Map) Map.Load(app.CurrentList); };
        Map.Changed += (_, _) => app.NotifyListEdited(Map);
    }

    /// <summary>Starts the background update check (if enabled). Called once the window is up; never throws.</summary>
    public Task CheckForUpdatesOnStartupAsync() => Updates.CheckOnStartupAsync();

    public AppServices App { get; }
    public ProgramViewModel Program { get; }
    public DatabaseViewModel Database { get; }
    public MapViewModel Map { get; }
    public ScannerSettingsViewModel ScannerSettings { get; }
    public LiveViewModel Live { get; }
    public ActivityViewModel Activity { get; }
    public AlertsViewModel Alerts { get; }
    public PreferencesViewModel Preferences { get; }
    /// <summary>The "new version available" banner above the tabs.</summary>
    public UpdateBannerViewModel Updates { get; }
}

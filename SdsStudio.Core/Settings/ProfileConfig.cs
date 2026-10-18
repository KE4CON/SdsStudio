using SdsStudio.Core.Hpd;

namespace SdsStudio.Core.Settings;

/// <summary>
/// BCDx36HP/profile.cfg — "Profile (owner's info, wx, location, …) and Limit Search".
/// A thin typed layer over <see cref="HpdFile"/>: every view wraps the file's own
/// <see cref="HpdRecord"/> objects, so edits land in place and everything else (unknown records,
/// reserved columns, line endings) round-trips byte-for-byte.
/// </summary>
public sealed class ProfileConfig
{
    public const string FileName = "profile.cfg";
    public const string ProductNameKeyword = "ProductName";

    private ProfileConfig(HpdFile file) => File = file;

    public HpdFile File { get; }

    public static ProfileConfig Parse(string text) => new(HpdFile.Parse(text));
    public static ProfileConfig Load(string path) => new(HpdFile.Load(path));
    public void Save(string path) => File.Save(path);
    public override string ToString() => File.ToString();

    /// <summary>ProductName "Model" (e.g. "SDS100").</summary>
    public string? ProductName => File.Find(ProductNameKeyword)?.Get(0);

    /// <summary>The model this profile belongs to, from ProductName.</summary>
    public ScannerModel Model => ScannerModels.Parse(ProductName);

    public GlobalSettings? Global => Wrap(GlobalSettings.Keyword, r => new GlobalSettings(r));
    public SearchCommonSettings? SearchCommon => Wrap(SearchCommonSettings.Keyword, r => new SearchCommonSettings(r));
    public CloseCallSettings? CloseCall => Wrap(CloseCallSettings.Keyword, r => new CloseCallSettings(r));
    public WeatherSettings? Weather => Wrap(WeatherSettings.Keyword, r => new WeatherSettings(r));
    public CurrentLocation? CurrentLocation => Wrap(Settings.CurrentLocation.Keyword, r => new CurrentLocation(r));
    public ClockOptions? Clock => Wrap(ClockOptions.Keyword, r => new ClockOptions(r));
    public DisplayOptions? Display => Wrap(DisplayOptions.Keyword, r => new DisplayOptions(r));
    public BacklightSettings? Backlight => Wrap(BacklightSettings.Keyword, r => new BacklightSettings(r));
    public BatterySettings? Battery => Wrap(BatterySettings.Keyword, r => new BatterySettings(r));
    public FrequencyList? IfxFrequencies => Wrap(FrequencyList.IfxKeyword, r => new FrequencyList(r));
    public FrequencyList? AvoidFrequencies => Wrap(FrequencyList.AvoidKeyword, r => new FrequencyList(r));

    public IReadOnlyList<CustomSearchRange> CustomSearches => All(CustomSearchRange.Keyword, r => new CustomSearchRange(r));
    public IReadOnlyList<ToneOutChannel> ToneOuts => All(ToneOutChannel.Keyword, r => new ToneOutChannel(r));
    public IReadOnlyList<WxSameGroup> WxSameGroups => All(WxSameGroup.Keyword, r => new WxSameGroup(r));

    public ServiceTypeFilter ServiceTypes =>
        new(File.Find(ServiceTypeFilter.Keyword), File.Find(ServiceTypeFilter.CustomKeyword));

    public BroadcastScreen BroadcastScreen =>
        new(File.Find(BroadcastScreen.PresetKeyword), File.Find(BroadcastScreen.CustomKeyword));

    private T? Wrap<T>(string keyword, Func<HpdRecord, T> make) where T : class =>
        File.Find(keyword) is { } r ? make(r) : null;

    private IReadOnlyList<T> All<T>(string keyword, Func<HpdRecord, T> make) => File.FindAll(keyword).Select(make).ToList();
}

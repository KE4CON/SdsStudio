using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SdsStudio.Services.Updates;

namespace SdsStudio.Desktop.ViewModels;

/// <summary>What one update check found: a newer release, or null plus the reason (null = up to date).</summary>
public sealed record UpdateCheckResult(UpdateInfo? Update, string? Error);

/// <summary>
/// The thin "SDS Studio X.Y.Z is available — Download / Dismiss" banner above the tabs, and the
/// Preferences tab's "Check now". Uses <see cref="UpdateChecker"/>, which only tells the user — it
/// never downloads or installs anything. The check is a delegate so tests can fake it.
/// </summary>
public partial class UpdateBannerViewModel : ViewModelBase
{
    private static readonly HttpClient SharedHttp = new();

    private readonly AppServices _app;
    private readonly Func<string, UpdateCheckOptions, CancellationToken, Task<UpdateCheckResult>> _check;
    private readonly Action<Uri> _openUrl;

    /// <param name="check">Fake in tests; defaults to <see cref="UpdateChecker"/> on a shared HttpClient.</param>
    /// <param name="currentVersion">Defaults to the app assembly's informational version.</param>
    /// <param name="openUrl">Opens a link in the browser; defaults to the OS shell.</param>
    public UpdateBannerViewModel(AppServices app,
        Func<string, UpdateCheckOptions, CancellationToken, Task<UpdateCheckResult>>? check = null,
        string? currentVersion = null, Action<Uri>? openUrl = null)
    {
        _app = app;
        _check = check ?? DefaultCheckAsync;
        _openUrl = openUrl ?? OpenInBrowser;
        CurrentVersion = currentVersion ?? UpdateChecker.GetCurrentVersion(typeof(UpdateBannerViewModel).Assembly);
    }

    public string CurrentVersion { get; }

    [ObservableProperty] public partial UpdateInfo? Available { get; set; }
    [ObservableProperty] public partial bool IsVisible { get; set; }
    [ObservableProperty] public partial bool IsChecking { get; set; }
    /// <summary>Plain-words result of the last check, for the Preferences tab.</summary>
    [ObservableProperty] public partial string LastResult { get; set; } = "";

    public string Message => Available is { } u ? $"SDS Studio {u.Version} is available (you have {CurrentVersion})." : "";

    partial void OnAvailableChanged(UpdateInfo? value) => OnPropertyChanged(nameof(Message));

    private static async Task<UpdateCheckResult> DefaultCheckAsync(string current, UpdateCheckOptions options, CancellationToken ct)
    {
        var checker = new UpdateChecker(SharedHttp);
        var info = await checker.CheckAsync(current, options, ct).ConfigureAwait(false);
        return new UpdateCheckResult(info, checker.LastError);
    }

    /// <summary>Startup check: runs only when "Check for updates automatically" is on. Never throws.</summary>
    public async Task CheckOnStartupAsync(CancellationToken ct = default)
    {
        var options = _app.Settings.Load().Updates;
        if (!options.Enabled) { LastResult = "Automatic update checks are off."; return; }
        await RunAsync(options, ct);
    }

    /// <summary>"Check now" — always asks, even when automatic checks are off (the user asked).</summary>
    [RelayCommand]
    public Task CheckNowAsync(CancellationToken ct) => RunAsync(new UpdateCheckOptions(Enabled: true), ct);

    private async Task RunAsync(UpdateCheckOptions options, CancellationToken ct)
    {
        if (IsChecking) return;
        IsChecking = true;
        LastResult = "Checking…";
        try
        {
            var r = await _check(CurrentVersion, options, ct);
            if (r.Update is { } u)
            {
                Available = u;
                IsVisible = true;
                LastResult = $"SDS Studio {u.Version} is available (you have {CurrentVersion}).";
            }
            else if (r.Error is { Length: > 0 } e)
                LastResult = $"Couldn't check for updates: {e}";
            else
                LastResult = $"You have the latest version ({CurrentVersion}).";
        }
        catch (Exception ex)
        {
            // The checker never throws; a fake or a future implementation might. Surface it, don't crash.
            LastResult = $"Couldn't check for updates: {ex.Message}";
        }
        finally { IsChecking = false; }
    }

    [RelayCommand]
    public void Download()
    {
        if (Available is not { } u) return;
        try { _openUrl(u.Url); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or PlatformNotSupportedException)
        {
            LastResult = $"Couldn't open the browser ({ex.Message}). The download page is {u.Url}";
        }
    }

    /// <summary>Hides the banner for this session; it comes back next start if the release is still newer.</summary>
    [RelayCommand]
    public void Dismiss() => IsVisible = false;

    private static void OpenInBrowser(Uri url) =>
        Process.Start(new ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true });
}

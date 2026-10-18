using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SdsStudio.Protocol;
using SdsStudio.Services;

namespace SdsStudio.Desktop.ViewModels;

/// <summary>Live control and monitoring over USB serial (SDS100/SDS200) or the network (SDS200).</summary>
public partial class LiveViewModel : ViewModelBase
{
    private ScannerClient? _client;
    private CancellationTokenSource? _poll;
    private HitLogger? _logger;
    private ScannerInfo? _last;

    public ObservableCollection<string> Ports { get; } = new();
    public ObservableCollection<Hit> Hits { get; } = new();
    public ObservableCollection<string> DisplayLines { get; } = new();

    [ObservableProperty] public partial bool UseNetwork { get; set; }
    [ObservableProperty] public partial string? SelectedPort { get; set; }
    [ObservableProperty] public partial string Host { get; set; } = "192.168.1.50";
    [ObservableProperty] public partial string LogPath { get; set; } = "";
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(ConnectCommand))] public partial bool IsConnected { get; set; }
    [ObservableProperty] public partial string Status { get; set; } = "Not connected.";

    [ObservableProperty] public partial string Model { get; set; } = "";
    [ObservableProperty] public partial string Mode { get; set; } = "";
    [ObservableProperty] public partial string ListName { get; set; } = "";
    [ObservableProperty] public partial string SystemName { get; set; } = "";
    [ObservableProperty] public partial string DepartmentName { get; set; } = "";
    [ObservableProperty] public partial string ChannelName { get; set; } = "";
    [ObservableProperty] public partial string FrequencyText { get; set; } = "";
    [ObservableProperty] public partial string ServiceType { get; set; } = "";
    [ObservableProperty] public partial int Signal { get; set; }
    [ObservableProperty] public partial string VolumeText { get; set; } = "";
    [ObservableProperty] public partial bool IsReceiving { get; set; }

    private readonly AppServices? _app;
    public LiveViewModel(AppServices app) : this() => _app = app;
    public LiveViewModel() => RefreshPorts();

    [RelayCommand]
    private void RefreshPorts()
    {
        Ports.Clear();
        foreach (var p in SerialScannerTransport.AvailablePorts()) Ports.Add(p);
        SelectedPort ??= Ports.FirstOrDefault(p => p.Contains("ACM") || p.Contains("usbmodem")) ?? Ports.FirstOrDefault();
    }

    private bool CanConnect() => !IsConnected;

    [RelayCommand(CanExecute = nameof(CanConnect))]
    private async Task Connect()
    {
        IScannerTransport transport;
        if (UseNetwork) transport = new UdpScannerTransport(Host.Trim());
        else if (!string.IsNullOrEmpty(SelectedPort)) transport = new SerialScannerTransport(SelectedPort);
        else { Status = "Pick a serial port (set the scanner's USB mode to Serial) or use the network."; return; }

        var client = new ScannerClient(transport);
        try
        {
            Status = $"Connecting to {transport.Description}…";
            await client.OpenAsync();
            Model = $"{await client.GetModelAsync()}  {await client.GetFirmwareAsync()}";
        }
        catch (Exception ex)
        {
            await client.DisposeAsync();
            Status = $"Could not connect: {ex.Message}";
            return;
        }

        _client = client;
        _client.Faulted += ex => Dispatcher.UIThread.Post(() => Status = ex.Message);
        _logger = new HitLogger { CsvPath = string.IsNullOrWhiteSpace(LogPath) ? null : LogPath.Trim() };
        _logger.HitEnded += h => Dispatcher.UIThread.Post(() => { Hits.Insert(0, h); while (Hits.Count > 500) Hits.RemoveAt(Hits.Count - 1); });
        IsConnected = true;
        Status = $"Connected via {client.Description}.";
        _poll = new CancellationTokenSource();
        _ = PollLoop(_poll.Token);
    }

    private async Task PollLoop(CancellationToken ct)
    {
        int failures = 0;
        while (!ct.IsCancellationRequested && _client is not null)
        {
            try
            {
                var info = await _client.GetScannerInfoAsync(ct);
                failures = 0;
                _logger?.Observe(info);
                Dispatcher.UIThread.Post(() => Show(info));
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                if (++failures >= 5) { Dispatcher.UIThread.Post(() => Status = $"Lost contact: {ex.Message}"); }
            }
            try { await Task.Delay(250, ct); } catch (OperationCanceledException) { break; }
        }
    }

    private void Show(ScannerInfo i)
    {
        _last = i;
        Mode = i.Mode;
        ListName = i.MonitorList?.Name ?? "";
        SystemName = i.System?.Name ?? "";
        DepartmentName = i.Department?.Name ?? "";
        ChannelName = i.ChannelLabel;
        FrequencyText = i.Tgid.Length > 0 ? $"TGID {i.Tgid}   {i.Frequency}" : i.Frequency;
        ServiceType = i.ServiceType;
        Signal = i.Signal ?? 0;
        VolumeText = $"Vol {i.Volume}  Sql {i.Squelch}";
        IsReceiving = i.IsReceiving;
        DisplayLines.Clear();
        foreach (var l in i.DisplayLines.Where(l => l.Length > 0)) DisplayLines.Add(l);
    }

    [RelayCommand]
    private async Task Disconnect()
    {
        _poll?.Cancel();
        _logger?.Close();
        if (_client is not null) await _client.DisposeAsync();
        _client = null;
        IsConnected = false;
        Status = "Disconnected.";
    }

    private async Task Run(Func<ScannerClient, Task> action)
    {
        if (_client is null) return;
        try { await action(_client); }
        catch (Exception ex) { Status = ex.Message; }
    }

    [RelayCommand] private Task HoldSystem() => Run(c => c.HoldAsync(Target.System, _last?.System?.Index ?? ""));
    [RelayCommand] private Task HoldDepartment() => Run(c => c.HoldAsync(Target.Department, _last?.Department?.Index ?? ""));
    [RelayCommand] private Task HoldChannel() => Run(c => c.HoldAsync(ChannelTarget(), _last?.Channel?.Index ?? ""));
    [RelayCommand] private Task AvoidChannel() => Run(c => c.AvoidAsync(ChannelTarget(), _last?.Channel?.Index ?? "", "", AvoidMode.Temporary));
    [RelayCommand] private Task Scan() => Run(c => c.ScanAsync());
    [RelayCommand] private Task Key(string key) => Run(c => c.PressKeyAsync(Enum.Parse<ScannerKey>(key)));

    private string ChannelTarget() => _last?.Channel?.Element == "TGID" ? Target.Tgid : Target.ConventionalFrequency;
}

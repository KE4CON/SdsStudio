using CommunityToolkit.Mvvm.ComponentModel;
using SdsStudio.Services;

namespace SdsStudio.Desktop.ViewModels;

/// <summary>One row of the Live tab's "Recent hits" list. The recording and transcript arrive later.</summary>
public partial class LiveHitRow : ObservableObject
{
    public LiveHitRow(Hit hit) => Hit = hit;

    public Hit Hit { get; }
    public string Time => Hit.Start.ToString("HH:mm:ss");
    public string Channel => Hit.Channel;
    public string Department => Hit.Department;
    public string FrequencyText => Hit.Tgid.Length > 0 ? $"TGID {Hit.Tgid}" : Hit.Frequency;
    public string DurationText => $"{Math.Max(0, (int)Math.Round(Hit.Duration.TotalSeconds))}s";
    public string UnitText => Hit.UnitId is { } u ? $"Unit {u}" : "";

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasRecording))] public partial string? RecordingPath { get; set; }
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasTranscript))] public partial string? Transcript { get; set; }

    public bool HasRecording => !string.IsNullOrEmpty(RecordingPath);
    public bool HasTranscript => !string.IsNullOrWhiteSpace(Transcript);
}

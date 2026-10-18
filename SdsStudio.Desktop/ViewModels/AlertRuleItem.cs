using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using SdsStudio.Services.Alerts;

namespace SdsStudio.Desktop.ViewModels;

/// <summary>
/// One alert rule as edited on the Alerts tab. Every <see cref="AlertRule"/> property has a field here;
/// <see cref="ToRule"/> builds the record that is saved (keeping the rule's <see cref="AlertRule.Id"/>).
/// </summary>
public sealed partial class AlertRuleItem : ObservableObject
{
    /// <summary>ntfy priority names, 1…5 (ntfy's own words).</summary>
    public static IReadOnlyList<string> PriorityNames { get; } =
        new[] { "1 — Min (no sound)", "2 — Low", "3 — Default", "4 — High", "5 — Urgent (long vibration)" };

    /// <summary>The trigger box's choices, in <see cref="AlertTrigger"/> order.</summary>
    public static IReadOnlyList<string> TriggerNames { get; } =
        new[] { "When someone starts talking", "When they stop talking" };

    private readonly string _id;

    public AlertRuleItem(AlertRule rule)
    {
        _id = rule.Id;
        Name = rule.Name;
        Enabled = rule.Enabled;
        TriggerIndex = rule.Trigger == AlertTrigger.HitEnd ? 1 : 0;
        System = rule.System ?? "";
        Department = rule.Department ?? "";
        Channel = rule.Channel ?? "";
        Tgid = rule.Tgid ?? "";
        Frequency = rule.Frequency ?? "";
        ServiceType = rule.ServiceType ?? "";
        UnitId = rule.UnitId ?? "";
        MinimumDurationSeconds = (decimal)rule.MinimumDurationSeconds;
        CooldownSeconds = rule.CooldownSeconds;
        PriorityIndex = Math.Clamp(rule.Priority, NtfySink.MinPriority, NtfySink.MaxPriority) - 1;
        Tags = string.Join(", ", rule.Tags);
        // An empty sink list means "every output".
        SendToNtfy = rule.Sinks.Count == 0 || rule.Sinks.Contains(NtfySink.SinkName, StringComparer.OrdinalIgnoreCase);
        SendToMqtt = rule.Sinks.Count == 0 || rule.Sinks.Contains(MqttSink.SinkName, StringComparer.OrdinalIgnoreCase);
    }

    public string Id => _id;

    [ObservableProperty] public partial string Name { get; set; }
    [ObservableProperty] public partial bool Enabled { get; set; }
    /// <summary>0 = when someone starts talking (HitStart), 1 = when they stop (HitEnd).</summary>
    [ObservableProperty] public partial int TriggerIndex { get; set; }
    [ObservableProperty] public partial string System { get; set; }
    [ObservableProperty] public partial string Department { get; set; }
    [ObservableProperty] public partial string Channel { get; set; }
    [ObservableProperty] public partial string Tgid { get; set; }
    [ObservableProperty] public partial string Frequency { get; set; }
    [ObservableProperty] public partial string ServiceType { get; set; }
    [ObservableProperty] public partial string UnitId { get; set; }
    [ObservableProperty] public partial decimal? MinimumDurationSeconds { get; set; }
    [ObservableProperty] public partial decimal? CooldownSeconds { get; set; }
    /// <summary>0…4 = ntfy priority 1…5.</summary>
    [ObservableProperty] public partial int PriorityIndex { get; set; }
    /// <summary>Comma-separated extra ntfy tags.</summary>
    [ObservableProperty] public partial string Tags { get; set; }
    [ObservableProperty] public partial bool SendToNtfy { get; set; }
    [ObservableProperty] public partial bool SendToMqtt { get; set; }

    public AlertTrigger Trigger => TriggerIndex == 1 ? AlertTrigger.HitEnd : AlertTrigger.HitStart;
    public bool IsHitEnd => Trigger == AlertTrigger.HitEnd;
    partial void OnTriggerIndexChanged(int value) { OnPropertyChanged(nameof(Trigger)); OnPropertyChanged(nameof(IsHitEnd)); }

    /// <summary>Raised whenever any field changes (the Alerts tab shows "unsaved changes").</summary>
    public event Action? Edited;

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is not (nameof(Summary) or nameof(DisplayName) or nameof(Trigger) or nameof(IsHitEnd)))
        {
            Edited?.Invoke();
            if (e.PropertyName != nameof(Enabled)) { base.OnPropertyChanged(new PropertyChangedEventArgs(nameof(Summary))); base.OnPropertyChanged(new PropertyChangedEventArgs(nameof(DisplayName))); }
        }
    }

    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? "(unnamed rule)" : Name;

    /// <summary>One plain-English line for the rules list, e.g. "Starts talking · System Fire* · TGID 1000-1099 → phone".</summary>
    public string Summary
    {
        get
        {
            var parts = new List<string> { Trigger == AlertTrigger.HitEnd ? "Stops talking" : "Starts talking" };
            void Add(string label, string v) { if (!string.IsNullOrWhiteSpace(v)) parts.Add($"{label} {v.Trim()}"); }
            Add("System", System);
            Add("Dept", Department);
            Add("Channel", Channel);
            Add("TGID", Tgid);
            Add("Freq", Frequency);
            Add("Service", ServiceType);
            Add("Unit", UnitId);
            if (parts.Count == 1) parts.Add("any hit");
            var outputs = new List<string>();
            if (SendToNtfy) outputs.Add("phone");
            if (SendToMqtt) outputs.Add("Home Assistant");
            return string.Join(" · ", parts) + " → " + (outputs.Count == 0 ? "nowhere" : string.Join(" + ", outputs));
        }
    }

    /// <summary>A problem that stops the rule being saved, or null.</summary>
    public string? Validate()
    {
        if (!SendToNtfy && !SendToMqtt) return $"Rule \"{DisplayName}\" doesn't send anywhere. Turn on Phone (ntfy) or Home Assistant (MQTT), or delete the rule.";
        if (MinimumDurationSeconds is < 0) return $"Rule \"{DisplayName}\": minimum duration can't be negative.";
        if (CooldownSeconds is < 0) return $"Rule \"{DisplayName}\": quiet time can't be negative.";
        return null;
    }

    public AlertRule ToRule() => new()
    {
        Id = _id,
        Name = Name.Trim(),
        Enabled = Enabled,
        Trigger = Trigger,
        System = Blank(System),
        Department = Blank(Department),
        Channel = Blank(Channel),
        Tgid = Blank(Tgid),
        Frequency = Blank(Frequency),
        ServiceType = Blank(ServiceType),
        UnitId = Blank(UnitId),
        MinimumDurationSeconds = (double)Math.Max(0, MinimumDurationSeconds ?? 0),
        CooldownSeconds = (int)Math.Max(0, Math.Round(CooldownSeconds ?? 0)),
        Priority = Math.Clamp(PriorityIndex + 1, NtfySink.MinPriority, NtfySink.MaxPriority),
        Tags = (Tags ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries),
        // Both on = every output (an empty list), so a future output is included too.
        Sinks = SendToNtfy && SendToMqtt ? Array.Empty<string>()
              : SendToNtfy ? new[] { NtfySink.SinkName }
              : new[] { MqttSink.SinkName },
    };

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    public override string ToString() => DisplayName;

}

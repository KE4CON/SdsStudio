using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

using SdsStudio.Protocol;

namespace SdsStudio.Services.Alerts;

/// <summary>
/// MQTT broker settings. <see cref="Username"/>/<see cref="Password"/> are supplied at runtime and are
/// never serialized or logged.
/// </summary>
public sealed record MqttOptions
{
    public const int DefaultPort = 1883;
    public const int DefaultTlsPort = 8883;
    public const string DefaultBaseTopic = "sdsstudio";
    public const string DefaultDiscoveryPrefix = "homeassistant";

    /// <summary>Broker host name or IP (e.g. 192.168.1.20 or homeassistant.local). Required.</summary>
    public string Host { get; init; } = "";
    public int Port { get; init; } = DefaultPort;
    public bool UseTls { get; init; }
    /// <summary>Empty → "sdsstudio-&lt;ScannerId&gt;".</summary>
    public string ClientId { get; init; } = "";
    /// <summary>Topics are &lt;BaseTopic&gt;/&lt;ScannerId&gt;/state, /hit, /alert, /availability.</summary>
    public string BaseTopic { get; init; } = DefaultBaseTopic;
    /// <summary>Home Assistant's discovery prefix (its default is "homeassistant").</summary>
    public string DiscoveryPrefix { get; init; } = DefaultDiscoveryPrefix;
    public bool PublishDiscovery { get; init; } = true;
    /// <summary>Short id for this scanner, used in topics and Home Assistant unique ids (e.g. "sds200").</summary>
    public string ScannerId { get; init; } = "scanner";
    /// <summary>Device name shown in Home Assistant (e.g. "SDS200 Scanner").</summary>
    public string ScannerName { get; init; } = "SDS Scanner";
    /// <summary>"SDS100" or "SDS200" (device model in Home Assistant).</summary>
    public string Model { get; init; } = "";

    [JsonIgnore] public string? Username { get; init; }
    [JsonIgnore] public string? Password { get; init; }

    public override string ToString() => $"{(UseTls ? "mqtts" : "mqtt")}://{Host}:{Port} ({BaseTopic}/{ScannerId})"; // no secrets
}

/// <summary>Current scanner state, published retained to the state topic.</summary>
public sealed record ScannerState(
    string System, string Department, string Channel, string Frequency, string Tgid, int? UnitId,
    string ServiceType, bool Receiving, string Mode)
{
    public static ScannerState Idle { get; } = new("", "", "", "", "", null, "", false, "");

    public static ScannerState From(ScannerInfo info) => new(
        info.System?.Name ?? "", info.Department?.Name ?? "", info.ChannelLabel, info.Frequency.Trim(), info.Tgid,
        Activity.UnitIdParser.FromInfo(info), info.ServiceType, info.IsReceiving, info.Mode);

    public static ScannerState From(Hit hit, bool receiving) => new(
        hit.System, hit.Department, hit.Channel, hit.Frequency.Trim(), hit.Tgid, hit.UnitId, hit.ServiceType, receiving, "");
}

/// <summary>One MQTT message to publish.</summary>
public sealed record MqttMessage(string Topic, string Payload, bool Retain);

/// <summary>
/// Pure builders for SDS Studio's MQTT topics and payloads, including Home Assistant MQTT discovery
/// (https://www.home-assistant.io/integrations/mqtt/ — "Discovery topic":
/// <c>&lt;discovery_prefix&gt;/&lt;component&gt;/[&lt;node_id&gt;/]&lt;object_id&gt;/config</c>; ids limited to
/// <c>[a-zA-Z0-9_-]</c>; best practice object_id = unique_id; an empty retained payload deletes the entity).
/// </summary>
public static partial class MqttPayloads
{
    public const string Online = "online";
    public const string Offline = "offline";
    public const string ConfigSuffix = "config";
    public const string OriginName = "SDS Studio";
    public const string Manufacturer = "Uniden";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    [GeneratedRegex("[^a-zA-Z0-9_-]")]
    private static partial Regex UnsafeId();

    /// <summary>Makes a string safe for an MQTT topic level / HA id: anything outside [a-zA-Z0-9_-] becomes '_'.</summary>
    public static string SafeId(string s)
    {
        var id = UnsafeId().Replace(s.Trim(), "_");
        return id.Length == 0 ? "scanner" : id;
    }

    public static string Root(MqttOptions o) => $"{o.BaseTopic.Trim('/')}/{SafeId(o.ScannerId)}";
    public static string StateTopic(MqttOptions o) => Root(o) + "/state";
    public static string HitTopic(MqttOptions o) => Root(o) + "/hit";
    public static string AlertTopic(MqttOptions o) => Root(o) + "/alert";
    public static string AvailabilityTopic(MqttOptions o) => Root(o) + "/availability";

    public static MqttMessage Availability(MqttOptions o, bool online) => new(AvailabilityTopic(o), online ? Online : Offline, true);

    public static MqttMessage State(MqttOptions o, ScannerState s) => new(StateTopic(o), JsonSerializer.Serialize(new
    {
        system = s.System,
        department = s.Department,
        channel = s.Channel,
        frequency = s.Frequency,
        tgid = s.Tgid,
        unit_id = s.UnitId,
        service_type = s.ServiceType,
        receiving = s.Receiving,
        mode = s.Mode,
    }, Json), true);

    public static MqttMessage HitEvent(MqttOptions o, Hit h) => new(HitTopic(o), JsonSerializer.Serialize(HitObject(h), Json), false);

    public static MqttMessage AlertEvent(MqttOptions o, AlertEvent a) => new(AlertTopic(o), JsonSerializer.Serialize(new
    {
        rule = a.Rule.Name,
        rule_id = a.Rule.Id,
        trigger = a.Trigger.ToString(),
        title = a.Title,
        message = a.Body,
        priority = a.Rule.Priority,
        hit = HitObject(a.Hit),
    }, Json), false);

    private static object HitObject(Hit h) => new
    {
        start = h.Start.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture),
        end = h.End.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture),
        duration = Math.Round(h.Duration.TotalSeconds, 1),
        favorites_list = h.FavoritesList,
        system = h.System,
        department = h.Department,
        channel = h.Channel,
        frequency = h.Frequency.Trim(),
        tgid = h.Tgid,
        unit_id = h.UnitId,
        service_type = h.ServiceType,
        scanner = h.ScannerName,
    };

    /// <summary>The entities SDS Studio creates in Home Assistant: (component, key, friendly name, icon).</summary>
    public static IReadOnlyList<(string Component, string Key, string Name, string Icon)> Entities { get; } = new[]
    {
        ("binary_sensor", "receiving", "Receiving", "mdi:radio-tower"),
        ("sensor", "system", "System", "mdi:sitemap"),
        ("sensor", "department", "Department", "mdi:folder-outline"),
        ("sensor", "channel", "Channel", "mdi:radio"),
        ("sensor", "frequency", "Frequency", "mdi:sine-wave"),
        ("sensor", "tgid", "Talkgroup ID", "mdi:pound"),
        ("sensor", "unit_id", "Unit ID", "mdi:account-voice"),
        ("sensor", "service_type", "Service type", "mdi:shape-outline"),
        ("sensor", "last_hit", "Last hit", "mdi:history"),
    };

    public static string UniqueId(MqttOptions o, string key) => $"sdsstudio_{SafeId(o.ScannerId)}_{key}";

    public static string DiscoveryTopic(MqttOptions o, string component, string key) =>
        $"{o.DiscoveryPrefix.Trim('/')}/{component}/{UniqueId(o, key)}/{ConfigSuffix}";

    /// <summary>Retained discovery config messages, one per entity.</summary>
    public static IReadOnlyList<MqttMessage> Discovery(MqttOptions o, string? softwareVersion = null)
    {
        var list = new List<MqttMessage>();
        foreach (var (component, key, name, icon) in Entities)
        {
            var cfg = new JsonObject
            {
                ["name"] = name,
                ["unique_id"] = UniqueId(o, key),
                ["icon"] = icon,
                ["availability_topic"] = AvailabilityTopic(o),
                ["payload_available"] = Online,
                ["payload_not_available"] = Offline,
            };
            if (key == "last_hit")
            {
                cfg["state_topic"] = HitTopic(o);
                cfg["value_template"] = "{{ value_json.channel }}";
                cfg["json_attributes_topic"] = HitTopic(o);
            }
            else
            {
                cfg["state_topic"] = StateTopic(o);
                cfg["value_template"] = component == "binary_sensor"
                    ? "{{ 'ON' if value_json.receiving else 'OFF' }}"
                    : $"{{{{ value_json.{key} if value_json.{key} is not none else '' }}}}";
                if (component == "binary_sensor")
                {
                    cfg["payload_on"] = "ON";
                    cfg["payload_off"] = "OFF";
                }
            }
            var device = new JsonObject
            {
                ["identifiers"] = new JsonArray($"sdsstudio_{SafeId(o.ScannerId)}"),
                ["name"] = o.ScannerName,
                ["manufacturer"] = Manufacturer,
            };
            if (!string.IsNullOrWhiteSpace(o.Model)) device["model"] = o.Model;
            cfg["device"] = device;
            var origin = new JsonObject { ["name"] = OriginName };
            if (!string.IsNullOrWhiteSpace(softwareVersion)) origin["sw_version"] = softwareVersion;
            cfg["origin"] = origin;
            list.Add(new MqttMessage(DiscoveryTopic(o, component, key), cfg.ToJsonString(), true));
        }
        return list;
    }

    /// <summary>Empty retained payloads that make Home Assistant delete the entities again.</summary>
    public static IReadOnlyList<MqttMessage> RemoveDiscovery(MqttOptions o) =>
        Entities.Select(e => new MqttMessage(DiscoveryTopic(o, e.Component, e.Key), "", true)).ToList();
}

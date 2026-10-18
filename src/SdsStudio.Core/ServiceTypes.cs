namespace SdsStudio.Core;

/// <summary>FuncTagId → Service Type, from the "Service Type" sheet of the SDS File Specification.</summary>
public static class ServiceTypes
{
    public static readonly IReadOnlyDictionary<int, string> All = new Dictionary<int, string>
    {
        [1] = "Multi-Dispatch", [2] = "Law Dispatch", [3] = "Fire Dispatch", [4] = "EMS Dispatch",
        [6] = "Multi-Tac", [7] = "Law Tac", [8] = "Fire-Tac", [9] = "EMS-Tac", [11] = "Interop",
        [12] = "Hospital", [13] = "Ham", [14] = "Public Works", [15] = "Aircraft", [16] = "Federal",
        [17] = "Business", [20] = "Railroad", [21] = "Other", [22] = "Multi-Talk", [23] = "Law Talk",
        [24] = "Fire-Talk", [25] = "EMS-Talk", [26] = "Transportation", [29] = "Emergency Ops",
        [30] = "Military", [31] = "Media", [32] = "Schools", [33] = "Security", [34] = "Utilities",
        [37] = "Corrections",
        [208] = "Custom 1", [209] = "Custom 2", [210] = "Custom 3", [211] = "Custom 4", [212] = "Custom 5",
        [213] = "Custom 6", [214] = "Custom 7", [215] = "Custom 8", [216] = "Racing Officials", [217] = "Racing Teams",
    };

    public const int Other = 21;

    public static string NameOf(string funcTagId) =>
        int.TryParse(funcTagId, out var id) && All.TryGetValue(id, out var n) ? n : funcTagId;

    public static bool IsValidId(string funcTagId) =>
        int.TryParse(funcTagId, out var id) && ((id >= 1 && id <= 37) || (id >= 208 && id <= 218));

    public static string? IdOf(string name)
    {
        if (int.TryParse(name, out var n) && IsValidId(name)) return n.ToString();
        var hit = All.FirstOrDefault(kv => string.Equals(kv.Value, name.Trim(), StringComparison.OrdinalIgnoreCase));
        return hit.Value is null ? null : hit.Key.ToString();
    }
}

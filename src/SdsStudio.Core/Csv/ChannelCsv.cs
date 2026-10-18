using System.Text;
using SdsStudio.Core.Favorites;
using SdsStudio.Core.Validation;

namespace SdsStudio.Core.Csv;

/// <summary>
/// Spreadsheet-friendly import/export of conventional channels and talkgroups.
/// One row per channel; System/Department columns rebuild the hierarchy on import.
/// </summary>
public static class ChannelCsv
{
    public static readonly string[] Header =
    {
        "Type", "System", "SystemType", "Department", "Name", "Frequency", "TGID", "Modulation",
        "Tone", "ServiceType", "Delay", "Avoid", "NumberTag", "Priority",
    };

    public static string Export(FavoritesList list)
    {
        var sb = new StringBuilder();
        WriteRow(sb, Header);
        foreach (var (s, g, c) in list.AllChannels())
            WriteRow(sb, new[]
            {
                "Conventional", s.Name, "Conventional", g.Name, c.Name, c.FrequencyMHz, "", c.Modulation,
                c.AudioOption, c.ServiceType, c.Delay, c.Avoid ? "On" : "Off", c.NumberTag, c.Priority ? "On" : "Off",
            });
        foreach (var (s, g, t) in list.AllTalkgroups())
            WriteRow(sb, new[]
            {
                "Talkgroup", s.Name, s.SystemType, g.Name, t.Name, "", t.Tgid, t.AudioType,
                "", t.ServiceType, t.Delay, t.Avoid ? "On" : "Off", t.NumberTag, t.Priority ? "On" : "Off",
            });
        return sb.ToString();
    }

    public sealed record ImportResult(int Added, IReadOnlyList<string> Errors);

    /// <summary>
    /// Adds rows to the list, creating systems and departments by name as needed.
    /// Talkgroup rows are added only to trunked systems that already exist (sites can't come from CSV).
    /// </summary>
    public static ImportResult Import(FavoritesList list, string csv)
    {
        var rows = Parse(csv).ToList();
        var errors = new List<string>();
        if (rows.Count == 0) return new(0, errors);
        var col = rows[0].Select((h, i) => (h.Trim(), i)).ToDictionary(x => x.Item1, x => x.i, StringComparer.OrdinalIgnoreCase);
        string Get(string[] r, string name) => col.TryGetValue(name, out var i) && i < r.Length ? r[i].Trim() : "";

        int added = 0;
        for (int n = 1; n < rows.Count; n++)
        {
            var r = rows[n];
            if (r.All(string.IsNullOrWhiteSpace)) continue;
            var line = n + 1;
            var type = Get(r, "Type");
            var sysName = Get(r, "System");
            var deptName = Get(r, "Department");
            if (sysName.Length == 0 || deptName.Length == 0) { errors.Add($"Line {line}: System and Department are required."); continue; }

            ChannelNode node;
            if (type.Equals("Talkgroup", StringComparison.OrdinalIgnoreCase) || (type.Length == 0 && Get(r, "TGID").Length > 0))
            {
                var ts = list.TrunkSystems.FirstOrDefault(s => s.Name == sysName);
                if (ts is null) { errors.Add($"Line {line}: trunked system '{sysName}' must already exist in the list."); continue; }
                var g = ts.Groups.FirstOrDefault(x => x.Name == deptName) ?? ts.AddGroup(deptName);
                var t = g.AddTalkgroup(Get(r, "Name"), Get(r, "TGID"));
                var at = Get(r, "Modulation");
                if (at.Length > 0) t.AudioType = at.ToUpperInvariant();
                node = t;
            }
            else
            {
                if (!Frequency.TryParseUserInput(Get(r, "Frequency"), out var hz)) { errors.Add($"Line {line}: bad frequency '{Get(r, "Frequency")}'."); continue; }
                var cs = list.ConventionalSystems.FirstOrDefault(s => s.Name == sysName) ?? list.AddConventionalSystem(sysName);
                var g = cs.Groups.FirstOrDefault(x => x.Name == deptName) ?? cs.AddGroup(deptName);
                var mod = Get(r, "Modulation");
                var c = g.AddChannel(Get(r, "Name"), hz, mod.Length > 0 ? mod.ToUpperInvariant() : "AUTO");
                c.AudioOption = AudioOption.FromUserInput(Get(r, "Tone"));
                node = c;
            }

            var svc = Get(r, "ServiceType");
            if (svc.Length > 0)
            {
                var id = ServiceTypes.IdOf(svc);
                if (id is null) errors.Add($"Line {line}: unknown service type '{svc}', left as Other.");
                else node.FuncTagId = id;
            }
            if (Get(r, "Delay") is { Length: > 0 } d) node.Delay = d;
            if (Get(r, "Avoid") is { Length: > 0 } a) node.Avoid = a.Equals("On", StringComparison.OrdinalIgnoreCase) || a.Equals("Yes", StringComparison.OrdinalIgnoreCase);
            if (Get(r, "NumberTag") is { Length: > 0 } nt) node.NumberTag = nt;
            if (Get(r, "Priority") is { Length: > 0 } p) node.Priority = p.Equals("On", StringComparison.OrdinalIgnoreCase) || p.Equals("Yes", StringComparison.OrdinalIgnoreCase);
            added++;
        }
        return new(added, errors);
    }

    private static void WriteRow(StringBuilder sb, IEnumerable<string> cells)
    {
        sb.AppendJoin(',', cells.Select(c => c.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0 ? "\"" + c.Replace("\"", "\"\"") + "\"" : c));
        sb.Append("\r\n");
    }

    /// <summary>RFC 4180 reader (quoted fields, doubled quotes, embedded newlines).</summary>
    public static IEnumerable<string[]> Parse(string text)
    {
        var row = new List<string>();
        var cell = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];
            if (quoted)
            {
                if (ch == '"' && i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                else if (ch == '"') quoted = false;
                else cell.Append(ch);
            }
            else if (ch == '"') quoted = true;
            else if (ch == ',') { row.Add(cell.ToString()); cell.Clear(); }
            else if (ch == '\n' || ch == '\r')
            {
                if (ch == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                row.Add(cell.ToString()); cell.Clear();
                yield return row.ToArray(); row.Clear();
            }
            else cell.Append(ch);
        }
        if (cell.Length > 0 || row.Count > 0) { row.Add(cell.ToString()); yield return row.ToArray(); }
    }
}

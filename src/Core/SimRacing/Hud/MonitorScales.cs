using Core.Config;

namespace Core.SimRacing.Hud;

internal static class MonitorScales
{
    public static int Of(IReadOnlyDictionary<string, int>? scales, string id) =>
        scales is not null && scales.TryGetValue(id, out int pct) ? Math.Clamp(pct, RaceHudSettings.MinMonitorScale, RaceHudSettings.MaxMonitorScale) : 100;

    public static IReadOnlyList<HudMonitor> Apply(IReadOnlyList<HudMonitor> monitors, IReadOnlyDictionary<string, int>? scales)
    {
        if (scales is null || scales.Count == 0) return monitors;
        var list = new List<HudMonitor>(monitors.Count);
        foreach (var m in monitors)
        {
            int pct = Of(scales, m.Id);
            list.Add(pct == 100 ? m : m with { Scale = m.Scale * pct / 100f });
        }
        return list;
    }

    public static void Set(Dictionary<string, int> scales, string id, int pct)
    {
        pct = Math.Clamp(pct, RaceHudSettings.MinMonitorScale, RaceHudSettings.MaxMonitorScale);
        if (pct == 100) scales.Remove(id);
        else scales[id] = pct;
    }

    public static Dictionary<string, int> Clean(Dictionary<string, int>? scales)
    {
        var clean = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var (id, pct) in scales ?? new())
            if (!string.IsNullOrWhiteSpace(id) && pct != 100) Set(clean, id.Trim(), pct);
        return clean;
    }
}

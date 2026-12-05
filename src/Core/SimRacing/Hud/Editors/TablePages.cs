namespace Core.SimRacing.Hud.Editors;

internal static class TablePages
{
    public const string Shows = "What it shows", Look = "Look", Warnings = "Warnings", More = "More";

    public static HudGroup[] Arrange(IEnumerable<HudGroup> groups, params (string Id, string Page, bool Open)[] order)
    {
        var byId = groups.ToDictionary(g => g.Id, StringComparer.Ordinal);
        var result = new List<HudGroup>();
        foreach (var (id, page, open) in order)
            if (byId.Remove(id, out var g)) result.Add(g with { Page = page, Open = open });
        foreach (var rest in byId.Values) result.Add(rest with { Page = More, Open = false });
        return result.ToArray();
    }
}

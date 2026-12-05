using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using Core.Config;

namespace Core.SimRacing.Hud.Widgets;

internal static class CreatorGrid
{
    public static readonly int[] Sizes = { 0, 2, 4, 5, 8, 10, 16, 20 };

    public static int Known(int size)
    {
        foreach (var s in Sizes)
            if (s == size) return size;
        return 4;
    }

    public static int LineEvery(int grid, double zoom, double fewest = 6)
    {
        if (grid <= 0 || zoom <= 0) return 0;
        int every = 1;
        while (grid * zoom * every < fewest && every < 64) every *= 2;
        return every;
    }
}

internal static class CreatorGroups
{
    public static string NewId() => "g" + Guid.NewGuid().ToString("N")[..6];

    public static void Tidy(List<HudWidgetConfig> parts)
    {
        foreach (var part in parts)
        {
            if (part.Group is null) continue;
            int members = 0;
            foreach (var other in parts)
                if (other.Group == part.Group) members++;
            if (members < 2) part.Group = null;
        }
    }

    public static List<string> Members(IReadOnlyList<HudWidgetConfig> parts, HudWidgetConfig part)
    {
        var ids = new List<string>();
        if (part.Group is null)
        {
            ids.Add(part.Id);
            return ids;
        }
        foreach (var p in parts)
            if (p.Group == part.Group) ids.Add(p.Id);
        return ids;
    }

    public static int Number(IReadOnlyList<HudWidgetConfig> parts, string? group)
    {
        if (group is null) return 0;
        var seen = new List<string>();
        foreach (var p in parts)
        {
            if (p.Group is null || seen.Contains(p.Group)) continue;
            seen.Add(p.Group);
            if (p.Group == group) return seen.Count;
        }
        return 0;
    }

    public static void Join(IEnumerable<HudWidgetConfig> parts)
    {
        string id = NewId();
        foreach (var p in parts) p.Group = id;
    }

    public static void Leave(IReadOnlyList<HudWidgetConfig> all, IEnumerable<HudWidgetConfig> picked)
    {
        var groups = picked.Select(p => p.Group).OfType<string>().ToHashSet();
        foreach (var p in all)
            if (p.Group is not null && groups.Contains(p.Group)) p.Group = null;
    }

    public static void Renumber(IEnumerable<HudWidgetConfig> copies)
    {
        var map = new Dictionary<string, string>();
        foreach (var p in copies)
        {
            if (p.Group is null) continue;
            if (!map.TryGetValue(p.Group, out var id)) map[p.Group] = id = NewId();
            p.Group = id;
        }
    }
}

internal static class CreatorMirror
{
    private static readonly (string Key, string A, string B)[] Swaps =
    {
        ("align", "left", "right"),
        ("dir", "left", "right"),
        ("slant", "up", "down"),
    };

    public static void Flip(HudWidgetConfig part, double axis)
    {
        part.X = Math.Clamp(2 * axis - part.X - part.W, 0, Math.Max(0, 1 - part.W));
        FlipLook(part);
    }

    public static void FlipLook(HudWidgetConfig part)
    {
        var def = HudCatalog.Find(part.Kind);
        foreach (var (key, a, b) in Swaps)
        {
            if (def?.Option(key) is not { } option) continue;
            string now = part.Options.TryGetValue(key, out var v) ? v : option.Default;
            string? to = now == a ? b : now == b ? a : null;
            if (to is null) continue;
            if (to == option.Default) part.Options.Remove(key); else part.Options[key] = to;
        }
        if (def?.Option("mirror") is { Kind: HudOptionKind.Bool } mirror)
        {
            bool on = part.Options.TryGetValue("mirror", out var m) ? m == "true" : mirror.Default == "true";
            string to = on ? "false" : "true";
            if (to == mirror.Default) part.Options.Remove("mirror"); else part.Options["mirror"] = to;
        }
        if (def?.Option("start") is { Kind: HudOptionKind.Int } start && def.Option("end") is { Kind: HudOptionKind.Int } end)
        {
            int s = Read(part, start), e = Read(part, end);
            Write(part, start, -e);
            Write(part, end, -s);
        }
        part.ResizeWith = part.ResizeWith switch { "right" => null, null or "none" => "right", "br" => "bottom", "bottom" => "br", _ => part.ResizeWith };
    }

    private static int Read(HudWidgetConfig part, HudOption o) =>
        int.TryParse(part.Options.TryGetValue(o.Key, out var v) ? v : o.Default, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) ? i : 0;

    private static void Write(HudWidgetConfig part, HudOption o, int value)
    {
        string text = Math.Clamp(value, (int)o.Min, (int)o.Max).ToString(CultureInfo.InvariantCulture);
        if (text == o.Default) part.Options.Remove(o.Key); else part.Options[o.Key] = text;
    }
}

internal static class CreatorHistory
{
    private static string Name(HudWidgetConfig part) => HudCatalog.Find(part.Kind)?.Name ?? part.Kind;

    private static string Rest(HudWidgetConfig part)
    {
        var copy = part.Copy();
        copy.X = copy.Y = copy.W = copy.H = 0;
        copy.Locked = copy.Hidden = false;
        copy.Group = null;
        return JsonSerializer.Serialize(copy);
    }

    private static string WidgetRest(HudWidgetConfig w)
    {
        var copy = w.Copy();
        copy.Parts = null;
        copy.Name = null;
        copy.W = copy.H = 0;
        return JsonSerializer.Serialize(copy);
    }

    public static string Describe(HudWidgetConfig before, HudWidgetConfig after)
    {
        var a = before.Parts ?? new();
        var b = after.Parts ?? new();
        var added = b.Where(p => a.All(x => x.Id != p.Id)).ToList();
        var removed = a.Where(p => b.All(x => x.Id != p.Id)).ToList();
        if (added.Count > 0 && removed.Count > 0 && removed.Count == a.Count) return "Replaced the parts";
        if (added.Count > 0) return added.Count == 1 ? "Added " + Name(added[0]) : "Added " + Race.RaceFormat.Count(added.Count, "part");
        if (removed.Count > 0) return removed.Count == 1 ? "Removed " + Name(removed[0]) : "Removed " + Race.RaceFormat.Count(removed.Count, "part");
        var moved = new List<HudWidgetConfig>();
        var sized = new List<HudWidgetConfig>();
        var changed = new List<HudWidgetConfig>();
        int locks = 0, unlocks = 0, hides = 0, shows = 0, grouped = 0, ungrouped = 0;
        foreach (var p in b)
        {
            var old = a.First(x => x.Id == p.Id);
            if (old.Locked != p.Locked) { if (p.Locked) locks++; else unlocks++; }
            if (old.Hidden != p.Hidden) { if (p.Hidden) hides++; else shows++; }
            if (old.Group != p.Group) { if (p.Group is null) ungrouped++; else grouped++; }
            if (Rest(old) != Rest(p)) changed.Add(p);
            else if (Math.Abs(old.W - p.W) > 1e-9 || Math.Abs(old.H - p.H) > 1e-9) sized.Add(p);
            else if (Math.Abs(old.X - p.X) > 1e-9 || Math.Abs(old.Y - p.Y) > 1e-9) moved.Add(p);
        }
        if (changed.Count > 0) return changed.Count == 1 ? "Changed " + Name(changed[0]) : "Changed " + Race.RaceFormat.Count(changed.Count, "part");
        if (grouped > 0) return "Grouped " + Race.RaceFormat.Count(grouped, "part");
        if (ungrouped > 0) return "Ungrouped " + Race.RaceFormat.Count(ungrouped, "part");
        if (locks + unlocks > 0) return (locks > 0 ? "Locked " : "Unlocked ") + Race.RaceFormat.Count(locks + unlocks, "part");
        if (hides + shows > 0) return (hides > 0 ? "Hid " : "Showed ") + Race.RaceFormat.Count(hides + shows, "part");
        if (sized.Count > 0) return sized.Count == 1 ? "Resized " + Name(sized[0]) : "Resized " + Race.RaceFormat.Count(sized.Count, "part");
        if (moved.Count > 0) return moved.Count == 1 ? "Moved " + Name(moved[0]) : "Moved " + Race.RaceFormat.Count(moved.Count, "part");
        for (int i = 0; i < b.Count; i++)
            if (a[i].Id != b[i].Id) return "Changed the part order";
        if (before.Name != after.Name) return "Renamed the widget";
        if (Math.Abs(before.W - after.W) > 1e-9 || Math.Abs(before.H - after.H) > 1e-9) return "Resized the widget";
        if (WidgetRest(before) != WidgetRest(after)) return "Changed the widget look";
        return "No change";
    }
}

internal static class CreatorWidgetFile
{
    public const string SharePrefix = "VW1.", Extension = ".vwidget";
    public const string Filter = "Velocita widgets (*.vwidget)|*.vwidget";
    private const string Mark = "velocitaWidget";
    private static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true };

    private static HudWidgetConfig Clean(HudWidgetConfig w)
    {
        var copy = w.Copy();
        copy.Hotkey = null;
        copy.PageHotkey = null;
        return copy;
    }

    public static string Code(HudWidgetConfig w)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(Clean(w));
        using var packed = new MemoryStream();
        using (var zip = new BrotliStream(packed, CompressionLevel.Optimal, true)) zip.Write(json);
        return SharePrefix + Convert.ToBase64String(packed.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    public static string Write(HudWidgetConfig w)
    {
        var doc = new Dictionary<string, object> { [Mark] = 1, ["widget"] = Clean(w) };
        return JsonSerializer.Serialize(doc, Pretty);
    }

    public static string FileName(HudWidgetConfig w)
    {
        string name = string.IsNullOrWhiteSpace(w.Name) ? "My widget" : w.Name.Trim();
        foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, ' ');
        return name.Trim() + Extension;
    }

    public static HudWidgetConfig? Read(string text)
    {
        text = (text ?? "").Trim();
        HudWidgetConfig? w;
        try
        {
            if (text.StartsWith(SharePrefix, StringComparison.Ordinal))
            {
                string b64 = text[SharePrefix.Length..].Replace('-', '+').Replace('_', '/');
                b64 = b64.PadRight(b64.Length + (4 - b64.Length % 4) % 4, '=');
                using var input = new MemoryStream(Convert.FromBase64String(b64));
                using var zip = new BrotliStream(input, CompressionMode.Decompress);
                w = JsonSerializer.Deserialize<HudWidgetConfig>(zip);
            }
            else
            {
                using var doc = JsonDocument.Parse(text);
                if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty(Mark, out _) || !doc.RootElement.TryGetProperty("widget", out var body)) return null;
                w = body.Deserialize<HudWidgetConfig>();
            }
        }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidDataException or IOException or NotSupportedException or InvalidOperationException)
        {
            return null;
        }
        if (w is null || w.Kind != CustomWidget.Kind) return null;
        w.Hotkey = null;
        w.PageHotkey = null;
        w.Parts = (w.Parts ?? new()).Where(p => p is not null && HudCatalog.Find(p.Kind) is not null && CustomWidget.CanHold(p.Kind)).Take(HudWidgetConfig.MaxParts).ToList();
        foreach (var p in w.Parts) p.Id = HudWidgetConfig.NewId(p.Kind);
        CreatorGroups.Renumber(w.Parts);
        w.Clamp();
        return w;
    }
}

internal static class CreatorPictures
{
    public const int Most = 8;

    public static readonly string[] FileKeys = Enumerable.Range(1, Most).Select(i => CreatorFields.FileKey + i.ToString(CultureInfo.InvariantCulture)).ToArray();
    public static readonly string[] FromKeys = Enumerable.Range(1, Most).Select(i => "at" + i.ToString(CultureInfo.InvariantCulture)).ToArray();

    public static int Pick(double? value, ReadOnlySpan<double> from, ReadOnlySpan<bool> has)
    {
        if (value is not { } x || !double.IsFinite(x)) return 0;
        int best = 0;
        double bestAt = double.NegativeInfinity;
        for (int i = 0; i < from.Length; i++)
        {
            if (i < has.Length && !has[i]) continue;
            if (from[i] <= x + 1e-9 && from[i] >= bestAt)
            {
                bestAt = from[i];
                best = i + 1;
            }
        }
        return best;
    }
}

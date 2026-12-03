using Core.SimRacing.Telemetry;

namespace Core.SimRacing.Race;

internal enum LeagueTier { None, Pro, Am, Gold, Silver, Bronze, Unrated }

internal readonly record struct TierModes(bool ProAm, bool Medals)
{
    public static readonly TierModes All = new(true, true);

    public bool Any => ProAm || Medals;
}

internal sealed class LeagueClasses
{
    public readonly HashSet<int> Pro = new(), Medal = new();

    public bool Active(TierModes modes) => (modes.ProAm && Pro.Count > 0) || (modes.Medals && Medal.Count > 0);
}

internal static class ProAm
{
    public const string Prefix = "PRO ";

    public static bool IsPro(string? name) =>
        name is { Length: > 4 } n && n.StartsWith(Prefix, StringComparison.Ordinal) && !char.IsWhiteSpace(n[Prefix.Length]);

    public static LeagueTier Medal(string? name)
    {
        if (name is not { Length: > 3 } n || n[0] != '[' || n[2] != ']') return LeagueTier.None;
        int rest = 3;
        while (rest < n.Length && char.IsWhiteSpace(n[rest])) rest++;
        if (rest >= n.Length) return LeagueTier.None;
        return char.ToLowerInvariant(n[1]) switch
        {
            'g' => LeagueTier.Gold,
            's' => LeagueTier.Silver,
            'b' => LeagueTier.Bronze,
            _ => LeagueTier.None,
        };
    }

    public static string Strip(string name)
    {
        if (IsPro(name)) return name[Prefix.Length..];
        if (Medal(name) == LeagueTier.None) return name;
        int rest = 3;
        while (char.IsWhiteSpace(name[rest])) rest++;
        return name[rest..];
    }

    public static LeagueClasses Classes(SessionInfo session)
    {
        var classes = new LeagueClasses();
        foreach (var d in session.Drivers)
        {
            if (!d.Races) continue;
            if (IsPro(d.Name)) classes.Pro.Add(d.ClassId);
            else if (Medal(d.Name) != LeagueTier.None) classes.Medal.Add(d.ClassId);
        }
        return classes;
    }

    public static LeagueTier TierOf(SessionInfo session, DriverEntry d, TierModes modes)
    {
        var classes = session.League;
        if (modes.Medals && classes.Medal.Contains(d.ClassId)) return Medal(d.Name) is var m && m != LeagueTier.None ? m : LeagueTier.Unrated;
        if (modes.ProAm && classes.Pro.Contains(d.ClassId)) return IsPro(d.Name) ? LeagueTier.Pro : LeagueTier.Am;
        return LeagueTier.None;
    }

    public static LeagueTier TierOf(SessionInfo session, int car, TierModes modes) =>
        session.ByCar.TryGetValue(car, out var d) ? TierOf(session, d, modes) : LeagueTier.None;

    public static int Rank(LeagueTier tier) => tier switch
    {
        LeagueTier.Am or LeagueTier.Silver => 1,
        LeagueTier.Bronze => 2,
        LeagueTier.Unrated => 3,
        _ => 0,
    };

    public static string Tier(LeagueTier tier) => tier switch
    {
        LeagueTier.Pro => "PRO",
        LeagueTier.Am => "AM",
        LeagueTier.Gold => "GOLD",
        LeagueTier.Silver => "SILVER",
        LeagueTier.Bronze => "BRONZE",
        LeagueTier.Unrated => "UNRATED",
        _ => "",
    };

    public static string Short(LeagueTier tier) => tier switch
    {
        LeagueTier.Gold => "G",
        LeagueTier.Silver => "S",
        LeagueTier.Bronze => "B",
        _ => Tier(tier),
    };

    public static int TierPosition(SessionInfo session, int me, int myClassPos, int[] classPositions)
    {
        if (myClassPos <= 0 || !session.ByCar.TryGetValue(me, out var mine)) return 0;
        var tier = TierOf(session, mine, TierModes.All);
        if (tier == LeagueTier.None) return 0;
        bool known = false;
        int n = 1;
        var drivers = session.Drivers;
        for (int i = 0; i < drivers.Count; i++)
        {
            var d = drivers[i];
            if (d.CarIdx == me || (uint)d.CarIdx >= (uint)classPositions.Length || d.ClassId != mine.ClassId) continue;
            int p = classPositions[d.CarIdx];
            if (p <= 0) continue;
            known = true;
            if (TierOf(session, d, TierModes.All) == tier && p < myClassPos) n++;
        }
        return known ? n : 0;
    }

    public static int TierPosition(SessionInfo session, int me, int myClassPos, IReadOnlyList<ResultEntry> results)
    {
        if (myClassPos <= 0 || !session.ByCar.TryGetValue(me, out var mine)) return 0;
        var tier = TierOf(session, mine, TierModes.All);
        if (tier == LeagueTier.None) return 0;
        bool known = false;
        int n = 1;
        for (int i = 0; i < results.Count; i++)
        {
            var r = results[i];
            if (r.CarIdx == me || r.ClassPosition <= 0 || !session.ByCar.TryGetValue(r.CarIdx, out var d) || d.ClassId != mine.ClassId) continue;
            known = true;
            if (TierOf(session, d, TierModes.All) == tier && r.ClassPosition < myClassPos) n++;
        }
        return known ? n : 0;
    }

    public static int TierPosition(SessionInfo session, int me, int myClassPos, IReadOnlyDictionary<int, int> classPositions)
    {
        if (myClassPos <= 0 || !session.ByCar.TryGetValue(me, out var mine)) return 0;
        var tier = TierOf(session, mine, TierModes.All);
        if (tier == LeagueTier.None) return 0;
        bool known = false;
        int n = 1;
        foreach (var (car, p) in classPositions)
        {
            if (car == me || p <= 0 || !session.ByCar.TryGetValue(car, out var d) || d.ClassId != mine.ClassId) continue;
            known = true;
            if (TierOf(session, d, TierModes.All) == tier && p < myClassPos) n++;
        }
        return known ? n : 0;
    }

    public static int[] Positions(IReadOnlyList<StandingRow> standings, SessionInfo session, TierModes modes, int[] into, Dictionary<(int Class, LeagueTier Tier), int> counts)
    {
        Array.Clear(into);
        counts.Clear();
        foreach (var s in standings)
        {
            if ((uint)s.CarIdx >= (uint)into.Length || !session.ByCar.TryGetValue(s.CarIdx, out var d)) continue;
            var key = (d.ClassId, TierOf(session, d, modes));
            int n = counts.GetValueOrDefault(key) + 1;
            counts[key] = n;
            into[s.CarIdx] = n;
        }
        return into;
    }
}

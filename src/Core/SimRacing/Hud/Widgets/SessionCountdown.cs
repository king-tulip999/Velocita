using Core.SimRacing.Race;
using Core.SimRacing.Telemetry;

namespace Core.SimRacing.Hud.Widgets;

internal static class SessionCountdown
{
    public const double LongestCountdown = 86400;

    public static bool RaceLater(SessionInfo info, int current)
    {
        var list = info.Sessions;
        for (int i = 0; i < list.Count; i++)
            if (list[i].Number > current && list[i].Kind == SessionKind.Race) return true;
        return false;
    }

    public static (string Label, string Value) Of(SessionKind kind, SessionPhase phase, double? remain, bool raceLater)
    {
        bool timed = remain is { } r && r >= 0 && r < LongestCountdown;
        if (kind == SessionKind.Race)
            return phase switch
            {
                SessionPhase.GetInCar => ("Get in car", timed ? RaceFormat.Clock(remain) : RaceFormat.Missing),
                SessionPhase.Warmup => ("Race start", "Warm-up"),
                SessionPhase.ParadeLaps => ("Race start", "Pace laps"),
                SessionPhase.Invalid => ("Race start", RaceFormat.Missing),
                _ => ("Race start", "Started"),
            };
        if (raceLater) return ("Race session in", timed ? RaceFormat.Clock(remain) : RaceFormat.Missing);
        return ("Race start", "No race next");
    }
}

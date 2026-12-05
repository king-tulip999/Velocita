using Core.SessionStats;
using Core.SimRacing.Coach;
using Core.SimRacing.Telemetry;
using Core.SimRacing.TrackMaps;

namespace Core.SimRacing.Hud.Widgets;

internal sealed class MapBrakeMarks
{
    private const double SampleDrop = 0.25;

    public static HudOption On { get; } = HudOption.Bool("brakeMarks", "Braking points", false, "A mark across the track where you started braking on your best lap. Needs Session Stats and 3 clean laps in this car and track");
    public static HudOption Color { get; } = HudOption.Color("brakeColor", "Braking point color", "Until one is picked, red");

    private object? _from;
    private double[] _marks = Array.Empty<double>();

    public static System.Drawing.Color Ink(HudPainter p, HudOptions o) => p.P.Night ? p.P.Danger : o.ColorOf("brakeColor") ?? p.P.Danger;

    public double[] Get(HudPainter p, TelemetryFrame f, TrackMap map)
    {
        if (p.IsPreview || f.Simulated)
        {
            if (!ReferenceEquals(_from, map))
            {
                _from = map;
                _marks = FromProfile(SpeedProfile.FromBends(FlatMapShape.Bends(map, f.Session.TrackLengthKm)), SampleDrop);
            }
            return _marks;
        }
        var live = CoachLive.Shared;
        live.Update(f);
        if (live.Plan?.Best is not { } best)
        {
            _from = null;
            return _marks = Array.Empty<double>();
        }
        if (!ReferenceEquals(_from, best))
        {
            _from = best;
            _marks = FromTrace(best);
        }
        return _marks;
    }

    internal static double[] FromTrace(LapTrace lap)
    {
        if (lap.LengthM <= 0 || lap[TraceChannel.Brake] is not { } brake) return Array.Empty<double>();
        var onsets = LapReplay.Onsets(brake, lap.StepM, CoachPlan.BrakeOn, CoachPlan.BrakeOff, CoachPlan.BrakeQuietM);
        var marks = new double[onsets.Count];
        for (int i = 0; i < marks.Length; i++) marks[i] = Math.Clamp(onsets[i] / lap.LengthM, 0, 1);
        return marks;
    }

    internal static double[] FromProfile(float[] profile, double drop)
    {
        int n = profile.Length;
        if (n < 8) return Array.Empty<double>();
        int reach = Math.Max(2, n / 12), apart = Math.Max(1, n / 40);
        var found = new List<double>();
        int last = -n;
        for (int i = 0; i < n; i++)
        {
            float here = profile[i], before = profile[(i - 1 + n) % n], after = profile[(i + 1) % n];
            if (here < before || here <= after) continue;
            float lowest = here;
            for (int k = 1; k <= reach; k++) lowest = Math.Min(lowest, profile[(i + k) % n]);
            if (here - lowest < drop || i - last < apart) continue;
            found.Add((i + 0.5) / n);
            last = i;
        }
        return found.ToArray();
    }
}

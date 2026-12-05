using System.Drawing;
using Core.SimRacing.Race;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class TimingWidget
{
    public const string SlowSectorsKey = "slowSectors", SectorBestKey = "sectorBest", SectorFasterKey = "sectorFaster", SectorSlowerKey = "sectorSlower", SectorFlashKey = "sectorFlash";
    public const int SectorWasBest = 0, SectorWasFaster = 1, SectorWasSlower = 2;
    private const double SectorFlashSeconds = 1.4;

    private Color _secBest, _secFaster, _secSlower, _miniSlower;
    private double _sectorNow, _sectorFlashAt = double.NegativeInfinity;
    private int _sectorFlashKind = SectorWasFaster, _flashLapCount = -1, _flashDoneCount = -1;

    private bool SectorFlashing => _sectorNow - _sectorFlashAt < SectorFlashSeconds;

    private void UseSectorColors(HudPainter p, HudView v)
    {
        bool night = p.P.Night;
        _secBest = !night && v.Options.ColorOf(SectorBestKey) is { } best ? best : p.P.Fastest;
        _secFaster = !night && v.Options.ColorOf(SectorFasterKey) is { } faster ? faster : p.P.Good;
        var own = night ? null : v.Options.ColorOf(SectorSlowerKey);
        _secSlower = own ?? (v.Options.Choice(SlowSectorsKey) == "yellow" ? p.P.Warn : p.P.Danger);
        _miniSlower = own ?? p.P.Warn;
    }

    private Color SectorColorOf(int kind) => kind switch { SectorWasBest => _secBest, SectorWasFaster => _secFaster, _ => _secSlower };

    internal static int SectorKind(double time, double? best, double? reference) =>
        best is null || time <= best.Value + 0.0005 ? SectorWasBest : reference is { } r && time < r ? SectorWasFaster : SectorWasSlower;

    private static int DoneCount(IReadOnlyList<double?> current)
    {
        int n = 0;
        for (int i = 0; i < current.Count; i++) if (current[i] is not null) n++;
        return n;
    }

    private void TrackSectorFlash(HudView v)
    {
        _sectorNow = v.Now;
        if (!v.Options.Bool(SectorFlashKey)) { _flashLapCount = -1; return; }
        var tracker = v.Race.Laps;
        var laps = tracker.Laps;
        int done = DoneCount(tracker.CurrentSectors);
        if (_flashLapCount < 0 || laps.Count < _flashLapCount)
        {
            _flashLapCount = laps.Count;
            _flashDoneCount = done;
            return;
        }
        int crossed = -1;
        double? time = null;
        if (laps.Count > _flashLapCount && laps[^1].Sectors is { Count: > 0 } last)
        {
            crossed = last.Count - 1;
            time = last[crossed];
        }
        else if (laps.Count == _flashLapCount && done > _flashDoneCount)
        {
            var current = tracker.CurrentSectors;
            for (int i = current.Count - 1; i >= 0; i--)
                if (current[i] is { } t) { crossed = i; time = t; break; }
        }
        _flashLapCount = laps.Count;
        _flashDoneCount = done;
        if (crossed < 0 || time is not { } x) return;
        int n = Math.Max(tracker.SectorCount, crossed + 1);
        var best = LapMath.BestSectors(laps, n);
        var reference = SectorsOf(BestLap(laps), n);
        _sectorFlashKind = SectorKind(x, crossed < best.Length ? best[crossed] : null, crossed < reference.Length ? reference[crossed] : null);
        _sectorFlashAt = v.Now;
    }

    private void SectorFlash(HudPainter p, HudView v, RectangleF box)
    {
        if (!v.Options.Bool(SectorFlashKey) || box.Width < 4 || box.Height < 4) return;
        double age = v.Now - _sectorFlashAt;
        if (p.IsPreview && (age < 0 || age >= SectorFlashSeconds)) age = v.Now % (SectorFlashSeconds * 3);
        float strength;
        if (age < 0 || age >= SectorFlashSeconds) return;
        else strength = p.NoFlash ? 0.8f : (float)(1 - age / SectorFlashSeconds);
        if (p.P.Night) strength *= 0.6f;
        var c = SectorColorOf(_sectorFlashKind);
        float k = p.Density, radius = p.Look.Corner;
        p.Fill(box, HudPalette.Alpha(c, (int)(40 * strength)), radius);
        p.Outline(box.Inflated(-1.5f * k, -1.5f * k), HudPalette.Alpha(c, (int)(235 * strength)), 3 * k, Math.Max(0, radius - 1.5f * k));
    }
}

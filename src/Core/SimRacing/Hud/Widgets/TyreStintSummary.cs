using System.Drawing;
using System.Globalization;
using Core.SimRacing.Race;
using Core.SimRacing.Telemetry;

namespace Core.SimRacing.Hud.Widgets;

internal sealed class TyreStint
{
    private readonly double?[] _start = new double?[4];
    private int? _fromLap;
    private bool _out, _stopOpen;
    private double _signature = double.NaN;
    private long _sequence = -1;

    public bool Ready { get; private set; }
    public int? Laps { get; private set; }
    public double?[] Used { get; } = new double?[4];
    public double?[] Left { get; } = new double?[4];

    public static double? Wear(TelemetryFrame f, int i) => TyresWidget.Lowest(f.TyreWearInner[i], f.TyreWearMiddle[i], f.TyreWearOuter[i]);

    public void Update(TelemetryFrame f)
    {
        if (f.Sequence == _sequence && f.Sequence != 0) return;
        _sequence = f.Sequence;
        if (f.Status != SimStatus.Connected || f.IsReplayPlaying) return;
        double signature = TyresWidget.Signature(f);
        bool atPits = f.IsInGarage || f.InPitStall || f.OnPitRoad;
        if (!atPits)
        {
            if (!_out)
            {
                _out = true;
                _stopOpen = false;
                _fromLap = f.Lap;
                for (int i = 0; i < 4; i++) _start[i] = Wear(f, i);
            }
            _signature = signature;
            return;
        }
        if (_out)
        {
            _out = false;
            _stopOpen = !f.IsInGarage && _fromLap is not null;
        }
        bool changed = !double.IsNaN(_signature) && Math.Abs(signature - _signature) > 1e-6;
        _signature = signature;
        if (!changed || !_stopOpen) return;
        Laps = f.Lap is { } lap && _fromLap is { } from && lap >= from ? lap - from : null;
        for (int i = 0; i < 4; i++)
        {
            double? now = Wear(f, i);
            Left[i] = now;
            Used[i] = now is { } n && _start[i] is { } s && s >= n - 0.001 ? Math.Max(0, s - n) : null;
        }
        Ready = true;
    }
}

internal sealed partial class TyresWidget
{
    private readonly TyreStint _stint = new();
    private static readonly string[] Corners = { "LF", "RF", "LR", "RR" };

    private static float StintHeight(HudPainter p) => p.LineHeight(p.SmallBold) + 8 * p.Density;

    private void StintRow(HudPainter p, RectangleF r)
    {
        float d = p.Density;
        p.Fill(new RectangleF(r.X, r.Y + 1, r.Width, 1), HudPalette.Alpha(p.P.LineStrong, 120));
        var row = new RectangleF(r.X, r.Y + 2 * d, r.Width, r.Height - 2 * d);
        if (!_stint.Ready)
        {
            p.Text("Last stint shows after your next stop", p.Small, p.P.Faint, row, HAlign.Left, VAlign.Center);
            return;
        }
        string lead = _stint.Laps is { } laps ? PooledText.Number("Last stint ", laps, laps == 1 ? " lap" : " laps") : "Last stint";
        string shortLead = _stint.Laps is { } n ? PooledText.Number("", n, n == 1 ? " lap" : " laps") : "";
        float itemW = p.Measure("RR", p.Small) + p.Measure("−100%", p.SmallBold) + 8 * d;
        float items = itemW * 4 + 6 * d * 3;
        float lw = p.Measure(p.LabelText(lead), p.Label) + 10 * d;
        if (lw + items > row.Width) { lead = shortLead; lw = lead.Length == 0 ? 0 : p.Measure(p.LabelText(lead), p.Label) + 10 * d; }
        if (lw + items > row.Width) lw = 0;
        if (lw > 0) p.Text(p.LabelText(lead), p.Label, p.LabelColor, new RectangleF(row.X, row.Y, lw, row.Height), HAlign.Left, VAlign.Center, false);
        float cw = (row.Width - lw) / 4;
        for (int i = 0; i < 4; i++)
        {
            var cell = new RectangleF(row.X + lw + i * cw, row.Y, cw, row.Height);
            float nw = p.Measure(Corners[i], p.Small) + 4 * d;
            p.Text(Corners[i], p.Small, p.P.Muted, new RectangleF(cell.X, cell.Y, nw, cell.Height), HAlign.Left, VAlign.Center, false);
            string value = _stint.Used[i] is { } used ? PooledText.Number("−", used * 100, "0", CultureInfo.InvariantCulture, "%") : RaceFormat.Missing;
            var ink = _stint.Used[i] is null ? p.P.Faint : _stint.Left[i] is { } left ? WearColor(p, left) : p.P.Heading;
            p.Number(value, p.SmallBold, ink, RectangleF.FromLTRB(cell.X + nw, cell.Y, cell.Right - 4 * d, cell.Bottom), HAlign.Right, VAlign.Center);
        }
    }
}

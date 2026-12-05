using Core.Config;

namespace Core.SimRacing.Hud;

internal sealed partial class HudPainter
{
    public const float ReadableScale = 1.15f;

    public bool NoFlash => ReducedMotion || Look.Calm;

    public bool Readable => Look.Readable;

    private static float ReadableScaleOf(HudAppearance look) => look.Readable ? ReadableScale : 1f;
}

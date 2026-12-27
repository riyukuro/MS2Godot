using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>A part of the display that only shows something (a title, a timer): the mouse goes to what lies below it. It is drawn anew
/// when what it shows changes.</summary>
public abstract class NativeShownPart : NativeHudPart
{
    protected NativeShownPart(UiHost host, object clip) : base(host, clip) { }

    /// <summary>One number for all of them: they have no tooltip.</summary>
    protected sealed override int TooltipId => NoTooltip;
    public const int NoTooltip = -14;
    public override void MarkAll() => Mark();
    protected override void AddHits(AsGraphics g) { }
    public override object At(double x, double y) => null;
    public sealed override AsTooltip TooltipOf(object hit) => null;
    public override RectD PlaceOf(object hit) => default;

    /// <summary>The host of such a part, which takes <paramref name="room"/> in its clip's own space.</summary>
    protected static NativePartHost HostOf(UiController c, RectD room)
    {
        var host = new NativePartHost(c, 1920, 1080);
        host.SetArea(room);
        return host;
    }
}

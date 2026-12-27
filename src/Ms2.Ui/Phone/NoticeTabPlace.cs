using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;

namespace Ms2.Ui.Phone;

/// <summary>
/// Port extension, not in the client: where the notice tab stands on a phone, in pixels. Its handle looks out at the safe left edge,
/// the panel slides out from there and is as high as the screen above the bars at the foot.
/// </summary>
/// <param name="Scale">The pixels of a unit of the panel.</param>
/// <param name="X">The panel's corner while it is away, less its own way.</param>
/// <param name="Room">The height the panel has, in its units.</param>
/// <param name="Reach">The least size a finger finds its buttons in, in its units.</param>
public readonly record struct NoticeTabPlace(float Scale, float X, float Y, double Room, double Reach)
{
    /// <summary>The pixels of a unit on a screen of the reference height: the title's letters are those of the other lines.</summary>
    const double UnitAtReference = 2.2;
    /// <summary>The least height the head and a page still have a use for, in units.</summary>
    const double LeastRoom = 420;

    /// <param name="side">The edge the other parts of the controls keep.</param>
    /// <param name="foot">The height of the bars at the foot.</param>
    public static NoticeTabPlace Of(PhoneScreen screen, float pcScale, double side, double foot)
    {
        double k = PhoneMetrics.ScaleFor(screen, 0), top = screen.Top, high = Math.Max(1, screen.Height - Math.Max(screen.Bottom, foot) - top);
        double scale = Math.Max(.1, Math.Min(Math.Max(pcScale, UnitAtReference * k), high / LeastRoom));
        double x = Math.Max(screen.Left, side) - (NativeNoticeDialog.AwayX + NativeNoticeDialog.Handle.X) * scale;
        return new((float)scale, (float)Math.Round(x), (float)Math.Round(top + high / 2 - NativeNoticeDialog.Middle * scale), high / scale,
            PhoneMetrics.TapMm * screen.Dpi / 25.4 / scale);
    }

    /// <summary>The handle while the panel is away, with all that takes a finger, in pixels.</summary>
    public RectD HandleBox
    {
        get
        {
            var h = NativeNoticeDialog.Handle;
            double w = Math.Max(h.W, Reach), tall = Math.Max(h.H, Reach);
            return new(X + (NativeNoticeDialog.AwayX + h.X) * Scale, Y + (h.Y - (tall - h.H) / 2) * Scale, w * Scale, tall * Scale);
        }
    }
}

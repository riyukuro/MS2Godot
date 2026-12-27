using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;

namespace Ms2.Ui.Phone;

/// <summary>
/// Port extension, not in the client: where the one-line ticker stands on a phone, in pixels. It hangs under the chat line, as wide as
/// that and at the same edge of the screen, and stays above the buttons; a finger finds it in the least height of a button.
/// </summary>
/// <param name="Scale">The pixels of a unit of the panel.</param>
/// <param name="Reach">The height the panel takes a finger in, in units of the panel.</param>
public readonly record struct TickerPlace(float Scale, float X, float Y, double Reach)
{
    /// <summary>The pixels of a unit on a screen of the reference height: the letters (16) become the size of the chat line's.</summary>
    const double UnitAtReference = 2.2;

    /// <param name="chat">The box of the chat line, empty when it is not shown; so are the other two.</param>
    /// <param name="entrance">The event's entrance, which may stand at the same place.</param>
    public static TickerPlace Of(PhoneScreen screen, float pcScale, RectD chat, RectD entrance, RectD buttons)
    {
        double k = PhoneMetrics.ScaleFor(screen, 0), gap = 16 * k;
        var panel = NativeCommunityPopup.Panel;
        double scale = Math.Max(pcScale, chat.W > 0 ? chat.W / panel.W : UnitAtReference * k);
        double w = panel.W * scale, h = panel.H * scale, tap = Math.Max(h, PhoneMetrics.TapMm * screen.Dpi / 25.4), more = (tap - h) / 2;
        double x = chat.W <= 0 ? screen.Width - screen.Right - PhoneMetrics.ReferenceEdge * k - w
            : chat.X + chat.W / 2 < screen.Width * .5 ? chat.X : chat.X + chat.W - w;
        double y = Math.Max(gap, more) + (chat.W > 0 ? chat.Y + chat.H : screen.Top);
        if (Meets(entrance, x, y - more, w, tap)) y = entrance.Y + entrance.H + Math.Max(gap, more);
        if (Meets(buttons, x, y - more, w, tap)) y = Math.Max(screen.Top + more, buttons.Y - Math.Max(gap, more) - h);
        return new((float)scale, (float)Math.Round(x), (float)Math.Round(y), tap / scale);
    }

    static bool Meets(RectD of, double x, double y, double w, double h) =>
        of.W > 0 && x < of.X + of.W && of.X < x + w && y < of.Y + of.H && of.Y < y + h;
}

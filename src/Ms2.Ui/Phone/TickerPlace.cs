using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;

namespace Ms2.Ui.Phone;

/// <summary>
/// Port extension, not in the client: where the one-line ticker stands on a phone, in pixels. It hangs under the chat line, as wide as
/// that and at the same edge of the screen, and stays above the buttons; a finger finds it in the least height of a button. A phone that
/// shows no chat line has the small map in that corner: the ticker stands beside it then.
/// </summary>
/// <param name="Scale">The pixels of a unit of the panel.</param>
/// <param name="Reach">The height the panel takes a finger in, in units of the panel.</param>
public readonly record struct TickerPlace(float Scale, float X, float Y, double Reach)
{
    /// <summary>The pixels of a unit on a screen of the reference height: the letters (16) become the size of the chat line's.</summary>
    const double UnitAtReference = 2.2;

    /// <param name="chat">The box of the chat line, empty when it is not shown; so are the other two.</param>
    /// <param name="entrance">The event's entrance, which may stand at the same place.</param>
    /// <param name="map">The small map, and <paramref name="signs"/> the event's cards in a row beside it.</param>
    /// <param name="boss">The bar of a boss in the middle of the upper edge.</param>
    public static TickerPlace Of(PhoneScreen screen, float pcScale, RectD chat, RectD entrance, RectD buttons, RectD map = default, RectD signs = default, RectD boss = default)
    {
        double k = PhoneMetrics.ScaleFor(screen, 0), gap = 16 * k;
        var panel = NativeCommunityPopup.Panel;
        double scale = Math.Max(pcScale, chat.W > 0 ? chat.W / panel.W : UnitAtReference * k);
        double w = panel.W * scale, h = panel.H * scale, tap = Math.Max(h, PhoneMetrics.TapMm * screen.Dpi / 25.4), more = (tap - h) / 2;
        double x = chat.W <= 0 ? screen.Width - screen.Right - PhoneMetrics.ReferenceEdge * k - w
            : chat.X + chat.W / 2 < screen.Width * .5 ? chat.X : chat.X + chat.W - w;
        double y = Math.Max(gap, more) + (chat.W > 0 ? chat.Y + chat.H : screen.Top);
        if (chat.W <= 0 && (Meets(map, x, y - more, w, tap) || Meets(signs, x, y - more, w, tap)))
        {
            var corner = Corner(map, signs);
            x = corner.X + corner.W / 2 < screen.Width * .5 ? corner.X + corner.W + gap : corner.X - gap - w;
            if (x < screen.Left && signs.W > 0)     // a long row leaves no room beside it: under the row then, beside the map
            {
                x = (map.W > 0 ? map.X - gap : Math.Min(signs.X + signs.W, screen.Width - screen.Right - PhoneMetrics.ReferenceEdge * k)) - w;
                y = signs.Y + signs.H + gap;
                more = Math.Min(more, gap);
            }
            if (Meets(boss, x, y - more, w, tap))
            {
                y = boss.Y + boss.H + gap;
                more = Math.Min(more, gap);
            }
            // the buttons begin soon below the map: a finger gets what is left above them, and the line itself stays whole
            if (Meets(buttons, x, y - more, w, h + 2 * more) && buttons.Y >= y + h) more = Math.Min(more, buttons.Y - y - h);
            tap = h + 2 * more;
        }
        if (Meets(entrance, x, y - more, w, tap)) y = entrance.Y + entrance.H + Math.Max(gap, more);
        if (Meets(buttons, x, y - more, w, tap)) y = Math.Max(screen.Top + more, buttons.Y - Math.Max(gap, more) - h);
        return new((float)scale, (float)Math.Round(x), (float)Math.Round(y), tap / scale);
    }

    /// <summary>The box of a further line of this place, as a finger finds it: right under the one above. Where it would lie on a button of
    /// the ring it begins a second column beside the first line, towards the middle of the screen.</summary>
    /// <param name="first">The line the column begins with, and <paramref name="above"/> the last one so far; both empty for the first line.</param>
    /// <param name="height">The height of the panel, in its units.</param>
    public RectD Box(PhoneScreen screen, double width, double height, RectD first, RectD above, ReadOnlySpan<RectD> buttons)
    {
        double w = width * Scale, h = Reach * Scale;
        if (above.IsEmpty) return new(X, Y - (Reach - height) / 2 * Scale, w, h);
        var under = new RectD(above.X, above.Y + above.H, w, h);
        if (!Meets(buttons, under)) return under;
        double gap = 16 * PhoneMetrics.ScaleFor(screen, 0);
        bool right = first.X + first.W / 2 >= screen.Width * .5;
        var beside = under with { X = Math.Round(right ? above.X - gap - w : above.X + above.W + gap), Y = first.Y };
        return beside.X < screen.Left || beside.X + w > screen.Width - screen.Right || Meets(buttons, beside) ? under : beside;
    }

    static bool Meets(ReadOnlySpan<RectD> any, RectD box)
    {
        foreach (var one in any) if (Meets(one, box.X, box.Y, box.W, box.H)) return true;
        return false;
    }

    /// <summary>The small map's box with the cards beside it. A part that is not shown has a box without a size at the screen's corner,
    /// which must not count: joined with the map it reaches over the whole screen.</summary>
    public static RectD Corner(RectD map, RectD signs) => map.W <= 0 ? signs.W <= 0 ? default : signs : signs.W <= 0 ? map : map.Union(signs);

    static bool Meets(RectD of, double x, double y, double w, double h) =>
        of.W > 0 && x < of.X + of.W && of.X < x + w && y < of.Y + of.H && of.Y < y + h;
}

using Ms2.Avm2.Flash;

namespace Ms2.Ui.Phone;

/// <summary>
/// Port extension, not in the client: where the offer buttons stand on a phone, in pixels. They stand in one row between the stick and
/// the buttons, over the health globe and what is beside it. More of them than fit there stand over the stick and the buttons too, and
/// only what is wider than the screen is drawn smaller.
/// </summary>
/// <param name="Scale">The pixels of a unit of the strip.</param>
/// <param name="X">The left edge of the row, <paramref name="Y"/> the upper one.</param>
public readonly record struct SmartPushPlace(float Scale, float X, float Y)
{
    /// <summary>The pixels of a unit on a screen of the reference height: the captions' letters (15) are then as large as the chat
    /// line's, and a button (64) takes a finger.</summary>
    const double UnitAtReference = 2.3;

    /// <param name="w">The row's size in units, and <paramref name="h"/>.</param>
    /// <param name="stick">The box of the stick, empty when it is not shown; so are the buttons'.</param>
    /// <param name="below">What may stand in the middle of the lower edge.</param>
    public static SmartPushPlace Of(PhoneScreen screen, float pcScale, double w, double h, RectD stick, RectD buttons, ReadOnlySpan<RectD> below)
    {
        double k = PhoneMetrics.ScaleFor(screen, 0), gap = 16 * k, scale = Math.Max(pcScale, UnitAtReference * k);
        double edge = screen.Left + gap, end = screen.Width - screen.Right - gap, left = edge, right = end;
        // a mirrored layout has them the other way round
        foreach (var side in (ReadOnlySpan<RectD>)[stick, buttons])
        {
            if (side.W <= 0) continue;
            if (side.X + side.W / 2 < screen.Width * .5) left = Math.Max(left, side.X + side.W + gap);
            else right = Math.Min(right, side.X - gap);
        }
        bool over = w * scale > right - left;
        if (over) (left, right, scale) = (edge, end, Math.Min(scale, (end - edge) / w));
        (w, h) = (w * scale, h * scale);
        double x = Math.Clamp((screen.Width - w) / 2, left, Math.Max(left, right - w)), foot = screen.Height - screen.Bottom - gap;
        foreach (var other in below)
            if (other.Y > screen.Height * .5) Lift(other);
        if (over) { Lift(stick); Lift(buttons); }
        return new((float)scale, (float)Math.Round(x), (float)Math.Round(Math.Max(screen.Top + gap, foot - h)));

        void Lift(RectD other)
        {
            if (other.W > 0 && x < other.X + other.W && other.X < x + w) foot = Math.Min(foot, other.Y - gap);
        }
    }
}

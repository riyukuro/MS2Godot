using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;

namespace Ms2.Ui.Phone;

/// <summary>
/// Port extension, not in the client: where the bar with the clock, the money and the buttons stands on a phone, in pixels. It shows
/// with the open menu, at the upper edge between what stands in the two upper corners, and under a boss's bar and the kill count.
/// </summary>
/// <param name="Scale">The pixels of a unit of the bar.</param>
/// <param name="X">The left edge of the bar, <paramref name="Y"/> the upper one.</param>
/// <param name="Widest">The units there are for its row.</param>
public readonly record struct UpperHudPlace(float Scale, float X, float Y, double Widest)
{
    /// <summary>The pixels of a unit on a screen of the reference height: the letters (16) are then a little larger than the
    /// smallest a phone may have, and a button's cell (62) takes a finger.</summary>
    const double UnitAtReference = 2.3;

    /// <summary>The units it needs at least at its lower place: with fewer buttons side by side it would cover the player.</summary>
    const double Least = 6 * NativeUpperHud.FingerButton;

    /// <param name="corners">What stands at the sides: the quest strip, the chat's line, the map, the notice tab, and each button
    /// of the controls. Empty ones are not there, and what begins below the bar does not count.</param>
    /// <param name="middle">What the bar goes under: the bar of a target, the kill count; empty while they do not show.</param>
    public static UpperHudPlace Of(PhoneScreen screen, float pcScale, ReadOnlySpan<RectD> corners, ReadOnlySpan<RectD> middle)
    {
        double k = PhoneMetrics.ScaleFor(screen, 0), gap = 16 * k;
        double scale = Math.Max(Math.Max(pcScale, UnitAtReference * k), PhoneMetrics.TapMm * screen.Dpi / 25.4 / NativeUpperHud.FingerButton);
        // on a small phone the lower place has too little room between the controls: the bar the player opened then covers what is in the
        // middle, and no button
        if (!Place(corners, middle, out var at)) Place(corners, default, out at);
        return at;

        bool Place(ReadOnlySpan<RectD> corners, ReadOnlySpan<RectD> middle, out UpperHudPlace at)
        {
            double left = screen.Left + gap, right = screen.Width - screen.Right - gap, top = screen.Top + gap;
            for (int round = 0; round < 2; round++)     // once more for what stands beside its lower place
            {
                foreach (var c in corners)
                {
                    if (c.W <= 0 || c.Y > top + NativeUpperHud.Tallest * scale) continue;
                    if (c.X + c.W / 2 < screen.Width * .5) left = Math.Max(left, c.X + c.W + gap);
                    else right = Math.Min(right, c.X - gap);
                }
                foreach (var m in middle)
                    if (m.W > 0 && m.X < right && left < m.X + m.W) top = Math.Max(top, m.Y + m.H + gap);
            }
            at = new((float)scale, (float)Math.Round(left), (float)Math.Round(top), Math.Floor((right - left) / scale));
            return at.Widest >= Least;
        }
    }
}

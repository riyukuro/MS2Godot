namespace Ms2.Ui.Phone;

/// <summary>
/// Port extension, not in the client: where the bar of a target's shield and the field game's gauge stand on a phone, in window pixels.
/// They hang in the middle under the boss's bar, one under the other, between what stands at the two sides of the upper edge.
/// </summary>
public readonly record struct FightBarPlace(float Scale, float X, float Y, float Foot)
{
    /// <summary>The smallest letters of a phone, in millimetres.</summary>
    const double LetterMm = 1.7;

    /// <param name="pcScale">The client's own scale: the bar is that large, or larger for its letters, and smaller only for the room.</param>
    /// <param name="over">The lowest pixel of what hangs over it, 0 for nothing.</param>
    /// <param name="left">The right edge of what stands at the left, <paramref name="right"/> the other side's left edge.</param>
    /// <param name="wide">The bar's size in units, and the size of its letters.</param>
    /// <param name="shrinks">A wide bar, whose letters get smaller than that where the parts beside it leave no more room, but not smaller than the client has them.</param>
    public static FightBarPlace Of(PhoneScreen screen, double textScale, float pcScale, float over, float left, float right, double wide, double high, double letters, bool shrinks = false)
    {
        double k = PhoneMetrics.ScaleFor(screen, 0), gap = 16 * k, middle = screen.Width * .5;
        double least = LetterMm * screen.Dpi / 25.4 / letters;
        double room = 2 * (Math.Min(middle - left, right - middle) - gap);
        double scale = Math.Max(pcScale, least * Math.Clamp(textScale, 1, 2));
        if (wide * scale > room) scale = Math.Max(shrinks ? Math.Min(pcScale, least) : least, room / wide);
        double y = Math.Max(screen.Top, over) + gap;
        return new((float)scale, (float)Math.Round(middle - wide * scale / 2), (float)Math.Round(y), (float)Math.Ceiling(Math.Round(y) + high * scale));
    }
}

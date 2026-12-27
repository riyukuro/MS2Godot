using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;

namespace Ms2.Ui.Phone;

/// <summary>
/// Port extension, not in the client: where the reward toasts stand on a phone, in pixels. They stand in the middle of the screen over
/// the health globe and what is beside it, and give way to the side where a long title would run under the buttons or the stick. A title
/// wider than the room between those two is drawn smaller, down to the size of plain letters, and stands over them when that is not enough.
/// </summary>
/// <param name="Scale">The pixels of a unit of the toasts.</param>
/// <param name="X">The left edge of their field, <paramref name="Y"/> its upper one.</param>
/// <param name="Reach">The height the skill level toast's button takes a finger in, in units of the toasts.</param>
public readonly record struct RewardPlace(float Scale, float X, float Y, double Reach)
{
    /// <summary>The pixels of a unit on a screen of the reference height: the title's letters (16) are then as large as the chat line's.</summary>
    const double UnitAtReference = 2.2;
    /// <summary>The picture and what shines round it, whatever the title says.</summary>
    public const double Band = 230;

    /// <param name="letters">The player's text size, 1 for the plain one: the title was laid out with it.</param>
    /// <param name="title">The width of the title that shows, in units.</param>
    /// <param name="stick">The box of the stick, empty when it is not shown; so are the buttons'.</param>
    /// <param name="below">What may stand in the middle of the lower edge.</param>
    /// <param name="button">The toast has the button. One without it leaves no room for the finger where a wide title already stands
    /// over the buttons: the kill count is not far above.</param>
    /// <param name="quests">The quest list: a title over the buttons may reach it, and moves aside as far as the screen has room.</param>
    public static RewardPlace Of(PhoneScreen screen, float pcScale, double letters, double title, RectD stick, RectD buttons, ReadOnlySpan<RectD> below, bool button = true, RectD quests = default)
    {
        double k = PhoneMetrics.ScaleFor(screen, 0), gap = 16 * k, scale = Math.Max(pcScale, UnitAtReference * k);
        var field = NativeRewardNotify.Bounds;
        double units = Math.Max(Band, title), edge = screen.Left + gap, end = screen.Width - screen.Right - gap, left = edge, right = end;
        // a mirrored layout has them the other way round
        foreach (var side in (ReadOnlySpan<RectD>)[stick, buttons])
        {
            if (side.W <= 0) continue;
            if (side.X + side.W / 2 < screen.Width * .5) left = Math.Max(left, side.X + side.W + gap);
            else right = Math.Min(right, side.X - gap);
        }
        double least = Math.Min(scale, UnitAtReference * k / Math.Max(1, letters));
        bool over = units * least > right - left;
        if (over) (left, right) = (edge, end);
        scale = over ? least : Math.Min(scale, (right - left) / units);
        double reach = Math.Max(NativeRewardNotify.Button.H, PhoneMetrics.TapMm * screen.Dpi / 25.4 / scale);
        // down to where the button takes a finger, for all of them: they follow each other in one place
        double w = units * scale, h = over && !button ? field.H * scale : Math.Max(field.H, NativeRewardNotify.Button.Y + (NativeRewardNotify.Button.H + reach) / 2) * scale;
        double x = w > right - left ? (left + right - w) / 2 : Math.Clamp((screen.Width - w) / 2, left, right - w);
        double foot = screen.Height - screen.Bottom - gap;
        foreach (var other in below)
            if (other.Y > screen.Height * .5) Lift(other);
        if (over)
        {
            Lift(stick);
            Lift(buttons);
            if (quests.W > 0 && x < quests.X + quests.W && quests.X < x + w && foot - h < quests.Y + quests.H && quests.Y < foot)
            {
                bool first = quests.X + quests.W / 2 < screen.Width * .5;
                double aside = first ? quests.X + quests.W + gap : quests.X - gap - w;
                if (first ? aside + w <= end : aside >= edge)
                {
                    x = aside;
                    Lift(stick);        // it may stand over the other one now
                    Lift(buttons);
                }
            }
        }
        return new((float)scale, (float)Math.Round(x + (w - field.W * scale) / 2), (float)Math.Round(foot - h), reach);

        void Lift(RectD other)
        {
            if (other.W > 0 && x < other.X + other.W && other.X < x + w) foot = Math.Min(foot, other.Y - gap);
        }
    }
}

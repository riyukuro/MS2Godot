using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;

namespace Ms2.Ui.Phone;

/// <summary>
/// Port extension, not in the client: where the whisper, gift and boss notes stand on a phone, in pixels. They hang under the chat line at
/// that side of the screen, may be wider than it toward the middle, and end above the buttons; with no room there they stand beside the chat line.
/// </summary>
/// <param name="Scale">The pixels of a unit of the notes.</param>
/// <param name="X">The side the notes are in line at: the right one, or the left one where the chat line is at the left.</param>
/// <param name="Wide">The widest note, in pixels.</param>
/// <param name="Widest">As wide as one may become that is higher than the room.</param>
/// <param name="High">The room for all of them, in pixels.</param>
/// <param name="LeastScale">As small as a note may become that is higher than the room.</param>
public readonly record struct WhisperPlace(float Scale, float X, float Y, bool AtLeft, float Wide, float Widest, float High, float LeastScale)
{
    /// <summary>What is left free beside the middle of a screen of the reference height: the character stands there.</summary>
    const double Middle = 260;
    /// <summary>The same for a note beside the chat line that would be higher than the room: only the character itself stays free.</summary>
    const double Near = 100;
    /// <summary>The part of its widest a note must have to stand beside something: some twenty letters a line.</summary>
    const double Narrow = .42;
    /// <summary>The smallest letters on it, in pixels.</summary>
    const double LeastLetters = 34;

    /// <param name="percent">The size of the letters the player chose, 1 for the client's.</param>
    /// <param name="chat">The box of the chat line, empty when it is not shown; so are the others.</param>
    /// <param name="kills">The box of the kill count beside the middle: the notes end before it, or stand under it where that is too narrow.</param>
    /// <param name="ticker">What a finger can hit of the ticker, which stands under the chat line too.</param>
    /// <param name="stick">A left-handed player's stick is under the chat line: the notes take taps, so they end above it.</param>
    /// <param name="lines">Where the chat's own lines come up: a note beside the chat line ends above them too, while its letters can be read.</param>
    public static WhisperPlace Of(PhoneScreen screen, float pcScale, double percent, RectD chat, RectD ticker, RectD entrance, RectD buttons, RectD kills = default, RectD stick = default, RectD lines = default)
    {
        double k = PhoneMetrics.ScaleFor(screen, 0), gap = 16 * k, least = LeastLetters * k / NativeWhisperNotify.LetterSize;
        double scale = Math.Max(pcScale, least);
        bool left = chat.W > 0 && chat.X + chat.W / 2 < screen.Width * .5;
        double x = chat.W <= 0 ? screen.Width - screen.Right - PhoneMetrics.ReferenceEdge * k : left ? chat.X : chat.X + chat.W;
        double one = NativeWhisperNotify.LeastBalloon * scale, narrow = NativeWhisperNotify.WidestNote * scale * Narrow, tall = 0;
        var (y, high, widest) = Room(x, gap + (chat.W > 0 ? chat.Y + chat.H : screen.Top));
        if (high < one && chat.W > 0)
        {
            double beside = left ? chat.X + chat.W + gap : chat.X - gap;
            // on a small screen that is too narrow: the note is above the character there, and may come nearer to the middle
            var room = Room(beside, chat.Y, Math.Min(narrow, Math.Abs(beside - screen.Width * .5)));
            double from = left ? beside : beside - room.Widest;
            if (Meets(lines, from, room.Y, room.Widest, screen.Height) && lines.Y - gap - room.Y >= one) room.High = Math.Min(room.High, lines.Y - gap - room.Y);
            if (room.High >= one && room.Widest >= narrow)
            {
                (x, y, high, widest) = (beside, room.Y, room.High, room.Widest);
                // a note may be higher than the room even with the smallest letters: it ends beside the stick then, not on its edge
                double aside = left ? stick.X + stick.W + gap - x : x - (stick.X - gap);
                if (stick.W > 0 && aside > 0 && aside <= 2 * gap) (x, widest) = (left ? x + aside : x - aside, Math.Max(narrow, widest - aside));
                double most = Math.Abs(x - screen.Width * .5) - Near * k;
                if (most > widest && !Meets(kills, left ? x : x - most, y, most, high)) tall = most;
            }
        }
        return new((float)scale, (float)Math.Round(x), (float)Math.Round(y), left, (float)Math.Min(widest, NativeWhisperNotify.WidestNote * scale), (float)Math.Max(widest, tall),
            (float)Math.Max(one, high), (float)Math.Min(scale, least / Math.Max(1, percent)));

        // the room from a height down, for notes in line at this side
        (double Y, double High, double Widest) Room(double x, double y, double atLeast = 0)
        {
            double wide = Math.Max(atLeast, Math.Abs(x - screen.Width * .5) - Middle * k), from = left ? x : x - wide;
            if (Meets(ticker, from, y, wide, one)) y = ticker.Y + ticker.H + gap;
            if (Meets(entrance, from, y, wide, one)) y = entrance.Y + entrance.H + gap;
            if (Meets(kills, from, y, wide, one))
            {
                double clear = left ? kills.X - gap - x : x - (kills.X + kills.W + gap);
                if (clear >= narrow) (wide, from) = (clear, left ? x : x - clear);
                else y = kills.Y + kills.H + gap;
            }
            double foot = screen.Height - screen.Bottom - gap;
            foreach (var under in (ReadOnlySpan<RectD>)[buttons, stick, entrance])
                if (under.Y > y && Meets(under, from, y, wide, screen.Height)) foot = Math.Min(foot, under.Y - gap);
            return (y, foot - y, wide);
        }
    }

    static bool Meets(RectD of, double x, double y, double w, double h) =>
        of.W > 0 && x < of.X + of.W && of.X < x + w && y < of.Y + of.H && of.Y < y + h;
}

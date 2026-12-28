using Ms2.Avm2.Flash;
using Ms2.Ui.Touch;

namespace Ms2.Ui.Phone;

/// <summary>Where a phone draws a part that a PC has at the middle of the upper edge (the lobby's title): as large as the notice lines,
/// between the parts beside them and right below what already hangs there.</summary>
public static class PhoneTopPart
{
    /// <param name="room">The notice lines' room at the usual text size (the part's own texts grow by the option).</param>
    /// <param name="part">The part on its stage, in units.</param>
    /// <returns>Where its stage is drawn, the units of width it has, and the lowest pixel it covers.</returns>
    public static (FitPlace At, double Width, float Bottom) Of(in NoticeRoom room, in RectD part)
    {
        double width = Math.Min(part.W, Math.Floor(2 * room.Half / room.Scale));
        float top = MathF.Round(room.Top - (float)NoticeRoom.Above * room.Scale), s = room.Scale;
        return (new(s, MathF.Round(room.Middle - (float)(part.X + part.W / 2) * s), MathF.Round(top - (float)part.Y * s)), width, top + (float)part.H * s);
    }

    /// <summary>The same for a part whose width cannot change: it is drawn smaller where the room is narrower than it.</summary>
    public static (FitPlace At, float Bottom) Whole(NoticeRoom room, in RectD part)
    {
        float s = (float)Math.Min(room.Scale, 2 * room.Half / part.W);
        var (at, _, bottom) = Of(room with { Scale = s, Top = room.Top - (float)NoticeRoom.Above * (room.Scale - s) }, part);
        return (at, bottom);
    }
}

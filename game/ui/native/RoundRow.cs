using System;
using System.Globalization;
using Godot;

namespace Ms2Godot.Ui.Native;

/// <summary>The row of an event's rounds: a box for each number, those that were, the one that is on, and those to come.</summary>
/// <param name="Boxes">What the clips of the boxes are named by: the first, those between, the last.</param>
/// <param name="Ground">The plate under them.</param>
/// <param name="High">How high that stands.</param>
/// <param name="Top">How far down in it the boxes stand.</param>
/// <param name="Apart">From one figure of a number to the next.</param>
sealed record RoundRow(string Boxes, string Ground, float High, float Top, float Apart)
{
    const string Digits = "uimassiveevent:massive_common_fontimage";
    const float Wide = 50, Rim = 5, DigitWide = 20, DigitHigh = 28, FieldWide = 42, FieldHigh = 30;
    static readonly string[] Places = ["Left", "Center", "Right"], Looks = ["deselect", "select", "disable"];

    public static float WidthOf(int count) => count * Wide + 2 * Rim;

    public void Ask(NativePictures p)
    {
        foreach (string place in Places) foreach (string look in Looks) p.Get(Boxes + place, p.FrameOf(Boxes + place, look));
        for (int d = 0; d < 10; d++) p.Get(Digits, d);
    }

    /// <summary>Draws the numbers from <paramref name="first"/> to <paramref name="last"/> with the row's left upper corner at a place.</summary>
    public void Draw(DrawLayer l, NativePictures pics, Vector2 at, int first, int last, int now)
    {
        if (last < first) return;
        NativeWindowCanvas.DrawPicture(l, pics.Stretch(Ground, WidthOf(last - first + 1), High), at);
        for (int n = first; n <= last; n++)
        {
            string box = Boxes + Places[n == first ? 0 : n == last ? 2 : 1];
            int look = Math.Sign(n - now) + 1;
            var place = at + new Vector2(Rim + (n - first) * Wide, Top);
            NativeWindowCanvas.DrawPicture(l, pics.Get(box, pics.FrameOf(box, Looks[look])), place);
            string number = n.ToString(CultureInfo.InvariantCulture);
            var digits = place + (pics.TransformOf(box, "num")?.Origin ?? Vector2.Zero)
                + new Vector2((FieldWide - DigitWide - (number.Length - 1) * Apart) / 2, (FieldHigh - DigitHigh) / 2);
            for (int d = 0; d < number.Length; d++) pics.Get(Digits, number[d] - '0').Draw(l.Id, digits + new Vector2(d * Apart, 0), new Color(1, 1, 1, look == 2 ? .5f : 1));
        }
    }
}

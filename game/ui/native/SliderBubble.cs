using Godot;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// What a slider says over its thumb under the mouse or while it is held. The clip in it moves and fades in once, so the parts are drawn where that clip has
/// them and the layer goes through its frames.
/// </summary>
sealed class SliderBubble(NativeWindowCanvas canvas, NativePictures pics, double fps)
{
    const string Bubble = "export_slider_gauge/m_tooltip", Clip = Bubble + "/" + NativeArt.Unnamed, Words = "m_percent";
    const double Least = 32.25, Rim = 17.7, Up = 31, Height = 26, Tail = 19;
    static readonly Vector2 TailSize = new(13, 10);

    readonly DrawLayer layer = canvas.NewLayer();
    object over;
    double time, x, y;
    int frame, last;

    static NativePicture Letters(NativePictures p) => p.Part(Clip, "text", static (n, _) => n == Words, 0, Transform2D.Identity);
    static NativePicture Ground(NativePictures p, double width) => p.Fitted(Clip, "m_bg", 0, new((float)width, (float)Height));
    static NativePicture End(NativePictures p) => p.Fitted(Clip, "m_tail", 0, TailSize);
    public static void Ask(NativePictures p) { Letters(p); Ground(p, Least); End(p); }

    /// <summary>Puts it over the thumb of <paramref name="slider"/>, whose middle is at <paramref name="middle"/>, on a slider whose upper
    /// edge is at <paramref name="top"/>. It comes in anew for another slider only.</summary>
    public void Show(object slider, string text, double middle, double top)
    {
        layer.Clear();
        PictureText words = null;
        foreach (var t in Letters(pics).Texts) if (t.Name == Words) words = t;
        if (words == null) { pics.Fail("no words in " + Clip); return; }
        double width = Math.Max(Least, canvas.TextWidth(words, text) + Rim);
        NativeWindowCanvas.DrawPicture(layer, Ground(pics, width), new(0, -2));
        NativeWindowCanvas.DrawPicture(layer, End(pics), new((float)(width / 2 - TailSize.X / 2), (float)Tail));
        canvas.DrawText(layer, canvas.Beside(words with { Rect = new Rect2(0, 0, (float)width, 22), Start = default }, -2, Tail + 4), text, Vector2.Zero, whole: true);
        (x, y) = (middle - width / 2, top - Up);
        if (!Equals(over, slider)) (over, time, frame, last) = (slider, 0, 0, pics.Timeline(Bubble).Frames - 1);
        Place();
    }

    public void Hide()
    {
        if (over == null) return;
        layer.Clear();
        (over, frame, last) = (null, 0, 0);
    }

    void Place()
    {
        var (at, alpha) = pics.PlaceAt(Bubble, null, frame) ?? (Transform2D.Identity, 1);
        TalkScenery.Place(layer, x + at.Origin.X, y + at.Origin.Y, alpha);
    }

    /// <summary>It is still coming in.</summary>
    public bool Moves => frame < last;

    public void Move(double delta)
    {
        if (!Moves) return;
        int f = Math.Min(last, (int)((time += delta) * fps));
        if (f == frame) return;
        frame = f;
        Place();
    }
}

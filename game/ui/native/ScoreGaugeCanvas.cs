using Godot;
using Ms2.Ui.Hud;
using Marks = Ms2.Ui.Hud.NativeScoreGauge.Marks;

namespace Ms2Godot.Ui.Native;

/// <summary>The field game's gauge, drawn from <see cref="NativeScoreGauge"/>. The pictures, their places and the text formats come
/// from the player's own movie file.</summary>
public sealed partial class ScoreGaugeCanvas : NativeWindowCanvas
{
    public const string Movie = "uishadowexpeditionbossbar";
    const string WithTitle = "UIScoreGaugeTypeA", WithoutTitle = "UIScoreGaugeTypeB", Gauge = "m_gauge", Colour = "m_status";
    /// <summary>The movie's fill is never narrower, not even an empty one.</summary>
    const float Least = 1;

    readonly NativeScoreGauge gauge;
    readonly string symbol;
    CutFill fill;
    Rect2 whole;
    DrawLayer texts;
    PictureText title, percent;

    public ScoreGaugeCanvas(NativeScoreGauge gauge, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, null, gauge, assets, art, image, missing)
    {
        this.gauge = gauge;
        symbol = gauge.Titled ? WithTitle : WithoutTitle;
        Name = "ScoreGauge";
    }

    public static void Ask(NativePictures pics)
    {
        foreach (string s in new[] { WithTitle, WithoutTitle }) { Plate(pics, s); Texts(pics, s); Fills(pics, s); }
    }

    static NativePicture Plate(NativePictures pics, string s) => pics.Part(s, "plate", static (name, _) => string.IsNullOrEmpty(name), 0, Transform2D.Identity);
    static NativePicture Texts(NativePictures pics, string s) => pics.Part(s, "texts", static (name, _) => name is "m_title" or "m_progressText", 0, Transform2D.Identity);
    static NativePicture Fills(NativePictures pics, string s) => Only(pics, s + "/" + Gauge, Colour);

    protected override void Make()
    {
        DrawPicture(NewLayer(), Plate(pics, symbol), Vector2.Zero);
        fill = new CutFill(this, pics.PlaceOf(symbol, Gauge) ?? Vector2.Zero);
        var colour = Fills(pics, symbol);
        fill.Paint(colour);
        whole = colour.Bounds;
        texts = NewLayer();
        foreach (var t in Texts(pics, symbol).Texts) if (t.Name == "m_title") title = t; else percent = t;
        if (percent == null || gauge.Titled && title == null) pics.Fail("no text field in " + symbol);
    }

    protected override void Fill()
    {
        var what = gauge.TakeMarks();
        if ((what & Marks.Fill) != 0) fill.Show(new Rect2(whole.Position, Math.Max(Least, whole.Size.X * (float)gauge.Fill.Front), whole.Size.Y));
        if ((what & Marks.Texts) != 0)
        {
            texts.Clear();
            if (gauge.Titled) DrawTextWithin(texts, title, gauge.Title, Vector2.Zero, title.Rect.Size.X - 4, middle: true);
            DrawTextWithin(texts, percent, gauge.Percent, Vector2.Zero, percent.Rect.Size.X - 4, middle: true);
        }
        gauge.Drawn();
    }
}

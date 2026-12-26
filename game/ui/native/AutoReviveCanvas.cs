using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The countdown to the revive that comes by itself, drawn natively: the picture of <see cref="AutoReviveHost"/>'s bar
/// (<see cref="NativeWindowCanvas"/>). A second draws one figure and its light once; from frame to frame only their places change.</summary>
public sealed partial class AutoReviveCanvas : NativeWindowCanvas
{
    public const string Movie = "uiautorevivecountdowndialog";
    const string Root = "revive_countdown", Timer = "export_countdown_timer", Times = "m_times", Figure = "m_number", Light = "m_numberOutline";
    static readonly StringName NodeName = "AutoReviveCanvas";

    readonly AutoReviveBar bar;
    DrawLayer band, figure, light;
    double time;
    int frame = -1;

    public AutoReviveCanvas(AutoReviveHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Bar, assets, art, image, missing)
    {
        bar = host.Bar;
        Name = NodeName;
    }

    static NativePicture Band(NativePictures p) => p.Part(Root, "band", static (name, _) => name != Times, 0, Transform2D.Identity);

    /// <summary>Everything the countdown can show.</summary>
    public static void Ask(NativePictures p)
    {
        Band(p);
        for (int n = 1; n <= AutoReviveBar.MostShown; n++)
        {
            p.Get(Timer + "/" + Figure, AutoReviveBar.FrameOf(n));
            p.Get(Timer + "/" + Light, AutoReviveBar.FrameOf(n));
        }
    }

    protected override void Make()
    {
        band = NewLayer();
        var number = NewLayer();
        Put(number, new Transform2D(0, new Vector2((float)AutoReviveBar.NumberX, (float)AutoReviveBar.NumberY)));
        figure = NewLayer(number);
        light = NewLayer(number, additive: true);
    }

    protected override void Fill()
    {
        if (!bar.TakeDirty()) return;
        band.Clear();
        var pic = Band(pics);
        DrawPicture(band, pic, Vector2.Zero);
        foreach (var t in pic.Texts) DrawTextWithin(band, t, assets.Str(t.Initial), Vector2.Zero, t.Rect.Size.X - 4, middle: LargeText);
        figure.Clear();
        light.Clear();
        frame = -1;
        if (bar.Number == 0) return;
        int figureFrame = AutoReviveBar.FrameOf(bar.Number);
        DrawPicture(figure, pics.Get(Timer + "/" + Figure, figureFrame), Vector2.Zero);
        DrawPicture(light, pics.Get(Timer + "/" + Light, figureFrame), Vector2.Zero);
        if (bar.Number != shown) time = 0;
        shown = bar.Number;
        PlaceNumber((int)(time * Fps));
    }
    int shown;

    /// <summary>The figure falls in from far larger than it is, its light goes out after it.</summary>
    void PlaceNumber(int to)
    {
        int last = pics.Timeline(Timer).Frames - 1;
        frame = Math.Min(to, last);
        Put(figure, pics.PlaceAt(Timer, Figure, frame));
        Put(light, pics.PlaceAt(Timer, Light, frame));
        if (frame == last) frame = -1;
    }

    protected override bool Moves => frame >= 0;
    protected override void Move(double delta)
    {
        if (frame < 0) return;
        time += delta;
        int f = (int)(time * Fps);
        if (f != frame) PlaceNumber(f);
    }
}

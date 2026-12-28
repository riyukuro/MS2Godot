using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The bar of the room timer, drawn from <see cref="NativeTimerGauge"/>. The full bar is drawn once into an item that shows a
/// part of it; the time that passes only sets that part.</summary>
public sealed partial class TimerGaugeCanvas : GuildCanvasBase
{
    public const string Movie = "uitimergaugedialog";
    const string Window = "UITimerGaugeDialog", Gauge = "UITimerGaugeBar", BarName = "m_gauge", Icon = "UITimerGaugeLapIcon", GlowName = "m_activateEffect";
    const string Glow = Icon + "/" + GlowName;
    const int BackDepth = 1, FullDepth = 5, RimDepth = 18, UnderDepth = 1, OverDepth = 3;
    const float FullWide = (float)TimerGaugeDialogController.BarWidth, FullHigh = 40;
    static readonly StringName NodeName = "TimerGauge";

    sealed class Mark
    {
        public DrawLayer Place, Glow;
        public double X = double.NaN;
        public bool? Near;
    }

    readonly NativeTimerGauge part;
    readonly List<Mark> marks = new();
    LayerTrack bar;
    DrawLayer full;
    float wide = -1;

    public TimerGaugeCanvas(NativeTimerGauge part, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, null, part, assets, art, image, missing)
    {
        this.part = part;
        Name = NodeName;
    }

    public static void Ask(NativePictures p)
    {
        p.Tracks(Window);
        foreach (int depth in stackalloc[] { BackDepth, FullDepth, RimDepth }) PieceOf(p, Gauge, depth);
        PieceOf(p, Icon, UnderDepth);
        PieceOf(p, Icon, OverDepth);
        p.Sweep(Glow);
    }

    // each has a name of its own, by which it is kept
    static NativePicture PieceOf(NativePictures p, string symbol, int depth) =>
        p.Part(symbol, depth switch { BackDepth => "under", OverDepth => "sign", FullDepth => "full", _ => "rim" }, static (name, _) => string.IsNullOrEmpty(name), 0, Transform2D.Identity, from: depth, to: depth);

    protected override void Make()
    {
        var all = NewLayer();
        bar = new LayerTrack(all, pics.Tracks(Window).Parts.Find(static c => c.Name == BarName));
        DrawPicture(all, PieceOf(pics, Gauge, BackDepth), Vector2.Zero);
        full = NewLayer(all);
        RenderingServer.CanvasItemSetClip(full.Id, true);
        DrawPicture(full, PieceOf(pics, Gauge, FullDepth), Vector2.Zero);
        DrawPicture(NewLayer(all), PieceOf(pics, Gauge, RimDepth), Vector2.Zero);
    }

    protected override bool Moves => base.Moves || part.Moving;

    protected override void Move(double delta)
    {
        base.Move(delta);
        if (!part.Moving) return;
        part.Advance(delta);
        bar.Show(part.Frame);
    }

    protected override void Fill()
    {
        bar.Show(part.Frame);
        // a movie keeps a place in twentieths of a pixel
        float now = MathF.Floor((float)part.Share * FullWide * 20 + .5f) / 20;
        if (now != wide)
        {
            wide = now;
            RenderingServer.CanvasItemSetCustomRect(full.Id, true, new Rect2(0, 0, wide, FullHigh));
            RenderingServer.CanvasItemSetVisible(full.Id, wide > 0);
        }
        for (int i = 0; i < part.Laps.Count; i++)
        {
            if (i == marks.Count) marks.Add(NewMark());
            Show(marks[i], part.Laps[i]);
        }
        part.Drawn();
    }

    Mark NewMark()
    {
        var place = NewLayer();
        DrawPicture(place, PieceOf(pics, Icon, UnderDepth), Vector2.Zero);
        var glow = NewLayer(place, additive: true);
        RenderingServer.CanvasItemSetTransform(glow.Id, pics.TransformOf(Icon, GlowName) ?? Transform2D.Identity);
        pics.Sweep(Glow).Draw(glow);
        DrawPicture(NewLayer(place), PieceOf(pics, Icon, OverDepth), Vector2.Zero);
        return new() { Place = place, Glow = glow };
    }

    static void Show(Mark mark, NativeTimerGauge.Lap lap)
    {
        if (mark.X != lap.X) RenderingServer.CanvasItemSetTransform(mark.Place.Id, new Transform2D(0, new Vector2((float)(mark.X = lap.X), 0)));
        if (mark.Near != lap.Near) RenderingServer.CanvasItemSetVisible(mark.Glow.Id, (mark.Near = lap.Near).Value);
    }
}

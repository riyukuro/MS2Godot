using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>A window's inner clip that does not stand at the root's corner, the gauge in it and the lights that run over it.</summary>
sealed partial class ScrollCanvas
{
    const string GaugeClip = "m_gauge", GaugeText = "m_exp", GaugeFill = "m_statusbar", GaugeEdge = "m_eff";
    /// <summary>The gauge in the running movie: where its fill starts, how wide it gets, and how far before its end the light stands.</summary>
    const float FillX = 5, FillWide = 326, FillHigh = 34;
    static readonly Vector2 EdgeAt = new(-3, -5);

    DrawLayer gauge, gaugeFill, gaugeEdge, gaugeText;
    readonly List<DrawLayer> shines = new();
    double flash = -1;
    int flashFrame = -1;

    static Vector2 InnerOf(ScrollPlan plan) => At(plan.InnerAt.X, plan.InnerAt.Y);
    Vector2 InOf(Piece part) => part.In == plan.Inner ? InnerOf(plan) : Vector2.Zero;

    /// <summary>What has layers of its own and is not in the page's picture.</summary>
    static bool OwnLayer(ScrollPlan plan, string name)
    {
        if (name == plan.Gauge) return true;
        foreach (var (clip, _, _) in plan.Shines) if (clip == name) return true;
        return false;
    }

    static string GaugeOf(ScrollPlan plan) => plan.Inner + "/" + plan.Gauge;
    static NativePicture GaugeBack(NativePictures p, ScrollPlan plan)
    {
        int n = 0;
        return p.Part(GaugeOf(plan) + "/" + GaugeClip, "back", (name, _) => string.IsNullOrEmpty(name) && n++ == 0, 0, Transform2D.Identity);
    }
    static NativePicture GaugeBar(NativePictures p, ScrollPlan plan)
    {
        string clip = GaugeOf(plan) + "/" + GaugeClip;
        return p.Get(clip + "/" + GaugeFill, 0, p.TransformOf(clip, GaugeFill) ?? Transform2D.Identity);
    }

    static void AskGauge(NativePictures p, ScrollPlan plan)
    {
        foreach (var (clip, _, _) in plan.Shines) p.Sweep(plan.Inner + "/" + clip);
        if (plan.Gauge == null) return;
        string gauge = GaugeOf(plan) + "/" + GaugeClip;
        GaugeBack(p, plan);
        GaugeBar(p, plan);
        p.Tracks(gauge);
        p.Sweep(gauge + "/" + NativeArt.Running, added: true);
        p.Sweep(gauge + "/" + GaugeEdge);
        Only(p, GaugeOf(plan), GaugeText);
    }

    void MakeGauge()
    {
        string clip = GaugeOf(plan) + "/" + GaugeClip;
        gauge = NewLayer();
        Put(gauge, InnerOf(plan) + (pics.PlaceAt(plan.Inner, plan.Gauge, plan.InnerPages[ScrollPlan.ChosenPage])?.At.Origin ?? Vector2.Zero));
        var bar = NewLayer(gauge);
        Put(bar, pics.PlaceOf(GaugeOf(plan), GaugeClip) ?? Vector2.Zero);
        DrawPicture(bar, GaugeBack(pics, plan), Vector2.Zero);
        gaugeFill = NewLayer(bar);
        RenderingServer.CanvasItemSetClip(gaugeFill.Id, true);
        DrawPicture(gaugeFill, GaugeBar(pics, plan), Vector2.Zero);
        var shine = pics.Tracks(clip).Parts.Find(static p => p.Name == null && p.Pictures == null);
        if (shine != null) pics.Sweep(clip + "/" + NativeArt.Running, added: true).Draw(NewLayer(gaugeFill, true), shine.Frames[0].Xf.Origin);
        gaugeEdge = NewLayer(bar);
        pics.Sweep(clip + "/" + GaugeEdge).Draw(gaugeEdge, add: false);
        pics.Sweep(clip + "/" + GaugeEdge).Draw(NewLayer(gaugeEdge, true), add: true);
        gaugeText = NewLayer(gauge);
        foreach (var (name, _, once) in plan.Shines)
        {
            var l = NewLayer(true);
            shines.Add(l);
            RenderingServer.CanvasItemSetVisible(l.Id, false);
            if (!once) pics.Sweep(plan.Inner + "/" + name).Draw(l);
        }
    }

    void DrawGauge()
    {
        var shown = win.Board.Gauge;
        RenderingServer.CanvasItemSetVisible(gauge.Id, shown != null);
        gaugeText.Clear();
        if (shown == null) return;
        // a movie keeps a place in twentieths of a pixel
        float wide = MathF.Floor((float)shown.Share * FillWide * 20 + .5f) / 20;
        RenderingServer.CanvasItemSetVisible(gaugeFill.Id, wide > 0);
        RenderingServer.CanvasItemSetCustomRect(gaugeFill.Id, true, new Rect2(FillX, 0, wide, FillHigh));
        Put(gaugeEdge, EdgeAt + new Vector2(wide, 0));
        foreach (var field in Only(pics, GaugeOf(plan), GaugeText).Texts) DrawRich(gaugeText, field, shown.Text, Vector2.Zero, shrinks: true);
    }

    /// <summary>Shows the lights of the page. One that plays once does so when the page <paramref name="came"/>, not in a window that opens with it.</summary>
    void ShowShines(bool came)
    {
        flash = flashFrame = -1;
        for (int i = 0; i < shines.Count; i++)
        {
            var (name, page, once) = plan.Shines[i];
            bool on = pageShown == page && (came || !once);
            RenderingServer.CanvasItemSetVisible(shines[i].Id, on);
            if (on && pics.PlaceAt(plan.Inner, name, plan.InnerPages[pageShown]) is { } at) RenderingServer.CanvasItemSetTransform(shines[i].Id, at.At.Translated(InnerOf(plan)));
            if (on && once) flash = 0;
        }
        if (flash == 0) Flash(0);
    }

    void Flash(double delta)
    {
        flash += delta;
        for (int i = 0; i < shines.Count; i++)
        {
            if (!plan.Shines[i].Once) continue;
            var clip = pics.Sweep(plan.Inner + "/" + plan.Shines[i].Clip);
            int frame = (int)(flash * clip.Fps);
            if (frame == flashFrame) return;
            flashFrame = frame;
            shines[i].Clear();
            if (frame < clip.Frames) clip.DrawFrame(shines[i], frame);
            else flash = -1;
        }
    }
}

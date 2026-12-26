using Godot;
using Ms2.Ui.Hud;
using Marks = Ms2.Ui.Hud.NativeShieldBar.Marks;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// The bar of a target's shield, drawn from <see cref="NativeShieldBar"/>: the movie's own clip played frame by frame, with the shield,
/// the texts and the skill's slot in it, and the light over the whole screen. A hit on the shield draws its number and nothing else.
/// The pictures, their places and the text formats come from the player's own movie file.
/// </summary>
public sealed partial class ShieldBarCanvas : NativeWindowCanvas
{
    public const string Movie = "uilapenshardshieldbar";
    const string Root = "UILapenshardShieldBar", GaugeName = "m_gauge", Gauge = Root + "/" + GaugeName, Shield = "m_renderShield", Slot = "m_slot", Glow = Root + "/m_screenEffect";
    /// <summary>The glow's picture is as wide and as high.</summary>
    const float GlowSize = 512;

    static readonly NoticeFilm.Rules Rules = new() { Holes = [Shield, Slot], Without = ["m_guideShield", "m_remainTime", "m_hp"] };

    readonly NativeShieldBar bar;
    DrawLayer body, shield, time, hp, slot, clock, glow;
    NoticeFilm film, light;
    LiveField timeField, hpField;
    Vector2 stands, textsAt;
    Transform2D glowAt;

    public ShieldBarCanvas(NativeShieldBar bar, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, null, bar, assets, art, image, missing)
    {
        this.bar = bar;
        Name = "ShieldBar";
    }

    public static void Ask(NativePictures pics)
    {
        NoticeFilm.Ask(pics, Gauge, Rules);
        NoticeFilm.Ask(pics, Glow);
        pics.Get(Gauge + "/" + Shield, 0);
        Texts(pics);
    }

    static NativePicture Texts(NativePictures pics) => pics.Part(Gauge, "texts", static (name, _) => name is "m_remainTime" or "m_hp", 0, Transform2D.Identity);

    protected override void Make()
    {
        body = NewLayer();
        film = new NoticeFilm(this, pics, body, Gauge, Rules);
        stands = pics.TransformAt(Root, GaugeName, NativeShieldBar.GrownFrame)?.Origin ?? Vector2.Zero;
        if (film.Hole(Shield) is { } hole)
        {
            shield = NewLayer(hole);
            DrawPicture(shield, pics.Get(Gauge + "/" + Shield, 0), Vector2.Zero);
            var lights = NewLayer(shield, true);
            DrawPicture(lights, pics.Get(Gauge + "/" + Shield, 0), Vector2.Zero, true);
            (time, hp) = (NewLayer(hole), NewLayer(hole));
            textsAt = -(pics.PlaceOf(Gauge, Shield) ?? Vector2.Zero);
        }
        else pics.Fail("no shield in the bar");
        if (film.Hole(Slot) is { } box) (slot, clock) = (NewLayer(box), NewLayer(box));
        else pics.Fail("no slot in the bar");
        foreach (var t in Texts(pics).Texts) if (t.Name == "m_hp") hpField = new(t); else timeField = new(t);
        if (hpField == null || timeField == null) pics.Fail("no text field in the bar");
        glow = NewLayer();
        light = new NoticeFilm(this, pics, glow, Glow);
    }

    protected override void Fill()
    {
        var what = bar.TakeMarks();
        if ((what & Marks.Frame) != 0) ShowFrame();
        if ((what & Marks.Share) != 0) RenderingServer.CanvasItemSetTransform(shield.Id, new Transform2D(new Vector2((float)bar.Share, 0), new Vector2(0, 1), Vector2.Zero));
        if ((what & Marks.Hp) != 0) DrawLive(hp, hpField, bar.Breaks ? default : bar.Hp.Text, textsAt);
        if ((what & Marks.Time) != 0) DrawLive(time, timeField, bar.Breaks ? default : bar.Time.Text, textsAt);
        if ((what & Marks.Slot) != 0) DrawSlot(0);
        if ((what & (Marks.Clock | Marks.Slot)) != 0)
        {
            clock.Clear();
            if (bar.CooldownLeft > 0) DrawClock(clock, Vector2.Zero, bar.Look, bar.CooldownLeft, bar.Look.Total);
        }
        bar.Drawn();
    }

    protected override void DrawSlot(int shown)
    {
        DrawSlotLook(slot, shown, bar.Look, false);
        SetGray(slot, bar.Gray);
    }

    protected override BagSlotLook ShownLook(int shown) => shown == 0 ? bar.Look : null;

    void ShowFrame()
    {
        var (at, alpha) = pics.PlaceAt(Root, GaugeName, bar.Grown) ?? (Transform2D.Identity, 1);
        RenderingServer.CanvasItemSetTransform(body.Id, new Transform2D(at.X, at.Y, at.Origin - stands));
        RenderingServer.CanvasItemSetModulate(body.Id, new Color(1, 1, 1, alpha));
        film.Show(bar.Frame);
        RenderingServer.CanvasItemSetVisible(glow.Id, !bar.Breaks);
        if (bar.Breaks) return;
        light.Show(bar.Light);
        // over all of the screen, wherever the bar stands
        var screen = GetViewportRect();
        var to = GetGlobalTransformWithCanvas().AffineInverse() * new Transform2D(new Vector2(screen.Size.X / GlowSize, 0), new Vector2(0, screen.Size.Y / GlowSize), screen.Position);
        if (to != glowAt) RenderingServer.CanvasItemSetTransform(glow.Id, glowAt = to);
    }
}

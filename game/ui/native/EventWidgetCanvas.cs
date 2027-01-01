using System;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>An event's small widget, drawn from <see cref="NativeEventWidget"/> with the player's own movie file: the ground and the
/// title, the reward in its slot, the gauge or the button in its place. The light round a slot whose reward waits is played by the
/// renderer, nothing is drawn again for it.</summary>
public sealed partial class EventWidgetCanvas : NativeWindowCanvas
{
    public const string Movie = "uieventwidgetdialog";
    static readonly StringName NodeName = "EventWidget";
    const string Dialog = "UIEventWidgetDialog", TitleField = Dialog + "/m_title", Gauge = Dialog + "/m_gageBar", Full = Gauge + "/m_gage",
        Light = Dialog + "/m_effect", Sparks = "export_effect_particle3", Button = Dialog + "/m_rewardBtn";
    /// <summary>The sparks' place in the light, from the widget's own corner, and how much larger they are.</summary>
    static readonly Vector2 LightAt = new(-13, 14), SparksIn = new(3.3f, 2.05f);
    const float SparksSize = 1.933f;
    const float GaugeInset = 2;
    static readonly Vector2 TitleAt = new(5, 8);

    readonly NativeEventWidget part;
    DrawLayer ground, words, slotGround, slotUnder, slot, slotOver, light, sparks;
    Part button;
    double high;
    bool lit;

    public EventWidgetCanvas(NativeEventWidget part, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, null, part, assets, art, image, missing)
    {
        this.part = part;
        Name = NodeName;
    }

    static NativePicture Ground(NativePictures p, double high) =>
        p.Part(Dialog, "ground", static (n, _) => string.IsNullOrEmpty(n), 0, new Transform2D(new Vector2(1, 0), new Vector2(0, (float)(high / NativeEventWidget.Height)), Vector2.Zero));
    static NativePicture SlotGround(NativePictures p) => Only(p, "export_slot", "m_defaultSlotBg");
    static NativePicture LightOf(NativePictures p) => p.Part(Light, "ring", static (n, _) => string.IsNullOrEmpty(n), 0, Transform2D.Identity, to: 1);
    static NativePicture SparksOf(NativePictures p, int frame) => p.Get(Sparks, frame, Transform2D.Identity.Scaled(new Vector2(SparksSize, SparksSize)));

    /// <summary>All the pictures of the widget.</summary>
    public static void Ask(NativePictures p)
    {
        Ground(p, NativeEventWidget.Height);
        Ground(p, NativeEventWidget.PhoneHeight);
        p.Get(TitleField);
        Only(p, Gauge, "m_back");
        p.Get(Full);
        p.Get(Gauge);
        SlotGround(p);
        foreach (string s in BagSlotLook.Symbols) if (p.Has(s)) p.Get(s);
        LightOf(p);
        for (int f = p.Timeline(Sparks).Frames - 1; f >= 0; f--) SparksOf(p, f);
        Rests(p, Button);
    }

    protected override void Make()
    {
        (ground, words) = (NewLayer(), NewLayer());
        (slotGround, slotUnder, slot, slotOver) = (NewLayer(), NewLayer(), NewLayer(), NewLayer());
        DrawPicture(slotGround, SlotGround(pics), SlotAt);
        foreach (var l in new[] { slotUnder, slot, slotOver }) Put(l, new Transform2D(0, SlotAt));
        MakeGlow();
        (light, sparks) = (NewLayer(), NewLayer(additive: true));
        button = NewPart(Button, 0, DrawButton);
    }

    protected override void Fill()
    {
        part.Drawn();
        if (high != part.High)
        {
            high = part.High;
            ground.Clear();
            DrawPicture(ground, Ground(pics, high), Vector2.Zero);
        }
        words.Clear();
        var field = pics.Get(TitleField).Texts[0];
        DrawTextWithin(words, field, part.Title, TitleAt, field.Rect.Size.X - 4, middle: true);
        if (!part.Full)
        {
            float y = (float)part.FootY;
            DrawPicture(words, Only(pics, Gauge, "m_back"), new Vector2(4, y));
            float wide = (float)(NativeEventWidget.GaugeWidth * part.Part);
            if (wide > 0) DrawPicture(words, pics.Stretch(Full, wide, pics.Get(Full).Bounds.Size.Y), new Vector2(4 + GaugeInset, y + GaugeInset));
            // out of the gauge, whose place for it has the letters' dark edge
            DrawTextWithin(words, pics.Get(Gauge).Texts[0], part.Progress, new Vector2(4, y), 60);
        }
        DrawSlot(0);
        GlowOn(part.SlotOver ? 0 : -1, SlotAt);
        ShowLight(part.Full);
        if (!part.Full) { if (button.State != null) Hide(button); }
        else if (button.State != part.ButtonLook || button.Index != (part.Phone ? 1 : 0))
        {
            button.Index = part.Phone ? 1 : 0;
            Show(button, part.ButtonLook);
        }
    }

    static readonly Vector2 SlotAt = new((float)NativeEventWidget.SlotBox.X, (float)NativeEventWidget.SlotBox.Y);

    protected override BagSlotLook ShownLook(int shown) => part.Look;
    protected override void DrawSlot(int shown) => DrawSlotLook(slotUnder, slot, slotOver, 0, part.Look, false);

    void DrawButton(Part p) => DrawPicture(p.Layer, pics.Get(p.Symbol, p.Frame), new Vector2(4, (float)part.FootY));

    void ShowLight(bool on)
    {
        if (on == lit) return;
        lit = on;
        light.Clear();
        sparks.Clear();
        if (!on) return;
        DrawPicture(light, LightOf(pics), LightAt);
        int frames = pics.Timeline(Sparks).Frames;
        for (int f = 0; f < frames; f++)
        {
            RenderingServer.CanvasItemAddAnimationSlice(sparks.Id, frames / Fps, f / Fps, (f + 1) / Fps);
            DrawPicture(sparks, SparksOf(pics, f), LightAt + SparksIn);
        }
    }
}

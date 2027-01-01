using System;
using System.Collections.Generic;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The row of minimized limited offers, drawn from <see cref="NativeAdPushBadges"/> with the player's own movie file. A card has
/// its layers for as long as the row is that long; only what changed on it is drawn again, so a second that passes draws one line of
/// text.</summary>
public sealed partial class AdPushCanvas : NativeWindowCanvas
{
    public const string Movie = "uiadpushdialog";
    static readonly StringName NodeName = "LimitedOffers";
    const string Card = "UIAdPushDialog_limited_min", Button = "export_btn_minimize_window";
    static readonly Vector2 SlotAt = new((float)NativeAdPushBadges.SlotBox.X, (float)NativeAdPushBadges.SlotBox.Y);
    static readonly BagSlotLook NoLook = new();

    /// <summary>The layers of one card, and what is drawn in them.</summary>
    sealed class Layers
    {
        public DrawLayer Root, Ground, Clock, Words, SlotGround, SlotUnder, Slot, SlotOver;
        public Part Button;
        public NativeAdPushBadges.Badge Of;
        public string Time;
        public float At = float.NaN;
    }

    readonly NativeAdPushBadges part;
    readonly List<Layers> cards = new();

    public AdPushCanvas(NativeAdPushBadges part, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, null, part, assets, art, image, missing)
    {
        this.part = part;
        Name = NodeName;
    }

    static NativePicture Ground(NativePictures p) =>
        p.Part(Card, "ground", static (n, _) => string.IsNullOrEmpty(n) || n == "m_bg", 0, Transform2D.Identity);
    static NativePicture Clock(NativePictures p) => Only(p, Card, "m_clock");
    static PictureText TimeField(NativePictures p) => Only(p, Card, "m_remainTime").Texts[0].Inside;
    static NativePicture SlotGround(NativePictures p) => Only(p, "export_slot", "m_defaultSlotBg");
    static readonly Transform2D ButtonIn = Transform2D.Identity.Scaled(new Vector2(.8f, .8f)).Translated(new Vector2((float)NativeAdPushBadges.OpenBox.X, (float)NativeAdPushBadges.OpenBox.Y));
    static NativePicture ButtonOf(NativePictures p, int frame) => p.Get(Button, frame, ButtonIn);

    /// <summary>All the pictures of the row.</summary>
    public static void Ask(NativePictures p)
    {
        Ground(p);
        Clock(p);
        TimeField(p);
        for (int f = p.Timeline(SlotOver).Frames - 1; f >= 0; f--) p.Get(SlotOver, f);
        SlotGround(p);
        Rests(p, Button, frame => ButtonOf(p, frame));
    }

    /// <summary>The cards' own layer; the light of a slot lies over all of them.</summary>
    DrawLayer row;

    protected override void Make()
    {
        row = NewLayer();
        MakeGlow();
    }

    Layers NewCard()
    {
        var c = new Layers { Root = NewLayer(inside: row) };
        (c.Ground, c.Clock, c.Words) = (NewLayer(inside: c.Root), NewLayer(inside: c.Root), NewLayer(inside: c.Root));
        (c.SlotGround, c.SlotUnder, c.Slot, c.SlotOver) = (NewLayer(inside: c.Root), NewLayer(inside: c.Root), NewLayer(inside: c.Root), NewLayer(inside: c.Root));
        foreach (var l in new[] { c.SlotUnder, c.Slot, c.SlotOver }) Put(l, SlotAt);
        c.Button = NewPart(Button, cards.Count, DrawButton, NewLayer(inside: c.Root));
        return c;
    }

    static void Put(DrawLayer l, Vector2 at) => RenderingServer.CanvasItemSetTransform(l.Id, new Transform2D(0, at));

    protected override void Fill()
    {
        part.Drawn();
        var shown = part.Shown;
        while (cards.Count < shown.Count) cards.Add(NewCard());
        for (int i = 0; i < cards.Count; i++)
        {
            var c = cards[i];
            if (i >= shown.Count) { Empty(i); continue; }
            var of = shown[i];
            float at = (float)(i * NativeAdPushBadges.Step - part.Row);
            if (at != c.At) Put(c.Root, new Vector2(c.At = at, 0));
            if (of != c.Of) DrawCard(i, of);
            if (of.ShowTime && c.Time != of.Time)
            {
                c.Time = of.Time;
                c.Words.Clear();
                var field = TimeField(pics);
                DrawTextWithin(c.Words, field, of.Time, Vector2.Zero, field.Rect.Size.X - 4, middle: true);
            }
            string look = part.ButtonLook(i);
            if (c.Button.State != look) Show(c.Button, look);
        }
        int lit = part.SlotOver;
        GlowOn(lit, lit < 0 ? Vector2.Zero : SlotAt + new Vector2(cards[lit].At, 0));
    }

    void DrawCard(int i, NativeAdPushBadges.Badge of)
    {
        var c = cards[i];
        if (c.Of == null)
        {
            DrawPicture(c.Ground, Ground(pics), Vector2.Zero);
            DrawPicture(c.SlotGround, SlotGround(pics), SlotAt);
        }
        c.Of = of;
        c.Time = null;
        c.Words.Clear();
        c.Clock.Clear();
        if (of.ShowTime) DrawPicture(c.Clock, Clock(pics), Vector2.Zero);
        DrawSlot(i);
    }

    void Empty(int i)
    {
        var c = cards[i];
        if (c.Of == null) return;
        (c.Of, c.Time) = (null, null);
        foreach (var l in new[] { c.Ground, c.Clock, c.Words, c.SlotGround }) l.Clear();
        DrawSlot(i);
        Hide(c.Button);
    }

    protected override BagSlotLook ShownLook(int shown) => shown < cards.Count && cards[shown].Of is { } of ? of.Look : NoLook;
    protected override void DrawSlot(int shown) => DrawSlotLook(cards[shown].SlotUnder, cards[shown].Slot, cards[shown].SlotOver, shown, ShownLook(shown), false);

    void DrawButton(Part p) => DrawPicture(p.Layer, ButtonOf(pics, p.Frame), Vector2.Zero);
}

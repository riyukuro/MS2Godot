using System;
using System.Collections.Generic;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The weekly reward's detail window (uidungeonpopuprewarddialog): the counts on the left, the gauge with its steps and their
/// items, and the button that starts the week's count again. A version's picture says where the parts are and whether it has the block
/// with the counts.</summary>
public sealed partial class PopupRewardCanvas : PlacedCanvas
{
    public const string Movie = "uidungeonpopuprewarddialog";
    const string Dialog = "UIDungeonPopupRewardDialog", United = Dialog + "/m_unitedReward", GaugeBar = United + "/m_gauge";
    const string Item = "UIDungeonSearchUnitedRewardItem", ItemGround = Item + "/m_bg", Point = Item + "/m_point", Check = Item + "/m_check";
    const string Count = "UIDungeonSearch_button_level", Reset = "export_btn_type_b_148", Info = "export_btn_info";
    const string WeeklyTitle = "rewardWeeklyTitle", WeeklyText = "m_rewardWeekly", DailyText = "m_rewardDaily";
    /// <summary>The counts move up by this much where the reset button stands below them (FUN_140e142f0).</summary>
    const float ResetLift = 22;
    static readonly StringName NodeName = "PopupRewardCanvas";
    readonly PopupRewardWindow win;
    readonly PopupRewardWindowHost host;
    public PopupRewardWindow Window => win;
    readonly Vector2 dialogAt, unitedAt;
    DrawLayer gauge, grounds;

    public PopupRewardCanvas(PopupRewardWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        (this.host, win) = (host, host.Window);
        dialogAt = -Corner(pics);
        unitedAt = dialogAt + (pics.PlaceOf(Dialog, "m_unitedReward") ?? Vector2.Zero);
        Name = NodeName;
    }

    public static void Ask(NativePictures p)
    {
        Rests(p, Exit);
        Own(p, Dialog); Own(p, United); p.Get(GaugeBar);
        Own(p, Item); p.Get(ItemGround); p.Get(Point); p.Get(Check);
        Own(p, Count); Rests(p, Reset); Rests(p, Info);
        AskSlots(p); AskSlotLight(p);
    }

    /// <summary>The window's top left corner in the dialog's own places: the title bar's.</summary>
    static Vector2 Corner(NativePictures p) => p.BoundsOf(Dialog, "m_dragBar")?.Position ?? Vector2.Zero;

    /// <summary>The places the running version's picture has.</summary>
    public static PopupRewardPlaces PlacesOf(NativePictures p)
    {
        var corner = Corner(p);
        var bar = p.BoundsOf(Dialog, "m_dragBar") ?? default;
        var close = (p.PlaceOf(Dialog, "m_closeButton") ?? Vector2.Zero) - corner;
        var united = (p.PlaceOf(Dialog, "m_unitedReward") ?? Vector2.Zero) - corner;
        var reset = united + (p.PlaceOf(United, "m_unitedRewardResetButton") ?? Vector2.Zero);
        var info = united + (p.PlaceOf(United, "m_infoIcon") ?? Vector2.Zero);
        bool block = p.TransformOf(United, WeeklyText) is { } t && Math.Abs(t.X.X) > 0.01f;
        return new(bar.Size.X, 218, bar.Size.Y, new(close.X, close.Y, 26, 27), new(reset.X, reset.Y, 148, 38), united.X, united.Y, block,
            block && p.PlaceOf(United, "m_infoIcon") != null ? new(info.X, info.Y, 22, 22) : default);
    }

    protected override bool Members(string binding, List<(string Name, object Value)> members) => host.Members(binding, members);
    protected override bool HasLight => false;
    protected override int? LitSlots => OnWindow;

    protected override void Make()
    {
        base.Make();
        (gauge, grounds) = (NewLayer(inside: Back), NewLayer(inside: Back));
        DrawPicture(gauge, pics.Get(GaugeBar), Vector2.Zero);
    }

    protected override Face? FaceOf(in Place p) => (PopupRewardPart)p.Part switch
    {
        PopupRewardPart.Close => new(Exit),
        PopupRewardPart.Info => new(Info),
        PopupRewardPart.Reset => new(Reset, "$s_dungeon_popup_reward_reset") { Grows = true },
        _ => null,
    };

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        var m = win.Model;
        Ground(back, Dialog, dialogAt);
        Ground(back, United, unitedAt);
        var bar = pics.TransformOf(United, "m_gauge") ?? Transform2D.Identity;
        float unit = (pics.BoundsOf(United, "m_gauge")?.Size.X ?? 1) / Math.Max(0.001f, Math.Abs(bar.X.X));
        Put(gauge, new Transform2D(new Vector2((float)m.Gauge / unit, 0), bar.Y, unitedAt + bar.Origin));
        grounds.Clear();
        for (int i = 0; i < m.Steps.Count; i++) Step(m.Steps[i], i, front);
        if (!win.At.CountBlock) return;
        // the counts alone make room for the button
        var lift = unitedAt - At(0, m.ResetVisible ? ResetLift : 0);
        var title = Field(United, WeeklyTitle);
        Lines(front, title, assets.Str(title.Initial), unitedAt, middle: true);
        DrawText(front, Field(United, WeeklyText), m.Weekly, lift, middle: true);
        if (m.DailyVisible) One(front, United, DailyText, m.Daily, lift);
    }

    void Step(in PopupRewardStep s, int i, DrawLayer front)
    {
        var at = unitedAt + At(s.X + PopupRewardPlaces.ClipX, PopupRewardPlaces.ClipY);
        if (s.ShowBg) DrawPicture(grounds, pics.Get(ItemGround), at + Of("m_bg"));
        Ground(grounds, Item, at);
        if (s.Reached) DrawPicture(grounds, pics.Get(Point), at + Of("m_point"));
        var box = win.SlotBox(i);
        NamedSlot(null, At(box.X, box.Y), s.Binding, new((int)PopupRewardPart.Slot, i));
        if (s.Reached) DrawPicture(front, pics.Get(Check), at + Of("m_check"));
        DrawPicture(front, Own(pics, Count), at + Of("m_rewardCount"));
        One(front, Count, TextField, s.Count, at + Of("m_rewardCount"));
    }

    Vector2 Of(string child) => pics.PlaceOf(Item, child) ?? Vector2.Zero;
}

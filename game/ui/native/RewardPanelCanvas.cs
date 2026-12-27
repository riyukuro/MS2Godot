using System;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>A window with the panel of the weekly dungeon rewards on it: the counts, the gauge with its steps and their items. The windows
/// differ in where the panel is.</summary>
public abstract partial class RewardPanelCanvas : PlacedCanvas
{
    const string Item = "UIDungeonSearchUnitedRewardItem", ItemGround = Item + "/m_bg", Point = Item + "/m_point", Check = Item + "/m_check";
    const string Count = "UIDungeonSearch_button_level";
    protected const string ResetButton = "export_btn_type_b_148", InfoButton = "export_btn_info";
    const string WeeklyTitle = "rewardWeeklyTitle", WeeklyText = "m_rewardWeekly", DailyText = "m_rewardDaily", Panel = "/m_unitedReward", Gauge = Panel + "/m_gauge";
    /// <summary>The counts move up by this much where the reset button stands below them (FUN_140e142f0).</summary>
    const float ResetLift = 22;
    readonly string united, gaugeBar;
    readonly int slotPart;
    DrawLayer gauge, grounds;

    protected RewardPanelCanvas(string movie, string dialog, int slotPart, NativeWindowHost host, PlacedWindow window, UiAssets assets, NativeWindowArt art,
        Func<string, Texture2D> image, Action<string> missing) : base(movie, host, window, assets, art, image, missing) =>
        (united, gaugeBar, this.slotPart) = (dialog + Panel, dialog + Gauge, slotPart);

    protected static void AskPanel(NativePictures p, string dialog)
    {
        Own(p, dialog + Panel); p.Get(dialog + Gauge);
        Own(p, Item); p.Get(ItemGround); p.Get(Point); p.Get(Check);
        Own(p, Count); Rests(p, ResetButton); Rests(p, InfoButton);
        AskSlots(p); AskSlotLight(p);
    }

    /// <summary>A version keeps the panel in its picture and shows it with no size.</summary>
    protected static bool HasPanel(NativePictures p, string dialog) => p.TransformOf(dialog, "m_unitedReward") is { } t && Math.Abs(t.X.X) > 0.01f;

    /// <summary>The panel's places in a window whose picture begins at a corner.</summary>
    protected static PopupRewardPlaces PanelOf(NativePictures p, string dialog, Vector2 corner, double width, double height, double bar)
    {
        string united = dialog + Panel;
        var close = (p.PlaceOf(dialog, "m_closeButton") ?? Vector2.Zero) - corner;
        var at = (p.PlaceOf(dialog, "m_unitedReward") ?? Vector2.Zero) - corner;
        var reset = at + (p.PlaceOf(united, "m_unitedRewardResetButton") ?? Vector2.Zero);
        var info = at + (p.PlaceOf(united, "m_infoIcon") ?? Vector2.Zero);
        bool block = p.TransformOf(united, WeeklyText) is { } t && Math.Abs(t.X.X) > 0.01f;
        return new(width, height, bar, new(close.X, close.Y, 26, 27), new(reset.X, reset.Y, 148, 38), at.X, at.Y, block,
            block && p.PlaceOf(united, "m_infoIcon") != null ? new(info.X, info.Y, 22, 22) : default);
    }

    /// <summary>The panel's places here; null where it is not shown.</summary>
    protected abstract PopupRewardPlaces PanelAt { get; }
    protected override int? LitSlots => OnWindow;

    protected override void Make()
    {
        base.Make();
        if (PanelAt == null) return;
        (gauge, grounds) = (NewLayer(inside: Back), NewLayer(inside: Back));
        DrawPicture(gauge, pics.Get(gaugeBar), Vector2.Zero);
    }

    protected void DrawPanel(PopupRewardModel m, DrawLayer back, DrawLayer front)
    {
        if (PanelAt is not { } places) return;
        var at = At(places.StepsX, places.StepsY);
        Ground(back, united, at);
        var bar = pics.TransformOf(united, "m_gauge") ?? Transform2D.Identity;
        float unit = (pics.BoundsOf(united, "m_gauge")?.Size.X ?? 1) / Math.Max(0.001f, Math.Abs(bar.X.X));
        Put(gauge, new Transform2D(new Vector2((float)m.Gauge / unit, 0), bar.Y, at + bar.Origin));
        grounds.Clear();
        for (int i = 0; i < m.Steps.Count; i++) Step(places, m.Steps[i], i, at, front);
        if (!places.CountBlock) return;
        // the counts alone make room for the button
        var lift = at - At(0, m.ResetVisible ? ResetLift : 0);
        var title = Field(united, WeeklyTitle);
        Lines(front, title, assets.Str(title.Initial), at, middle: true);
        DrawText(front, Field(united, WeeklyText), m.Weekly, lift, middle: true);
        if (m.DailyVisible) One(front, united, DailyText, m.Daily, lift);
    }

    void Step(PopupRewardPlaces places, in PopupRewardStep s, int i, Vector2 panel, DrawLayer front)
    {
        var at = panel + At(s.X + PopupRewardPlaces.ClipX, PopupRewardPlaces.ClipY);
        if (s.ShowBg) DrawPicture(grounds, pics.Get(ItemGround), at + Of("m_bg"));
        Ground(grounds, Item, at);
        if (s.Reached) DrawPicture(grounds, pics.Get(Point), at + Of("m_point"));
        var box = places.Slot(s.X);
        NamedSlot(null, At(box.X, box.Y), s.Binding, new(slotPart, i));
        if (s.Reached) DrawPicture(front, pics.Get(Check), at + Of("m_check"));
        DrawPicture(front, Own(pics, Count), at + Of("m_rewardCount"));
        One(front, Count, TextField, s.Count, at + Of("m_rewardCount"));
    }

    Vector2 Of(string child) => pics.PlaceOf(Item, child) ?? Vector2.Zero;
}

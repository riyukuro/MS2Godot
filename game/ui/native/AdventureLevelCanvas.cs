using System.Globalization;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The adventure level drawn natively: the picture of <see cref="AdventureLevelWindow"/>.</summary>
public sealed partial class AdventureLevelCanvas : PlacedCanvas
{
    public const string Movie = "uiadventureleveldialog";
    const string Dialog = "UIAdventureLevelDialog", Ability = "UIAdventureLevelDialog_ability_renderer", Mission = "UIAdventureLevelDialog_mission_render",
        Before = "export_btn_page_prev", After = "export_btn_page_next", Claim = "export_btn_type_b_156", Sparks = "export_effect_particle3";
    /// <summary>The frames of a mission: under way, its reward waits, taken.</summary>
    const int UnderWay = 0, Waits = 10, Taken = 20;
    const double FullBar = 540, BarHigh = 24;
    static readonly StringName NodeName = "AdventureLevelCanvas";
    static readonly PathArt way = new("UIAdventureLevelDialog_guideEntity", "UIAdventureLevelDialog_guideBar", AdventureLevelWindow.Way) { Locks = true };

    readonly AdventureLevelWindow win;
    readonly AdventureLevelView view;

    public AdventureLevelCanvas(AdventureLevelWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        view = win.View;
        Name = NodeName;
    }

    static string ExpBar(NativePictures p) => p.ClassOf(Dialog, "m_expBar") ?? "";
    static NativePicture Status(NativePictures p) => ChildAt(p, Ability, "m_abilityStatus", 0);
    static NativePicture StatusText(NativePictures p) => p.Part(Ability, "m_abilityStatus/text", static (n, _) => n == TextField, 0, Transform2D.Identity, within: "m_abilityStatus");
    static NativePicture Note(NativePictures p) => Only(p, Dialog, TextField);
    static NativePicture Card(NativePictures p, int frame) => p.Part(Mission, "ground", static (n, _) => n == null, frame, Transform2D.Identity);
    /// <summary>The sheet and the sign over a mission whose reward was taken.</summary>
    static NativePicture TakenPart(NativePictures p) => p.Part(Mission, "taken", static (n, _) => n == null, Taken, Transform2D.Identity, from: 2);
    static NativePicture FullPart(NativePictures p, double wide) => p.Fitted(ExpBar(p), "expbar", 0, At(wide, BarHigh));

    public static void Ask(NativePictures p)
    {
        AskCommon(p, null, 0);
        Frame(p, Dialog);
        p.Part(ExpBar(p), "ground", static (n, _) => n is null or TextField, 0, Transform2D.Identity);
        FullPart(p, FullBar);
        Only(p, Ability, "m_slotLock"); Only(p, Ability, "m_levelTextField"); Only(p, "export_slot", "m_defaultSlotBg");
        Status(p); StatusText(p); Note(p);
        Card(p, UnderWay); TakenPart(p);
        Only(p, Mission, "m_missionName"); Only(p, Mission, "m_slotName");
        p.Sweep(Sparks);
        Rests(p, Before); Rests(p, After); Rests(p, Claim);
        AskPath(p, way);
    }

    protected override bool BarStays(int list) => false;

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        var frame = Frame(pics, Dialog);
        DrawPicture(back, frame, Vector2.Zero);
        foreach (var t in frame.Texts) if (t.Initial is ['$', ..]) DrawWrapped(back, t, assets.Str(t.Initial), Vector2.Zero);
        DrawText(back, Named(pics.Get("export_label_title"), TextField), assets.Str("$s_adventure_level_dialog_title"), pics.PlaceOf(Dialog, "m_title") ?? At(78, 19));
        DrawWrapped(back, Named(Note(pics), TextField).Inside, assets.Str("$s_adventure_level_weekly_mission_desc"), Vector2.Zero);
        DrawText(front, Named(Only(pics, Dialog, "m_levelText"), "m_levelText"), view.LevelLine, Vector2.Zero);

        var at = pics.PlaceOf(Dialog, "m_expBar") ?? At(219.2, 268);
        var bar = pics.Part(ExpBar(pics), "ground", static (n, _) => n is null or TextField, 0, Transform2D.Identity);
        DrawPicture(front, bar, at);
        if (view.Part > 0) DrawPicture(front, FullPart(pics, Math.Max(1, FullBar * view.Part)), at + At(3, 3));
        DrawText(front, Named(bar, TextField), (100 * view.Part).ToString("0.00", CultureInfo.InvariantCulture) + " %", at);

        for (int i = 0; i < view.Abilities.Count; i++) DrawAbility(back, front, view.Abilities[i], At(AdventureLevelWindow.AbilityX + i % AdventureLevelWindow.InRow * AdventureLevelWindow.AbilityStep,
            AdventureLevelWindow.AbilityY + i / AdventureLevelWindow.InRow * AdventureLevelWindow.AbilityStepY));
    }

    void DrawAbility(DrawLayer back, DrawLayer l, AdventureAbility a, Vector2 at)
    {
        DrawPicture(back, Only(pics, "export_slot", "m_defaultSlotBg"), at);
        if (a.Locked) DrawPicture(l, Only(pics, Ability, "m_slotLock"), at);
        else
        {
            GroundIcon(new Rect2(at, new Vector2(60, 60)), a.Icon);
            var status = Status(pics);
            DrawPicture(l, status, at);
            DrawText(l, Named(StatusText(pics), TextField), "+" + a.Percent.ToString("0.0", CultureInfo.InvariantCulture) + "%", at);
        }
        if (a.Label.Length > 0) DrawText(l, Named(Only(pics, Ability, "m_levelTextField"), "m_levelTextField"), a.Label, at);
    }

    protected override Face? FaceOf(in Place p) => (AdventureSpot)p.Part switch
    {
        AdventureSpot.Close => new(Exit),
        AdventureSpot.Before => new(Before),
        AdventureSpot.After => new(After),
        AdventureSpot.Take => TakeFace(way),
        AdventureSpot.Item or AdventureSpot.PathItem => SlotFace(p),
        AdventureSpot.Goal => GoalFace(way, view.Path, p.Index, p.Index == view.Path.Here),
        AdventureSpot.Claim => new(Claim, AdventureLevelWindow.ClaimLabel),
        _ => null,
    };


    protected override void DrawRow(int list, int index, RowView v)
    {
        if (list == 0) { DrawPathRow(way, view.Path, index, v, view, false); return; }
        var m = view.Missions[index];
        DrawPicture(v.Under, Card(pics, UnderWay), Vector2.Zero);
        if (m.Reward != null) RowSlot(v, At(AdventureLevelWindow.ItemX, AdventureLevelWindow.ItemY), AdventureLevelWindow.ItemSize, view, m.Reward);
        DrawRich(v.Over, Named(Only(pics, Mission, "m_slotName"), "m_slotName"), m.ItemName, Vector2.Zero, shrinks: true);
        DrawRich(v.Over, Named(Only(pics, Mission, "m_missionName"), "m_missionName"), m.Text, Vector2.Zero, shrinks: true);
        if (m.Taken) DrawPicture(v.Over, TakenPart(pics), Vector2.Zero);
        else if (m.Ready) RowSweep(v, Sparks, pics.PlaceAt(Mission, "m_effect", Waits)?.At.Origin ?? At(72.5, 4), 1.87);
    }
}

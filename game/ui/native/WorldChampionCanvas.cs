using System;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The rewards of the world champion's season, drawn natively: the picture of <see cref="WorldChampionWindow"/>.</summary>
public sealed partial class WorldChampionCanvas : PlacedCanvas
{
    public const string Movie = "uiworldchampionrewarddialog";
    const string Dialog = "UIWorldChampionRewardDialog", Slot = "UIWorldChampionRewardDialog_fla.StepSlot_5", LevelButton = "UIWorldChampionRewardDialog_button_level",
        TitleSymbol = "UIWorldChampionRewardItemTitle", TitleChild = "m_rewardTitle", SeasonField = "m_curSeason", TextField = "textField", ClearChild = "m_clearIcon", GiftChild = "icon",
        Before = "export_btn_page_prev", After = "export_btn_page_next", GoButton = "export_btn_type_b_186", GuideButton = "export_btn_type_d_b", Sparks = "export_effect_particle4";
    const float SparksScale = 0.8f, GoLetters = 160, GiftRoom = 32;
    const int FloorDepth = 105;
    static readonly string[] signs = ["finish", "process", "hold"];
    static readonly Vector2 sparksAt = new(14.2f, 21.45f);
    static readonly StringName NodeName = "WorldChampionCanvas";

    readonly WorldChampionWindow window;
    readonly WorldChampionView view;
    DrawLayer steps, ring, reward;

    public WorldChampionCanvas(WorldChampionWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        window = host.Window;
        view = window.View;
        Name = NodeName;
    }

    /// <summary>A step's sign, without the light that plays around the current one.</summary>
    static NativePicture Sign(NativePictures p, string label) => p.Part(Slot, "sign", static (n, symbol) => n == null && symbol != Sparks, p.FrameOf(Slot, label), Transform2D.Identity);
    /// <summary>What the window shows by itself: the ground, and the light on the floor, which lies over the rewards and under the clear sign.</summary>
    static NativePicture Ground(NativePictures p) => p.Part(Dialog, "ground", static (n, _) => n == null, 0, Transform2D.Identity, to: FloorDepth - 1);
    static NativePicture Floor(NativePictures p) => p.Part(Dialog, "floor", static (n, _) => n == null, 0, Transform2D.Identity, from: FloorDepth);
    static NativePicture ClearSign(NativePictures p) => ChildAt(p, Dialog, ClearChild, 0);
    static NativePicture Gift(NativePictures p) => ChildAt(p, TitleSymbol, GiftChild, 0);

    public static void Ask(NativePictures p)
    {
        AskPlain(p, null, 0);
        Ground(p); Floor(p); Only(p, Dialog, TextField); Only(p, Dialog, SeasonField); Only(p, TitleSymbol, TextField); ClearSign(p); Gift(p);
        foreach (string label in signs) Sign(p, label);
        Rests(p, Before); Rests(p, After); Rests(p, GoButton); Rests(p, GuideButton); Rests(p, LevelButton);
        foreach (string state in new[] { "selected_up", "selected_over", "selected_down" }) p.Get(LevelButton, p.FrameOf(LevelButton, state));
        AskSlots(p);
        p.Sweep(Sparks);
    }

    /// <summary>This movie's title bar has no light.</summary>
    protected override bool HasLight => false;

    protected override void Make()
    {
        base.Make();
        steps = NewLayer();
        ring = NewLayer();
        pics.Sweep(Sparks).Draw(NewLayer(true, ring));
        reward = NewLayer();
    }

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        var frame = Ground(pics);
        DrawPicture(back, frame, Vector2.Zero);
        foreach (var t in frame.Texts) if (t.Initial is ['$', ..]) DrawText(back, t, assets.Str(t.Initial), Vector2.Zero);
        foreach (var t in Only(pics, Dialog, TextField).Texts) if (t.Initial is ['$', ..]) DrawRich(back, t, assets.Str(t.Initial), Vector2.Zero, shrinks: true);
    }

    protected override Face? FaceOf(in Place p) => (WorldChampionSpot)p.Part switch
    {
        WorldChampionSpot.Close => new(Exit),
        WorldChampionSpot.PageBack => new(Before),
        WorldChampionSpot.PageOn => new(After),
        WorldChampionSpot.Guide => new(GuideButton, WorldChampionView.GuideKey),
        WorldChampionSpot.Go => new(GoButton, WorldChampionView.GoKey) { Most = GoLetters },
        WorldChampionSpot.Step => new(LevelButton, view.Labels[p.Index]) { Selected = view.Chosen(p.Index) },
        WorldChampionSpot.Item => SlotFace(p),
        _ => null,
    };

    protected override void FillMore(PlacedMarks marks)
    {
        if ((marks & PlacedMarks.Content) == 0) return;
        steps.Clear();
        int now = -1;
        for (int i = 0; i < view.Shown; i++)
        {
            string label = view.SignOf(i);
            if (label == "process") now = i;
            DrawPicture(steps, Sign(pics, label), At(WorldChampionWindow.StepLeft(i), WorldChampionWindow.StepY));
        }
        RenderingServer.CanvasItemSetVisible(ring.Id, now >= 0);
        if (now >= 0)
            RenderingServer.CanvasItemSetTransform(ring.Id, new Transform2D(new Vector2(SparksScale, 0), new Vector2(0, SparksScale), At(WorldChampionWindow.StepLeft(now), WorldChampionWindow.StepY) + sparksAt));

        reward.Clear();
        DrawPicture(reward, Floor(pics), Vector2.Zero);
        DrawRich(reward, Only(pics, Dialog, SeasonField).Texts[0], view.Season, Vector2.Zero, shrinks: true);
        var title = Field(TitleSymbol, TextField);
        var at = pics.PlaceOf(Dialog, TitleChild) ?? Vector2.Zero;
        // a label of a sign and a name: its line stands in the middle of its height
        DrawTextWithin(reward, title, view.Reward, at, title.Rect.Size.X - 4, middle: true);
        // the present stands right before the letters, which stand in the middle
        DrawPicture(reward, Gift(pics), at + new Vector2((float)Math.Round(title.Rect.GetCenter().X - WidthOf(title, view.Reward) / 2 - GiftRoom), 0));
        if (view.Clear) DrawPicture(reward, ClearSign(pics), Vector2.Zero);
        for (int i = 0; i < view.Items.Count; i++)
            GroundSlot(At(window.ItemX(i), WorldChampionWindow.ItemY), WorldChampionWindow.ItemSize, view, view.Items[i], hit: new PlaceHit((int)WorldChampionSpot.Item, i));
    }
}

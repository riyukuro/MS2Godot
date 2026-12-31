using System;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The rewards of the world champion's season, drawn natively: the picture of <see cref="WorldChampionWindow"/>.</summary>
public sealed partial class WorldChampionCanvas : PlacedCanvas
{
    public const string Movie = "uiworldchampionrewarddialog";
    const string Dialog = "UIWorldChampionRewardDialog", Slot = "UIWorldChampionRewardDialog_fla.StepSlot_5", LevelButton = "UIWorldChampionRewardDialog_button_level",
        TitleSymbol = "UIWorldChampionRewardItemTitle", TitleChild = "m_rewardTitle", SeasonField = "m_curSeason", TextField = "textField", ClearChild = "m_clearIcon",
        Before = "export_btn_page_prev", After = "export_btn_page_next", GoButton = "export_btn_type_b_186", GuideButton = "export_btn_type_d_b", Sparks = "export_effect_particle4";
    const float SparksScale = 0.8f, GoLetters = 160;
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
    static NativePicture ClearSign(NativePictures p) => ChildAt(p, Dialog, ClearChild, 0);

    public static void Ask(NativePictures p)
    {
        AskCommon(p, null, 0);
        Frame(p, Dialog); Only(p, Dialog, TextField); Only(p, Dialog, SeasonField); Only(p, TitleSymbol, TextField); ClearSign(p);
        foreach (string label in signs) Sign(p, label);
        Rests(p, Before); Rests(p, After); Rests(p, GoButton); Rests(p, GuideButton); Rests(p, LevelButton);
        foreach (string state in new[] { "selected_up", "selected_over", "selected_down" }) p.Get(LevelButton, p.FrameOf(LevelButton, state));
        AskSlots(p);
        p.Sweep(Sparks);
    }

    protected override void Make()
    {
        steps = NewLayer();
        ring = NewLayer();
        pics.Sweep(Sparks).Draw(NewLayer(true, ring));
        reward = NewLayer();
        base.Make();
    }

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        var frame = Frame(pics, Dialog);
        DrawPicture(back, frame, Vector2.Zero);
        foreach (var t in frame.Texts) if (t.Initial is ['$', ..]) DrawText(back, t, assets.Str(t.Initial), Vector2.Zero);
        foreach (var t in Only(pics, Dialog, TextField).Texts) if (t.Initial is ['$', ..]) DrawRich(back, t, assets.Str(t.Initial), Vector2.Zero, shrinks: true);
    }

    protected override Face? FaceOf(in Place p) => (WorldChampionSpot)p.Part switch
    {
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
        DrawRich(reward, Only(pics, Dialog, SeasonField).Texts[0], view.Season, Vector2.Zero, shrinks: true);
        One(reward, TitleSymbol, TextField, view.Reward, pics.PlaceOf(Dialog, TitleChild) ?? Vector2.Zero);
        if (view.Clear) DrawPicture(reward, ClearSign(pics), Vector2.Zero);
        for (int i = 0; i < view.Items.Count; i++)
            GroundSlot(At(window.ItemX(i), WorldChampionWindow.ItemY), WorldChampionWindow.ItemSize, view, view.Items[i], hit: new PlaceHit((int)WorldChampionSpot.Item, i));
    }
}

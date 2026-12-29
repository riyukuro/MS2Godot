using System;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The end of a survival round, drawn natively: the picture of <see cref="SurvivalResultWindow"/>. Both halves are the movie's own clips,
/// which come and go by their own timelines; at rest nothing moves.</summary>
public sealed partial class SurvivalResultCanvas : PlacedCanvas
{
    public const string Movie = "uisurvivalgameresultdialog";
    const string Dialog = "survival_game_reuslt_dialog", Top = Dialog + "/m_top", Panel = Dialog + "/m_bottom", LevelBar = "m_survival_exp_bar", Text = "/m_Text", Gauge = LevelBar + "/m_exp_bar/m_gauge", LevelUp = LevelBar + "/m_survival_level_up_eff",
        Exp = LevelBar + "/m_exp_bar" + Text, Level = LevelBar + "/m_survival_level_text", Flash = LevelUp + "/m_bar", FlashSymbol = Panel + "/" + Flash, FlashText = "m_survival_level_up_text", Arrow = "m_svlLevelBuffUpIcon", Items = "m_RewardItems",
        LevelHead = "m_txtMapleSurvivalLevel", Rating = "m_survival_rating" + Text, Prestige = "m_reward_hero_exp" + Text, Earned = "m_reward_exp" + Text, Leave = "m_btnExit", Watch = "m_btnWatch",
        Headline = "m_messgeText/m_name", Place = "m_text/m_textRanking" + Text, Kills = "m_text/m_textKill" + Text, Time = "m_text/m_textPlayTime" + Text,
        LeaveButton = "UISurvivalGameResultDialog_btn_exit", WatchButton = "UISurvivalGameResultDialog_btn_watch";
    static readonly NoticeFilm.Rules topRules = new() { Without = ["m_firework1", "m_firework2", "m_firework3", "m_firework4"] }, panelRules = new()
    {
        Moved = [Gauge, Arrow, LevelUp], Holes = [Items, Flash, Leave], Without = [Watch, "m_eventBenefitsAdvExp", "m_eventBenefitsCharExp"],
    };
    const double GaugeX = 5, GaugeEdge = 8;
    static readonly Vector2 panelAt = At(0, SurvivalResultWindow.PanelY);
    static readonly StringName NodeName = "SurvivalResultCanvas";

    readonly SurvivalResultWindow win;
    readonly SurvivalResultView view;
    DrawLayer topLayer, buttonsIn, slotsIn;
    NoticeFilm top, panel;
    LayerTrack flashLight, flashWords;
    int flashFrom;
    double arrowX;
    int shownTop = -1, shownPanel = -1, shownClock = -1;

    public SurvivalResultCanvas(SurvivalResultWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        view = win.View;
        Name = NodeName;
    }

    public static void Ask(NativePictures p)
    {
        NoticeFilm.Ask(p, Top, topRules);
        NoticeFilm.Ask(p, Panel, panelRules);
        p.Tracks(FlashSymbol); p.Get(FlashSymbol + "/" + FlashText);
        Rests(p, LeaveButton); Rests(p, WatchButton);
        AskSlots(p);
    }

    protected override bool HasLight => false;
    protected override DrawLayer ButtonsIn => buttonsIn;
    protected override DrawLayer SlotsIn => slotsIn;

    protected override void Make()
    {
        topLayer = NewLayer();
        top = new NoticeFilm(this, pics, topLayer, Top, topRules);
        var low = NewLayer();
        RenderingServer.CanvasItemSetTransform(low.Id, new Transform2D(0, panelAt));
        panel = new NoticeFilm(this, pics, low, Panel, panelRules);
        var tracks = pics.Tracks(Panel);
        // the base draws the buttons and the items where they stand in the window; what they hang on moves them only on their way in and out
        buttonsIn = Hung(Leave); slotsIn = Hung(Items);
        arrowX = RestOf(Arrow).Origin.X;
        flashFrom = tracks.Parts.Find(static t => t.Name == LevelBar).First;
        MakeFlash(panel.Hole(Flash));
        base.Make();
        ShowFrame();

        Transform2D RestOf(string name) => tracks.Parts.Find(t => t.Name == name).Frames[SurvivalResultWindow.PanelOpened].Xf;
        DrawLayer Hung(string name)
        {
            var l = NewLayer(panel.Hole(name));
            RenderingServer.CanvasItemSetTransform(l.Id, (new Transform2D(0, panelAt) * RestOf(name)).AffineInverse());
            return l;
        }
    }

    /// <summary>The light that goes along the gauge with a new level, and the words that flash up with it and stay.</summary>
    void MakeFlash(DrawLayer inside)
    {
        var clip = pics.Tracks(FlashSymbol);
        var light = clip.Parts.Find(static p => p.Name == null);
        flashLight = new LayerTrack(NewLayer(inside, additive: true), light);
        DrawPicture(flashLight.Layer, light.Pictures[0], Vector2.Zero, true);
        var words = NewLayer(inside);
        flashWords = new LayerTrack(words, clip.Parts.Find(static p => p.Name == FlashText), adds: true);
        One(words, Named(pics.Get(FlashSymbol + "/" + FlashText), "m_mesoText"), Words(SurvivalResultView.LevelUpKey), Vector2.Zero);
    }

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        RenderingServer.CanvasItemSetTransform(topLayer.Id, new Transform2D(0, At((SurvivalResultWindow.Wide - SurvivalResultWindow.TopWide) / 2, SurvivalResultWindow.FromBottom - view.StageHigh)));
        foreach (var w in top.Texts) w.Say(w.Name switch { Headline => view.Headline, Place => view.Place, Kills => view.Kills, Time => view.Time, _ => Words(w.Field.Initial) });
        foreach (var w in panel.Texts)
            w.Say(w.Name switch
            {
                Rating => view.Rating ?? Words(SurvivalResultView.UnrankedKey), Level => view.Level, Exp => view.Exp ?? Words(SurvivalResultView.MostKey),
                Prestige => view.Prestige, Earned => view.Earned, _ => Words(w.Field.Initial),
            });
        // the size of the letters may be another one
        top.Renew(); panel.Renew();
        top.Write(Write); panel.Write(Write);
        if (panel.Text(LevelHead + "/textField") is { } head) win.HeadWide = WidthOf(head.Field, head.Text);
        RenderingServer.CanvasItemSetTransform(panel.Hole(Gauge).Id, new Transform2D(new Vector2((float)view.Share, 0), new Vector2(0, 1), At(GaugeX * (1 - view.Share), 0)));
        RenderingServer.CanvasItemSetVisible(panel.Hole(Gauge).Id, view.Share > 0);
        RenderingServer.CanvasItemSetVisible(panel.Hole(LevelUp).Id, view.Rose);
        for (int i = 0; i < view.Items.Count; i++)
            if (view.Items[i] != null) GroundSlot(At(SurvivalResultWindow.ItemsX[i], SurvivalResultWindow.PanelY + SurvivalResultWindow.ItemY), SurvivalResultWindow.ItemSize, view, view.Items[i]);
        ShowFrame();
    }

    void Write(NoticeFilm.Words w, Color? color)
    {
        if (w.Name is Headline or Rating) Lines(w.Layer, w.Field, w.Name == Headline ? Escape(w.Text) : w.Text, Vector2.Zero);
        else if (w.Name == Exp)
        {
            // large letters leave some of the gauge free beside them
            double room = w.Field.Rect.Size.X - 2 * GaugeEdge;
            One(w.Layer, w.Field, w.Text, Vector2.Zero, room);
            GaugeFree = (w.Field.Rect.Size.X - WidthOf(w.Field, w.Text, room)) / 2;
        }
        else One(w.Layer, w.Field, w.Text, Vector2.Zero);
    }

    /// <summary>What the words on the level's gauge leave free at each side, for a check.</summary>
    public double GaugeFree { get; private set; }

    void ShowArrow()
    {
        // the movie shows it once the panel stands
        RenderingServer.CanvasItemSetVisible(panel.Hole(Arrow).Id, view.Bonus && shownPanel >= SurvivalResultWindow.PanelOpened);
        RenderingServer.CanvasItemSetTransform(panel.Hole(Arrow).Id, new Transform2D(0, At(SurvivalResultWindow.BonusX + win.HeadWide - arrowX, 0)));
    }

    protected override bool Moves => base.Moves || shownTop != win.TopFrame || shownPanel != win.PanelFrame || shownClock != win.PanelClock || view.Leaving;
    protected override void Move(double delta)
    {
        base.Move(delta);
        if (shownTop != win.TopFrame || shownPanel != win.PanelFrame || shownClock != win.PanelClock) ShowFrame();
    }

    void ShowFrame()
    {
        (shownTop, shownPanel, shownClock) = (win.TopFrame, win.PanelFrame, win.PanelClock);
        top.Show(shownTop); panel.Show(shownPanel, shownClock);
        int flash = Math.Clamp(shownClock - flashFrom, 0, SurvivalResultWindow.FlashRests);
        flashLight.Show(flash); flashWords.Show(flash);
        ShowArrow();
        // letters that are shown larger are drawn again for that size
        top.Write(Write); panel.Write(Write);
    }

    protected override Face? FaceOf(in Place p) => (SurvivalResultSpot)p.Part switch
    {
        SurvivalResultSpot.Watch => new(WatchButton, SurvivalResultView.WatchKey) { Most = LineIn(p) },
        SurvivalResultSpot.Leave => new(LeaveButton, SurvivalResultView.LeaveKey) { Most = LineIn(p) },
        SurvivalResultSpot.Item => SlotFace(p),
        _ => null,
    };
}

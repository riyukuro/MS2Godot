using System.Globalization;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The lobby of the survival round, drawn natively: the picture of <see cref="SurvivalLobbyWindow"/>.</summary>
public sealed partial class SurvivalLobbyCanvas : PlacedCanvas
{
    public const string Movie = "uimaplesurvivaldialog";
    const string Dialog = "UIMapleSurvivalDialog", Page = Dialog + "/m_mainPage", Mark = Page + "/m_rankMarkMovie", Gauge = "m_survivalLevelGauge", Level = "m_survivalLevelText", Exp = "m_survivalLevelExpText",
        Season = "m_seasonTitle", Period = "m_seasonPeriod", Rating = "m_ratingText", Most = Page + "/m_rewardMaxMovie", Reward = Page + "/m_rewardMovie", RewardText = "m_survivalLevelRewardText", Shine = Reward + "/m_eff1",
        Search = Page + "/m_progressIcon", Found = Search + "/@11,0", FoundText = "m_text", FoundSign = "@3,0", Register = "UIMapleSurvivalDialog_btn_register", Unregister = "UIMapleSurvivalDialog_btn_unregister",
        InfoButton = "export_btn_type_a_156", RankingButton = "export_btn_type_d_a", TakeButton = "export_btn_type_b", Sign = "export_btn_info";
    const int SearchGround = 4, SearchRadar = 5, ShineGround = 1, ShineLight = 2;
    /// <summary>What a long label leaves free at each end of the small button.</summary>
    const double TakeEdge = 9;
    const double GaugeWide = 360, GaugeHigh = 30;
    static readonly Vector2 pageAt = At(SurvivalLobbyWindow.PageX, SurvivalLobbyWindow.PageY), gaugeAt = pageAt + At(22, 436), markAt = pageAt + At(441, 421), mostAt = pageAt + At(30, 497),
        rewardAt = At(SurvivalLobbyWindow.RewardX, SurvivalLobbyWindow.RewardY), shineAt = rewardAt + At(-2.5, 15.8), searchAt = pageAt + At(311, 257), foundAt = searchAt + At(20, 24), foundTextAt = At(-181, 60);
    static readonly StringName NodeName = "SurvivalLobbyCanvas";
    static readonly Func<string, string, bool> all = static (_, _) => true, still = static (n, _) => n is null or "textField", fields = static (n, _) => n is Level or Exp or Season or Period or Rating, plain = static (n, _) => n is null;

    readonly SurvivalLobbyView view;
    readonly DrawLayer[] shines = new DrawLayer[SurvivalLobbyView.Slots];
    DrawLayer search, searchText;
    ShaderMaterial textFades, signFades;      // kept as long as their layers

    public SurvivalLobbyCanvas(SurvivalLobbyWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        view = host.Window.View;
        Name = NodeName;
    }

    static NativePicture PageOf(NativePictures p) => p.Part(Page, "ground", still, 0, Transform2D.Identity);
    static NativePicture FieldsOf(NativePictures p) => p.Part(Page, "fields", fields, 0, Transform2D.Identity);
    static NativePicture GaugeOf(NativePictures p, double wide) => p.Fitted(Page, Gauge, 0, At(wide, GaugeHigh));
    static NativePicture MarkOf(NativePictures p, int grade) => p.Get(Mark, p.FrameOf(Mark, "_" + grade.ToString(CultureInfo.InvariantCulture)), Scaled(0.7, 0.7));
    static NativePicture ShineOf(NativePictures p, int depth) => p.Part(Shine, depth == ShineGround ? "ground" : "light", all, 0, Transform2D.Identity, from: depth, to: depth, nested: depth == ShineLight ? NativePictures.Plays : 0);
    static NativePicture SearchOf(NativePictures p, bool radar) => p.Part(Search, radar ? "radar" : "ground", all, 0, Transform2D.Identity, from: radar ? SearchRadar : 0, to: radar ? SearchRadar : SearchGround, nested: radar ? NativePictures.Plays : 0);

    public static void Ask(NativePictures p)
    {
        AskCommon(p, null, 0);
        Frame(p, Dialog);
        PageOf(p); FieldsOf(p); GaugeOf(p, GaugeWide);
        for (int i = 0; i <= SurvivalLobbyView.Grades; i++) MarkOf(p, i);
        p.Get(Most);
        p.Part(Reward, "ground", plain, 0, Transform2D.Identity);
        Only(p, Reward, RewardText);
        ShineOf(p, ShineGround); ShineOf(p, ShineLight);
        SearchOf(p, false); SearchOf(p, true);
        p.Tracks(Found);
        p.Get(Found + "/" + FoundText); p.Get(Found + "/" + FoundSign);
        Rests(p, Register); Rests(p, Unregister); Rests(p, InfoButton); Rests(p, RankingButton); Rests(p, TakeButton); Rests(p, Sign);
        AskSlots(p);
    }

    protected override void Make()
    {
        base.Make();
        for (int i = 0; i < shines.Length; i++)
        {
            var l = shines[i] = NewLayer();
            RenderingServer.CanvasItemSetTransform(l.Id, new Transform2D(0, shineAt + At(i * SurvivalLobbyWindow.SlotStep, 0)));
            DrawPicture(l, ShineOf(pics, ShineGround), Vector2.Zero);
            ShineOf(pics, ShineLight).Play(NewLayer(true, l).Id, Vector2.Zero, pics.Rate, FrameRateClock.RenderTime, add: true);
        }
        search = NewLayer();
        DrawPicture(search, SearchOf(pics, false), searchAt);
        SearchOf(pics, true).Play(NewLayer(inside: search).Id, searchAt, pics.Rate, FrameRateClock.RenderTime);
        var parts = pics.Tracks(Found).Parts;
        searchText = NewLayer(inside: search);
        textFades = NativeSweep.Breathe(searchText, parts.Find(static p => p.Name == FoundText));
        var sign = NewLayer(inside: search);
        DrawPicture(sign, pics.Get(Found + "/" + FoundSign), foundAt);
        signFades = NativeSweep.Breathe(sign, parts.Find(static p => p.Name == null));
    }

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        DrawPicture(back, Frame(pics, Dialog), Vector2.Zero);
        One(back, Named(pics.Get("export_label_title"), TextField), Words(SurvivalLobbyView.TitleKey), pics.PlaceOf(Dialog, "m_title") ?? At(78, 19));
        var page = PageOf(pics);
        DrawPicture(back, page, pageAt);
        foreach (var t in page.Texts) Lines(back, t.Inside, Words(t.Initial), pageAt);
        var said = FieldsOf(pics);
        One(back, Named(said, Season).Inside, view.Season, pageAt);
        Lines(back, Named(said, Period).Inside, Escape(view.Period), pageAt);
        if (Math.Floor(GaugeWide * view.Share) is >= 1 and var wide) DrawPicture(back, GaugeOf(pics, wide), gaugeAt);
        One(back, Named(said, Exp), view.Exp, pageAt);
        One(back, Named(said, Level), view.Level, pageAt);
        DrawPicture(back, MarkOf(pics, view.Grade), markAt);
        One(back, Named(said, Rating), view.Rating, pageAt);
        DrawReward(back);
    }

    void DrawReward(DrawLayer l)
    {
        if (view.RewardOf == null)
        {
            var most = pics.Get(Most);
            DrawPicture(l, most, mostAt);
            foreach (var t in most.Texts) Lines(l, t, Words(t.Initial), mostAt);
            return;
        }
        DrawPicture(l, pics.Part(Reward, "ground", plain, 0, Transform2D.Identity), rewardAt);
        One(l, Named(Only(pics, Reward, RewardText), RewardText), view.RewardOf, rewardAt);
        for (int i = 0; i < view.Rewards.Count; i++)
            if (view.Rewards[i] != null) GroundSlot(At(SurvivalLobbyWindow.SlotX + i * SurvivalLobbyWindow.SlotStep, SurvivalLobbyWindow.SlotY), SurvivalLobbyWindow.SlotSize, view, view.Rewards[i]);
    }

    protected override Face? FaceOf(in Place p) => (LobbySpot)p.Part switch
    {
        LobbySpot.Close => new(Exit),
        LobbySpot.Act => new(view.Waits ? Unregister : Register, view.Waits ? SurvivalLobbyView.CancelKey : SurvivalLobbyView.RegisterKey) { Most = LineIn(p) },
        LobbySpot.Info => new(InfoButton, SurvivalLobbyView.InfoKey) { Most = LineIn(p) },
        LobbySpot.Ranking => new(RankingButton, SurvivalLobbyView.RankingKey) { Most = LineIn(p) },
        LobbySpot.GradeInfo => new(Sign),
        LobbySpot.Take => new(TakeButton, SurvivalLobbyView.TakeKey) { Most = LineIn(p, TakeEdge) },
        LobbySpot.Reward => SlotFace(p),
        _ => null,
    };

    protected override void FillMore(PlacedMarks marks)
    {
        if ((marks & PlacedMarks.Content) == 0) return;
        for (int i = 0; i < shines.Length; i++) RenderingServer.CanvasItemSetVisible(shines[i].Id, view.RewardOf != null && view.Gained && view.Rewards[i] != null);
        RenderingServer.CanvasItemSetVisible(search.Id, view.Waits);
        searchText.Clear();
        if (view.Waits) Lines(searchText, Named(pics.Get(Found + "/" + FoundText), TextField), Words(SurvivalLobbyView.SearchKey), foundAt + foundTextAt);
    }
}

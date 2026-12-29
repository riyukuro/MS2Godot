using System.Globalization;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The window of the ranked fights between two players, drawn natively: the picture of <see cref="RankDuelWindow"/>.</summary>
public sealed partial class RankDuelCanvas : PlacedCanvas
{
    public const string Movie = "uirankpvpdialog";
    const string Dialog = "PvpRankDialog", RegisterPage = Dialog + "/m_registerPage", ListPage = Dialog + "/m_statisticsPage", Mark = RegisterPage + "/m_rankMark", Row = ListPage + "/m_history1",
        Shop = "rank_pvp_honor_shop_button", Register = "PvpRankDialog_register_button", Unregister = "PvpRankDialog_unregister_button", TabButton = "export_renderer_category", Check = "export_checkbox_white",
        Info = "export_btn_info", GradesButton = "export_btn_type_d_a", Jobs = "export_job_icon_partysearch", Gauge = "m_gauge", Honor = "export_icon_honor";
    const double TabOwn = 137, GradesOwn = 70, GaugeWide = 367, GaugeHigh = 30, RowStep = 40;
    static readonly Vector2 pageAt = At(RankDuelWindow.PageX, RankDuelWindow.PageY), listAt = At(RankDuelWindow.ListX, RankDuelWindow.ListY), rowAt = At(76, 110), markAt = At(441, 418), gaugeAt = At(18.05, 422.85), honorAt = At(26, 428);
    static readonly StringName NodeName = "RankDuelCanvas";
    static readonly Func<string, string, bool> still = static (n, c) => n is null or "textField" && c is not ("export_btn_info" or Efc or Honor), fields = static (n, _) => n is "m_rewardText" or "m_seasonWinCount" or "m_seasonBestRating" or "m_rating",
        listStill = static (n, _) => n is null or "m_totalHistory", rowTexts = static (n, _) => n != "jobIcon";

    readonly RankDuelView view;

    public RankDuelCanvas(RankDuelWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        view = host.Window.View;
        Name = NodeName;
    }

    static NativePicture PageOf(NativePictures p) => p.Part(RegisterPage, "ground", still, 0, Transform2D.Identity);
    static NativePicture FieldsOf(NativePictures p) => p.Part(RegisterPage, "fields", fields, 0, Transform2D.Identity);
    static NativePicture ListOf(NativePictures p) => p.Part(ListPage, "ground", listStill, 0, Transform2D.Identity);
    static NativePicture RowOf(NativePictures p) => p.Part(Row, "texts", rowTexts, 0, Transform2D.Identity);
    static NativePicture GaugeOf(NativePictures p, double part) => p.Fitted(RegisterPage, Gauge, 0, At(Math.Max(1, GaugeWide * part), GaugeHigh));
    static NativePicture MarkOf(NativePictures p, int grade) => p.Get(Mark, p.FrameOf(Mark, "_" + grade.ToString(CultureInfo.InvariantCulture)), Scaled(0.7, 0.7));

    public static void Ask(NativePictures p)
    {
        AskCommon(p, null, 0);
        Frame(p, Dialog);
        PageOf(p); FieldsOf(p); ListOf(p); RowOf(p); GaugeOf(p, 1);
        for (int i = 1; i <= RankDuelView.Grades; i++) MarkOf(p, i);
        for (int i = p.Timeline(Jobs).Frames - 1; i >= 0; i--) p.Get(Jobs, i);
        AskStretched(p, TabButton, RankDuelWindow.TabWide / TabOwn);
        AskStretched(p, GradesButton, RankDuelWindow.GradesWide / GradesOwn);
        Rests(p, Shop); Rests(p, Register); Rests(p, Unregister); Rests(p, Info);
        AskCheck(p, Check);
        p.Get(Honor);
    }

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        DrawPicture(back, Frame(pics, Dialog), Vector2.Zero);
        DrawTitle(back);
        if (view.Tab == 0) DrawRegister(back); else DrawHistory(back);
    }

    void DrawTitle(DrawLayer l)
    {
        var title = pics.Get("export_label_title");
        One(l, Named(title, TextField), Words(RankDuelView.TitleKey), pics.PlaceOf(Dialog, "m_title") ?? At(78, 19));
    }

    void DrawRegister(DrawLayer l)
    {
        var page = PageOf(pics);
        DrawPicture(l, page, pageAt);
        foreach (var t in page.Texts) Lines(l, t.Inside, Words(t.Initial), pageAt);
        if (view.RewardPart > 0) DrawPicture(l, GaugeOf(pics, view.RewardPart), pageAt + gaugeAt);
        DrawPicture(l, pics.Get(Honor), pageAt + honorAt);
        var said = FieldsOf(pics);
        One(l, Named(said, "m_rewardText"), view.Reward, pageAt, color: view.Over ? Tint(RankPvPDialogController.RedColor) : null);
        One(l, Named(said, "m_seasonWinCount"), view.Wins, pageAt);
        One(l, Named(said, "m_seasonBestRating"), view.Best, pageAt);
        DrawPicture(l, MarkOf(pics, view.Grade), pageAt + markAt);
        One(l, Named(said, "m_rating"), view.Rating, pageAt);
    }

    void DrawHistory(DrawLayer l)
    {
        var page = ListOf(pics);
        DrawPicture(l, page, listAt);
        foreach (var t in page.Texts) One(l, t, t.Name == "m_totalHistory" ? view.Total : Words(t.Initial), listAt);
        var row = RowOf(pics);
        for (int i = 0; i < view.History.Count; i++)
        {
            var (r, at) = (view.History[i], listAt + rowAt + At(0, i * RowStep));
            DrawPicture(l, pics.Get(Jobs, pics.FrameOf(Jobs, "_" + r.Sign.ToString(CultureInfo.InvariantCulture))), at);
            One(l, Named(row, "jobName"), r.Job, at);
            One(l, Named(row, "winCount"), r.Wins, at);
            One(l, Named(row, "winRate"), r.Rate, at, color: Tint(r.RateColor));
        }
    }

    static Color Tint(int rgb) => new((uint)rgb << 8 | 0xff);

    protected override Face? FaceOf(in Place p) => (DuelSpot)p.Part switch
    {
        DuelSpot.Close => new(Exit),
        DuelSpot.Tab => new(TabButton, RankDuelView.TabKey(p.Index)) { Wide = TabOwn, Lower = 5.5f },
        DuelSpot.Shop => new(Shop, RankDuelView.ShopKey) { Most = LineIn(p) },
        DuelSpot.Act => new(view.Registered ? Unregister : Register, view.Registered ? RankDuelView.CancelKey : RankDuelView.RegisterKey) { Most = LineIn(p) },
        DuelSpot.Observe => new(Check, RankDuelView.ObserveKey) { Selected = view.Observes, Room = Box(28.7, 2, RankDuelWindow.CheckWide - 28.7, 22) },
        DuelSpot.ObserveInfo or DuelSpot.GradeInfo => new(Info),
        DuelSpot.Grades => new(GradesButton, RankDuelView.GradesKey) { Wide = GradesOwn, Most = LineIn(p) },
        _ => null,
    };
}

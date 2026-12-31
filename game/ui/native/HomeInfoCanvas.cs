using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The home's info panel drawn by the engine (<see cref="HomeInfoWindow"/>) from the pictures of the game's own movie.</summary>
public sealed partial class HomeInfoCanvas : PlacedCanvas
{
    public const string Movie = "uihomeinfodialog";
    const string Dialog = "uihomeinfodialog_dialog", Panel = "uihomeinfodialog_homeinfopanel", Build = "uihomeinfodialog_homeconvenientpanel", Scroller = "export_scroll",
        Fold = "uihomeinfodialog_btn_minmax", Channel = "uihomeinfodialog_dropdown_channel", Edit = "uihomeinfodialog_btn_setting", Report = "uihomeinfodialog_btn_houseReport", Vote = "uihomeinfodialog_btn_recommend",
        Service = "uihomeinfodialog_btn_housefunction", ServiceIcon = "UIHomeInfoDialog_fla.buff_housefunction_14", Row = "uihomeinfodialog_itemrenderer", Take = "export_btn_cancel", BalanceButton = "export_btn_type_a_142", MeratIcon = "export_icon_merat";
    static readonly StringName NodeName = "HomeInfoCanvas";
    static readonly Func<string, string, bool> bare = static (n, _) => n is null;
    static readonly string[] services = ["_bank", "_doctor", "_guest_book", "_exit", "_exit_preview"];
    const double IconSize = 0.8;
    static readonly Vector2 VoteMiddle = At(10, 10);

    readonly HomeInfoWindow win;
    readonly HomeInfoView view;

    public HomeInfoCanvas(HomeInfoWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        view = win.View;
        Name = NodeName;
    }

    protected override bool HasLight => false;
    protected override string BarOf(int list) => Scroller;

    static NativePicture PanelOf(NativePictures p, string form) => p.Part(Panel, "frame", bare, p.FrameOf(Panel, form), Transform2D.Identity);
    static NativePicture PreviewTexts(NativePictures p) => p.Part(Panel, "words", static (n, _) => n is "m_itemName" or "m_creator" or TextField or "m_extensionArea" or "m_extensionHeight", p.FrameOf(Panel, "preview"), Transform2D.Identity);
    static NativePicture BuildFrame(NativePictures p) => p.Part(Build, "frame", bare, 0, Transform2D.Identity);
    static NativePicture ButtonOf(NativePictures p, int frame) => p.Part(Service, "face", bare, frame, Transform2D.Identity);
    static NativePicture IconOf(NativePictures p, int service) => p.Get(ServiceIcon, p.FrameOf(ServiceIcon, services[service]), Scaled(IconSize, IconSize));
    static NativePicture ChannelOf(NativePictures p) => p.Get(Channel, p.State(Channel, "disabled").End);
    static NativePicture MeratOf(NativePictures p, bool red) => p.Get(MeratIcon, p.FrameOf(MeratIcon, red ? "rbmerat" : "bmerat"));

    public static void Ask(NativePictures p)
    {
        AskBar(p, Scroller, HomeInfoWindow.BarWide, HomeInfoWindow.NoticeBarHeight - 2 * HomeInfoWindow.Arrow, HomeInfoWindow.ListBarHeight - 2 * HomeInfoWindow.Arrow);
        Frame(p, Dialog);
        PanelOf(p, "self"); PanelOf(p, "preview");
        PreviewTexts(p);
        BuildFrame(p);
        ChannelOf(p);
        MeratOf(p, false); MeratOf(p, true);
        foreach (string s in new[] { Fold, Edit, Report, Vote, Take, BalanceButton }) Rests(p, s);
        foreach (string s in new[] { "selected_up", "selected_over", "selected_down" }) p.Get(Fold, p.State(Fold, s).End);
        Rests(p, Service, f => ButtonOf(p, f));
        for (int i = 0; i < services.Length; i++) IconOf(p, i);
        p.Part(Row, "face", bare, 0, Transform2D.Identity);
        p.Get(Clock, 1);
    }

    // ---- the ground

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        var now = view.Now;
        DrawPicture(back, Frame(pics, Dialog), Vector2.Zero);
        var channel = ChannelOf(pics);
        var at = At(HomeInfoWindow.ChannelX, HomeInfoWindow.ChannelY);
        DrawPicture(back, channel, at);
        // over the minimap's own channel, and with its letters
        DrawText(back, Named(channel, TextField), now.Channel, at);
        if (win.ShowsWords)
        {
            var panel = At(0, HomeInfoWindow.PanelY);
            DrawPicture(back, PanelOf(pics, "self"), panel);
            One(back, Middle(Field(Panel, "m_address")), now.Address, panel);
            One(back, Panel, "m_constructScore", now.Score, panel);
        }
        else if (win.ShowsPreview)
        {
            var panel = At(0, HomeInfoWindow.PanelY);
            DrawPicture(back, PanelOf(pics, "preview"), panel);
            var words = PreviewTexts(pics);
            One(back, Named(words, "m_itemName"), now.Preview.Name, panel);
            One(back, Named(words, "m_creator"), now.Preview.Creator, panel);
            One(back, Named(words, TextField), assets.Str("$s_home_info_homesize"), panel);
            One(back, Named(words, "m_extensionArea"), now.Preview.Area, panel);
            One(back, Named(words, "m_extensionHeight"), now.Preview.Height, panel);
        }
        if (win.ShowsBuild) DrawBuild(back);
    }

    void DrawBuild(DrawLayer l)
    {
        var at = At(0, win.BuildY);
        DrawPicture(l, BuildFrame(pics), at);
        DrawPicture(l, MeratOf(pics, view.Now.RedMerat), at + (pics.PlaceOf(Build, "m_merat") ?? At(8, 53)));
        One(l, Build, "m_balanceMeso", view.Now.Meso, at);
        One(l, Build, "m_balanceMerat", view.Now.Merat, at);
        // both titles have the same name
        foreach (var t in Only(pics, Build, "m_notice").Texts) One(l, t, assets.Str(t.Initial), at);
    }

    // ---- the lists

    protected override void DrawRow(int list, int row, RowView v)
    {
        if (list == 0)
        {
            var t = Field(Panel, "m_notice");
            t = t with { Rect = t.Rect with { Position = Vector2.Zero } };
            var block = BlockOf(t, Plain(view.Now.Notice));
            t = Taller(t, block.Height + 4 - t.Rect.Size.Y);
            DrawBlock(v.Over, t, block, Vector2.Zero, v.Top);
            win.SetNotice(block.Height + 4);
            return;
        }
        DrawPicture(v.Under, pics.Part(Row, "face", bare, 0, Transform2D.Identity), Vector2.Zero);
        One(v.Over, Row, "m_charName", view.Helpers[row], Vector2.Zero);
    }

    protected override Face? FaceOf(in Place p) => (HomeInfoSpot)p.Part switch
    {
        HomeInfoSpot.Fold => new(Fold) { Selected = view.Folded },
        HomeInfoSpot.Edit => new(Edit),
        HomeInfoSpot.Report => new(Report),
        HomeInfoSpot.Vote => new(Vote) { Off = VoteMiddle },
        HomeInfoSpot.Bank or HomeInfoSpot.Doctor or HomeInfoSpot.Book or HomeInfoSpot.Leave => new(Service) { Part = bare },
        HomeInfoSpot.Balance => new(BalanceButton, "$s_home_info_construct_balance"),
        HomeInfoSpot.Remove => new(Take),
        _ => null,
    };

    // ---- the services' pictures and the clocks over them: a pressed button's stands lower

    sealed class ServiceView { public DrawLayer Icon, Clock; public int Shown = -1; public Vector2 At; }
    readonly ServiceView[] shown = new ServiceView[4];
    readonly BagSlotLook words = new();

    protected override void Make()
    {
        base.Make();
        for (int i = 0; i < shown.Length; i++)
        {
            var icon = NewLayer(inside: Over);
            shown[i] = new ServiceView { Icon = icon, Clock = NewLayer(inside: icon) };
            RenderingServer.CanvasItemSetTransform(shown[i].Clock.Id, Scaled(IconSize, IconSize));
        }
    }

    protected override void FillMore(PlacedMarks m)
    {
        if ((m & PlacedMarks.Content) != 0)
        {
            (words.Sec, words.Min, words.Hour, words.Day) = (MessageBoxData.Common(0x5ce), MessageBoxData.Common(0x5cc), MessageBoxData.Common(0x5ca), MessageBoxData.Common(0x5cb));
            foreach (var s in shown) s.Shown = -1;
        }
        for (int i = 0; i < shown.Length; i++) ShowService(i, (m & PlacedMarks.Content) != 0);
        if ((m & (PlacedMarks.Content | HomeInfoWindow.Clocks)) == 0) return;
        for (int i = 0; i < 2; i++)
        {
            shown[i].Clock.Clear();
            var (remain, total) = view.WaitOf((HomeInfoView.Call)i);
            if (shown[i].Shown >= 0 && remain > 0) DrawClock(shown[i].Clock, Vector2.Zero, words, remain, total);
        }
    }

    void ShowService(int i, bool again)
    {
        var s = shown[i];
        var hit = new PlaceHit((int)HomeInfoSpot.Bank + i);
        if (win.PlaceOf(hit) is not { } p)
        {
            if (again) s.Icon.Clear();
            return;
        }
        var at = At(p.X, p.Y) + (pics.TransformAt(Service, "m_icon", pics.State(Service, StateOf(hit)).End)?.Origin ?? At(8, 7));
        int icon = win.ShowsPreview ? services.Length - 1 : i;
        if (s.Shown != icon)
        {
            s.Shown = icon;
            s.Icon.Clear();
            DrawPicture(s.Icon, IconOf(pics, icon), Vector2.Zero);
        }
        if (!again && s.At == at) return;
        s.At = at;
        RenderingServer.CanvasItemSetTransform(s.Icon.Id, new Transform2D(0, at));
    }
}

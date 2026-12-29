using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The housing point window drawn by the engine (<see cref="HousingPointWindow"/>) from the pictures of the game's own movie.</summary>
public sealed partial class HousingPointCanvas : PlacedCanvas
{
    public const string Movie = "uiugchousingpointdialog";
    const string Dialog = "ugchousingpoint_dialog", Back = "bg_housing_bg", Info = "ugchousingpoint_info", Row = "ugchousingpoint_list_deck", Sizes = "ugchousingpoint_extension", Gauge = "ugchousingpoint_gaugebar",
        Grade = "ugchousingpoint_housinglevel", Take = "ugchousingpoint_btn_small_check", Fold = "ugchousingpoint_btn_housingpoint", Help = "export_btn_info", Gift = "common_tooltip_rankIcon",
        Smaller = "export_btn_page_prev", Larger = "export_btn_page_next";
    const double ArrowScale = 0.667;
    /// <summary>The gauge's ground lies below that depth, its light from there on.</summary>
    const int GaugeLight = 4;
    const double GaugeX = 3;
    static readonly StringName NodeName = "HousingPointCanvas";
    static readonly Func<string, string, bool> bare = static (n, _) => n is null;
    /// <summary>Of what the house has too few of.</summary>
    static readonly Color gray = new(0x707070ff);

    readonly HousingPointWindow win;
    DrawLayer gift;
    Rect2 giftBox;

    public HousingPointCanvas(HousingPointWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        Name = NodeName;
    }

    protected override bool HasLight => false;

    static NativePicture GroundOf(NativePictures p, double high) => p.Get(Back, 0, Scaled(HousingPointWindow.W / 40, high / 42));
    static NativePicture ShadeOf(NativePictures p) => p.Part(Dialog, "shade", bare, 0, Transform2D.Identity);
    static NativePicture LinesOf(NativePictures p, string symbol) => p.Part(symbol, "lines", bare, 0, Transform2D.Identity);
    static NativePicture StripeOf(NativePictures p) => p.Part(Row, "stripe", bare, p.FrameOf(Row, "bg"), Transform2D.Identity);
    static NativePicture GaugeGround(NativePictures p) => p.Part(Gauge, "ground", bare, 0, Transform2D.Identity, to: GaugeLight - 1);
    static NativePicture GaugeFill(NativePictures p, double part) => p.Part(Gauge, "light", bare, p.Timeline(Gauge).Frames - 1, new Transform2D(new Vector2((float)part, 0), new Vector2(0, 1), At(GaugeX * (1 - part), 0)), from: GaugeLight);
    const double TakeWide = 62, TakeHigh = 29;
    /// <summary>The original adds 100 of 255 to the dark tick (46 of 255) of the button that is off.</summary>
    static readonly Color pale = new(3.17f, 3.17f, 3.17f);
    static NativePicture GiftGround(NativePictures p) => p.Part(Gift, "ground", bare, 0, Transform2D.Identity);

    public static void Ask(NativePictures p)
    {
        GroundOf(p, HousingPointWindow.InfoHigh); ShadeOf(p); LinesOf(p, Info); LinesOf(p, Sizes); StripeOf(p); GaugeGround(p); GaugeFill(p, 1); GiftGround(p); Only(p, Gauge, "m_textField");
        foreach (string s in new[] { "m_interiorPointTitle", "m_interiorPoint", "m_interiorTitle" }) Only(p, Info, s);
        foreach (string s in new[] { "m_placeText", "m_extensionAreaText", "m_extensionHeightText", "m_extensionAreaCountText", "m_extensionHeightCountText" }) Only(p, Sizes, s);
        foreach (string s in new[] { "m_name", "m_count", "m_point" }) Only(p, Row, s);
        foreach (string s in new[] { Grade, Fold }) Rests(p, s);
        AskCheck(p, Take, HousingPointWindow.TakeWidth / TakeWide, HousingPointWindow.TakeHeight / TakeHigh);
        foreach (string s in new[] { "selected_up", "selected_over", "selected_down" }) p.Get(Fold, p.State(Fold, s).End);
        p.Get(Help);
        foreach (string s in new[] { Smaller, Larger }) AskStretched(p, s, ArrowScale, ArrowScale);
    }

    protected override void Make()
    {
        base.Make();
        gift = NewLayer(inside: Over);
    }

    static string Digits(long n) => n.ToString(System.Globalization.CultureInfo.InvariantCulture);

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        var now = win.View.Now;
        DrawPicture(back, GroundOf(pics, win.PanelHigh), Vector2.Zero);
        DrawPicture(back, ShadeOf(pics), Vector2.Zero);
        var info = At(HousingPointWindow.InfoX, HousingPointWindow.InfoY);
        DrawPicture(back, LinesOf(pics, Info), info);
        One(back, Info, "m_interiorTitle", now.Title, info);
        var gauge = info + At(76, 25);
        DrawPicture(back, GaugeGround(pics), gauge);
        if (now.Part > 0) DrawPicture(back, GaugeFill(pics, now.Part), gauge);
        One(back, Gauge, "m_textField", now.Master ? assets.Str("$s_ugc_housepoint_max") : Digits(now.Exp) + "/" + Digits(now.Need), gauge);
        string title = assets.Str("$s_ugc_housepoint");
        One(back, Info, "m_interiorPointTitle", title, info);
        win.SetTitle(Math.Ceiling(WidthOf(Field(Info, "m_interiorPointTitle"), title)));
        DrawRich(back, Field(Info, "m_interiorPoint"), Digits(now.Point) + "<font size='20' color='#ffffff'> / " + Digits(now.MostPoints) + "</font>", info, shrinks: true);
        gift.Clear();
        if (now.Icon.Length > 0)
        {
            var at = info + At(277, 69);
            DrawPicture(back, GiftGround(pics), at);
            DrawIcon(gift, new Rect2(at, new Vector2(60, 60)), now.Icon);
        }
        if (win.View.Folded) return;
        for (int i = 0; i < win.View.Rows.Count; i++)
        {
            var row = win.View.Rows[i];
            var at = At(HousingPointWindow.ListX, HousingPointWindow.ListY + i * HousingPointWindow.RowHigh);
            if (i % 2 != 0) DrawPicture(back, StripeOf(pics), at);
            Color? tone = row.Active ? null : gray;
            One(back, Row, "m_name", row.Name, at, color: tone);
            One(back, Row, "m_count", row.Count, at, color: tone);
            One(back, Row, "m_point", row.Point, at, color: tone);
        }
        var sizes = At(HousingPointWindow.SizesX, win.SizesY);
        DrawPicture(back, LinesOf(pics, Sizes), sizes);
        Lines(back, Taller(Field(Sizes, "m_placeText"), 10), now.Places, sizes);
        One(back, Sizes, "m_extensionAreaText", assets.Str("$s_home_info_area"), sizes);
        One(back, Sizes, "m_extensionHeightText", assets.Str("$s_home_info_height"), sizes);
        One(back, Sizes, "m_extensionAreaCountText", now.Area, sizes);
        One(back, Sizes, "m_extensionHeightCountText", now.Height, sizes);
    }

    protected override Face? FaceOf(in Place p) => (HousingPointSpot)p.Part switch
    {
        HousingPointSpot.Grade => new(Grade, Digits(win.View.Now.Grade)),
        HousingPointSpot.Help => new(Help),
        HousingPointSpot.Take => new(Take) { Wide = TakeWide, High = TakeHigh, Fades = CheckMark, Faded = pale },
        HousingPointSpot.Smaller => new(Smaller) { Wide = 36, High = 36 },
        HousingPointSpot.Larger => new(Larger) { Wide = 36, High = 36 },
        HousingPointSpot.Fold => new(Fold) { Selected = win.View.Folded },
        _ => null,
    };
}

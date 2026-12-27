using System.Globalization;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The daily missions drawn natively: the picture of <see cref="DailyMissionWindow"/>.</summary>
public sealed partial class DailyMissionCanvas : PlacedCanvas
{
    public const string Movie = "uidailymissiondialog";
    const string Dialog = "UIDailyMissionDialog", Row = "UIDailyiMissionDialog_renderer", Tab = "UIDailyMissionDialog_tab", Bubble = "UIDailyiMissionDialog_no_letter", Info = "export_btn_info", Bar = "export_scroll";
    /// <summary>The frames of the points' sign, of a star and of a mission's kind.</summary>
    const int Lit = 5, StarOff = 9, Dungeon = 5, Boss = 10;
    const int Stars = 3;
    static readonly StringName NodeName = "DailyMissionCanvas";
    static readonly PathArt way = new("UIDailyMissionDialog_guideEntity", "UIDailyMissionDialog_guideBar", DailyMissionWindow.Way);

    readonly DailyMissionWindow win;
    readonly DailyMissionView view;
    DrawLayer light;

    public DailyMissionCanvas(DailyMissionWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        view = win.View;
        Name = NodeName;
    }

    static string Sign(NativePictures p) => p.ClassOf(Dialog, "m_missionPoint") ?? "";
    /// <summary>The light that runs over the points' sign, its number too.</summary>
    static NativeSweep LightOf(NativePictures p) => p.Sweep(Sign(p) + "/" + NativeArt.Standing + "9," + Lit, added: true);
    static string Kind(NativePictures p) => p.ClassOf(Row, "m_icon") ?? "";
    static string Star(NativePictures p) => p.ClassOf(Tab, "m_mission0") ?? "";
    static string Take(NativePictures p) => p.ClassOf(Row, "m_receive") ?? "";
    static NativePicture Whole(NativePictures p, string symbol, int frame) => p.Part(symbol, "ground", static (n, _) => n == null, frame, Transform2D.Identity);
    static NativePicture Note(NativePictures p) => Only(p, Dialog, TextField);
    /// <summary>The ground of the row the mouse is on.</summary>
    static NativePicture White(NativePictures p) => p.Part(Row, "white", static (n, _) => n == null, 10, Transform2D.Identity, to: 1);
    static readonly Transform2D StarSize = Scaled(0.8, 0.8);
    static readonly string[] rowParts = ["m_disabled", "m_point", "m_exp"];

    public static void Ask(NativePictures p)
    {
        AskCommon(p, Bar, DailyMissionWindow.BarWide, DailyMissionWindow.BarTrack);
        Frame(p, Dialog);
        AskSlotLight(p, DailyMissionWindow.PartSize);
        p.Get(Sign(p), Lit); LightOf(p); Note(p); White(p);
        foreach (int f in new[] { 0, Dungeon, Boss }) p.Get(Kind(p), f);
        p.Get(Star(p), 0, StarSize); p.Get(Star(p), StarOff, StarSize);
        for (int i = 0; i < 4; i++) p.Get(Bubble, 10 * i);
        foreach (string s in rowParts) Only(p, Row, s);
        p.Fitted(Row, "m_strike", 0, At(100, 2));
        Rests(p, Tab, f => p.Part(Tab, "face", TabParts, f, Transform2D.Identity));
        AskCheck(p, Take(p)); Rests(p, Info);
        AskPath(p, way);
    }
    static readonly Func<string, string, bool> TabParts = static (n, _) => n is null or TextField;

    protected override string BarOf(int list) => Bar;
    protected override bool BarStays(int list) => list == 0;

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        var frame = Frame(pics, Dialog);
        DrawPicture(back, frame, Vector2.Zero);
        foreach (var t in frame.Texts) if (t.Initial is ['$', ..]) DrawText(back, t, assets.Str(t.Initial), Vector2.Zero);
        DrawText(back, Named(pics.Get("export_label_title"), TextField), assets.Str("$s_dailymission_title"), pics.PlaceOf(Dialog, "m_title") ?? At(76.5, 18.75));
        var at = pics.PlaceOf(Dialog, "m_missionPoint") ?? At(739, 114);
        var sign = pics.Get(Sign(pics), Lit);
        DrawPicture(front, sign, at);
        DrawText(front, Named(sign, TextField), view.Path.Reached.ToString(CultureInfo.InvariantCulture) + " / " + view.MostPoints.ToString(CultureInfo.InvariantCulture), at);
        if (light == null) LightOf(pics).Draw(light = NewLayer(true, front), at);      // the renderer plays it, and nothing in it changes
        DrawWrapped(back, Named(Note(pics), TextField), assets.Str("$s_levelup_guide_reset_desc"), Vector2.Zero);
        for (int i = 0; i < view.Groups.Count; i++) DrawSigns(Over, view.Groups[i], At(DailyMissionWindow.TabX + i * DailyMissionWindow.TabStep, DailyMissionWindow.TabY));
    }

    /// <summary>What was taken of a group's missions, as stars, and how many rewards wait.</summary>
    void DrawSigns(DrawLayer l, DailyGroup g, Vector2 at)
    {
        if (!g.On) return;
        for (int i = 0; i < Stars; i++)
        {
            string name = "m_mission" + i.ToString(CultureInfo.InvariantCulture);
            DrawPicture(l, pics.Get(Star(pics), i < g.Taken ? 0 : StarOff, StarSize), at + (pics.PlaceOf(Tab, name) ?? At(40 + 21 * i, 34)));
        }
        if (g.Ready <= 0) return;
        string n = g.Ready.ToString(CultureInfo.InvariantCulture);
        var bubble = pics.Get(Bubble, 10 * Math.Min(3, n.Length - 1));
        var place = at + (pics.PlaceOf(Tab, "m_count") ?? At(120.5, -8.8));
        DrawPicture(l, bubble, place);
        DrawText(l, Named(bubble, TextField), n, place);
    }

    protected override Face? FaceOf(in Place p) => (DailySpot)p.Part switch
    {
        DailySpot.Close => new(Exit),
        DailySpot.Info => new(Info),
        DailySpot.Group => new(Tab, view.Groups[p.Index].Label) { Selected = p.Index == view.Group, Part = TabParts },
        DailySpot.Claim => new(Take(pics)) { Fades = CheckMark },
        DailySpot.Take => TakeFace(way),
        DailySpot.Item or DailySpot.PathItem => SlotFace(p),
        _ => null,
    };

    protected override void DrawRow(int list, int index, RowView v)
    {
        if (list == 1) { DrawPathRow(way, view.Path, index, v, view, true, "$s_dailymission_mp_start"); return; }
        var r = view.Rows[index];
        if (win.RowUnder == index) DrawPicture(v.Under, White(pics), Vector2.Zero);
        DrawPicture(v.Under, pics.Get(Kind(pics), KindFrame(r.Icon)), pics.PlaceOf(Row, "m_icon") ?? At(7, 14));
        var text = Named(Only(pics, Row, "m_desc"), "m_desc");
        DrawRich(v.Over, text, r.Text, Vector2.Zero, middle: true, shrinks: true);
        if (r.Exp > 0) DrawPicture(v.Under, Only(pics, Row, "m_exp"), Vector2.Zero);
        if (r.Points > 0) DrawPicture(v.Under, Only(pics, Row, "m_point"), Vector2.Zero);
        if (r.Reward != null) RowSlot(v, At(DailyMissionWindow.ItemX, DailyMissionWindow.PartY), DailyMissionWindow.PartSize, view, r.Reward);
        if (r.Ready || r.Taken) DrawStrikes(v.Over, text, r.Text, wide => pics.Fitted(Row, "m_strike", 0, At(wide, 2)));
        if (r.Taken) DrawPicture(v.Over, Only(pics, Row, "m_disabled"), Vector2.Zero);
    }

    int KindFrame(string icon) => pics.FrameOf(Kind(pics), icon);
}

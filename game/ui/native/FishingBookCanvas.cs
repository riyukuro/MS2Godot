using System.Globalization;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The fishing book drawn natively: the picture of <see cref="FishingBookWindow"/>.</summary>
public sealed partial class FishingBookCanvas : PlacedCanvas
{
    public const string Movie = "uifishingbookdialog";
    const string Dialog = "UIFishingBookDialog", Tile = "UIFishingBookDialog_renderer", Tab = "UIFIshingBookDialog_radioButton", Way = "UIFishingBookDialog_gauge", Bar = "export_scroll_gold",
        Before = "export_btn_page_prev", After = "export_btn_page_next", New = "export_icon_new",
        Big = Dialog + "/m_fishIcon", BigGrade = Big + "/grade";
    /// <summary>The depth from which a fish has its light, and the frame from which the medals' picture has none to show.</summary>
    const int Light = 8, NoMedal = 30;
    const double GaugeWide = 375, GaugeHigh = 20;
    /// <summary>An unknown fish is its own shadow, on a trace of its rank's ground.</summary>
    static readonly Color shadow = new(0.25f, 0.25f, 0.25f, 0.2f), trace = new(1, 1, 1, 0.2f);
    /// <summary>The ground of a rank is as large as a bag's slot, a fish's place is larger.</summary>
    static readonly Transform2D wide = new(new Vector2(1.2f, 0), new Vector2(0, 1.2f), Vector2.Zero);
    static readonly StringName NodeName = "FishingBookCanvas";
    static readonly Func<string, string, bool> bare = static (n, _) => n == null, words = static (n, _) => n is null or TextField,
        texts = static (n, _) => n is "m_title" or "m_page" or "m_fishName" or "m_fishingExp" or "m_fishGrade" or "m_fishDesc" or "m_totalCatchTxt" or "m_totalCatchCount" or "m_bigSizeCatchTxt" or "m_bigSizeCatchCount"
            or "m_bestRecordTxt" or "m_bestRecord" or "m_fisherTitle" or "m_fisherGrade";

    readonly FishingBookWindow win;
    readonly FishingBookView view;

    public FishingBookCanvas(FishingBookWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        view = win.View;
        Name = NodeName;
    }

    static string Frames(NativePictures p, string child) => p.ClassOf(Dialog, child) ?? "";
    static NativePicture TextsOf(NativePictures p) => p.Part(Dialog, "texts", texts, 0, Transform2D.Identity);
    static NativePicture TileOf(NativePictures p) => p.Part(Tile, "ground", bare, 0, Transform2D.Identity, to: Light - 1);
    static NativePicture BigOf(NativePictures p) => p.Part(Big, "ground", bare, 0, Transform2D.Identity);
    static string Medal(NativePictures p) => p.ClassOf(Tile, "m_medal") ?? "";

    public static void Ask(NativePictures p)
    {
        AskCommon(p, Bar, FishingBookWindow.BarWide, FishingBookWindow.BarHigh - 2 * FishingBookWindow.Arrow);
        Frame(p, Dialog); TextsOf(p); TileOf(p); BigOf(p); p.Get(New); p.Get("export_label_title");
        p.Part(Way, "ground", bare, 0, Transform2D.Identity); p.Fitted(Way, "gauge", 0, At(GaugeWide, GaugeHigh));
        Rests(p, Tab, f => p.Part(Tab, "face", words, f, Transform2D.Identity));
        Rests(p, Tile, f => p.Part(Tile, "face", bare, f, Transform2D.Identity, from: Light));
        Rests(p, Before); Rests(p, After);
        foreach (string title in titles) p.Get(Frames(p, "m_fisherGradeIcon"), p.FrameOf(Frames(p, "m_fisherGradeIcon"), title));
        for (int i = 0; i < 4; i++) p.Get(Frames(p, "m_fishMedal"), 10 * i);
        for (int i = 0; i < 3; i++) p.Get(Medal(p), 10 * i);
        for (int i = 1; i < 6; i++) p.Get(BigGrade, 10 * i);
        for (int i = 2; i < 7; i++) p.Get(BagSlotLook.GradeSymbol(i), 0, wide);
    }
    static readonly string[] titles = ["_0", "_10000191", "_10000192", "_10000193", "_10000194", "_10000602", "_10000603"];

    protected override string BarOf(int list) => Bar;
    protected override bool BarStays(int list) => list == 1;
    protected override bool HasLight => false;

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        DrawPicture(back, Frame(pics, Dialog), Vector2.Zero);
        DrawText(back, Named(pics.Get("export_label_title"), TextField), assets.Str("$s_fishingbook_title"), pics.PlaceOf(Dialog, "m_title") ?? At(77, 21));
        var t = TextsOf(pics);
        var f = view.Fisher;
        string signs = Frames(pics, "m_fisherGradeIcon");
        DrawPicture(back, pics.Get(signs, pics.FrameOf(signs, "_" + f.TitleId.ToString(CultureInfo.InvariantCulture))), pics.PlaceOf(Dialog, "m_fisherGradeIcon") ?? At(44, 92));
        DrawText(back, Named(t, "m_fisherTitle"), f.Title, Vector2.Zero);
        var way = At(FishingBookWindow.GaugeX, FishingBookWindow.GaugeY);
        DrawPicture(back, pics.Part(Way, "ground", bare, 0, Transform2D.Identity), way);
        if (f.Part > 0) DrawPicture(back, pics.Fitted(Way, "gauge", 0, At(Math.Max(1, GaugeWide * f.Part), GaugeHigh)), way + At(2.5, 3));
        DrawText(back, Named(t, "m_fisherGrade"), f.Grade, Vector2.Zero);
        DrawText(back, Named(t, "m_page"), (view.Page + 1).ToString(CultureInfo.InvariantCulture), Vector2.Zero);
        for (int i = 0; i < FishingBookView.Tabs; i++)
            if (view.News[i]) DrawPicture(Over, pics.Get(New), At(FishingBookWindow.TabX + i % 2 * FishingBookWindow.TabStepX, FishingBookWindow.TabY + i / 2 * FishingBookWindow.TabStepY) + (pics.PlaceOf(Tab, "m_new") ?? At(28, -9)));
        DrawFish(back, t);
    }

    void DrawFish(DrawLayer l, NativePicture t)
    {
        var at = pics.PlaceOf(Dialog, "m_fishIcon") ?? At(445.5, 100);
        DrawPicture(l, BigOf(pics), at);
        if (view.Detail is not { } d) return;
        string medal = Frames(pics, "m_fishMedal");
        if (d.Rank > 1) pics.Get(BigGrade, pics.FrameOf(BigGrade, "_" + d.Rank.ToString(CultureInfo.InvariantCulture))).Draw(l.Id, at + At(11, 5), d.Known ? Colors.White : trace);
        GroundIcon(new Rect2(at + At(12, 6), At(120, 120)), d.Icon, d.Known ? null : shadow);
        DrawPicture(l, pics.Get(medal, pics.FrameOf(medal, "_" + d.Medal.ToString(CultureInfo.InvariantCulture))), pics.PlaceOf(Dialog, "m_fishMedal") ?? At(591, 148));
        DrawText(l, Named(t, "m_fishName"), d.Name, At(0, 1.8));
        DrawText(l, Named(t, "m_fishingExp"), d.Area, Vector2.Zero);
        DrawText(l, Named(t, "m_fishGrade"), d.Grade, Vector2.Zero);
        if (!d.Known) return;
        foreach (var (label, value, word, text) in new[] { ("m_totalCatchTxt", "m_totalCatchCount", "$s_fishingbook_count", d.Total), ("m_bigSizeCatchTxt", "m_bigSizeCatchCount", "$s_fishingbook_bigfish_count", d.Big), ("m_bestRecordTxt", "m_bestRecord", "$s_fishingbook_big_size", d.Best) })
        {
            DrawText(l, Named(t, label), assets.Str(word), Vector2.Zero);
            DrawText(l, Named(t, value), text, Vector2.Zero);
        }
    }

    protected override Face? FaceOf(in Place p) => (FishingSpot)p.Part switch
    {
        FishingSpot.Close => new(Exit),
        FishingSpot.Tab => new(Tab, FishingBookView.TabLabel(p.Index)) { Part = words, Room = new Rect2(25, 5, 152, 23), Selected = p.Index == view.Tab },
        FishingSpot.Before => new(Before),
        FishingSpot.After => new(After),
        FishingSpot.Fish => new(Tile) { Part = bare, From = Light, Selected = p.Index == view.Place },
        _ => null,
    };

    protected override void DrawRow(int list, int index, RowView v)
    {
        if (list == 1) { DrawAbout(v); return; }
        for (int i = 0; i < FishingBookWindow.InRow; i++)
        {
            var at = At(i * FishingBookWindow.FishStep, 0);
            var box = new Rect2(at, At(FishingBookWindow.FishSize, FishingBookWindow.FishSize));
            if (view.At(index * FishingBookWindow.InRow + i) is not { } fish) break;
            DrawPicture(v.Under, TileOf(pics), at);
            if (BagSlotLook.GradeSymbol(fish.Rank) is { } rank) pics.Get(rank, 0, wide).Draw(v.Under.Id, at, fish.Known ? Colors.White : trace);
            RowIcon(v, box, fish.Icon, fish.Known ? null : shadow);
            if (fish.Known && fish.Medal > 0) DrawPicture(v.Over, pics.Get(Medal(pics), pics.FrameOf(Medal(pics), "_" + fish.Medal.ToString(CultureInfo.InvariantCulture))), at + (pics.PlaceOf(Tile, "m_medal") ?? At(44, 44)));
            if (fish.New) DrawPicture(v.Over, pics.Get(New), at);
        }
    }

    void DrawAbout(RowView v)
    {
        var links = new List<LinkBox>();
        double high = 0;
        if (view.Detail is { } d)
        {
            var t = Named(TextsOf(pics), "m_fishDesc");
            var block = BlockOf(t, d.About);
            // the row begins where the field does
            var at = At(-FishingBookWindow.AboutX, -FishingBookWindow.AboutY - 0.3);
            t = Taller(t, block.Height + 4 - t.Rect.Size.Y);
            DrawBlock(v.Over, t, block, at, v.Top);
            AddLinks(links, block, t, at);
            high = at.Y + t.Rect.Position.Y + block.Height + 4;
        }
        win.SetAbout(high, links);
    }
}

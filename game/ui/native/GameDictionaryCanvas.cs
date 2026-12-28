using System.Globalization;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The dictionary drawn natively: the picture of <see cref="GameDictionaryWindow"/>.</summary>
public sealed partial class GameDictionaryCanvas : PlacedCanvas
{
    public const string Movie = "uigamedictionarydialog";
    const string Dialog = "UIGameDictionaryDialog", ListBox = Dialog + "_ScrollingList", Empty = Dialog + "_Detail", Npc = Dialog + "_Detail_Npc", Item = Dialog + "_Detail_Item", Slot = Dialog + "_minislot",
        Content = Dialog + "_Content", Row = "dictionary_search_result", Bar = "export_scroll", Tab = "export_btn_tab", Stat = "common_tooltip_desc_stat", Sign = "m_icon", Notice = "m_notice";
    /// <summary>The own width of a tab's picture.</summary>
    const double TabWide = 72;
    /// <summary>The own width of an entry's picture.</summary>
    const double RowWide = 248;
    /// <summary>Below the first of an item's texts, and between them.</summary>
    const double TextGap = 9, Bottom = 12;
    /// <summary>How far right of its field the movie sets what it says of an npc.</summary>
    static readonly Vector2 aside = At(4, 0);
    static readonly StringName NodeName = "GameDictionaryCanvas";
    static readonly Func<string, string, bool> bare = static (n, _) => n != Sign, words = static (n, _) => n is null or TextField;

    readonly GameDictionaryWindow win;
    readonly GameDictionaryView view;

    public GameDictionaryCanvas(GameDictionaryWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        view = win.View;
        Name = NodeName;
    }

    static NativePicture Whole(NativePictures p, string symbol) => p.Part(symbol, "ground", static (n, _) => n == null, 0, Transform2D.Identity);
    static NativePicture Paper(NativePictures p) => p.Part(Npc, "ground", static (_, _) => true, 0, Transform2D.Identity, within: "m_bg");
    static string PageOf(NativePictures p, string detail) => p.ClassOf(detail, "m_contents") ?? "";
    static string SignOf(NativePictures p) => p.ClassOf(Row, Sign) ?? "";
    static string Head(NativePictures p) => p.ClassOf(PageOf(p, Item), "m_nameAndRank") ?? "";
    static string GradeOf(NativePictures p) => p.ClassOf(Stat, "m_textGrade") ?? "";

    public static void Ask(NativePictures p)
    {
        AskCommon(p, Bar, GameDictionaryWindow.BarWide, GameDictionaryWindow.ListHeight - 2 * GameDictionaryWindow.Arrow, GameDictionaryWindow.PageHeight - 2 * GameDictionaryWindow.Arrow);
        AskStretched(p, Entry, GameDictionaryWindow.SearchWidth / EntryWide);
        AskStretched(p, Tab, GameDictionaryWindow.TabWidth / TabWide, part: words);
        Rests(p, Magnifier);
        AskStretched(p, Row, GameDictionaryWindow.RowWidth / RowWide, part: bare);
        Frame(p, Dialog); Whole(p, ListBox); Whole(p, Empty); Paper(p); Only(p, Empty, Notice); Whole(p, Slot);
        foreach (string s in new[] { "npc", "mob_normal", "mob_elite", "mob_boss", "item_normal", "item_rare", "item_elite", "item_excellent", "item_legendary", "item_artifact" }) p.Get(SignOf(p), p.FrameOf(SignOf(p), s));
        for (int i = 2; i < 7; i++) p.Get(BagSlotLook.GradeSymbol(i));
    }

    protected override string BarOf(int list) => Bar;
    protected override string EntryHint => "$s_gamedictionary_search";
    protected override bool HasLight => false;

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        var frame = Frame(pics, Dialog);
        DrawPicture(back, frame, Vector2.Zero);
        foreach (var t in frame.Texts) DrawText(back, t, assets.Str("$s_gamedictionary_title"), Vector2.Zero);
        DrawPicture(back, Whole(pics, ListBox), At(GameDictionaryWindow.ListX, GameDictionaryWindow.ListY));
        var page = At(GameDictionaryWindow.PageX, GameDictionaryWindow.PageY);
        if (view.Detail != null) { DrawPicture(back, Paper(pics), page); return; }
        DrawPicture(back, Whole(pics, Empty), page);
        DrawWrapped(back, Named(Only(pics, Empty, Notice), Notice), assets.Str(view.Notice), page);
    }

    protected override Face? FaceOf(in Place p) => (DictionarySpot)p.Part switch
    {
        DictionarySpot.Close => new(Exit),
        DictionarySpot.Magnifier => new(Magnifier),
        DictionarySpot.Tab => new(Tab, GameDictionaryView.TabLabel(p.Index)) { Wide = TabWide, Part = words, Selected = p.Index == view.Tab },
        DictionarySpot.Row => new(Row, view.Rows[p.Index].Name) { Wide = RowWide, Part = bare, Selected = p.Index == view.Row, Top = true },
        _ => null,
    };

    protected override void DrawRow(int list, int index, RowView v)
    {
        if (list == 0) { DrawPicture(v.Over, pics.Get(SignOf(pics), pics.FrameOf(SignOf(pics), GameDictionaryView.SignOf(view.Rows[index]))), pics.PlaceOf(Row, Sign) ?? At(3, 5)); return; }
        if (view.Detail is not { } d) return;
        var links = new List<LinkBox>();
        double high = d.Item is { } item ? DrawItem(v, d, item) : DrawNpc(v, d, links);
        win.SetPage(high + Bottom, links);
    }

    void DrawPortrait(RowView v, string page, string icon, int grade)
    {
        var at = pics.PlaceOf(page, Sign) ?? At(15, 13);
        DrawPicture(v.Under, Whole(pics, Slot), at);
        if (BagSlotLook.GradeSymbol(grade) is { } ground) DrawPicture(v.Under, pics.Get(ground), at);
        if (icon.Length > 0) RowIcon(v, new Rect2(at + At(0.7, 0), At(60, 60)), icon);
    }

    /// <summary>A field no wider than the page, which cuts what stands right of it: the movie's own fields of an npc end up to 6 beyond it.</summary>
    static PictureText InPage(PictureText t, Vector2 at)
    {
        float over = at.X + t.Rect.End.X - (float)GameDictionaryWindow.PageWidth - 1;      // the letters end 2 before their field does
        return over <= 0 ? t : t with { Rect = t.Rect.GrowSide(Side.Right, -over) };
    }

    double DrawNpc(RowView v, DictionaryDetail d, List<LinkBox> links)
    {
        string page = PageOf(pics, Npc);
        DrawPortrait(v, page, d.Icon, d.Entry.LevelOrGrade);
        var name = InPage(Named(Only(pics, page, "m_name"), "m_name"), aside);
        DrawTextWithin(v.Over, name, d.Entry.Name, aside + At(0, 3), name.Rect.Size.X - 4);
        DrawRich(v.Over, InPage(Named(Only(pics, page, "m_info"), "m_info"), aside), d.Info, aside, shrinks: true);
        var at = (pics.PlaceOf(page, "m_content") ?? At(9, 80)) + aside;
        var t = InPage(Named(pics.Get(Content), TextField), at);
        var block = BlockOf(t, d.Content);
        t = Taller(t, block.Height + 4 - t.Rect.Size.Y);
        DrawBlock(v.Over, t, block, at, v.Top);
        AddLinks(links, block, t, at);
        return at.Y + t.Rect.End.Y;
    }

    double DrawItem(RowView v, DictionaryDetail d, DictionaryItem item)
    {
        string page = PageOf(pics, Item), head = Head(pics), number = item.Grade.ToString(CultureInfo.InvariantCulture);
        var at = pics.PlaceOf(page, "m_nameAndRank") ?? At(11, 14);
        var stars = pics.Get(head, pics.FrameOf(head, "_" + number));
        DrawPicture(v.Under, stars, at);
        var name = Named(stars, TextField);
        DrawTextWithin(v.Over, name, item.Name, at + At(0, 1.3), name.Rect.Size.X - 4);
        DrawPortrait(v, page, d.Icon, d.Entry.LevelOrGrade);
        at = pics.PlaceOf(page, "m_stat") ?? At(85, 72);
        if (item.Title.Length > 0) DrawRich(v.Over, Named(pics.Part(Stat, "m_textField0", static (n, _) => n == "m_textField0", item.Value.Length > 0 ? pics.FrameOf(Stat, "_2") : 0, Transform2D.Identity), "m_textField0"), item.Title, at, shrinks: true);
        if (item.Value.Length > 0)
        {
            string grade = GradeOf(pics);
            var glow = pics.Get(grade, pics.FrameOf(grade, "_" + Math.Max(1, item.Grade).ToString(CultureInfo.InvariantCulture)));
            foreach (var t in glow.Texts) DrawText(v.Over, t, item.Value, at + (pics.PlaceOf(Stat, "m_textGrade") ?? At(0, 21)));
        }
        double y = 0;
        foreach (var (field, html) in new[] { ("m_extraDescription", item.Facts), ("m_itemStatus", item.Status), ("m_itemDescription", item.About), ("m_itemGuideDescription", item.Guide) })
        {
            if (html.Length == 0) continue;
            var t = Named(Only(pics, page, field), field);
            if (y == 0) y = t.Rect.Position.Y;
            t = t with { Rect = new Rect2(t.Rect.Position.X, (float)y, t.Rect.Size.X, t.Rect.Size.Y), Style = t.Style.Wrapped() };
            var block = BlockOf(t, html);
            DrawBlock(v.Over, t = Taller(t, block.Height + 4 - t.Rect.Size.Y), block, Vector2.Zero, v.Top);
            y = t.Rect.End.Y + TextGap;
        }
        return y;
    }
}

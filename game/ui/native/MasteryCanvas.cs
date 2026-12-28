using System.Globalization;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The masteries drawn natively: the picture of <see cref="MasteryWindow"/>.</summary>
public sealed partial class MasteryCanvas : PlacedCanvas
{
    public const string Movie = "uimasterydialog";
    const string Dialog = "UIMasteryDialog", Tab = "UIMasteryDialog_btn_maintab", Sub = "export_renderer_category", Level = "UIMasteryDialog_LevelGuideControl", Filter = "UIMasteryDialog_MagicScrollControl",
        Radio = "UIMasteryDialog_radio", Recipe = "UIMasteryDialog_renderer_mastery", Kind = "UIMasteryDialog_renderer_housing", Thing = "UIMasteryDialog_renderer_slot", Need = "UIMasteryDialog_requireSlot",
        Bar = "export_scroll_dark", Before = "export_btn_page_prev", After = "export_btn_page_next", Craft = "export_btn_type_b_156", Info = "export_btn_info", Chance = "$s_dungeon_room_probability_notice", Meso = "export_icon_meso";
    const double SubWide = 137;
    /// <summary>The frames of the dialog with the runes, of the filter with all kinds, and of a rune's page for another job's weapon.</summary>
    const int Runes = 10, AllSlots = 10, OtherJob = 10;
    /// <summary>The depth from which a row has its light, a cell its own.</summary>
    const int RowLight = 7, CellLight = 5;
    /// <summary>Where a tab's word begins, the room behind it and the width of the sign of a waiting reward.</summary>
    const double TabTextX = 13, GiftGap = 5, GiftWide = 25;
    const double GaugeWide = 540, GaugeHigh = 24;
    const float FadedRow = 0.4f;
    static readonly StringName NodeName = "MasteryCanvas";
    static readonly PathArt way = new("UIMasteryDialog_guideEntity", "UIMasteryDialog_guideBar", MasteryWindow.Way) { Locks = true };
    const float ChanceSize = 16;
    static readonly Vector2 level = At(193, 133), filter = At(206, 133), gauge = At(196, 136), chance = At(775, 86), chanceText = At(798, 88.1);

    readonly MasteryWindow win;
    readonly MasteryView view;

    public MasteryCanvas(MasteryWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        view = win.View;
        Name = NodeName;
    }

    static readonly Func<string, string, bool> bare = static (n, _) => n == null, lined = static (n, _) => n == null || n.StartsWith("ikNode", StringComparison.Ordinal), words = static (n, _) => n is null or TextField,
        named = static (n, _) => n is "m_name" or "m_state" or "m_mastery" or "m_desc" or "m_place" or "m_costText" or "m_meso";
    static readonly string[] pages = ["UIMasteryDialog_gatheringPage", "UIMasteryDialog_breedingPage", "UIMasteryDialog_craftPage", "UIMasteryDialog_magicScrollPage"];

    static NativePicture GroundOf(NativePictures p, bool runes) => p.Part(Dialog, "frame", lined, runes ? Runes : 0, Transform2D.Identity);
    static NativePicture PageOf(NativePictures p, string page, int frame = 0) => p.Part(page, "ground", bare, frame, Transform2D.Identity);
    static NativePicture TextsOf(NativePictures p, string symbol, int frame = 0) => p.Part(symbol, "texts", named, frame, Transform2D.Identity);
    static NativePicture FilterOf(NativePictures p, int frame) => p.Part(Filter, "words", bare, frame, Transform2D.Identity);
    static NativePicture LineOf(NativePictures p) => p.Part(Level, "line", words, 0, Transform2D.Identity, within: "m_gradeMovie");
    static NativePicture RowOf(NativePictures p, string row) => p.Part(row, "ground", bare, 0, Transform2D.Identity, to: RowLight - 1);
    static NativePicture CellOf(NativePictures p) => p.Part(Thing, "ground", bare, 0, Transform2D.Identity, to: CellLight - 1);
    static NativePicture ChanceOf(NativePictures p) => p.Part(Sub, "word", static (n, _) => n == TextField, 0, Transform2D.Identity);
    static string Icon(NativePictures p) => p.ClassOf(Tab, "icon") ?? "";
    static string Gift(NativePictures p) => p.ClassOf(Tab, "reward") ?? "";
    static string House(NativePictures p) => p.ClassOf(Kind, "m_icon") ?? "";

    public static void Ask(NativePictures p)
    {
        AskCommon(p, null, 0);
        Rests(p, Bar + "/upArrow"); Rests(p, Bar + "/downArrow"); Rests(p, Bar + "/thumb");
        GroundOf(p, false); GroundOf(p, true);
        Rests(p, Tab, f => p.Part(Tab, "face", words, f, Transform2D.Identity, to: TabLight - 1));
        for (int i = 0; i < MasteryView.Tabs; i++) p.Get(Icon(p), 10 * i);
        p.Get(Gift(p), 0);
        AskStretched(p, Sub, MasteryWindow.SubWidth / SubWide);
        ChanceOf(p); p.Get(Info);
        LineOf(p); Only(p, Level, "m_gradeText"); p.Fitted(Level, "gauge", 0, At(GaugeWide, GaugeHigh), "m_gradeMovie");
        AskPath(p, way);
        Rests(p, Before); Rests(p, After); Rests(p, Radio); Rests(p, Craft);
        FilterOf(p, 0); FilterOf(p, AllSlots);
        foreach (string s in pages) { PageOf(p, s); TextsOf(p, s); }
        PageOf(p, pages[3], OtherJob); TextsOf(p, pages[3], OtherJob);
        Only(p, Need, "m_itemCnt"); Only(p, Need, "m_itemRankBG"); p.Get(Meso);
        foreach (string row in new[] { Recipe, Kind })
        {
            RowOf(p, row); TextsOf(p, row);
            Rests(p, row, f => p.Part(row, "face", bare, f, Transform2D.Identity, from: RowLight));
        }
        p.Get(House(p), 0); p.Get(House(p), 10);
        CellOf(p); Only(p, Thing, "m_lock");
        Rests(p, Thing, f => p.Part(Thing, "face", bare, f, Transform2D.Identity, from: CellLight));
    }
    const int TabLight = 8;

    protected override string BarOf(int list) => Bar;
    protected override bool BarStays(int list) => list > 0;

    // ---- around the lists

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        DrawPicture(back, GroundOf(pics, win.OnRunes), Vector2.Zero);
        DrawText(back, Named(pics.Get("export_label_title"), TextField), assets.Str("$s_mastery_dialog_title"), pics.PlaceOf(Dialog, "m_title") ?? At(78, 19));
        for (int i = 0; i < MasteryView.Tabs; i++)
        {
            if (!view.HasTab(i)) continue;
            var at = At(MasteryWindow.TabX + i * MasteryWindow.TabWidth, MasteryWindow.TabY);
            DrawPicture(Over, pics.Get(Icon(pics), 10 * i), at + (pics.PlaceOf(Tab, "icon") ?? At(132, 8)));
            if (!view.Waits(i)) continue;
            // the sign of a waiting reward stands behind the word
            var t = Named(pics.Part(Tab, "face", words, 0, Transform2D.Identity, to: TabLight - 1), TextField);
            DrawPicture(Over, pics.Get(Gift(pics), 0), at + At(Math.Min(TabTextX + DrawnWidth(t, assets.Str(TabWord(i))) + GiftGap, MasteryWindow.TabWidth - GiftWide), 18));
        }
        // the note that rewards may hold chances, in the languages whose table has it
        if (assets.Str(Chance) is var note && note != Chance)
        {
            DrawPicture(back, pics.Get(Info), chance);
            var word = Named(ChanceOf(pics), TextField);
            DrawText(back, word with { Style = word.Style.OfSize(ChanceSize).With(Colors.Black) }, note, chanceText, full: true);
        }
        if (win.OnRunes)
        {
            foreach (var t in FilterOf(pics, view.AllSlots ? AllSlots : 0).Texts) DrawWrapped(back, t, assets.Str(t.Initial), filter);
        }
        else DrawLevel(back, front);
        DrawPage(back, front);
    }

    void DrawLevel(DrawLayer back, DrawLayer front)
    {
        if (view.Level.Length == 0) return;
        DrawText(front, Named(Only(pics, Level, "m_gradeText"), "m_gradeText"), view.Level, level, middle: true);
        var line = LineOf(pics);
        DrawPicture(back, line, level);
        if (view.Part > 0) DrawPicture(front, pics.Fitted(Level, "gauge", 0, At(GaugeWide * view.Part, GaugeHigh), "m_gradeMovie"), gauge);
        DrawText(front, Named(line, TextField), Words(view.Gauge), level);
    }

    // ---- the page

    readonly List<LinkBox> links = new();

    void DrawPage(DrawLayer back, DrawLayer l)
    {
        links.Clear();
        if (view.Page is { Kind: not MasteryPageKind.Furniture } p) DrawPage(back, l, p);
        win.SetLinks([.. links]);
    }

    void DrawPage(DrawLayer back, DrawLayer l, MasteryPage p)
    {
        string symbol = pages[(int)p.Kind];
        int frame = p.OtherJob ? OtherJob : 0;
        var at = At(MasteryWindow.PageX, win.PageY);
        var ground = PageOf(pics, symbol, frame);
        DrawPicture(back, ground, at);
        foreach (var t in ground.Texts) if (t.Initial is ['$', ..] && assets.Str(t.Initial) is var word)
        {
            // one of them brings its colour in the global version
            if (word.Contains('<')) DrawRich(l, t, word, at, shrinks: true); else DrawWrapped(l, t, word, at);
        }
        var icon = at + At(18, p.Kind == MasteryPageKind.Craft ? 15 : 21);
        if (BagSlotLook.GradeSymbol(p.Rank) is { } rank) DrawPicture(back, pics.Get(rank), icon);
        GroundIcon(new Rect2(icon, At(60, 60)), p.Icon);
        var texts = TextsOf(pics, symbol, frame);
        var name = Named(texts, "m_name");
        // the name and the line under it stand together beside the picture
        var block = BlockOf(name, p.Name);
        bool one = block.Count < 2;
        DrawRich(l, name, p.Name, one ? at + At(0, MasteryWindow.NameDownAt(block.Height, Grown(name))) : at, shrinks: true);
        DrawRich(l, Named(texts, "m_mastery"), p.Gain, one ? at - At(0, MasteryWindow.GainUp) : at, shrinks: true);
        if (p.Kind is MasteryPageKind.Find or MasteryPageKind.Breed) DrawRich(l, Named(texts, "m_desc"), p.About, at, shrinks: true);
        if (p.Kind == MasteryPageKind.Find && p.Places.Length > 0) DrawPlaces(l, Named(texts, "m_place"), p.Places, at);
        if (view.Crafts)
        {
            var cost = Named(texts, "m_costText");
            string word = assets.Str(cost.Initial);
            DrawText(l, cost, word, at);
            var coin = at + At(cost.Rect.Position.X + TextWidth(cost, word) + 10, cost.Rect.Position.Y);
            DrawPicture(l, pics.Get(Meso), coin);
            var sum = Named(texts, "m_meso");
            DrawText(l, sum, p.Meso.ToString("N0", CultureInfo.InvariantCulture), new Vector2(coin.X + 22 - sum.Rect.Position.X - 2, at.Y));
        }
        for (int i = 0; i < Math.Min(p.Needs.Count, MasteryWindow.MostSlots); i++)
        {
            var slot = at + At(MasteryWindow.SlotX + i * MasteryWindow.SlotStep, MasteryWindow.NeedY(p.Kind));
            GroundSlot(slot, MasteryWindow.Slot, view, p.Needs[i].Item, Only(pics, Need, "m_itemRankBG"));
            var count = Named(Only(pics, Need, "m_itemCnt"), "m_itemCnt");
            count = count with { Rect = count.Rect.GrowIndividual(3, 0, 3, 0) };
            DrawRich(l, count, p.Needs[i].Count, slot, shrinks: true);
        }
        for (int i = 0; i < Math.Min(p.Results.Count, MasteryWindow.MostSlots); i++)
            GroundSlot(at + At(MasteryWindow.SlotX + i * MasteryWindow.SlotStep, MasteryWindow.ResultY(p)), MasteryWindow.Slot, view, p.Results[i]);
    }

    /// <summary>The maps, each a link: the window learns where they stand.</summary>
    void DrawPlaces(DrawLayer l, PictureText t, string html, Vector2 at)
    {
        var block = BlockOf(t, html);
        DrawBlock(l, t, block, at, GetGlobalTransformWithCanvas().Origin.Y);
        AddLinks(links, block, t, at);
    }

    // ---- the parts

    protected override Face? FaceOf(in Place p) => (MasterySpot)p.Part switch
    {
        MasterySpot.Close => new(Exit),
        MasterySpot.Tab => new(Tab, TabWord(p.Index)) { Selected = p.Index == view.Tab, Part = words, To = TabLight - 1 },
        MasterySpot.Sub => new(Sub, view.Subs[p.Index]) { Wide = SubWide, Selected = p.Index == view.Sub, Lower = 5.5f },
        MasterySpot.Before => new(Before),
        MasterySpot.After => new(After),
        MasterySpot.Take => TakeFace(way),
        MasterySpot.PathItem or MasterySpot.Need or MasterySpot.Result => SlotFace(p),
        MasterySpot.Goal => GoalFace(way, view.Path, p.Index, p.Index == view.Path.Here),
        MasterySpot.Row => new(view.Rows[p.Index].Level > 0 ? Kind : Recipe) { Part = bare, From = RowLight, State = p.Index == view.Row ? "selected_up" : null },
        MasterySpot.Thing => new(Thing) { Part = bare, From = CellLight },
        MasterySpot.Slot => new(Radio, SlotWord(p.Index)) { Selected = p.Index == view.Slot, Room = radioRoom, Middle = true },
        MasterySpot.Grade => new(Radio, GradeWord(p.Index)) { Selected = p.Index == view.Grade, Room = radioRoom, Middle = true },
        MasterySpot.Craft => new(Craft, view.Page.Kind == MasteryPageKind.Rune ? "$s_mastery_dialog_craft_magic_scroll" : "$s_mastery_dialog_craft"),
        _ => null,
    };
    static readonly Rect2 radioRoom = Box(25, 1, 75, 36);
    static readonly string[] tabWords = ["$s_mastery_dialog_main_tab_gathering", "$s_mastery_dialog_main_tab_manufacturing", "$s_mastery_dialog_main_tab_leisure", "$s_mastery_dialog_main_tab_magicScroll"],
        slotWords = [.. Enumerable.Range(1, MasteryView.Slots).Select(static i => "$s_mastery_dialog_slot_category_" + i.ToString(CultureInfo.InvariantCulture))],
        gradeWords = [.. Enumerable.Range(1, MasteryView.Grades).Select(static i => "$s_mastery_dialog_grade_category_" + i.ToString(CultureInfo.InvariantCulture))];
    internal static string TabWord(int i) => tabWords[i];
    internal static string SlotWord(int i) => slotWords[i];
    internal static string GradeWord(int i) => gradeWords[i];

    protected override void DrawRow(int list, int index, RowView v)
    {
        if (list == 0) { DrawPathRow(way, view.Path, index, v, view, false, view.Begin, view.Path.Here < 0); return; }
        if (list == 2) { DrawThings(index, v); return; }
        var r = view.Rows[index];
        string symbol = r.Level > 0 ? Kind : Recipe;
        DrawPicture(v.Under, RowOf(pics, symbol), Vector2.Zero);
        var texts = TextsOf(pics, symbol);
        DrawRich(v.Over, Named(texts, "m_name"), r.Name, Vector2.Zero, shrinks: true);
        if (r.Level > 0)
        {
            var at = pics.PlaceOf(Kind, "m_icon") ?? At(249, 10);
            var sign = pics.Get(House(pics), r.Active ? 0 : 10);
            DrawPicture(v.Over, sign, at);
            DrawText(v.Over, Named(sign, TextField), r.Level.ToString(CultureInfo.InvariantCulture), at);
        }
        else
        {
            if (BagSlotLook.GradeSymbol(r.Rank) is { } rank) DrawPicture(v.Under, pics.Get(rank), At(6, 6));
            RowIcon(v, Box(6, 6, 60, 60), r.Icon);
            DrawRich(v.Over, Named(texts, "m_state"), r.State, Vector2.Zero, shrinks: true);
        }
        if (!r.Active) RowFade(v, FadedRow);
    }

    void DrawThings(int row, RowView v)
    {
        var things = view.Page.Things;
        for (int i = row * MasteryWindow.InRow, c = 0; c < MasteryWindow.InRow && i < things.Count; i++, c++)
        {
            var at = At(c * MasteryWindow.ThingStep, 0);
            DrawPicture(v.Under, CellOf(pics), at);
            RowIcon(v, new Rect2(at + At(6, 5), At(60, 60)), things[i].Icon);
            if (things[i].Locked) DrawPicture(v.Over, Only(pics, Thing, "m_lock"), at);
        }
    }
}

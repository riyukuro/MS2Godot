using System.Globalization;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The trophy window drawn natively: the picture of <see cref="AchieveWindow"/>.</summary>
public sealed partial class AchieveCanvas : PlacedCanvas
{
    public const string Movie = "uiachievedialog";
    const string Dialog = "achieve_dialog_body", Hero = "achieve_entity_heroTrophy", Summary = "achieve_entity_summaryTrophy", Row = "achieve_renderer_heroTrophy", KindBox = "achieve_dialog_filter";
    const string Claim = "achieve_button_reward", Expand = "achieve_button_expand", Bookmark = "achieve_button_bookmark", Kinds = "achieve_button_filter", Clear = "achieve_button_trophy";
    const string Detail = "achieve_detail", Slot = "achieve_detail_slot", Condition = "achieve_detail_condition", Need = "achieve_detail_trophy", Split = "achieve_detail_splitLine", Score = "achieve_label_summaryCategory", Reward = "achieve_label_heroReward";
    const string Tab = "export_renderer_category", LowTab = "export_renderer_category_low", Goods = "export_bg_goods", Dye = "achieve_button_colorbutton";
    /// <summary>The frames of a row's halves: with one line of description or two, closed or open.</summary>
    const int TwoLined = 10, OpenGround = 10, DoneGrade = 10;
    /// <summary>The number of the rewards that wait has come in at the end of both.</summary>
    const int LastBadge = 11, LastAccept = 18;
    /// <summary>The frame of a trophy of the summary at which its tooltip shows.</summary>
    const int OverFrame = 10;
    const double SplitWide = 20, ClearIcon = 110, RowMedal = ClearIcon * 0.73;
    static readonly StringName NodeName = "AchieveCanvas";

    readonly AchieveWindow win;
    readonly AchieveView view;
    DrawLayer shelf, tip, tipOver;

    public AchieveCanvas(AchieveWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        view = win.View;
        Name = NodeName;
        win.TwoLines = TwoLines;
        win.LinksOf = LinksOf;
        win.RewardWidth = row => 4 + LaidOut(RewardField(pics), Words(view.RowOf(row).Reward), RewardField(pics).Rect.Size.X - 4);
    }

    // ---- the pictures

    static string Half(NativePictures p, bool done) => p.ClassOf(Row, done ? "m_complete" : "m_normal") ?? "";
    static NativePicture Texts(NativePictures p, bool done, bool two) =>
        p.Part(Half(p, done), "texts", static (n, _) => n is "title" or "desc" or "date", two ? TwoLined : 0, Transform2D.Identity);
    static NativePicture GaugeBack(NativePictures p, bool two) => p.Part(Half(p, false), "gauge back", static (n, _) => n == null, two ? TwoLined : 0, Transform2D.Identity);
    static PictureText RewardField(NativePictures p) => p.Get(Reward).Texts[0];
    static NativePicture EmptyRow(NativePictures p) => Only(p, Row, "m_empty");
    static string Accept(NativePictures p) => p.ClassOf(Row, "m_accept") ?? "";
    static NativePicture Badge(NativePictures p) => ChildAt(p, Accept(p), "count", LastBadge, outer: LastAccept);
    static NativePicture HeroGround(NativePictures p) => p.Part(Hero, "ground", static (n, _) => n == null, 0, Transform2D.Identity);
    static NativePicture SummaryGround(NativePictures p) => p.Part(Summary, "ground", static (n, _) => n == null || n.StartsWith("trophy_bg", StringComparison.Ordinal), 0, Transform2D.Identity);
    static NativePicture SummaryTexts(NativePictures p) =>
        p.Part(Summary, "texts", static (n, _) => n == "m_total" || n != null && n.StartsWith("date", StringComparison.Ordinal), 0, Transform2D.Identity);
    static NativePicture KindTitle(NativePictures p) => p.Part(KindBox, "title", static (n, _) => n == null, 0, Transform2D.Identity);
    static NativePicture ClearTip(NativePictures p) => p.Part(Clear, "tip texts", static (n, _) => n is "title" or "desc", 0, Transform2D.Identity, within: "tooltip", outer: OverFrame);
    static NativePicture ClearGrade(NativePictures p, int frame) => p.Part(Clear + "/tooltip", "grade", static (_, _) => true, frame, Transform2D.Identity, within: "grade");
    static int GradeFrame(int grade) => Math.Clamp(grade, 1, DoneGrade) - 1;

    static readonly double TickBy = AchieveWindow.TickWidth / CheckBoxWide;

    /// <summary>Everything the window can show.</summary>
    public static void Ask(NativePictures p)
    {
        AskCommon(p, WoodBar, AchieveWindow.BarWide, AchieveWindow.BarTrack);
        Frame(p, Dialog); HeroGround(p); SummaryGround(p); SummaryTexts(p); EmptyRow(p); Badge(p);
        p.Get(Reward); p.Get(Score); p.Get(Condition); p.Get(Slot); p.Get(Split); Only(p, Slot, "m_checked");
        foreach (bool done in new[] { false, true })
        {
            foreach (bool two in new[] { false, true }) Texts(p, done, two);
            for (int g = 0; g <= DoneGrade; g++) ChildAt(p, Half(p, done), "grade", g);
            RowGround(p, done, null); RowGround(p, done, anyRow);
        }
        GaugeBack(p, false); GaugeBack(p, true);
        for (int g = 0; g <= DoneGrade; g++) { ChildAt(p, Slot, "grade", g); ChildAt(p, Need, "grade", g); ClearGrade(p, g); }
        p.Sweep(Accept(p) + "/eff1", added: true);
        p.Tracks(Clear);
        Rests(p, Clear);
        foreach (string s in new[] { Claim, Expand, Bookmark, Kinds, Need, Magnifier, Cross, ButtonA }) Rests(p, s);
        AskStretched(p, Tab, AchieveWindow.TabWidth / TabWide); AskStretched(p, LowTab, AchieveWindow.TabWidth / TabWide);
        AskStretched(p, Entry, AchieveWindow.SearchWidth / EntryWide);
        AskStretched(p, DropDown, AchieveWindow.FilterWidth / DropDownWide);
        AskStretched(p, ListRow, (AchieveWindow.FilterWidth - 2) / ListRowWide);
        AskStretched(p, CheckBox, TickBy);
        p.Get(ListGround, 0, Scaled(AchieveWindow.FilterWidth / ListGroundSize, ChoicesHigh / ListGroundSize));
        // its two colours are whole images, whose size only a texture tells: they are made when they are first drawn
        Rests(p, Dye, f => p.Part(Dye, "face", bare, f, Transform2D.Identity));
        KindTitle(p); ClearTip(p);
        int kinds = new AchieveView { Global = p.Global }.KindRows.Length;
        p.Fitted(KindBox, "m_bg", 0, At(AchieveWindow.BoxWidth, AchieveWindow.BoxHeight(kinds)));
        p.Stretch(Goods, 314, (float)AchieveWindow.KindsGround(kinds));
    }

    const double TabWide = 137, ChoicesHigh = AchieveView.Filters * AchieveWindow.ChoiceHeight + 2;

    /// <summary>The ground of a row; an open one reaches as far under its details as a closed one under its reward.</summary>
    static NativePicture RowGround(NativePictures p, bool done, AchieveRow open)
    {
        string symbol = p.ClassOf(Half(p, done), "bg") ?? "";
        return open == null ? p.Get(symbol) : p.Stretch(symbol, (float)AchieveWindow.RowWidth, (float)(AchieveWindow.OpenStep(open) + AchieveWindow.RowHeight - AchieveWindow.RowStep), frame: OpenGround);
    }
    static readonly AchieveRow anyRow = new();
    static readonly Func<string, string, bool> bare = static (n, _) => n == null;
    const string DyeColor = "m_colorBG", DyeSecond = "m_colorBG2";

    // ---- the window

    protected override void Make()
    {
        base.Make();
        shelf = NewLayer(); tip = NewLayer(); tipOver = NewLayer();
    }

    protected override string EntryHint => "$s_achieve_search";
    protected override bool BarStays(int list) => list == 0;

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        DrawPicture(back, Frame(pics, Dialog), Vector2.Zero);
        DrawText(back, Named(pics.Get("export_label_title"), TextField), assets.Str("$s_achieve_title"), At(78, 19));
        if (view.OnSummary) DrawSummary(back); else DrawPage(back);
    }

    static readonly Vector2 Page = At(AchieveWindow.PageX, AchieveWindow.PageY);

    void DrawPage(DrawLayer back)
    {
        DrawPicture(back, HeroGround(pics), Page);
        if (!win.List.Hidden) return;
        var at = At(AchieveWindow.ListX, AchieveWindow.ListY);
        var empty = EmptyRow(pics);
        DrawPicture(back, empty, at);
        DrawText(back, empty.Texts[0], assets.Str(view.EmptyText), at);
    }

    void DrawSummary(DrawLayer back)
    {
        DrawPicture(back, SummaryGround(pics), Page);
        foreach (var t in SummaryGround(pics).Texts) if (t.Initial is ['$', ..]) DrawText(back, t, assets.Str(t.Initial), Page);
        var texts = SummaryTexts(pics);
        DrawText(back, Named(texts, "m_total"), Points(view.Score), Page);
        for (int i = 0; i < scores.Length; i++) DrawText(back, pics.Get(Score).Texts[0], Points(view.Scores[i]), Page + (pics.PlaceOf(Summary, scores[i]) ?? Vector2.Zero));
        for (int i = 0; i < Math.Min(AchieveWindow.ClearPlaces, view.Clears.Count); i++) DrawText(back, Named(texts, "date" + i.ToString(CultureInfo.InvariantCulture)), view.Clears[i].Date, Page + At(0, 1));
    }
    static readonly string[] scores = ["m_combat", "m_adventure", "m_life"];
    static string Points(int n) => n.ToString(CultureInfo.InvariantCulture);

    protected override void FillOwn(PlacedMarks own) => DrawClearTip();

    protected override Face? FaceOf(in Place p)
    {
        int row = p.Index / AchieveWindow.InRow, n = p.Index % AchieveWindow.InRow;
        switch ((AchieveSpot)p.Part)
        {
            case AchieveSpot.Close: return new(Exit);
            case AchieveSpot.Category:
                var node = view.Nodes[p.Index];
                return new(node.Low ? LowTab : Tab, node.Title) { Wide = TabWide, Selected = p.Index == view.Tab, Lower = 5.5f };
            case AchieveSpot.Kinds: return new(Kinds, "$s_achieve_reward_filter_button");
            case AchieveSpot.Magnifier: return new(Magnifier);
            case AchieveSpot.Cross: return new(Cross);
            case AchieveSpot.Filter: return new(DropDown, AchieveView.FilterLabel(view.Filter)) { Wide = DropDownWide, Selected = win.FilterOpen };
            case AchieveSpot.FilterRow: return new(ListRow, AchieveView.FilterLabel(p.Index)) { Wide = ListRowWide, Selected = p.Index == view.Filter, TextX = 4 };
            case AchieveSpot.Claim: return new(Claim, "$s_achieve_reward_accept");
            case AchieveSpot.Expand: return new(Expand) { Selected = view.IsOpen(row) };
            case AchieveSpot.Mark: return new(Bookmark) { Selected = view.RowOf(row).Marked };
            case AchieveSpot.Color: return new(Dye) { Part = bare };
            case AchieveSpot.Need: return new(Need, view.RowOf(row).Needs[n].Name);
            case AchieveSpot.TickAll: return new(CheckBox, AchieveView.AllLabel) { Wide = CheckBoxWide, Selected = view.AllTicked, Room = TickRoom };
            case AchieveSpot.Tick: return new(CheckBox, AchieveView.KindLabel(view.KindRows[p.Index])) { Wide = CheckBoxWide, Selected = view.Ticked(view.KindRows[p.Index]), Room = TickRoom };
            case AchieveSpot.Ok: return new(ButtonA, "$s_achieve_reward_filter_ok");
            case AchieveSpot.Cancel: return new(ButtonA, "$s_achieve_reward_filter_cancel");
            case AchieveSpot.Many: return new(ButtonA, view.ManyText);
            default: return null;
        }
    }

    static readonly Rect2 TickRoom = Box(29, 0.75, AchieveWindow.TickWidth - 32, 22);

    protected override void DrawBox(DrawLayer back, DrawLayer front)
    {
        if (!view.KindsOpen) { DrawChoices(back, AchieveWindow.FilterX, AchieveWindow.FilterY + AchieveWindow.FilterHeight + 1, AchieveWindow.FilterWidth, ChoicesHigh); return; }
        var at = At(AchieveWindow.BoxX, AchieveWindow.BoxY);
        DrawPicture(back, pics.Fitted(KindBox, "m_bg", 0, At(AchieveWindow.BoxWidth, AchieveWindow.BoxHeight(view.KindRows.Length))), at);
        DrawText(back, KindTitle(pics).Texts[0], assets.Str("$s_achieve_reward_title"), at - At(0, 6.25), middle: true);
        DrawPicture(back, pics.Stretch(Goods, 314, (float)AchieveWindow.KindsGround(view.KindRows.Length)), at + At(7, 37));
    }

    // ---- a row

    PictureText DescField(bool done, bool two) => Named(Texts(pics, done, two), "desc");
    bool TwoLines(int row) => view.RowOf(row) is var r && TextWidth(DescField(r.Done, false), r.Plain) > DescField(r.Done, false).Rect.Size.X - 4;

    protected override void DrawRow(int list, int index, RowView v)
    {
        if (list != 0) return;
        var r = view.RowOf(index);
        bool two = TwoLines(index), open = view.IsOpen(index);
        DrawPicture(v.Under, RowGround(pics, r.Done, open ? r : null), Vector2.Zero);
        var texts = Texts(pics, r.Done, two);
        string half = Half(pics, r.Done);
        DrawPicture(v.Under, ChildAt(pics, half, "grade", r.Done ? DoneGrade : GradeFrame(r.Grade)), Vector2.Zero);
        DrawText(v.Over, Named(texts, "title"), r.Name, Vector2.Zero);
        if (r.Links.Count > 0) { var (field, at) = LinkField(r, two); DrawAllLines(v.Over, field, r.Desc, at, marked: true); }
        else if (two) DrawAllLines(v.Over, Named(texts, "desc"), r.Plain, At(0, TwoDown));
        else DrawDesc(v.Over, Named(texts, "desc"), r);
        if (r.Done) DrawText(v.Over, Named(texts, "date"), r.Date, Vector2.Zero); else DrawGauge(v, r, two);
        double reward = AchieveWindow.RewardY(r.Done, two);
        for (int i = 0; i < r.Colors.Count; i++) DrawColor(v.Under, r.Colors[i], At(AchieveWindow.RewardX + AchieveWindow.ColorStep * i, reward));
        if (r.Reward.Length > 0) DrawText(v.Over, RewardField(pics), r.Reward, At(AchieveWindow.RewardTextX(r), reward + AchieveWindow.RewardDown));
        RowIcon(v, Box(16.5, 50, RowMedal, RowMedal), r.Icon);
        if (r.Waiting > 0) DrawWaiting(v, r.Waiting);
        if (open) DrawDetail(v, r);
    }

    /// <summary>How much lower than the layout has them the two lines stand: the first where a single one does.</summary>
    const double TwoDown = 7;

    /// <summary>The field of a description with links, which is drawn and pressed at the same place.</summary>
    (PictureText Field, Vector2 At) LinkField(AchieveRow r, bool two)
    {
        var t = DescField(r.Done, two);
        return two ? (t, At(0, TwoDown)) : LargeText ? (LargeDesc(t, r.Done), Vector2.Zero) : (Taller(t, 14), At(0, 1));
    }
    IReadOnlyList<LinkBox> LinksOf(int row)
    {
        var r = view.RowOf(row);
        if (linked.TryGetValue(r.Id, out var kept) && kept.Row == r && kept.Percent == TextPercent) return kept.Links;
        var (field, at) = LinkField(r, TwoLines(row));
        var links = new List<LinkBox>();
        AddLinks(links, AllLines(field, r.Desc).Block, field, at);
        linked[r.Id] = (r, TextPercent, links);
        return links;
    }
    readonly Dictionary<int, (AchieveRow Row, int Percent, List<LinkBox> Links)> linked = new();

    /// <summary>A description of one line. It takes the whole larger text size, for which its field is too low, and stands between the
    /// name and the gauge.</summary>
    void DrawDesc(DrawLayer l, PictureText t, AchieveRow r)
    {
        if (!LargeText) { DrawText(l, t, r.Plain, At(0, 1)); return; }
        DrawTextWithin(l, LargeDesc(t, r.Done), r.Plain, Vector2.Zero, t.Rect.Size.X - 4);
    }
    PictureText LargeDesc(PictureText t, bool done)
    {
        ref var kept = ref largeDesc[done ? 1 : 0];
        if (kept.From != t.Style || kept.Percent != TextPercent) kept = (t.Style, TextPercent, t.Style.Sized(TextPercent / 100f));
        return Taller(Beside(t with { Style = kept.Large }, 50, 26), 14);
    }
    readonly (PaintStyle From, int Percent, PaintStyle Large)[] largeDesc = new (PaintStyle, int, PaintStyle)[2];

    void DrawGauge(RowView v, AchieveRow r, bool two)
    {
        DrawPicture(v.Under, GaugeBack(pics, two), Vector2.Zero);
        var (x, y, wide) = two ? (113f, 109f, 374f) : (113f, 77f, 448f);
        string half = Half(pics, false);
        if (Math.Round(r.Part * wide) is >= 1 and var part) DrawPicture(v.Under, pics.Fitted(half + "/gauge", "bar", 0, At(part, 20)), At(x + 3, y));
        var count = Named(Only(pics, half, "gauge"), "count");
        count = count with { Rect = new Rect2(At(0, count.Rect.Position.Y - 77), new Vector2(wide + 6, count.Rect.Size.Y)) };
        DrawText(v.Over, count, r.Progress.Length > 0 ? r.Progress : r.Count.ToString("N0", CultureInfo.InvariantCulture) + " / " + r.Goal.ToString("N0", CultureInfo.InvariantCulture), At(x, y));
    }

    /// <summary>A colour the reward gives, under the frame that is its place's picture. A second one covers the first.</summary>
    void DrawColor(DrawLayer l, in AchieveColor c, Vector2 at)
    {
        Only(pics, Dye, DyeColor).Draw(l.Id, at, Opaque(c.Color));
        if (c.Second is { } second) Only(pics, Dye, DyeSecond).Draw(l.Id, at, Opaque(second));
        static Color Opaque(uint rgb) => new((rgb << 8) | 0xff);
    }

    /// <summary>The light round the button of a reward that waits, and how many do.</summary>
    void DrawWaiting(RowView v, int count)
    {
        string accept = Accept(pics);
        var at = pics.PlaceOf(Row, "m_accept") ?? At(490, 100);
        pics.Sweep(accept + "/eff1", added: true).Draw(v.Add, at + (pics.PlaceOf(accept, "eff1") ?? Vector2.Zero));
        var badge = Badge(pics);
        DrawPicture(v.Over, badge, at);
        DrawText(v.Over, badge.Texts[0], count.ToString(CultureInfo.InvariantCulture), at);
    }

    void DrawDetail(RowView v, AchieveRow r)
    {
        var at = At(AchieveWindow.DetailX, AchieveWindow.DetailY);
        DrawPicture(v.Under, pics.Fitted(Detail, "m_bg", 0, At(AchieveWindow.DetailWidth, AchieveWindow.DetailHeight(r))), at);
        for (int i = 0; i < r.Conditions.Count; i++)
        {
            var line = at + At(4, 10 + AchieveWindow.LineStep * i);
            var t = Named(pics.Get(Condition), TextField);
            string s = "· " + r.Conditions[i].Text;
            DrawText(v.Over, t, s, line);
            if (r.Conditions[i].Done) Through(line + (pics.PlaceOf(Condition, "completeLine") ?? At(8, 3)), Condition, FieldWidth(t, s) + 5);
        }
        for (int i = 0; i < r.Needs.Count; i++)
        {
            var line = at + At(4, 8 + AchieveWindow.LineStep * i);
            DrawPicture(v.Over, ChildAt(pics, Need, "grade", GradeFrame(r.Needs[i].Grade)), line);
            if (r.Needs[i].Done) Through(line + (pics.PlaceOf(Need, "completeLine") ?? At(29, 7)), Need, FieldWidth(Named(pics.Get(Need), TextField), r.Needs[i].Name) + 25);
        }
        double slots = AchieveWindow.SlotsY(r);
        if (r.Lines > 0) DrawPicture(v.Under, pics.Get(Split, 0, Scaled(AchieveWindow.DetailWidth / SplitWide, 1)), at + At(0, slots - 8));
        for (int i = 0; i < r.Grades.Count; i++)
        {
            var (slot, g) = (at + At(AchieveWindow.SlotInset + AchieveWindow.SlotStep * i, slots), r.Grades[i]);
            DrawPicture(v.Under, SlotGround(pics), slot);
            RowIcon(v, new Rect2(slot, At(60, 60)), r.Icon, g.Done ? Colors.White : Unreached);
            DrawPicture(v.Over, ChildAt(pics, Slot, "grade", GradeFrame(g.Grade)), slot);
            if (g.Marked) DrawPicture(v.Over, Only(pics, Slot, "m_checked"), slot);
        }
        void Through(Vector2 from, string symbol, double width) => DrawPicture(v.Over, pics.Fitted(symbol, "completeLine", 0, At(width, 13)), from);
    }

    static NativePicture SlotGround(NativePictures p) => p.Part(Slot, "ground", static (n, _) => n == null, 0, Transform2D.Identity);
    static readonly Color Unreached = new(0.35f, 0.35f, 0.35f);

    // ---- the last trophies

    /// <summary>The picture of one: under the mouse it grows and shines, along the frames of its button.</summary>
    sealed class ClearPicture { public Part Moves; public DrawLayer Icon, Shine; public string Path; }
    readonly ClearPicture[] clears = new ClearPicture[AchieveWindow.ClearPlaces];

    static bool Moving(NativePictures p, string part, int frame, out Transform2D at, out float alpha)
    {
        (at, alpha) = (Transform2D.Identity, 0);
        if (p.Tracks(Clear).Parts.Find(t => t.Name == part) is not { Frames.Length: > 0 } found) return false;
        var (xf, mul) = found.Frames[Math.Min(frame, found.Frames.Length - 1)];
        (at, alpha) = (xf, mul.A);
        return true;
    }

    protected override void Fill()
    {
        base.Fill();
        for (int i = 0; i < clears.Length; i++)
        {
            string icon = view.OnSummary && i < view.Clears.Count ? view.Clears[i].Icon : null;
            var c = clears[i];
            if (c == null)
            {
                if (icon == null) continue;
                var (x, y) = AchieveWindow.ClearAt(i);
                var root = NewLayer(inside: shelf);
                RenderingServer.CanvasItemSetTransform(root.Id, new Transform2D(0, At(x, y)));
                c = clears[i] = new ClearPicture { Icon = NewLayer(inside: root), Shine = NewLayer(true, root) };
                var made = c;
                c.Moves = NewPart(Clear, i, p => PlaceClear(made, p.Frame), NewLayer(inside: root));
            }
            if (c.Path != icon)
            {
                c.Path = icon;
                var box = Box(0, 0, ClearIcon, ClearIcon);
                DrawIcon(c.Icon, box, icon);
                DrawIcon(c.Shine, box, icon);
            }
            if (icon == null) { Hide(c.Moves); continue; }
            string state = StateOf(new((int)AchieveSpot.Clear, i));
            if (c.Moves.State != state) Show(c.Moves, state);
        }
        if (!view.OnSummary) DrawClearTip();
    }

    void PlaceClear(ClearPicture c, int frame)
    {
        if (!Moving(pics, "icon", frame, out var at, out _)) at = new Transform2D(0, At(-8, 0));
        RenderingServer.CanvasItemSetTransform(c.Icon.Id, at);
        bool shines = Moving(pics, "iconEffect", frame, out at, out float alpha) && alpha > 0;
        RenderingServer.CanvasItemSetVisible(c.Shine.Id, shines);
        if (!shines) return;
        RenderingServer.CanvasItemSetTransform(c.Shine.Id, at);
        RenderingServer.CanvasItemSetModulate(c.Shine.Id, new Color(1, 1, 1, alpha));
    }

    /// <summary>The name of the trophy under the mouse, its grade and what it was given for.</summary>
    void DrawClearTip()
    {
        tip.Clear(); tipOver.Clear();
        if (win.Hover is not { Part: (int)AchieveSpot.Clear, Index: var i } || !view.OnSummary || i >= view.Clears.Count) return;
        var c = view.Clears[i];
        var texts = ClearTip(pics);
        PictureText title = Named(texts, "title"), desc = Named(texts, "desc");
        var place = pics.PlaceOf(Clear, "tooltip") ?? At(-15, 136.5);
        float left = desc.Rect.Position.X - place.X;
        float wide = Math.Max(TextWidth(title, c.Title) + title.Rect.Position.X - place.X, TextWidth(desc, c.Desc) + left) + left;
        var (x, y) = AchieveWindow.ClearAt(i);
        // it stays in the window
        var at = At(Math.Min(x, AchieveWindow.W - 12 - wide - place.X), Math.Min(y, AchieveWindow.H - 8 - 54 - place.Y));
        DrawPicture(tip, pics.Fitted(Clear + "/tooltip", "bg", 0, new Vector2(wide, 54)), at + place);
        DrawPicture(tip, ClearGrade(pics, GradeFrame(c.Grade)), at + place);
        DrawText(tipOver, title with { Rect = new Rect2(title.Rect.Position, new Vector2(wide, title.Rect.Size.Y)) }, c.Title, at);
        DrawText(tipOver, desc with { Rect = new Rect2(desc.Rect.Position, new Vector2(wide, desc.Rect.Size.Y)) }, c.Desc, at);
    }
}

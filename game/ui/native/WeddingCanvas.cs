using Ms2.Ui.Items;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The couple's window drawn by the engine (<see cref="WeddingWindow"/>) from the pictures of the game's own movie.</summary>
public sealed partial class WeddingCanvas : PlacedCanvas
{
    public const string Movie = "uiweddingdialog";
    const string Dialog = "UIWeddingDialog", Tab = "UIWeddingDialog_tab", Edit = "UIWeddingDialog_edit", Input = "UIWeddingDialog_input";
    const string Notes = "UIWeddingDialog_PageMessage", Missions = "UIWeddingDialog_PageMission", Row = "UIWeddingDialog_PageMission_renderer";
    const string Skills = "UIWeddingDialog_PageSkill", Tile = "UIWeddingDialog_PageSkill_renderer", Thumb = "UIWeddingAffinityDialog_thumb", Take = "UILevelUpGuideDialog_check";
    const string Love = Dialog + "/m_affinity", Gauge = Love + "/gauge", Heart = Gauge + "/pointer", Plate = Dialog + "/m_divorce";
    const string Info = "export_btn_info", Grey = "export_btn_type_d_a", Yellow = "export_btn_type_d_b", Title = "export_label_title";
    const string TitleText = "$s_wedding_dialog_title", TheirTitle = "$s_wedding_dialog_partner_message", MyTitle = "$s_wedding_dialog_my_message", Hint = "$s_wedding_dialog_default_message", Asked = "$s_wedding_dialog_divorce_request_";
    /// <summary>The window's sign lies over its bar.</summary>
    const int SignDepth = 42;
    const double PlainWide = 70, PictureTall = 178;
    /// <summary>Where the gauge stands, how wide its first and its last frame show the bar, and how far the heart goes a frame.</summary>
    const float GaugeX = 313, GaugeY = 381, FirstPart = 9.15f, HeartStep = 4.08f, HeartY = 334;
    const int Steps = 99;
    static readonly Color hint = new(0xb4b4b4ff);
    static readonly StringName NodeName = "WeddingCanvas";
    static readonly Func<string, string, bool> unnamed = static (n, _) => n == null;
    static readonly Func<string, string, bool> tabParts = static (n, _) => n is null or TextField;
    static readonly string[] heads = ["m_anniversary", "m_coupleName", "m_counter"], loves = ["minExp", "maxExp", "grade", "exp"];
    static readonly string[] rowParts = ["m_desc", "m_exp", "m_slot", "m_slot2", "m_disabled", "m_disabled2", "m_disabled3"], tileParts = ["m_status", "m_weddingIcon", "m_level"];

    readonly WeddingWindow win;
    readonly WeddingView view;
    readonly Action<int> SetTextPercent;
    readonly Part[] thumbs = new Part[2];
    DrawLayer heart;

    public WeddingCanvas(WeddingWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        (win, view) = (host.Window, host.Window.View);
        SetTextPercent = host.Note.SetPercent;
        Name = NodeName;
    }

    static NativePicture Bare(NativePictures p, string symbol) => p.Part(symbol, "ground", unnamed, 0, Transform2D.Identity);
    static NativePicture Sign(NativePictures p) => p.Part(Dialog, "sign", unnamed, 0, Transform2D.Identity, null, SignDepth, SignDepth);
    static NativePicture Hollow(NativePictures p) => p.Part(Gauge, "hollow", unnamed, 0, Transform2D.Identity, null, 0, 2);
    static NativePicture Filled(NativePictures p) => p.Part(Gauge, "filled", unnamed, 0, Transform2D.Identity, null, 4, 4);

    /// <summary>The heart over the end of the bar beats and grows bright.</summary>
    static NativePicture Beating(NativePictures p) => p.Playing(Heart, Transform2D.Identity);

    public static void Ask(NativePictures p)
    {
        AskCommon(p, null, 0);
        AskStretched(p, Grey, WeddingWindow.PictureWidth / PlainWide);
        AskStretched(p, Yellow, WeddingWindow.WideButton / PlainWide);
        AskSlotLight(p, WeddingWindow.GiftSize);
        AskCheck(p, Take);
        Frame(p, Dialog); Sign(p); Hollow(p); Filled(p); Beating(p);
        foreach (string s in new[] { Notes, Missions, Skills, Row, Tile, Plate, Love }) Bare(p, s);
        foreach (string s in heads) Only(p, Dialog, s);
        foreach (string s in loves) Only(p, Love, s);
        foreach (string s in rowParts) Only(p, Row, s);
        foreach (string s in tileParts) Only(p, Tile, s);
        Only(p, Dialog, "m_profile"); Only(p, Plate, "m_anniversary");
        p.Fitted(Row, "m_strike", 0, At(100, 2));
        p.Get(Input); p.Get(Title);
        Rests(p, Tab, f => p.Part(Tab, "face", tabParts, f, Transform2D.Identity));
        foreach (string s in new[] { Edit, Thumb, Info, Grey }) Rests(p, s);
    }

    protected override void Make()
    {
        base.Make();
        heart = NewLayer();
        RenderingServer.CanvasItemSetMaterial(heart.Id, NativeTint.Normal.GetRid());     // it grows bright by a color added to its own
        Beating(pics).Play(heart.Id, Vector2.Zero, pics.Rate, 0);
        for (int i = 0; i < thumbs.Length; i++) thumbs[i] = NewPart(Thumb, i, p => DrawPicture(p.Layer, pics.Get(p.Symbol, p.Frame), Vector2.Zero));
    }

    protected override void Fill()
    {
        SetTextPercent(TextPercent);
        base.Fill();
    }

    /// <summary>The movie's gauge has a hundred frames.</summary>
    float Frame99 => FrameOf(view);
    static float FrameOf(WeddingView v) => (float)Math.Floor(v.Love.Part * Steps);
    /// <summary>What the heart on the gauge fills while it beats.</summary>
    internal static Rect2 HeartBox(WeddingView v) => new(GaugeX + HeartStep * FrameOf(v) - 42, HeartY - 16, 90, 76);

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        DrawPicture(back, Frame(pics, Dialog), Vector2.Zero);
        DrawPicture(front, Sign(pics), Vector2.Zero);
        DrawText(front, Named(pics.Get(Title), TextField), assets.Str(TitleText), pics.PlaceOf(Dialog, "m_title") ?? At(78, 19));
        Line(front, Dialog, "m_coupleName", view.Head.Names);
        Line(front, Dialog, "m_counter", view.Head.Days);
        Line(front, Dialog, "m_anniversary", view.Head.Anniversary);
        if (view.Head.Picture is { Length: > 0 } picture) GroundIcon(new Rect2(At(87, 228), At(PictureTall, PictureTall)), picture);
        else DrawPicture(back, Only(pics, Dialog, "m_profile"), Vector2.Zero);
        DrawLove(back, front);
        if (view.Head.Divorce)
        {
            var at = pics.PlaceOf(Dialog, "m_divorce") ?? At(296, 425);
            DrawPicture(back, Bare(pics, Plate), at);
            var text = Named(Only(pics, Plate, "m_anniversary"), "m_anniversary");
            DrawTextWithin(front, text, assets.Str(Asked), at, text.Rect.Size.X - 4);
        }
        var page = At(WeddingWindow.PageX, WeddingWindow.PageY);
        switch (view.Tab)
        {
            case WeddingPage.Message: DrawNotes(back, front, page); break;
            case WeddingPage.Mission: DrawPicture(back, Bare(pics, Missions), page); break;
            case WeddingPage.Skill: DrawPicture(back, Bare(pics, Skills), page); break;
        }
    }

    void Line(DrawLayer to, string symbol, string field, string text, Vector2 at = default)
    {
        var t = Named(Only(pics, symbol, field), field);
        DrawTextWithin(to, t, text, at, t.Rect.Size.X - 4);
    }

    void DrawLove(DrawLayer back, DrawLayer front)
    {
        var at = pics.PlaceOf(Dialog, "m_affinity") ?? At(289, 300);
        var gauge = At(GaugeX, GaugeY);
        DrawPicture(back, Bare(pics, Love), at);      // the plate behind the grade
        DrawPicture(back, Hollow(pics), gauge);
        float wide = FirstPart + ((float)WeddingWindow.GaugeWidth - FirstPart) * Frame99 / Steps;
        Filled(pics).Draw(back.Cut(new Rect2(At(WeddingWindow.GaugeX, WeddingWindow.GaugeY), At(wide, WeddingWindow.GaugeHigh))), gauge);
        Put(heart, new Transform2D(0, At(GaugeX + HeartStep * Frame99, HeartY)));
        Line(front, Love, "minExp", "0", at);
        Line(front, Love, "maxExp", view.Love.Range.ToString("0", System.Globalization.CultureInfo.InvariantCulture), at);
        Line(front, Love, "exp", view.Love.Exp, at);
        Line(front, Love, "grade", view.Love.Grade, at);
    }

    void DrawNotes(DrawLayer back, DrawLayer front, Vector2 page)
    {
        DrawPicture(back, Bare(pics, Notes), page);
        DrawTitle(front, pics.FieldAt(Notes, 3, 0), assets.Str(TheirTitle), page + At(WeddingWindow.TheirTitleX, WeddingWindow.TitleY), 0);
        // the pencil or the two buttons stand on the own note's line
        DrawTitle(front, pics.FieldAt(Notes, 6, 0), assets.Str(MyTitle), page + At(WeddingWindow.MyTitleX, WeddingWindow.TitleY), view.Writing ? (float)WeddingWindow.SmallButton : (float)(WeddingWindow.MineX + WeddingWindow.NoteWidth - WeddingWindow.WriteX));
        DrawNote(front, view.Theirs, page + At(WeddingWindow.TheirsX, WeddingWindow.NoteY), null);
        if (view.Writing) return;          // the field shows the words
        bool empty = view.Mine.Length == 0;
        DrawNote(front, empty ? assets.Str(Hint) : view.Mine, page + At(WeddingWindow.MineX, WeddingWindow.NoteY), empty ? hint : null);
    }

    void DrawTitle(DrawLayer to, PictureText t, string text, Vector2 at, float side) => DrawTextWithin(to, t, text, at, t.Rect.Size.X - 4 - 2 * side);

    void DrawNote(DrawLayer to, string text, Vector2 at, Color? color)
    {
        if (!string.IsNullOrEmpty(text)) DrawRich(to, Named(pics.Get(Input), TextField), Plain(text), at, color, shrinks: true);
    }

    protected override string BarOf(int list) => null;

    protected override void FillMore(PlacedMarks m)
    {
        for (int i = 0; i < thumbs.Length; i++)
        {
            var (part, list) = (thumbs[i], win.Lists[i]);
            if (list.Hidden || list.Bar.Last == 0) { if (part.State != null) Hide(part); continue; }
            Put(part.Layer, new Transform2D(0, At(list.Bar.X, list.Bar.ThumbY)));
            string state = list.Bar.Dragging ? "down" : StateOf(new((int)WeddingSpot.Thumb, i));
            if (part.State != state) Show(part, state);
        }
    }

    protected override Face? FaceOf(in Place p) => (WeddingSpot)p.Part switch
    {
        WeddingSpot.Close => new(Exit),
        WeddingSpot.History => new(Info),
        WeddingSpot.Tab => new(Tab, view.Tabs[p.Index]) { Selected = p.Index == (int)view.Tab, Part = tabParts },
        WeddingSpot.Picture => new(Grey, assets.Str("$s_wedding_dialog_picture_change")) { Wide = PlainWide },
        WeddingSpot.Divorce => new(Yellow, assets.Str("$s_wedding_dialog_divorce")) { Wide = PlainWide },
        WeddingSpot.Write => new(Edit) { State = StateOf(p.Hit) == "down" ? "over" : null },      // the pencil has a pressed picture that the original never shows
        WeddingSpot.Drop => new(Grey, assets.Str("$s_wedding_dialog_message_cancel")),
        WeddingSpot.Save => new(Grey, assets.Str("$s_wedding_dialog_message_save")),
        WeddingSpot.Take => new(Take) { Fades = CheckMark },
        WeddingSpot.Receive => new(Yellow, assets.Str("$s_wedding_dialog_skill_receive")) { Wide = PlainWide },
        WeddingSpot.Gift => SlotFace(p),
        _ => null,
    };

    protected override void DrawRow(int list, int index, RowView v)
    {
        if (list == 1)
        {
            for (int i = index * WeddingWindow.SkillsWide; i < Math.Min(view.Skills.Count, (index + 1) * WeddingWindow.SkillsWide); i++)
                DrawSkill(v, view.Skills[i], At(WeddingWindow.SkillX(i), WeddingWindow.SkillsY));
            return;
        }
        var m = view.Missions[index];
        DrawPicture(v.Under, Bare(pics, Row), RowAt);
        var text = Named(Only(pics, Row, "m_desc"), "m_desc");
        DrawRich(v.Over, text, m.Text, RowAt, middle: true, shrinks: true);
        if (m.Satisfied) DrawStrikes(v.Over, text with { Rect = new Rect2(text.Rect.Position + RowAt, text.Rect.Size) }, m.Text, wide => pics.Fitted(Row, "m_strike", 0, At(wide, 2)));
        DrawGift(v, m.First, "m_slot", WeddingWindow.FirstX, m.Taken ? "m_disabled" : null);
        DrawGift(v, m.Second, "m_slot2", WeddingWindow.SecondX, m.Taken ? "m_disabled2" : null);
        DrawPicture(v.Under, Only(pics, Row, "m_exp"), RowAt);
        if (m.Taken) DrawPicture(v.Over, Only(pics, Row, "m_disabled3"), RowAt);
    }

    static readonly Vector2 RowAt = new(0, (float)WeddingWindow.RowTop);

    void DrawGift(RowView v, ItemInfoSlot item, string slot, double x, string taken)
    {
        DrawPicture(v.Under, Only(pics, Row, slot), RowAt);
        if (item != null) RowSlot(v, At(x, WeddingWindow.RowTop + WeddingWindow.GiftY), WeddingWindow.GiftSize, view, item, bare: true);
        if (taken != null) DrawPicture(v.Over, Only(pics, Row, taken), RowAt);
    }

    void DrawSkill(RowView v, WeddingSkill s, Vector2 at)
    {
        DrawPicture(v.Under, Bare(pics, Tile), at);
        RowIcon(v, new Rect2(at + (pics.PlaceOf(Tile, "m_icon") ?? At(20, 4)), At(60, 60)), s.Icon, gray: !s.Active);
        if (s.Item) DrawPicture(v.Over, Only(pics, Tile, "m_weddingIcon"), at);
        else
        {
            var status = Only(pics, Tile, "m_status");
            DrawPicture(v.Over, status, at);
            var words = status.Texts[0];      // the plate is made wider, its letters are not
            DrawText(v.Over, words with { Scale = new Vector2(words.Scale.Y, words.Scale.Y) }, s.Status, at);
        }
        var level = Named(Only(pics, Tile, "m_level"), "m_level");
        DrawTextWithin(v.Over, level, s.Level, at, level.Rect.Size.X - 4);
    }
}

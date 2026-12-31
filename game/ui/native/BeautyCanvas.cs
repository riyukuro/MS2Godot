using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The salon drawn natively: the picture of <see cref="BeautyWindow"/>, with the panel at the right, the lesson and what can be changed
/// at the look beside it, and the box with the old hair and the new one.</summary>
public sealed partial class BeautyCanvas : PlacedCanvas
{
    public const string Movie = "uibeautyshopdialog";
    const string Dialog = "UIBeautyShopDialog", Fee = Dialog + "/m_fee", Emblem = Dialog + "/m_emblem", Looks = Dialog + "_custom_style", HairLooks = Dialog + "_custom_style_hair", RandomLooks = Dialog + "_custom_style_random",
        Guide = Dialog + "_movie_guide", GuideTitle = Dialog + "_movie_title", Option = Dialog + "_custom_option", Choice = Dialog + "_style_select", ChoiceTitle = Dialog + "l_label_title", ChoiceRow = Dialog + "_btn_style_select",
        RandomLight = RandomLooks + "/@11,0", Save = "export_btn_type_b_186", Reset = "export_btn_type_a", Bar = "export_scroll", CapBox = "export_checkboxt_black", RadioOnly = "export_radio_only", TitleLabel = "export_label_title",
        Tile = "export_renderer_edititem", TileGround = Tile + "/m_bg", TileSigns = Tile + "/m_decoIcon", PlaceTile = "export_btn_custompos", Tag = "export_market_saletag", Bill = "export_custom_tooltip", BillRow = Bill + "/m_list", Tone = "export_common_tooltip_tooltipText";
    const string Price = "merat", Before = "originalMerat", Strike = "saleStrike", CafeWord = "pcbang", TitleField = "m_title", Comment = "m_comment", Name_ = "m_name", ToneField = "m_textField", TonePanel = "m_panel";
    static readonly StringName NodeName = "BeautyCanvas";
    static readonly string[] tags = ["None", "New", "Hot", "Event", "Sale", "Special"], lessons = ["m_descLeftClick", "m_descRightClick", "m_descWheel"];
    static readonly Func<string, string, bool> any = static (_, _) => true, unnamed = static (n, _) => n == null, gear = static (n, _) => n == "m_editable", locked = static (n, _) => n == "m_lock", mine = static (n, _) => n == "m_my",
        still = static (n, _) => n is null or "m_slotBg", optionSigns = static (n, _) => n == null;
    /// <summary>The depths of a tile's chosen ground and of its light.</summary>
    const int ChosenDepth = 3, LightDepth = 11;
    static readonly Transform2D tagSize = Scaled(0.6, 0.6);
    static readonly Vector2 titleAt = new(78, 19), emblemAt = new(13, -14), feeAt = new(12, 0), guideTitleAt = new(8, 13), choiceTitleAt = new(13, 13), radioAt = new(23, 39), choiceTileAt = new(66, 10);
    /// <summary>The emblem of the page with the hair and the make-up, and the one of the face and the skin.</summary>
    const int HairEmblem = 5, FaceEmblem = 0;
    const double TitleRoom = 320, CheckRoom = 27, CapUp = 2, FilmRim = 0, BillWide = 313, BillUp = -1.8, BillFoot = 18.3, BillTop = 11, BillLeft = 5, BillPriceRight = 13, BillPriceUp = 3.7, ToneHigh = 42, ToneLeast = 40, ToneGap = 4;
    const float Grown = 1.07f, NoticeMore = 6, NameIn = 5, DetailIn = 2, PriceGap = 10, StrikeStep = 8;

    readonly BeautyWindow win;
    readonly BeautyView view;
    readonly WindowFilm film;
    readonly CustomArt options;
    readonly ColorArt colors;
    readonly DrawLayer[] choiceIcons = new DrawLayer[2];
    DrawLayer ground, custom, random, titleStill, titleLight, tip;
    SliderBubble bubble;
    bool lit;

    public BeautyCanvas(BeautyWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        Name = NodeName;
        win = host.Window;
        view = win.View;
        film = new WindowFilm(this, assets.Packs);
        options = new CustomArt(this, win.Options, PlaceTile);
        colors = new ColorArt(this, win.Colors);
    }

    protected override void Make()
    {
        ground = NewLayer(); custom = NewLayer(); options.MakeTracks();
        base.Make();
        titleStill = NewLayer(inside: Back); titleLight = NewLayer(true, Back); random = NewLayer(inside: Back);
        options.MakeIcons(Over);
        colors.Make(Back, Over);
        for (int i = 0; i < choiceIcons.Length; i++) choiceIcons[i] = NewLayer();
        bubble = new(this, pics, Fps);
        tip = NewLayer();
    }

    static NativePicture Board(NativePictures p, string symbol, string child, double width, double height) => p.Fitted(symbol, child, 0, At(width, height));
    static NativePicture FeeGround(NativePictures p) => p.Part(Fee, "still", unnamed, 0, Transform2D.Identity);
    static readonly Vector2 randomAt = new(3, 3);
    static NativePicture LooksGround(NativePictures p, string symbol) => p.Part(symbol, "still", static (n, c) => n is null or "m_bg" or "m_slotBg", 0, Transform2D.Identity, to: symbol == RandomLooks ? 6 : int.MaxValue);
    static NativePicture GroundOf(NativePictures p, bool skin) => p.Get(TileGround, p.State(TileGround, skin ? "skin" : "normal").First);
    static NativePicture ChosenGround(NativePictures p) => p.Part(Tile, "chosen", any, p.State(Tile, "selected_up").End, Transform2D.Identity, from: ChosenDepth, to: ChosenDepth);
    static NativePicture NoLook(NativePictures p) => p.Get(TileGround, p.State(TileGround, "disabled").First);
    static NativePicture Gear(NativePictures p) => p.Part(Tile, "gear", gear, 0, Transform2D.Identity);
    static NativePicture Lock(NativePictures p) => p.Part(Tile, "lock", locked, 0, Transform2D.Identity);
    static NativePicture Mine(NativePictures p) => p.Part(TileSigns, "mine", mine, 0, Transform2D.Identity);
    static NativePicture TagOf(NativePictures p, int tag) => p.Get(Tag, p.State(Tag, tags[tag]).End, tagSize);
    static NativePicture GuideGround(NativePictures p) => p.Part(Guide, "still", unnamed, 0, Transform2D.Identity);
    static NativePicture OptionSigns(NativePictures p) => p.Part(Option, "signs", optionSigns, 0, Transform2D.Identity);
    static NativePicture ChoiceGround(NativePictures p) => p.Part(Choice, "still", static (n, _) => n is null or "m_bg", 0, Transform2D.Identity);
    static NativePicture ChoiceRowGround(NativePictures p) => p.Part(ChoiceRow, "still", unnamed, 0, Transform2D.Identity);
    static NativePicture StrikeOf(NativePictures p, float wide) => p.Fitted(Fee, Strike, 0, new Vector2(MathF.Ceiling(wide / StrikeStep) * StrikeStep, 2));
    static string LooksOf(BeautyView v) => v.Special ? RandomLooks : v.Kind == BeautyShopDialogController.KindHair ? HairLooks : Looks;

    public static void Ask(NativePictures p)
    {
        AskCommon(p, null, 0);
        AskBar(p, Bar, ColorPlaces.BarWide, BeautyWindow.BarHeight_ - 2 * ColorPlaces.Arrow, ColorPanel.Long.BarHeight - 2 * ColorPlaces.Arrow);
        FeeGround(p);
        foreach (string s in new[] { Price, Before, CafeWord }) Only(p, Fee, s);
        p.Get(Emblem, HairEmblem); p.Get(Emblem, FaceEmblem); p.Get(TitleLabel);
        foreach (string s in new[] { Looks, HairLooks, RandomLooks }) { LooksGround(p, s); Only(p, s, TitleField); }
        Only(p, RandomLooks, Comment); p.Sweep(RandomLight);
        GroundOf(p, false); GroundOf(p, true); ChosenGround(p); NoLook(p); Gear(p); Lock(p); Mine(p);
        for (int i = 1; i < tags.Length; i++) TagOf(p, i);
        GuideGround(p); p.Get(GuideTitle); foreach (string s in lessons) Only(p, Guide, s);
        OptionSigns(p); Only(p, Option, Name_);
        ChoiceGround(p); p.Get(ChoiceTitle); ChoiceRowGround(p); Only(p, ChoiceRow, Name_);
        p.Get(BillRow); p.Get(Tone);
        ColorArt.Ask(p); CustomArt.Ask(p, PlaceTile); SliderBubble.Ask(p);
        Rests(p, Tile, f => p.Part(Tile, "face", any, f, Transform2D.Identity, from: LightDepth, to: LightDepth));
        Rests(p, Save); Rests(p, Reset); Rests(p, RadioOnly); AskCheck(p, CapBox); AskStretched(p, Entry, BeautyWindow.PartWidth / EntryWide);
    }

    protected override string BarOf(int list) => Bar;
    protected override bool HasLight => false;
    protected override string EntryHint => BeautyView.FindWord;
    // the look under the mouse is a little larger than its place, also at the list's edge
    protected override double RimOf(int list) => list == 0 ? 3 : 0;

    /// <summary>The film's player, null before it plays (checks).</summary>
    internal VideoPlayerNode Film => film.Player;

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        ground.Clear(); custom.Clear(); random.Clear();
        bool open = view.Page != 0;
        RenderingServer.CanvasItemSetVisible(titleStill.Id, open);
        RenderingServer.CanvasItemSetVisible(titleLight.Id, open);
        DrawGuide();
        DrawCustom();
        if (!open) return;
        var (left, top) = win.PanelAt;
        var corner = At(left, top);
        DrawPicture(back, Board(pics, Dialog, "m_bg", BeautyWindow.PanelWidth, win.PanelHeight), corner);
        if (win.HasStrip) DrawPicture(back, Board(pics, Dialog, "m_bg", BeautyWindow.PanelWidth, win.StripHeight), At(win.StripAt.X, win.StripAt.Y));
        if (!lit) DrawTitleLight(titleStill, titleLight);
        lit = true;
        RenderingServer.CanvasItemSetTransform(titleStill.Id, new Transform2D(0, corner));
        RenderingServer.CanvasItemSetTransform(titleLight.Id, new Transform2D(0, corner));
        DrawPicture(front, pics.Get(Emblem, view.Kind is BeautyShopDialogController.KindHair or BeautyShopDialogController.KindMakeup ? HairEmblem : FaceEmblem), corner + emblemAt);
        DrawTextWithin(front, Named(pics.Get(TitleLabel), TextField), assets.Str(view.Title), corner + titleAt, (float)TitleRoom);
        if (view.HasLooks) DrawLooks(back);
        if (view.HasColors) colors.DrawGround(back, view.ColorsTitle);
        DrawFee(back);
    }

    static readonly Color NoneColor = Color.Color8(0xdd, 0xdd, 0xdd);     // the title's own colour is as dark as the looks' ground

    void DrawLooks(DrawLayer back)
    {
        string symbol = LooksOf(view);
        var at = At(win.LooksAt.X, win.LooksAt.Y);
        DrawPicture(back, LooksGround(pics, symbol), at);
        var title = Named(Only(pics, symbol, TitleField), TitleField);
        DrawTextWithin(back, title, assets.Str(view.LooksTitle), at, title.Rect.Size.X - 4);
        if (view.NoneWord is { } none)
            DrawTextWithin(back, title, assets.Str(none), at + new Vector2(0, (float)(BeautyWindow.TileY + BeautyWindow.TilePitch) - title.Rect.Position.Y), title.Rect.Size.X - 4, NoneColor, middle: true);
        if (!view.Special) return;
        DrawRich(back, Named(Only(pics, symbol, Comment), Comment), assets.Str(BeautyView.RandomWord), at, middle: true, shrinks: true, freely: true);
        RenderingServer.CanvasItemSetTransform(random.Id, new Transform2D(0, at + randomAt));
        pics.Sweep(RandomLight).Draw(random);
    }

    void DrawFee(DrawLayer back)
    {
        var at = At(win.PanelAt.X, win.PanelAt.Y + win.PanelHeight - BeautyWindow.FeeUp) + feeAt;
        var still = FeeGround(pics);
        DrawPicture(back, still, at);
        if (still.Texts.Count > 0) DrawTextWithin(back, still.Texts[0], assets.Str(BeautyView.FeeWord), at, still.Texts[0].Rect.Size.X - 4);
        var price = Named(Only(pics, Fee, Price), Price);
        DrawRich(back, price, view.Fee.Price ?? "", at, shrinks: true);
        float begins = price.Rect.End.X - 2 - Math.Min(price.Rect.Size.X - 4, LayOut(price, view.Fee.Price ?? "").Width);
        if (!string.IsNullOrEmpty(view.Fee.Was))
        {
            // the old price stands before the new one, struck through
            var was = Named(Only(pics, Fee, Before), Before);
            float wide = TextWidth(was, view.Fee.Was), from = begins - PriceGap - wide;
            was = was with { Rect = new Rect2(from - 2, was.Rect.Position.Y, wide + 4, was.Rect.Size.Y) };
            DrawTextWithin(back, was, view.Fee.Was, at, wide + 1, middle: true);
            DrawPicture(back, StrikeOf(pics, wide), at + new Vector2(from + (wide - MathF.Ceiling(wide / StrikeStep) * StrikeStep) / 2, was.Rect.GetCenter().Y - 1));
            begins = from;
        }
        if (!view.Fee.Sale) return;
        var cafe = Named(Only(pics, Fee, CafeWord), CafeWord);
        DrawTextWithin(back, cafe, assets.Str(BeautyView.SaleWord), at, Math.Min(cafe.Rect.Size.X - 4, begins - PriceGap - cafe.Rect.Position.X - 2));
    }

    protected override void DrawRow(int list, int row, RowView v)
    {
        if (list == 1) { colors.DrawRow(row, v); return; }
        for (int i = 0; i < BeautyWindow.TilesInRow; i++)
        {
            int n = row * BeautyWindow.TilesInRow + i;
            double x = i * BeautyWindow.TilePitch;
            var at = At(x, 0);
            if (n >= view.Looks.Count) { DrawPicture(v.Under, NoLook(pics), at); continue; }
            var look = view.Looks[n];
            DrawPicture(v.Under, n == view.Chosen ? ChosenGround(pics) : GroundOf(pics, look.SkinGround), at);
            RowIcon(v, Box(x, 0, BeautyWindow.TileSize, BeautyWindow.TileSize), look.Icon);
            if (look.Editable) DrawPicture(v.Over, Gear(pics), at);
            if (look.Locked) DrawPicture(v.Over, Lock(pics), at);
            if (look.SaleTag > 0 && look.SaleTag < tags.Length)
            {
                var pic = TagOf(pics, look.SaleTag);
                DrawPicture(SignsOf(v), pic, at);
                if (pic.Texts.Count > 0) DrawTurned(v, pic.Texts[0], assets.Str("$s_saletag_" + tags[look.SaleTag].ToLowerInvariant()), at);
            }
            if (look.Worn) DrawPicture(SignsOf(v), Mine(pics), at);
        }
    }

    // ---- the lesson and what can be changed

    const double GuideTitleWidth = 328;
    void DrawGuide()
    {
        var (x, y) = win.GuideAt;
        film.Show(ground, Box(x + BeautyWindow.FilmX + FilmRim, y + BeautyWindow.FilmY + FilmRim, BeautyWindow.FilmWidth - 2 * FilmRim, BeautyWindow.FilmHeight - 2 * FilmRim), view.Film);
        if (!win.HasGuide) return;
        var at = At(x, y);
        DrawPicture(ground, GuideGround(pics), at);
        var title = Named(pics.Get(GuideTitle), TextField);
        DrawTextWithin(ground, title with { Rect = new Rect2(title.Rect.Position, At(GuideTitleWidth, title.Rect.Size.Y)) }, assets.Str(view.FilmTitle), at + guideTitleAt, (float)GuideTitleWidth - 4);
        for (int i = 0; i < lessons.Length; i++) DrawRich(ground, Named(Only(pics, Guide, lessons[i]), lessons[i]), assets.Str(view.FilmLines[i]), at, middle: true, shrinks: true);
    }

    void DrawCustom()
    {
        if (view.Custom is { } c)
        {
            var at = At(win.CustomAt.X, win.CustomAt.Y);
            DrawPicture(custom, Board(pics, Option, "m_bg", BeautyWindow.CustomWidth, win.CustomHeight), at);
            DrawPicture(custom, OptionSigns(pics), at);
            var name = Named(Only(pics, Option, Name_), Name_);
            DrawTextWithin(custom, name, c.Name, at, name.Rect.Size.X - 4);
        }
        options.Draw(custom);
    }

    // ---- the choice after the random hair

    protected override void DrawBox(DrawLayer back, DrawLayer front)
    {
        if (!view.Choosing) return;
        var (x, y) = win.ChoiceAt;
        var at = At(x, y);
        var still = ChoiceGround(pics);
        DrawPicture(back, still, at);
        if (still.Texts.Count > 0) DrawRich(back, still.Texts[0] with { Rect = still.Texts[0].Rect.GrowIndividual(0, 0, 0, NoticeMore) }, assets.Str(BeautyView.ChoiceNotice), at, middle: true, shrinks: true);
        var title = Named(pics.Get(ChoiceTitle), TextField);
        double wide = BeautyWindow.ChoiceWidth - 2 * choiceTitleAt.X;
        DrawTextWithin(back, title with { Rect = new Rect2(title.Rect.Position, At(wide, title.Rect.Size.Y)) }, assets.Str(BeautyView.ChoiceTitle), at + choiceTitleAt, (float)wide - 4);
        for (int i = 0; i < 2; i++)
        {
            var row = at + At(BeautyWindow.ChoiceRowX, BeautyWindow.ChoiceRowY + i * BeautyWindow.ChoicePitch);
            var look = i == 0 ? view.Old : view.New;
            DrawPicture(back, ChoiceRowGround(pics), row);
            DrawPicture(back, GroundOf(pics, look.SkinGround), row + choiceTileAt);
            DrawRich(front, Named(Only(pics, ChoiceRow, Name_), Name_), look.Name, row, middle: true, shrinks: true);
        }
    }

    void FillChoice()
    {
        for (int i = 0; i < choiceIcons.Length; i++)
        {
            var look = !view.Choosing ? null : i == 0 ? view.Old : view.New;
            var at = At(win.ChoiceAt.X + BeautyWindow.ChoiceRowX, win.ChoiceAt.Y + BeautyWindow.ChoiceRowY + i * BeautyWindow.ChoicePitch) + choiceTileAt;
            DrawIcon(choiceIcons[i], new Rect2(at, At(BeautyWindow.TileSize, BeautyWindow.TileSize)), look?.Icon);
        }
    }

    // ---- what follows the hand

    protected override void FillMore(PlacedMarks m)
    {
        if ((m & PlacedMarks.Content) != 0) FillChoice();
        if ((m & (PlacedMarks.Content | PlacedMarks.Own)) != 0) { options.Fills(); if (view.HasColors) colors.Fill(); }
        int on = (BeautySpot)win.Hover.Part == BeautySpot.Look && view.HasLooks && win.Hover.Index != view.Chosen ? win.Hover.Index : -1, column = Math.Max(on, 0) % BeautyWindow.TilesInRow;
        GrowIcon(0, on < 0 ? -1 : on / BeautyWindow.TilesInRow, column, At(column * BeautyWindow.TilePitch + BeautyWindow.TileSize / 2, BeautyWindow.TileSize / 2), Grown);
        FillTip();
    }

    (PlaceHit Of, string Says, double X) tipped;
    void FillTip()
    {
        var held = win.Pressed;
        bool turns = view.Custom is { Degree: not null } c && (BeautySpot)held.Part == BeautySpot.Slider && held.Index == c.Sliders - 1;
        if (turns)
        {
            var (knobX, knobY) = win.Options.KnobAt(held.Index);
            bubble.Show("degree", view.Custom.Degree + "°", knobX + CustomRows.ThumbWidth / 2, knobY);
            if (bubble.Moves) Wake();
        }
        else bubble.Hide();

        bool mixes = (BeautySpot)held.Part is BeautySpot.Table or BeautySpot.Shade && view.Colors.Tip.Length > 0;
        bool costs = !mixes && win.TellsBill;
        var now = mixes ? (held, view.Colors.Tip, win.HandX) : costs ? (win.Hover, "", 0) : default;
        if (now == tipped && !costs) return;
        tipped = now;
        tip.Clear();
        if (mixes) DrawTone(view.Colors.Tip);
        else if (costs) DrawBill();
    }

    /// <summary>The name of the tone, over the table, where the hand hides nothing of it.</summary>
    void DrawTone(string says)
    {
        var t = Named(pics.Get(Tone), ToneField);
        double wide = Math.Max(ToneLeast, Math.Ceiling(TextWidth(t, says) + 14)), x = Math.Clamp(win.HandX - wide / 2, 0, win.Width - wide), y = win.Colors.PaletteAt.Y + ColorPlaces.TableY - ToneHigh - ToneGap;
        DrawPicture(tip, Board(pics, Tone, TonePanel, wide, ToneHigh), At(x, y));
        DrawText(tip, t with { Rect = new Rect2(0, 0, (float)wide, (float)ToneHigh) }, says, At(x, y), middle: true);
    }

    /// <summary>What the cost is made of, over it.</summary>
    void DrawBill()
    {
        if (view.Bill() is not { } bill) return;
        var row = pics.Get(BillRow);
        PictureText category = Named(row, "category"), price = Named(row, "price"), detail = Named(row, "detail");
        string words = bill.Detail.TrimEnd();
        float high = Math.Max(detail.Rect.Size.Y, BlockOf(detail, words).Height + 4);
        detail = detail with { Rect = new Rect2(detail.Rect.Position, detail.Rect.Size.X, high) };
        double height = BillTop + detail.Rect.End.Y + BillFoot;
        var at = At(win.PanelAt.X + BeautyWindow.PartX + BeautyWindow.PartWidth - BillWide, win.PanelAt.Y + win.PanelHeight - BeautyWindow.FeeUp - BillUp - height);
        DrawPicture(tip, Board(pics, Bill, "m_bg", BillWide, height), at);
        at += At(BillLeft, BillTop);
        // the price stands at the end of the line that says what is paid for
        price = price with { Rect = new Rect2(price.Rect.Position.X - (float)BillPriceRight, detail.Rect.Position.Y - (float)BillPriceUp, price.Rect.Size) };
        DrawRich(tip, price, bill.PriceText, at, detail.Style.Color, shrinks: true);
        DrawTextWithin(tip, category, bill.Category, at + At(NameIn, 0), (float)BillWide - 2 * (float)BillLeft - 2 * NameIn);
        DrawRich(tip, detail, words, at + At(DetailIn, 0));
    }

    protected override bool Moves => base.Moves || colors.Moves || bubble is { Moves: true };
    protected override void Move(double delta)
    {
        base.Move(delta);
        if (colors.Moves) colors.Move(delta);
        bubble.Move(delta);
    }

    protected override Face? FaceOf(in Place p) => (BeautySpot)p.Part switch
    {
        BeautySpot.Look => new(Tile) { From = LightDepth, To = LightDepth, Part = any, Selected = p.Index == view.Chosen, Above = true },
        BeautySpot.Cap => new(CapBox, BeautyView.CapWord) { Selected = view.Cap, Room = Box(CheckRoom, -CapUp, BeautyWindow.PartWidth - 2 * BeautyWindow.CapX - CheckRoom, BeautyWindow.CapHeight), Middle = true },
        BeautySpot.Fight => new(CapBox, BeautyView.FightWord) { Selected = view.Fight, Room = Box(CheckRoom, -CapUp, win.FightBox.Width - CheckRoom, BeautyWindow.FightHeight), Middle = true },
        BeautySpot.Save => new(Save, view.SaveWord),
        BeautySpot.Reset => new(Reset, BeautyView.ResetWord),
        BeautySpot.Close => new(Exit),
        BeautySpot.Slider => options.Slider(p),
        BeautySpot.Position => options.Position(p),
        BeautySpot.Choice => new(RadioOnly) { Off = radioAt, Selected = p.Index == (view.TakesNew ? 1 : 0) },
        BeautySpot.Take => new(Reset, BeautyView.ChoiceWord),
        _ => colors.FaceOf(p),
    };
}

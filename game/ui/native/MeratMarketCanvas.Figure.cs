using System.Globalization;
using Godot;
using Ms2.Quest;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Shop;

namespace Ms2Godot.Ui.Native;

// the cards of the home and of the sets, their counts, and the figure with what stands around it
public sealed partial class MeratMarketCanvas
{
    const double GoodsGround = 70;

    // ---- the notice that runs under the page

    const double NoticeX = 13, NoticeY = 13, NoticeWidth = 740, SecondPurse = 288, NoticeHeight = 40, NoticeGap = 50, NoticeSpeed = 100;
    static Shader running;
    static readonly StringName Run = "run", Unit = "unit", Speed = "speed";
    ShaderMaterial runs;
    DrawLayer noticeCut;

    DrawLayer MakeNotice(DrawLayer inside)
    {
        noticeCut = NewLayer(inside: inside);
        RenderingServer.CanvasItemSetClip(noticeCut.Id, true);
        // the renderer moves the letters, nothing is drawn again: each letter's own place is made smaller by what it is drawn with
        running ??= new Shader { Code = "shader_type canvas_item; uniform float run = 1.0; uniform float unit = 1.0; uniform float speed = 60.0; void vertex() { VERTEX.x -= mod(TIME * speed, run) * unit / length(MODEL_MATRIX[0].xy); }" };
        runs = new ShaderMaterial { Shader = running };
        runs.SetShaderParameter(Speed, NoticeSpeed);
        var l = NewLayer(inside: noticeCut);
        RenderingServer.CanvasItemSetMaterial(l.Id, runs.GetRid());
        return l;
    }

    void DrawNotice(Vector2 at)
    {
        runs.SetShaderParameter(Unit, GetGlobalTransform().Scale.X);
        notice.Clear();
        if (view.Notice.Length == 0) return;
        // without the second purse the bar goes on to the first one
        double seen = NoticeWidth + (view.HasRed ? 0 : SecondPurse);
        RenderingServer.CanvasItemSetCustomRect(noticeCut.Id, true, Box(12 + NoticeX, 801 + NoticeY, seen, NoticeHeight));
        var t = Text(Dialog + "/m_bottomMerat", "m_notice", "textField1");
        t = t with { Rect = new Rect2(t.Rect.Position, At(4000, t.Rect.Size.Y)) };
        var block = LayOut(t, view.Notice);
        float wide = 0;
        foreach (var line in block.Lines) wide = Math.Max(wide, line.Width * t.Scale.X);
        float run = MathF.Ceiling(wide) + (float)NoticeGap;
        runs.SetShaderParameter(Run, run);
        for (float x = 0; x < seen + run; x += run) DrawRich(notice, t, view.Notice, at + At(x, 0));
    }

    // ---- a card

    void DrawCard(RowView v, MarketRow r, string card, Vector2 at)
    {
        bool home = card == HomeCard;
        string board = card + "/m_bg";
        DrawPicture(v.Under, pics.Part(board, "default", ownBoard, Custom, Transform2D.Identity), at);
        if (r.Banner) RowIcon(v, new Rect2(at, At(MeratMarketWindow.CardWidth, MeratMarketWindow.CardHeight)), r.Ground);
        var l = RowLayer(v);
        if (!r.Banner && r.Ground.Length > 0 && pics.Has(BoardOf(r))) DrawPicture(l, pics.Get(BoardOf(r)), at);
        if (home && !r.Banner && !(r.Ground.Length > 0 && pics.Has(BoardOf(r)))) DrawBare(v, l, r, at);
        if (home) DrawHomeTexts(l, r, at); else DrawSetTexts(l, r, at);
        if (r.PcBang && pics.Has(Cafe)) DrawPicture(l, Only(pics, card, "m_pcBang"), at);
        if (r.Extra.Length > 0) DrawPicture(l, Only(pics, card, "m_extraButtonBg"), at);
        if (r.Gone)
        {
            DrawPicture(l, Only(pics, card, "m_buyBg"), at);
            DrawRich(l, Text(card, "m_tfSoldOut"), assets.Str(r.Expired ? "$s_meratmarket_text_limited_expired" : "$s_meratmarket_text_limited_soldout"), at, middle: true, shrinks: true);
        }
        else if (!view.MustDraw(r))
        {
            DrawPrices(v.Over, BigPrice, r, at + At(340, 232), !view.CanBuy(r));
            if (r.TwoPrices) DrawPrices(v.Over, BigPrice, r, at + At(340 - MeratMarketWindow.SecondPrice, 232), !view.CanBuy(r), true);
        }
    }

    /// <summary>An offer whose picture is no banner and brings no board: the card shows its thing and name, as the page of a phone does.</summary>
    void DrawBare(RowView v, DrawLayer l, MarketRow r, Vector2 at)
    {
        const double Side = 130;
        if (r.Icon.Length > 0) RowIcon(v, new Rect2(at + At((MeratMarketWindow.CardWidth - Side) / 2, 28), At(Side, Side)), r.Icon);
        if (view.NameOf(r) is not { Length: > 0 } name) return;
        var t = Text(HomeCard + "/m_content", "m_desc");
        t = t with { Rect = new Rect2(At(40, 168), At(MeratMarketWindow.CardWidth - 80, t.Rect.Size.Y)) };
        DrawLaid(l, t, LayOut(t, name), at, shrink: true, align: HorizontalAlignment.Center);
    }

    void DrawHomeTexts(DrawLayer l, MarketRow r, Vector2 at)
    {
        // an offer of set hours has its words over the button, its count at the left
        if (r.Desc.Length > 0) DrawOnBoard(l, r.Kind == 1 ? "m_contentChangeableDesc" : "m_content", r.Desc, at);
        if (r.Luck.Length == 0) return;
        var info = Only(pics, HomeCard, "m_randomSaleInfo");
        DrawPicture(l, info, at);
        DrawRich(l, Named(info, "m_saleInfoText"), r.Luck, at, shrinks: true);
        DrawRich(l, Named(info, "m_expiredText"), r.DrawnUntil, at, shrinks: true);
    }

    /// <summary>A line on its own dark ground, as wide as the line.</summary>
    void DrawOnBoard(DrawLayer l, string child, string html, Vector2 at)
    {
        string symbol = HomeCard + "/" + child;
        if (!pics.Has(symbol)) return;
        var t = Text(symbol, "m_desc");
        var ground = pics.TransformOf(symbol, "m_descBg") ?? Transform2D.Identity;
        var place = at + (pics.PlaceOf(HomeCard, child) ?? Vector2.Zero);
        float most = (float)(MeratMarketWindow.CardWidth - (place.X - at.X) - t.Rect.Position.X - 6), wide = Math.Min(most, LayOut(t, html).Lines[0].Width * t.Scale.X + 8);
        t = t with { Rect = new Rect2(t.Rect.Position, new Vector2(wide, t.Rect.Size.Y)) };
        var size = new Vector2(t.Rect.End.X - ground.Origin.X + 6, (float)GoodsGround * ground.Scale.Y);
        DrawPicture(l, pics.Fitted(symbol, "m_descBg", 0, size), place + ground.Origin);
        DrawRich(l, t, html, place, shrinks: true);
    }

    void DrawSetTexts(DrawLayer l, MarketRow r, Vector2 at)
    {
        string content = SetCard + "/m_content";
        if (r.Name.Length > 0) DrawRich(l, Text(content, "m_itemName"), r.Name, at, shrinks: true);
        if (r.Desc.Length > 0) DrawRich(l, Text(content, "m_desc"), r.Desc, at, shrinks: true);
        if (r.Remain.Length == 0) return;
        DrawPicture(l, Only(pics, SetCard, "m_remainBg"), at);
        DrawRich(l, Text(SetCard, "m_remain"), r.Remain, at, middle: true, shrinks: true);
    }

    /// <summary>What the sale of an offer counts down to; only these texts are drawn anew when a second passes.</summary>
    void DrawCounts()
    {
        counts.Clear();
        if (view.Page is not { Kind: MarketPageKind.Cards } p || !pics.Has(HomeCard + "/m_contentChangeableRemainTime")) return;
        for (int i = 0; i < p.ShownCount; i++)
            if (p.At(i) is { } r && CountOf(r) is { Length: > 0 } text)
                DrawOnBoard(counts, "m_contentChangeableRemainTime", text, At(MeratMarketWindow.CardsX + i % MeratMarketWindow.CardColumns * MeratMarketWindow.CardX, MeratMarketWindow.CardsY + i / MeratMarketWindow.CardColumns * MeratMarketWindow.CardY));
    }

    string CountOf(MarketRow r)
    {
        if (r.Clock == MarketClock.None) return "";
        string time = CharacterListController.TimeSpanText((uint)view.Left(r), true);
        return r.Clock switch
        {
            MarketClock.Soon => assets.Str("$s_meratmarket_text_changeable_comming_soon"),
            MarketClock.Next => ClientFormat.Format(assets.Str("$s_meratmarket_text_changeable_nextTime"), time),
            _ => ClientFormat.Format(assets.Str("$s_meratmarket_text_changeable_remainTime"), time),
        };
    }

    // ---- the figure

    const double ThumbFoot = MeratMarketWindow.GroundTop + MeratMarketWindow.GroundHigh - 12, SeekThumbWide = 22;
    double ThumbY => ThumbFoot - view.Figure.Ground * (MeratMarketWindow.GroundHigh - 18);
    double SeekThumbX => MeratMarketWindow.SeekX + (double)view.Figure.Second / Math.Max(1, view.Figure.Seconds) * (MeratMarketWindow.SeekWidth - SeekThumbWide);

    void DrawPerson()
    {
        var f = view.Figure;
        person.Clear(); figure.Clear(); figureOver.Clear();
        Only(pics, Person, "m_bg").Draw(person.Id, Figure, new Color(1, 1, 1, (float)f.Ground));
        DrawPicture(person, Only(pics, Person, "m_mouseIconBg"), Figure);
        DrawPicture(person, pics.Get(RightDrag), Figure + At(21, 24));
        DrawPicture(person, pics.Get(Wheel), Figure + At(21, 95));
        if (image(avatar) is { } picture)
        {
            figure.Pages.Add(picture);
            RenderingServer.CanvasItemAddTextureRect(figure.Id, new Rect2(At(MeratMarketWindow.TurnX, MeratMarketWindow.TurnY), picture.GetSize()), picture.GetRid());
        }
        DrawSlider();
        if (f.HasPoses)
        {
            DrawPicture(figureOver, pics.Part(PoseBack, "back", bare, 0, Transform2D.Identity), Figure + At(159, 592));
            for (int i = 0; i < MeratMarketWindow.Poses; i++) DrawPicture(figureOver, pics.Get(PoseIcon + (i + 1).ToString(CultureInfo.InvariantCulture)), At(MeratMarketWindow.PoseX + MeratMarketWindow.PoseStep * i, MeratMarketWindow.PoseY));
        }
        if (f.HasSkins)
            for (int i = 0; i < f.Skins.Count; i++)
                if (win.PlaceOf(MeratSpot.Skin, i) is { } at) Only(pics, SkinButton, SkinColor).Draw(figureOver.Id, At(at.X, at.Y), new Color((f.Skins[i].Shown << 8) | 0xff));
        if (f.Blueprint.Length > 0) DrawRich(figureOver, Text(Person, "m_blueprintInfo", "notice"), assets.Str("$s_meratmarket_text_notice_blueprint"), Figure, shrinks: true);
        if (f.Coloring && f.HasColoring) DrawRich(figureOver, Text(Person, "m_noticePreviewColoring", TextField), assets.Str("$s_meratmarket_text_notice_preview_coloring"), Figure, middle: true, shrinks: true);
        DrawMusic(f);
        DrawWorn(f);
        Show(thumb, StateOf(new((int)MeratSpot.Ground)));
        thumb.Draw(thumb);
    }

    void DrawSlider()
    {
        var at = Figure + At(15, 311);
        DrawPicture(figureOver, Only(pics, Slider, "track"), at);
        double high = view.Figure.Ground * (MeratMarketWindow.GroundHigh - 14);
        if (high >= 1) DrawPicture(figureOver, pics.Fitted(Slider, "m_statusBar", 0, At(4, high)), at + At(7, -7 - high));
    }

    void DrawMusic(MarketFigure f)
    {
        if (!f.HasMusic) { Hide(seekThumb); return; }
        if (f.HasAbout)
        {
            var about = Only(pics, Person, "m_musicInfo");
            DrawPicture(figureOver, about, Figure);
            DrawRich(figureOver, Named(about, "m_title"), f.Title, Figure, middle: true, shrinks: true);
            DrawRich(figureOver, Named(about, "m_writer"), f.Writer, Figure, shrinks: true);
            DrawRich(figureOver, Named(about, "m_info"), f.About, Figure, shrinks: true);
        }
        string control = Person + "/m_musicControl";
        var at = At(MeratMarketWindow.MusicX, MeratMarketWindow.MusicY);
        DrawText(figureOver, Text(control, "m_time"), f.Time, at);
        DrawPicture(figureOver, pics.Fitted(Seek, "track", 0, At(MeratMarketWindow.SeekWidth, 8.5)), At(MeratMarketWindow.SeekX, MeratMarketWindow.SeekY + 5.7));
        double done = SeekThumbX - MeratMarketWindow.SeekX + SeekThumbWide / 2;
        DrawPicture(figureOver, pics.Fitted(Seek, "m_statusBar", 0, At(done, 6)), At(MeratMarketWindow.SeekX + 1, MeratMarketWindow.SeekY + 7));
        Show(seekThumb, StateOf(new((int)MeratSpot.Seek)));
        seekThumb.Draw(seekThumb);
    }

    void DrawWorn(MarketFigure f)
    {
        while (worn.Count < f.Worn.Count) worn.Add(NewLayer(inside: figureOver));
        for (int i = 0; i < worn.Count; i++)
        {
            if (i >= f.Worn.Count) { DrawIcon(worn[i], default, null); continue; }
            var (x, y) = MeratMarketWindow.WornAt(i);
            DrawPicture(figureOver, pics.Get(WornSlot), At(x, y));
            if (BagSlotLook.GradeSymbol(f.Worn[i].Grade) is { } ground) DrawPicture(figureOver, pics.Get(ground), At(x, y));
            DrawIcon(worn[i], Box(x, y, MeratMarketWindow.WornSize, MeratMarketWindow.WornSize), f.Worn[i].Icon);
        }
    }
}

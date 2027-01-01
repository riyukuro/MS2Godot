using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The booking of a wedding hall drawn by the engine (<see cref="WeddingBookingWindow"/>) from the pictures of the game's own movie.</summary>
public sealed partial class WeddingBookingCanvas : PlacedCanvas
{
    public const string Movie = "uiweddinghallreservationdialog";
    const string Dialog = "UIWeddingHallReservationDialog", Tab = Dialog + "_tab", Row = Dialog + "_selectRenderer";
    const string HallPage = Dialog + "_PageSelect", DayPage = Dialog + "_PageSchedule", Confirm = Dialog + "_PageConfirm", Change = Dialog + "_PageChange", Cancel = Dialog + "_PageCancel";
    const string Pack = HallPage + "/m_package", Medal = HallPage + "/m_grade", Glitter = HallPage + "/@10,0", Person = Confirm + "/m_groom";
    const string Blue = Dialog + "_blueButton", Pink = Dialog + "_pinkButton", HoverLight = Blue + "/@2,10", PickedLight = Blue + "/@2,40";
    const string Scroll = "export_scroll_dark", Before = "export_btn_page_prev", After = "export_btn_page_next", Info = "export_btn_info", Radio = "export_radio_only", Foot = "export_btn_type_b_156";
    /// <summary>The first depth of the page's children that stand over its ground: the rest move, are filled or are buttons.</summary>
    const int OverGround = 5;
    /// <summary>The middle of the day is blue, from seven at night to seven in the morning too; the hours between are pink, as the movie has its buttons.</summary>
    const int Quarter = 6;
    static readonly StringName NodeName = "WeddingBookingCanvas";
    static readonly Vector2 page = At(WeddingBookingWindow.PageX, WeddingBookingWindow.PageY);
    /// <summary>Where the picture of one of the couple stands on their card. The movie presses the square picture into it (measured).</summary>
    static readonly Rect2 portrait = new(67, 32, 154, 135);
    static readonly Rect2 footLines = new(6, 3, (float)WeddingBookingWindow.FootWide - 12, (float)WeddingBookingWindow.FootHigh - 6);
    static readonly Vector2 hoverAt = new(-76.75f, -72.65f), pickedAt = new(-7, -7);
    static readonly Func<string, string, bool> unnamed = static (n, _) => n == null;
    static readonly Func<string, string, bool> any = static (_, _) => true;
    static readonly Func<string, string, bool> words = static (n, _) => n is null or TextField;
    /// <summary>The medals of the three classes: the child of the movie's sign, and the depth of its words.</summary>
    static readonly (string Clip, int Words)[] medals = [(Medal + "/@1,0", 2), (Medal + "/@1,14", 6), (Medal + "/@1,29", 18)];
    static readonly string[] pages = [HallPage, DayPage, Confirm, Change, Cancel];
    static readonly (int Depth, string Key)[] dayWords =
        [(6, WeddingBookingView.DayLabel), (7, WeddingBookingView.PublicLabel), (9, WeddingBookingView.Morning), (10, WeddingBookingView.Afternoon)];
    static readonly (int Depth, string Key)[] lineWords =
        [(22, WeddingBookingView.PriceLine), (24, WeddingBookingView.HallLine), (26, WeddingBookingView.DateLine), (28, WeddingBookingView.PublicLine)];

    readonly WeddingBookingWindow win;
    readonly WeddingBookingView view;
    readonly WindowFilm film;
    readonly Part[] hours = new Part[WeddingBookingView.Hours], clocks = new Part[WeddingBookingView.Hours];
    readonly DrawLayer[] cards = new DrawLayer[2];
    DrawLayer screen, shown, around, glitter, medal, medalLight, over, picked, pickedLight, medalWords;
    NativePicture medalShown;

    public WeddingBookingCanvas(WeddingBookingWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        (win, view, film) = (host.Window, host.Window.View, new WindowFilm(this, assets.Packs));
        Name = NodeName;
    }

    static NativePicture GroundOf(NativePictures p, string page) => p.Part(page, "ground", unnamed, 0, Transform2D.Identity, to: OverGround);
    static NativePicture CardOf(NativePictures p) => p.Part(Person, "ground", unnamed, 0, Transform2D.Identity, to: 2);
    /// <summary>The field a symbol has at a depth, where the symbol has it. The movie gives several of its fields one name.</summary>
    static PictureText TextAt(NativePictures p, string symbol, int depth)
    {
        var texts = p.Part(symbol, "@" + depth, any, 0, Transform2D.Identity, from: depth, to: depth).Texts;
        return texts.Count > 0 ? texts[0] : null;
    }
    static NativePicture Playing(NativePictures p, string clip) => p.Playing(clip, Transform2D.Identity);
    /// <summary>An hour's button without its light, which is a clip of its own.</summary>
    static NativePicture HourOf(NativePictures p, string symbol, int frame) => p.Part(symbol, "heart", unnamed, frame, Transform2D.Identity, to: 1);

    public static void Ask(NativePictures p)
    {
        AskPlain(p, Scroll, WeddingBookingWindow.BarWide, WeddingBookingWindow.BarTrack);
        AskSlots(p); AskSlotLight(p, WeddingBookingWindow.GiftSize);
        Frame(p, Dialog); TextAt(p, Dialog, 11);
        TextAt(p, Pack, 1); TextAt(p, Pack, 2); TextAt(p, Person, 7);
        foreach (int depth in new[] { 6, 7, 8, 9, 10, 15, 17 }) TextAt(p, DayPage, depth);
        for (int depth = 22; depth <= 29; depth++) TextAt(p, Confirm, depth);
        foreach (var (clip, depth) in medals) TextAt(p, clip, depth);
        foreach (string s in pages) GroundOf(p, s);
        CardOf(p); Only(p, HallPage, "m_list"); Only(p, HallPage, "m_name"); Only(p, HallPage, "m_desc"); Only(p, Pack, "price");
        p.Part(Pack, "ground", unnamed, 0, Transform2D.Identity);
        p.MaskOf(HallPage); p.MaskOf(Person);
        foreach (string s in new[] { Glitter, HoverLight, PickedLight, medals[0].Clip, medals[1].Clip, medals[2].Clip }) Playing(p, s);
        foreach (string s in new[] { Blue, Pink }) Rests(p, s, f => { HourOf(p, s, f); ClockOf(p, s, f); });
        foreach (string s in new[] { Tab, Row }) Rests(p, s, f => p.Part(s, "face", words, f, Transform2D.Identity));
        NoHall(p);
        foreach (string s in new[] { Before, After, Info, Radio, Foot }) Rests(p, s);
    }

    protected override bool HasLight => false;
    protected override string BarOf(int list) => Scroll;
    internal VideoPlayerNode Film => film.Player;

    protected override void Make()
    {
        base.Make();
        (around, glitter, screen) = (NewLayer(), NewLayer(true), NewLayer());
        Play(around, Glitter, false); Play(glitter, Glitter, true);
        Put(around, new Transform2D(0, page + At(340, 15)));
        Put(glitter, new Transform2D(0, page + At(340, 15)));
        Cut(screen, HallPage);
        shown = NewLayer(screen);
        for (int i = 0; i < cards.Length; i++)
        {
            var hole = NewLayer();
            Cut(hole, Person);
            Put(hole, new Transform2D(0, CardAt(i)));
            cards[i] = NewLayer(hole);
        }
        (medal, medalLight, medalWords) = (NewLayer(), NewLayer(true), NewLayer());
        for (int i = 0; i < hours.Length; i++) hours[i] = NewPart(HourSymbol(i), i, p => DrawPicture(p.Layer, HourOf(pics, p.Symbol, p.Frame), Vector2.Zero));
        (over, picked, pickedLight) = (NewLayer(true), NewLayer(), NewLayer(true));
        for (int i = 0; i < clocks.Length; i++) clocks[i] = NewPart(HourSymbol(i), i, DrawClock);
        for (int i = 0; i < hours.Length; i++)
        {
            var (x, y) = WeddingBookingWindow.HourAt(i);
            var at = new Transform2D(0, At(x, y));
            Put(hours[i].Layer, at); Put(clocks[i].Layer, at);
        }
    }

    /// <summary>The layers of <paramref name="hole"/> show in the outline only that masks the symbol's picture.</summary>
    void Cut(DrawLayer hole, string symbol)
    {
        if (pics.MaskOf(symbol) is not { Length: > 2 } line) return;
        Put(hole, new Transform2D(0, page));
        NativeSweep.FillStencil(hole, Array.ConvertAll(Geometry2D.TriangulatePolygon(line), i => line[i]));
    }

    /// <summary>The light of an hour plays from its first frame each time it comes on.</summary>
    void Play(DrawLayer l, string clip, bool add) { l.Clear(); Playing(pics, clip).Play(l.Id, Vector2.Zero, pics.Rate, FrameRateClock.RenderTime, add); }

    static string HourSymbol(int hour) => hour / Quarter is 0 or 3 ? Blue : Pink;
    Vector2 CardAt(int i) => page + (pics.PlaceOf(Confirm, i == 0 ? "m_groom" : "m_bride") ?? At(i == 0 ? 69 : 428, 56));

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        DrawPicture(back, Frame(pics, Dialog), Vector2.Zero);
        Line(front, TextAt(pics, Dialog, 11), assets.Str(WeddingBookingView.Title), Vector2.Zero);
        DrawPicture(back, GroundOf(pics, pages[(int)view.Page]), page);
        bool halls = view.Page == WeddingBookingPage.Halls;
        if (halls) DrawHalls(back, front);
        film.Show(shown, Box(324, 50, 430, 240), halls ? view.Hall?.Film ?? "" : "");
        PlayMedal(halls);
        if (view.Page == WeddingBookingPage.Day) DrawDay(front);
        for (int i = 0; i < cards.Length; i++) cards[i].Clear();
        if (view.OnSummary && view.Summary is { } s) DrawSummary(back, front, s);
    }

    void Line(DrawLayer to, PictureText t, string text, Vector2 at)
    {
        if (t != null && !string.IsNullOrEmpty(text)) DrawTextWithin(to, t, text, at, t.Rect.Size.X - 4);
    }

    void DrawHalls(DrawLayer back, DrawLayer front)
    {
        DrawPicture(back, Only(pics, HallPage, "m_list"), page);
        for (int i = view.Halls.Count; i < WeddingBookingWindow.RowsShown; i++) DrawPicture(back, NoHall(pics), At(WeddingBookingWindow.ListX, WeddingBookingWindow.ListY + i * WeddingBookingWindow.RowStep));
        var pack = page + (pics.PlaceOf(HallPage, "m_package") ?? At(317, 409));
        DrawPicture(back, pics.Part(Pack, "ground", unnamed, 0, Transform2D.Identity), pack);
        Line(front, TextAt(pics, Pack, 1), assets.Str(WeddingBookingView.PriceLabel), pack);
        var gifts = TextAt(pics, Pack, 2);
        if (LargeText && gifts != null)
        {
            // the field is two lines high: a label that large letters make too wide for it stays beside the gifts, not halfway down the field
            gifts = gifts with { Rect = new Rect2(gifts.Rect.Position.X, (float)WeddingBookingWindow.GiftY - pack.Y, gifts.Rect.Size.X, (float)WeddingBookingWindow.GiftSize) };
            DrawTextWithin(front, gifts, assets.Str(WeddingBookingView.GiftLabel), pack, gifts.Rect.Size.X - 4, middle: true);
        }
        else DrawFitted(front, gifts, assets.Str(WeddingBookingView.GiftLabel), pack);
        if (view.Hall is not { } hall) return;
        Line(front, Named(Only(pics, HallPage, "m_name"), "m_name"), hall.Name, page);
        DrawRich(front, Named(Only(pics, HallPage, "m_desc"), "m_desc"), hall.Text, page, shrinks: true);
        DrawRich(front, Named(Only(pics, Pack, "price"), "price"), hall.Price, pack - new Vector2(1.5f, 0), shrinks: true);     // measured: the movie ends its line there
        for (int i = 0; i < Math.Min(WeddingBookingWindow.Gifts, hall.Gifts.Count); i++)
            GroundSlot(At(WeddingBookingWindow.GiftX + i * WeddingBookingWindow.GiftStep, WeddingBookingWindow.GiftY), WeddingBookingWindow.GiftSize, view, hall.Gifts[i], bare: true,
                hit: new((int)WeddingBookingSpot.Gift, i));
    }

    /// <summary>The glitter behind the frame and the medal of the hall's class. The clips go on while the hall stays.</summary>
    void PlayMedal(bool halls)
    {
        int grade = halls && view.Hall is { Grade: >= 1 and <= 3 } hall ? hall.Grade - 1 : -1;
        var clip = grade < 0 ? null : Playing(pics, medals[grade].Clip);
        var at = page + (pics.PlaceOf(HallPage, "m_grade") ?? At(705, 18));
        medalWords.Clear();
        if (medalShown != clip)
        {
            medalShown = clip;
            medal.Clear(); medalLight.Clear();
            clip?.Play(medal.Id, Vector2.Zero, pics.Rate, 0);
            clip?.Play(medalLight.Id, Vector2.Zero, pics.Rate, 0, true);
            Put(medal, new Transform2D(0, at)); Put(medalLight, new Transform2D(0, at));
        }
        if (grade >= 0) Line(medalWords, TextAt(pics, medals[grade].Clip, medals[grade].Words), assets.Str(WeddingBookingView.Grades[grade]), at);
    }

    void DrawDay(DrawLayer front)
    {
        foreach (var (depth, key) in dayWords) Line(front, TextAt(pics, DayPage, depth), assets.Str(key), page);
        Line(front, TextAt(pics, DayPage, 8), view.Day.Date, page);
        Choice(front, 15, WeddingBookingView.PublicChoice);
        Choice(front, 17, WeddingBookingView.PrivateChoice);
    }

    /// <summary>The words beside a circle: as many lines as the field has the height for, in its middle, smaller where that is not enough.</summary>
    void Choice(DrawLayer to, int depth, string key)
    {
        if (ChoiceAt(depth) is { } t) DrawRich(to, t, assets.Str(key), page, middle: true, shrinks: true, freely: true);
    }
    PictureText ChoiceAt(int depth) => TextAt(pics, DayPage, depth) is { } t ? t with { Style = t.Style.Wrapped() } : null;

    /// <summary>How large the words beside a circle are drawn, 1 as in the original at the normal text size.</summary>
    internal float ChoiceSize(bool open) =>
        LaidOut(ChoiceAt(open ? 15 : 17), assets.Str(open ? WeddingBookingView.PublicChoice : WeddingBookingView.PrivateChoice), true, true).Size * Settings.TextSize / 100f;

    void DrawSummary(DrawLayer back, DrawLayer front, WeddingSummary s)
    {
        for (int i = 0; i < cards.Length; i++)
        {
            var at = CardAt(i);
            DrawPicture(back, CardOf(pics), at);
            DrawIcon(cards[i], portrait, i == 0 ? s.GroomPicture : s.BridePicture);
            Line(front, TextAt(pics, Person, 7), i == 0 ? s.Groom : s.Bride, at);
        }
        foreach (var (depth, key) in lineWords) Line(front, TextAt(pics, Confirm, depth), assets.Str(key), page);
        Line(front, TextAt(pics, Confirm, 25), s.Hall, page);
        Line(front, TextAt(pics, Confirm, 27), s.Date, page);
        Line(front, TextAt(pics, Confirm, 29), assets.Str(s.Public ? WeddingBookingView.PublicValue : WeddingBookingView.PrivateValue), page);
        if (!string.IsNullOrEmpty(s.Price)) DrawRich(front, TextAt(pics, Confirm, 23), s.Price, page, shrinks: true);
    }

    /// <summary>A place of the list without a hall.</summary>
    static NativePicture NoHall(NativePictures p) => p.Part(Row, "empty", unnamed, p.FrameOf(Row, "disabled"), Transform2D.Identity);
    static NativePicture ClockOf(NativePictures p, string hour, int frame) => p.Part(hour, TextField, static (n, _) => n == TextField, frame, Transform2D.Identity);

    void DrawClock(Part p) => Line(p.Layer, Named(ClockOf(pics, p.Symbol, p.Frame), TextField), WeddingBookingView.Clock(p.Index), Vector2.Zero);

    protected override void FillMore(PlacedMarks m)
    {
        bool day = view.Page == WeddingBookingPage.Day;
        int lit = -1, on = day ? view.Hour : -1;
        for (int i = 0; i < hours.Length; i++)
        {
            string state = null;
            if (day)
            {
                state = StateOf(new((int)WeddingBookingSpot.Hour, i));
                if (i == on) state = Selected(state);
                else if (state == "over") lit = i;
            }
            Turn(hours[i], state); Turn(clocks[i], state);
        }
        if (lit != litHour && (litHour = lit) >= 0) Play(over, HoverLight, true);
        if (on != onHour && (onHour = on) >= 0) { Play(picked, PickedLight, false); Play(pickedLight, PickedLight, true); }
        Move(over, lit, hoverAt); Move(picked, on, pickedAt); Move(pickedLight, on, pickedAt);
        bool halls = view.Page == WeddingBookingPage.Halls;
        if (halls == framed) return;
        framed = halls;
        RenderingServer.CanvasItemSetVisible(around.Id, halls);
        RenderingServer.CanvasItemSetVisible(glitter.Id, halls);
    }
    /// <summary>The frame of the film shows, as from the start.</summary>
    bool framed = true;
    /// <summary>The hours whose lights play.</summary>
    int litHour = -1, onHour = -1;

    void Turn(Part p, string state)
    {
        if (p.State == state) return;
        if (state == null) Hide(p); else Show(p, state);
    }

    static void Move(DrawLayer l, int hour, Vector2 off)
    {
        RenderingServer.CanvasItemSetVisible(l.Id, hour >= 0);
        if (hour < 0) return;
        var (x, y) = WeddingBookingWindow.HourAt(hour);
        Put(l, new Transform2D(0, off + At(x, y)));
    }

    protected override Face? FaceOf(in Place p) => (WeddingBookingSpot)p.Part switch
    {
        WeddingBookingSpot.Close => new(Exit),
        WeddingBookingSpot.Tab => new(Tab, view.Tabs[p.Index]) { Selected = p.Index == view.Tab, Part = words, Broken = new Rect2(4, 5, 172, 46), Least = 0.85f },
        WeddingBookingSpot.Hall => new(Row, view.Halls[p.Index].Name) { Selected = view.Hall?.Id == p.Thing, Part = words, Broken = new Rect2(41, 5, 178, 45), Least = 0.9f },
        WeddingBookingSpot.Gift => SlotFace(p),
        WeddingBookingSpot.Earlier => new(Before),
        WeddingBookingSpot.Later => new(After),
        WeddingBookingSpot.Info => new(Info),
        WeddingBookingSpot.Public => new(Radio) { Selected = view.Public == (p.Index == 0) },
        WeddingBookingSpot.Left => new(Foot, view.Left) { Broken = footLines, Least = 0.85f, State = view.Waits(WeddingBookingSpot.Left) ? "disabled" : null },
        WeddingBookingSpot.Right => new(Foot, view.Right) { Broken = footLines, Least = 0.85f, State = view.Waits(WeddingBookingSpot.Right) ? "disabled" : null },
        _ => null,
    };
}

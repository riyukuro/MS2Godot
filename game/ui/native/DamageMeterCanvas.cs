using Godot;
using Ms2.Ui.Hud;
using FaceMarks = Ms2.Ui.Hud.NativeDamageMeter.FaceMarks;
using Marks = Ms2.Ui.Hud.NativeDamageMeter.Marks;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// A damage meter, drawn from <see cref="NativeDamageMeter"/>: the party's, the chaos meter or the player's own. Each row has a bar
/// that is drawn once and shows a part of itself, and layers of their own for its value and for who it is: a hit draws the digits
/// of the values that changed and nothing else. A row that slides only moves its layers. The pictures, their places and the text
/// formats come from the player's own movie files.
/// </summary>
public sealed partial class DamageMeterCanvas : NativeWindowCanvas
{
    public const string PartyMovie = "uipartydpsdialog", ChaosMovie = "uichaosdpsdialog", OwnMovie = "uiindividualdpsdialog";

    const string JobIcon = "export_job_icon_dps_meter";
    /// <summary>A bar's fill among the pictures without a name of its clip: over its mask, in the own row over the plate too.</summary>
    const int Fills = 1, OwnFill = 2;
    /// <summary>The button more of a meter that has one, and the heads of its columns.</summary>
    const string MoreButton = "export_btn_info";
    const float HeadY = 6, HeadHigh = 49, ColumnGap = 6;
    /// <summary>A value's field: how wide it is and the room behind it. Some movies' rows and fields go on far to the right.</summary>
    const float ValueWide = 103, ValueEnd = 3;
    /// <summary>The buttons' size on a phone; a finger takes the whole field round one.</summary>
    const float FingerScale = 2;
    /// <summary>The room for hh:mm:ss at the right end of the title.</summary>
    const float ClockWide = 66;
    static readonly string[] States = { "up", "over", "down" };
    static readonly NoticeFilm.Rules TopLight = new() { Without = new[] { "@1", "m_next", "m_current" } };

    /// <summary>The symbols of a movie: all begin with the movie's own name.</summary>
    sealed class Names
    {
        public string Body, Title, Top, Member, Gauge, Mine, Timer;
        public string[] Buttons;
    }

    static Names Of(string movie)
    {
        string own = movie switch { PartyMovie => "UIPartyDPSDialog", ChaosMovie => "UIChaosDPSDialog", _ => "UIIndividualDPSDialog" };
        if (movie == OwnMovie)
            return new() { Body = own + "_Body", Title = own + "_Body", Mine = own + "_rank_member_me", Timer = own + "_rank_member_me/m_timer",
                Buttons = new[] { own + "_textToggleButton", own + "_resetButton", own + "_Body/m_closeButton" } };
        return new() { Body = own + "_body", Title = own + "_body/m_titleBar", Top = own + "_rank_member_top", Member = own + "_rank_member", Gauge = own + "_rank_member/m_current",
            Mine = own + "_rank_member_me", Timer = own + "_body/m_timer",
            Buttons = new[] { own + "_noticeButton", own + "_textToggleButton", own + "_resetButton", own + "_closeButton" } };
    }

    /// <summary>A member's layers: the bar, the value and who it is.</summary>
    sealed class FaceLook
    {
        public NativeDamageMeter.Face Shows;
        public DrawLayer Root, Bar, Who, Value;
        public readonly List<DrawLayer> More = new();
        public Rid Cut;
    }

    sealed class RowLook
    {
        public DrawLayer Root, Clip, Ground, Light;
        public FaceLook Now, Next;
        public int Frame = -1;
    }

    readonly NativeDamageMeter meter;
    readonly Names names;
    readonly RowLook[] rows;
    readonly Part[] buttons;
    readonly (float Next, float Now)[] slide = new (float, float)[NativeDamageMeter.SlideFrames + 1];
    FaceLook mine;
    DrawLayer plate, line, head, words, clock, mineGround;
    NoticeFilm light;
    PictureText value, ownValue, time, rank, level, name, title, timeLabel, hint;
    int lit = -1;
    /// <summary>The chaos meter's names and values stand halfway down their fields, those of the party's meter at the top.</summary>
    readonly bool centred;
    (PictureText Name, PictureText Value, PictureText Own) fields;

    public DamageMeterCanvas(NativeDamageMeter meter, string movie, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(movie, null, meter, assets, art, image, missing)
    {
        this.meter = meter;
        names = Of(movie);
        centred = movie == ChaosMovie;
        rows = new RowLook[meter.Single ? 0 : meter.Rows.Count];
        buttons = new Part[meter.Buttons.Count];
        Name = movie switch { PartyMovie => "PartyMeter", ChaosMovie => "ChaosMeter", _ => "OwnMeter" };
    }

    /// <summary>The pictures; <paramref name="more"/>: with those of a meter that has further columns.</summary>
    public static void Ask(string movie, NativePictures pics, bool more)
    {
        if (more) Rests(pics, MoreButton);
        var n = Of(movie);
        Only(pics, n.Body, "m_bg");
        pics.Get(n.Mine, 0);
        Bar(pics, n.Mine, 0);
        if (movie != OwnMovie) Bar(pics, n.Mine, OwnFill);
        foreach (string button in n.Buttons) Rests(pics, button);
        pics.Get(n.Timer, 0);
        if (movie == OwnMovie)
        {
            pics.Get(n.Body, 0);        // its title
            return;
        }
        pics.Get(n.Title, 0);
        Only(pics, n.Body, "m_MyRankLine");
        Bar(pics, n.Gauge, Fills);
        Bar(pics, n.Member, 0);
        pics.Get(n.Gauge, 0);
        NoticeFilm.Ask(pics, n.Top, TopLight);
        pics.Get(JobIcon, 0);
        foreach (int frame in pics.Timeline(JobIcon).Labels.Values) pics.Get(JobIcon, frame);
    }

    /// <summary>A picture without a name, by its place in the clip. A bar's mask counts as one but draws nothing: the bar comes whole.</summary>
    static NativePicture Bar(NativePictures pics, string symbol, int index)
    {
        int n = 0;
        return pics.Part(symbol, "bar " + index, (name, _) => string.IsNullOrEmpty(name) && n++ == index, 0, Transform2D.Identity);
    }

    PictureText Field(NativePicture p, string name, int unnamed = 0)
    {
        foreach (var t in p.Texts) if (name == null ? string.IsNullOrEmpty(t.Name) && unnamed-- == 0 : t.Name == name) return t;
        pics.Fail("no text field " + (name ?? "without a name"));
        return null;
    }

    static Vector2 At(double x, double y) => new((float)x, (float)y);
    static void Place(DrawLayer l, double x, double y) => RenderingServer.CanvasItemSetTransform(l.Id, new Transform2D(0, At(x, y)));

    // ---- layers

    protected override void Make()
    {
        plate = NewLayer();
        line = NewLayer();
        var own = pics.Get(names.Mine, 0);
        if (!meter.Single)
        {
            var member = pics.Get(names.Gauge, 0);
            (rank, level, name, value) = (Field(member, "m_rankText"), Field(member, "m_levelText"), Field(member, "m_nameText"), InTheRow(Field(member, "m_dpsText")));
            ownValue = InTheRow(Field(own, "m_dpsText"));
            fields = (name, value, ownValue);
            for (int f = 0; f < slide.Length; f++)
                slide[f] = (pics.TransformAt(names.Member, "m_next", f)?.Origin.Y ?? 0, pics.TransformAt(names.Member, "m_current", f)?.Origin.Y ?? 0);
            for (int i = 0; i < rows.Length; i++)
            {
                var root = NewLayer();
                Place(root, NativeDamageMeter.RowX, meter.Rows[i].Y);
                var ground = NewLayer(root);
                DrawPicture(ground, Bar(pics, names.Member, 0), Vector2.Zero);
                var cut = NewLayer(root);
                RenderingServer.CanvasItemSetCustomRect(cut.Id, true, new Rect2(0, 0, (float)NativeDamageMeter.RowWidth, (float)NativeDamageMeter.RowHigh));
                RenderingServer.CanvasItemSetClip(cut.Id, true);
                rows[i] = new RowLook { Root = root, Clip = cut, Ground = ground, Next = NewFace(cut, names.Gauge, Fills), Now = NewFace(cut, names.Gauge, Fills) };
                if (i > 0) continue;
                if (!LikeTheRow(Bar(pics, names.Member, 0), NativeDamageMeter.RowWidth)) RenderingServer.CanvasItemSetClip((rows[i].Light = NewLayer(root)).Id, true);
                light = new NoticeFilm(this, pics, rows[i].Light ?? root, names.Top, TopLight);
            }
            var clockPicture = pics.Get(names.Timer, 0);
            (time, timeLabel, hint) = (Field(clockPicture, "m_timerText"), Field(clockPicture, null), Field(clockPicture, null, 1));
            title = Field(pics.Get(names.Title, 0), "m_titleText");
        }
        else
        {
            ownValue = Field(own, "m_meterText");
            var clockPicture = pics.Get(names.Timer, 0);
            (time, timeLabel) = (Field(clockPicture, "m_timerText"), Field(clockPicture, null));
            title = Field(pics.Get(names.Body, 0), "m_titleText");
        }
        var mineRoot = NewLayer();
        DrawPicture(mineGround = NewLayer(mineRoot), Bar(pics, names.Mine, 0), Vector2.Zero);
        mine = NewFace(mineRoot, names.Mine, meter.Single ? -1 : OwnFill);
        mine.Root = mineRoot;
        head = NewLayer();
        words = NewLayer();
        clock = NewLayer();
        for (int i = 0; i < buttons.Length; i++) buttons[i] = NewPart(SymbolOf(i), i, DrawButton);
    }

    string SymbolOf(int button)
    {
        if (meter.Buttons[0].Is != MeterButton.More) return names.Buttons[button];
        return button == 0 ? MoreButton : names.Buttons[button - 1];
    }

    FaceLook NewFace(DrawLayer under, string symbol, int bar)
    {
        var root = NewLayer(under);
        var f = new FaceLook { Root = root, Bar = NewLayer(root), Who = NewLayer(root), Value = NewLayer(root) };
        if (bar < 0) return f;
        f.Cut = f.Bar.Cut(default);
        Bar(pics, symbol, bar).Draw(f.Cut, Vector2.Zero);
        return f;
    }

    // ---- drawing

    protected override void Fill()
    {
        var what = meter.TakeMarks();
        if ((what & Marks.Plate) != 0)
        {
            if (centred) (name, value, ownValue) = (Middle(fields.Name), Middle(fields.Value), Middle(fields.Own));
            DrawPlate();
        }
        if ((what & (Marks.Rows | Marks.Plate)) != 0) FillRows();
        if ((what & (Marks.Title | Marks.Plate)) != 0) DrawTitle();
        if ((what & (Marks.Time | Marks.Plate)) != 0) DrawTime((what & (Marks.Plate | Marks.Title)) != 0 || what == Marks.All);
        if ((what & (Marks.Buttons | Marks.Plate)) != 0)
            foreach (var p in buttons)
                if (meter.Open) Show(p, States[meter.LookOf(meter.Buttons[p.Index])]);
                else if (p.State != null) Hide(p);
        meter.Drawn();
    }

    void DrawPlate()
    {
        plate.Clear();
        line.Clear();
        var r = meter.Plate;
        DrawPicture(plate, pics.Stretch(names.Body + "/m_bg", (float)r.W, (float)r.H), At(r.X, r.Y));
        if (meter.Tint != 0) RenderingServer.CanvasItemAddRect(plate.Id, new Rect2(At(r.X + 2, r.Y + 2), At(r.W - 4, r.H - 4)), Color.Color8((byte)(meter.Tint >> 16), (byte)(meter.Tint >> 8), (byte)meter.Tint, (byte)(meter.Tint >> 24)));
        if (columns != meter.Columns)
        {
            columns = meter.Columns;
            FitRows();
        }
        if (meter.Single) { Place(mine.Root, NativeDamageMeter.RowX, meter.OwnY); return; }
        var from = pics.PlaceOf(names.Body, "m_MyRankLine") ?? Vector2.Zero;
        var (x, y) = meter.Line;
        var under = Only(pics, names.Body, "m_MyRankLine");
        DrawPicture(line, under, At(x, y) - from);
        float along = LikeTheRow(under, LineWide) ? 1 : (float)LineWide / under.Bounds.Size.X;
        RenderingServer.CanvasItemSetTransform(line.Id, new Transform2D(new Vector2(along, 0), Vector2.Down, At(x * (1 - along), 0)));
        Place(mine.Root, NativeDamageMeter.RowX, meter.OwnY);
    }

    double RowWide => NativeDamageMeter.RowWidth + columns * NativeDamageMeter.ColumnWide;
    double LineWide => meter.Wide - 2 * meter.Line.X;
    static bool LikeTheRow(NativePicture p, double wide) => Math.Abs(p.Bounds.Size.X - wide) < 1;

    /// <summary>A value's field that ends behind the row, moved back into it.</summary>
    static PictureText InTheRow(PictureText t) => t == null || t.Rect.End.X <= NativeDamageMeter.RowWidth ? t
        : t with { Rect = new Rect2((float)NativeDamageMeter.RowWidth - ValueEnd - ValueWide, t.Rect.Position.Y, ValueWide, t.Rect.Size.Y) };

    /// <summary>The rows are as wide as the meter with its columns, whatever the movie's are.</summary>
    void FitRows()
    {
        void Fit(DrawLayer l, NativePicture p) =>
            RenderingServer.CanvasItemSetTransform(l.Id, LikeTheRow(p, RowWide) ? Transform2D.Identity : new Transform2D(0, new Vector2((float)RowWide / p.Bounds.Size.X, 1), 0, Vector2.Zero));
        Fit(mineGround, Bar(pics, names.Mine, 0));
        foreach (var row in rows)
        {
            Fit(row.Ground, Bar(pics, names.Member, 0));
            RenderingServer.CanvasItemSetCustomRect(row.Clip.Id, true, new Rect2(0, 0, (float)RowWide, (float)NativeDamageMeter.RowHigh));
            if (row.Light != null) RenderingServer.CanvasItemSetCustomRect(row.Light.Id, true, new Rect2(0, -(float)NativeDamageMeter.RowHigh, (float)RowWide, 3 * (float)NativeDamageMeter.RowHigh));
        }
    }

    void FillRows()
    {
        for (int i = 0; i < rows.Length; i++)
        {
            var (look, row) = (rows[i], meter.Rows[i]);
            bool shows = row.Shown && i < meter.Listed;
            RenderingServer.CanvasItemSetVisible(look.Root.Id, shows);
            if (!shows) continue;
            // the two faces change places when a slide ends; so do their layers
            if (!ReferenceEquals(look.Now.Shows, row.Now) && ReferenceEquals(look.Next.Shows, row.Now)) (look.Now, look.Next) = (look.Next, look.Now);
            Fill(look.Now, row.Now, value);
            if (row.Slides) Fill(look.Next, row.Next, value);
            int f = row.Slides ? row.Frame : 0;
            if (f == look.Frame) continue;
            look.Frame = f;
            RenderingServer.CanvasItemSetVisible(look.Next.Root.Id, f > 0);
            Place(look.Now.Root, 0, f > 0 ? slide[f].Now : 0);
            Place(look.Next.Root, 0, f > 0 ? slide[f].Next : NativeDamageMeter.RowHigh);
        }
        if (light != null)
        {
            int f = Math.Max(0, meter.Rows[0].Frame);
            if (f != lit) light.Show(lit = f);
        }
        RenderingServer.CanvasItemSetVisible(mine.Root.Id, meter.OwnShown || !meter.Single);
        if (meter.OwnShown) Fill(mine, meter.Own, ownValue);
    }

    void Fill(FaceLook look, NativeDamageMeter.Face face, PictureText field)
    {
        var what = face.TakeMarks();
        if (!ReferenceEquals(look.Shows, face)) (look.Shows, what) = (face, FaceMarks.All);
        if ((what & FaceMarks.Bar) != 0 && look.Cut.IsValid)
            RenderingServer.CanvasItemSetCustomRect(look.Cut, true, new Rect2(0, 0, (float)face.Filled, (float)NativeDamageMeter.RowHigh));
        if ((what & FaceMarks.Value) != 0) DrawLive(look.Value, field, face.Value.Text);
        if ((what & FaceMarks.More) != 0)
            for (int i = 0; i < Math.Max(look.More.Count, columns); i++)
            {
                if (i == look.More.Count) look.More.Add(NewLayer(look.Root));
                if (i < columns && i < face.More.Length) DrawLive(look.More[i], Column(field, i), face.More[i].Text); else look.More[i].Clear();
            }
        if ((what & FaceMarks.Who) == 0 || meter.Single) return;
        var l = look.Who;
        l.Clear();
        DrawTextWithin(l, rank, Number(face.Rank), Vector2.Zero, rank.Rect.Size.X - 4);
        // a job without an icon has the first one, as in the movie
        if (!jobs.TryGetValue(face.Job, out int job)) jobs[face.Job] = job = pics.Timeline(JobIcon).Labels.GetValueOrDefault("_" + Number(face.Job));
        DrawPicture(l, pics.Get(JobIcon, job), pics.PlaceOf(names.Gauge, "m_jobIcon") ?? Vector2.Zero);
        DrawTextWithin(l, level, Number(face.Level), Vector2.Zero, level.Rect.Size.X - 4);
        DrawTextWithin(l, name, face.Name, Vector2.Zero, name.Rect.Size.X - 4);
    }

    int columns = -1;
    readonly Dictionary<(PictureText, int), PictureText> columnFields = new();

    /// <summary>A value's field moved into a further column.</summary>
    PictureText Column(PictureText field, int i)
    {
        if (!columnFields.TryGetValue((field, i), out var t))
            columnFields[(field, i)] = t = field with
            {
                Rect = new Rect2((float)(NativeDamageMeter.RowWidth + i * NativeDamageMeter.ColumnWide) + ColumnGap, field.Rect.Position.Y, (float)NativeDamageMeter.ColumnWide - 2 * ColumnGap, field.Rect.Size.Y),
            };
        return t;
    }

    readonly Dictionary<int, int> jobs = new();
    static readonly Dictionary<int, string> numbers = new();

    /// <summary>A rank or a level: a ranking that changes all the time makes no string of it twice.</summary>
    static string Number(int n)
    {
        if (!numbers.TryGetValue(n, out string s)) numbers[n] = s = n.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return s;
    }

    void DrawTitle()
    {
        head.Clear();
        if (!meter.Titled) return;
        var at = meter.Single ? Vector2.Zero : new Vector2(9, 9);
        var field = title;
        // the button more takes the title's end
        if (meter.Buttons[0] is { Is: MeterButton.More } first && !meter.Touch)
            field = title with { Rect = new Rect2(title.Rect.Position, (float)first.X - 4 - at.X - title.Rect.Position.X, title.Rect.Size.Y) };
        DrawLaid(head, field, LayOut(title, meter.Title), at, shrink: true);
        if (columns > 0) DrawHeads();
    }

    /// <summary>The columns' names in the title's colour, as large as the values, on more lines when they are needed. They all have one
    /// size, at which each has room and no word is broken.</summary>
    void DrawHeads()
    {
        var first = HeadField(0);
        var style = StyleOf(first);
        float width = first.Rect.Size.X;
        while (style.Grown > LeastHead && !HeadsFit(style, width)) style = style.Sized(Math.Max(LeastHead, style.Grown - .05f));
        for (int i = 0; i < columns; i++)
        {
            var name = HeadField(i);
            var block = text.Rich(style, Plain(meter.Heads[i]), width, NoPicture);
            var field = new Rect2(name.Rect.Position + At(NativeDamageMeter.RowX, 0), name.Rect.Size);
            text.Draw(head.Id, style, block, field, name.Start, style.Color, head.Pages, null, 1, Math.Max(0, HeadHigh - 4 - block.Height), name.Scale);
        }
    }

    bool HeadsFit(PaintStyle style, float width)
    {
        for (int i = 0; i < columns; i++)
        {
            string name = meter.Heads[i];
            if (text.Rich(style, Plain(name), width, NoPicture).Height > HeadHigh - 4) return false;
            foreach (string word in name.Split(' '))
                if (text.WholeWidth(style, word) > width - 4) return false;
        }
        return true;
    }

    PictureText HeadField(int i)
    {
        var name = Column(ownValue, i);
        return name with { Rect = new Rect2(name.Rect.Position.X, HeadY, name.Rect.Size.X, HeadHigh), Style = name.Style.With(title.Style.Color).Wrapped() };
    }

    static readonly Func<HtmlImage, TextNode.ImageBox> NoPicture = static _ => default;
    /// <summary>The smallest letters of the columns' names, as a share of the values'.</summary>
    const float LeastHead = .5f;

    void DrawTime(bool label)
    {
        if (label) words.Clear();
        if (!meter.Titled) { clock.Clear(); return; }
        var at = meter.Single ? At(NativeDamageMeter.RowX, meter.OwnY) + (pics.PlaceOf(names.Mine, "m_timer") ?? Vector2.Zero) : At(NativeDamageMeter.RowX, meter.TimeY);
        // an opened phone's ranking has the buttons under it: the digits stand at the title, where the buttons are on a PC
        bool alone = meter.Touch && !meter.Single;
        if (alone) at.X += (float)NativeDamageMeter.RowWidth - ClockWide - time.Rect.Position.X;
        if (label && !alone)
        {
            DrawText(words, timeLabel, assets.Str(timeLabel.Initial), at);
            if (hint != null) DrawAllLines(words, hint, assets.Str(hint.Initial), at);          // two lines start at the field's top, as one does
        }
        // a long word for the time pushes the digits on
        float behind = timeLabel.Rect.Position.X + TextWidth(timeLabel, assets.Str(timeLabel.Initial)) + 6 - time.Rect.Position.X;
        DrawLive(clock, time, meter.Time.Text, at, alone ? 0 : Math.Max(0, behind));
    }

    void DrawButton(Part p)
    {
        var place = meter.PlaceOf(meter.Buttons[p.Index]);
        float size = meter.Touch ? FingerScale : 1;
        var at = At(place.X + (place.W - NativeDamageMeter.ButtonWide * size) / 2, place.Y + (place.H - NativeDamageMeter.ButtonHigh * size) / 2);
        RenderingServer.CanvasItemSetTransform(p.Layer.Id, new Transform2D(0, new Vector2(size, size), 0, at));
        DrawPicture(p.Layer, pics.Get(SymbolOf(p.Index), p.Frame), Vector2.Zero);
    }
}

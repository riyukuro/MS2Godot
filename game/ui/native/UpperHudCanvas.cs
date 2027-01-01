using Godot;
using Ms2.Ui.Accessibility;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// The bar at the top, drawn from <see cref="NativeUpperHud"/> with the player's own movie file. The row and its buttons are drawn
/// where they change; the notice's line is drawn once and moves, the lights and the sign of a search only move and fade, and the
/// sparks of the hot time are played by the renderer.
/// </summary>
public sealed partial class UpperHudCanvas : NativeWindowCanvas
{
    public const string Movie = "uiupperhuddialog";
    const string Root = "UpperHudDialog", Ground = Root + "/m_bg", Clock = Root + "/m_clockIcon", TimeClip = Root + "/m_time";
    const string Meso = Root + "/m_meso", Merat = Root + "/m_marat", VersionField = "m_version";
    const string NoticeClip = Root + "/m_eventText", NoticeGround = NoticeClip + "/@1,0", Gain = Root + "/m_effectMerat";
    const string Hot = Root + "/m_effectHotTime", Sparks = Hot + "/eff", Search = Root + "/m_searchDungeon", SearchWords = Search + "/@2,0";
    const string BadgePart = "badge", BadgeCount = "badgeCount";
    const int NoticeDepth = 4, HotSign = 3, SearchGround = 1, SearchText = 2, SearchLight = 6;
    static readonly StringName NodeName = "UpperHud";

    /// <summary>The part of the notice's clip its text can be seen in: the rectangle that masks it.</summary>
    static readonly Rect2 Lane = new(4, 1, 470, 26);
    /// <summary>The mask of the search sign's light is the sign's border alone: its four sides, next to each other.</summary>
    static readonly Rect2[] Border = { new(1, 0, 210, 3), new(1, 29, 210, 3), new(1, 3, 3, 26), new(208, 3, 3, 26) };
    /// <summary>The middle of the lights of a gain in their clip, which stands over the middle of what was gained.</summary>
    static readonly Vector2 GainMiddle = new(69, 25);
    /// <summary>How much larger a button is drawn for a finger.</summary>
    const float FingerScale = 1.5f;

    /// <summary>The buttons by <see cref="TopButton"/>: their clip, and whether the movie has them over the lights of a gain.</summary>
    static readonly (string Clip, bool Above)[] Clips =
    [
        ("m_tokenPocketButton", false), ("m_maidStatusButton", false), ("m_fishingBookButton", true), ("m_pcBangButton", false),
        ("m_pcBangButtonCn1", false), ("m_pcBangButtonCn2", false), ("m_keyboardGuideButton", true), ("m_keyboardMode", true),
        ("m_mouseMode", true), ("m_gamePadOn", true), ("m_gamePadOff", true), ("m_searchButton", false),
    ];
    /// <summary>Each as it stands, under the mouse, pressed and off: the picture that comes in on the frame of that name.</summary>
    static readonly string[][] Faces = Array.ConvertAll(Clips, static c => Array.ConvertAll(new[] { 0, 10, 20, 30 }, f => $"{Root}/{c.Clip}/@1,{f}"));

    readonly UpperHudController owner;
    readonly NativeUpperHud part;
    DrawLayer ground, noticeRoot, noticeGround, lane, line, row, below, above, hot, search, version;
    PictureText time, meso, merat, notice, versionText, searchText, badgeCount;
    SweepSteps meratGain, tokenGain;
    DrawLayer meratGainAt, tokenGainAt;
    LayerTrack searchWords;
    readonly LayerTrack[] searchLight = new LayerTrack[Border.Length];
    float noticeUp;

    public UpperHudCanvas(UpperHudController owner, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, null, owner.Native, assets, art, image, missing)
    {
        (this.owner, part) = (owner, owner.Native);
        Name = NodeName;
    }

    /// <summary>All the pictures of the bar.</summary>
    public static void Ask(NativePictures pics)
    {
        pics.Stretch(Ground, 600, (float)NativeUpperHud.GroundH);
        pics.Stretch(NoticeGround, (float)NativeUpperHud.NoticeW, (float)NativeUpperHud.NoticeH);
        pics.Get(Clock, 0);
        pics.Get(Meso, 0);
        pics.Get(Merat, 0);
        pics.Get(TimeClip, 0);
        pics.FieldAt(NoticeClip, NoticeDepth, 0);
        foreach (var faces in Faces) foreach (string face in faces) pics.Get(face, 0);
        // the number beside the maid, and beside the mark of the PC room where the movie has it
        foreach (var kind in Enum.GetValues<TopButton>())
            if ((int)kind < Clips.Length && pics.PlaceOf($"{Root}/{Clips[(int)kind].Clip}", BadgePart) != null) pics.Get(BadgeOn(kind), 0);
        pics.Sweep(Gain);
        Sign(pics);
        pics.Sweep(Sparks);
        pics.Tracks(Search);
        pics.Get(SearchWords, 0);
    }

    /// <summary>The picture over the sparks of the hot time.</summary>
    static NativePicture Sign(NativePictures pics) => pics.Part(Hot, "sign", static (_, _) => true, 0, Transform2D.Identity, from: HotSign, to: HotSign);

    static string BadgeOn(TopButton kind) => $"{Root}/{Clips[(int)kind].Clip}/{BadgePart}";

    // the larger letters of the option

    PictureText[] movable;
    readonly PaintStyle[] large = new PaintStyle[5];
    int largeFor;

    /// <summary>The bar's own texts have no box of a fixed size: what follows moves on. The letters take what the option asks for, those
    /// of the notice what its line has room for.</summary>
    protected override PaintStyle StyleOf(PictureText t)
    {
        if (!LargeText || movable == null) return t.Style;
        int i = 0;
        while (i < movable.Length && !ReferenceEquals(movable[i], t)) i++;
        if (i == movable.Length) return base.StyleOf(t);
        if (largeFor != TextPercent) { Array.Clear(large); largeFor = TextPercent; }
        if (large[i] is { } known) return known;
        float by = Math.Min(TextPercent, TextSizePolicy.MaxPercent) / 100f;
        if (ReferenceEquals(t, notice)) by = Math.Clamp(Lane.Size.Y / (float)LineOf(t.Style, t.Style.Size), 1, by);
        return large[i] = t.Style.Sized(t.Style.Grown * by);
    }

    static double LineOf(PaintStyle style, float size) => Ms2.Avm2.Flash.TextMeasure.LineHeight(style.FontClass, size, 0);

    /// <summary>How much higher the line of a text is with the larger letters: half of it goes above, so that they stay in the middle.</summary>
    float Higher(PictureText t)
    {
        var style = StyleOf(t);
        return style.Size == t.Style.Size ? 0 : (float)(LineOf(style, style.Size) - LineOf(style, t.Style.Size));
    }

    protected override void Make()
    {
        time = Free(Placed(TimeClip, "timeText"));
        meso = Free(Placed(Meso, "mesoText"));
        merat = Free(Placed(Merat, "maratText"));
        badgeCount = Placed(BadgeOn(TopButton.MaidStatus), BadgeCount);
        notice = Field(NoticeClip, NoticeDepth);
        versionText = Field(Root, pics.DepthOf(Root, VersionField) ?? -1);
        searchText = pics.Get(SearchWords, 0).Texts[0];
        movable = [time, meso, merat, versionText, notice];
        part.PcBangCounts = pics.PlaceOf($"{Root}/{Clips[(int)TopButton.PcBang].Clip}", BadgePart) != null;

        ground = NewLayer();
        noticeRoot = NewLayer();
        DrawPicture(noticeGround = NewLayer(noticeRoot), pics.Stretch(NoticeGround, (float)NativeUpperHud.NoticeW, (float)NativeUpperHud.NoticeH), Vector2.Zero);
        line = NewLayer(lane = Clipped(noticeRoot, Lane));
        (row, below) = (NewLayer(), NewLayer());
        (meratGainAt, tokenGainAt) = (NewLayer(), NewLayer());
        var lights = pics.Sweep(Gain);
        meratGain = new SweepSteps(this, meratGainAt, lights, add: false, moves: true);
        tokenGain = new SweepSteps(this, tokenGainAt, lights, add: false, moves: true);
        above = NewLayer();

        hot = NewLayer();
        var sparks = NewLayer(hot, additive: true);
        Put(sparks, pics.TransformOf(Hot, "eff"));
        pics.Sweep(Sparks).Draw(sparks);
        DrawPicture(NewLayer(hot, additive: true), Sign(pics), Vector2.Zero);

        search = NewLayer();
        DrawPicture(search, Piece(SearchGround).Pictures[0], Vector2.Zero);
        searchWords = new LayerTrack(NewLayer(search), Piece(SearchText));
        for (int i = 0; i < Border.Length; i++)
        {
            searchLight[i] = new LayerTrack(NewLayer(Clipped(search, Border[i]), additive: true), Piece(SearchLight));
            DrawPicture(searchLight[i].Layer, Piece(SearchLight).Pictures[0], Vector2.Zero);
        }
        version = NewLayer();
    }

    DrawLayer Clipped(DrawLayer under, Rect2 to)
    {
        var lane = NewLayer(under);
        RenderingServer.CanvasItemSetCustomRect(lane.Id, true, to);
        RenderingServer.CanvasItemSetClip(lane.Id, true);
        return lane;
    }

    /// <summary>A field in its clip's space, for a text that field is placed in by its name.</summary>
    PictureText Placed(string clip, string name) =>
        pics.Get(clip, 0).Texts.Find(t => t.Name == name) ?? throw new InvalidOperationException($"{clip} has no {name}");

    /// <summary>An amount's field is as wide as its number: larger letters are not made small again for the box of the layout.</summary>
    static PictureText Free(PictureText t) => t with { Rect = new Rect2(t.Rect.Position, new Vector2(400, t.Rect.Size.Y)) };

    PictureText Field(string clip, int depth) => pics.FieldAt(clip, depth, 0) ?? throw new InvalidOperationException($"{clip} has no text at {depth}");

    NativeSweep.Part Piece(int depth) =>
        pics.Tracks(Search).Parts.Find(p => p.Depth == depth && p.Pictures != null) ?? throw new InvalidOperationException($"{Search} has nothing at {depth}");

    static void Seen(DrawLayer l, bool shown) => RenderingServer.CanvasItemSetVisible(l.Id, shown);
    static void Stand(DrawLayer l, double x, double y) => RenderingServer.CanvasItemSetTransform(l.Id, new Transform2D(0, new Vector2((float)x, (float)y)));

    protected override void Fill()
    {
        // the texts' widths place the rest: what they move is marked here and drawn below
        if (owner.Native == part) owner.Letters(StyleOf(time).Size, StyleOf(meso).Size, StyleOf(merat).Size, StyleOf(notice).Size, StyleOf(versionText).Size);
        var marks = part.TakeMarks();
        if ((marks & UpperHudMarks.Row) != 0) WriteRow();
        if ((marks & UpperHudMarks.Buttons) != 0)
        {
            below.Clear();
            above.Clear();
            foreach (var b in part.Buttons) if (b.Shown) DrawButton(b);
        }
        if ((marks & UpperHudMarks.Notice) != 0) WriteNotice();
        if ((marks & (UpperHudMarks.Notice | UpperHudMarks.NoticeAt)) != 0) Stand(line, part.NoticeX, (pics.PlaceOf(NoticeClip, "textField")?.Y ?? 0) - noticeUp);
        if ((marks & UpperHudMarks.Frames) == 0) return;
        meratGain.Show(part.MeratGain);
        tokenGain.Show(part.TokenGain);
        searchWords.Show(part.SearchFrame);
        foreach (var side in searchLight) side.Show(part.SearchFrame);
    }

    void WriteRow()
    {
        float down = (float)(NativeUpperHud.TextY + part.TextDown);
        ground.Clear();
        DrawPicture(ground, pics.Stretch(Ground, (float)part.GroundW, (float)part.RowsH), Vector2.Zero);
        row.Clear();
        DrawPicture(row, pics.Get(Clock, 0), new Vector2((float)NativeUpperHud.ClockX, down));
        DrawText(row, time, part.Time, new Vector2((float)NativeUpperHud.TimeX, down - Higher(time) / 2), whole: true);
        Amount(Meso, meso, part.Meso, part.MesoX);
        if (part.HasMerat) Amount(Merat, merat, part.Merat, part.MeratX);

        version.Clear();
        if (part.HasVersion)
        {
            var laid = LayOut(versionText, part.Version);
            // below each other they would not stand in the middle of the higher row by themselves
            // where it begins is set by the movie: the field's own indent does not count
            double top = part.Finger ? part.VersionY + (NativeUpperHud.FingerButton - laid.Height) / 2 : (pics.PlaceOf(Root, VersionField)?.Y ?? 0) - Higher(versionText) / 2;
            DrawText(version, versionText, laid, new Rect2(new Vector2((float)part.VersionX, (float)top + versionText.Rect.Position.Y), new Vector2(laid.Width + 8, laid.Height + 8)));
        }

        Seen(hot, part.HotTime);
        Stand(hot, NativeUpperHud.HotX, NativeUpperHud.HotY + part.TextDown);
        Seen(search, part.Searching);
        Stand(search, NativeUpperHud.SearchX, NativeUpperHud.SearchY + part.Lower);
        searchWords.Layer.Clear();
        DrawPicture(searchWords.Layer, Piece(SearchText).Pictures[0], Vector2.Zero);
        DrawRich(searchWords.Layer, searchText, Plain(assets.Str(searchText.Initial)), Vector2.Zero, shrinks: true);

        Stand(meratGainAt, part.MeratX - NativeUpperHud.GainBefore, NativeUpperHud.GainY + part.TextDown);
        var token = part.PlaceOf(part[TopButton.TokenPocket]);
        Stand(tokenGainAt, token.X + token.W / 2 - GainMiddle.X, token.Y + token.H / 2 - GainMiddle.Y);

        void Amount(string clip, PictureText field, string s, double x)
        {
            var at = new Vector2((float)x, down);
            DrawPicture(row, pics.Get(clip, 0), at);
            DrawText(row, field, s, at - new Vector2(0, Higher(field) / 2), whole: true);
        }
    }

    void DrawButton(UpperHudButton b)
    {
        int kind = (int)b.Kind;
        var layer = Clips[kind].Above ? above : below;
        var place = part.PlaceOf(b);
        float scale = part.Finger ? FingerScale : 1, rim = ((float)place.W - (float)NativeUpperHud.Button * scale) / 2;
        var at = new Vector2((float)place.X + rim, (float)place.Y + rim);
        RenderingServer.CanvasItemAddSetTransform(layer.Id, new Transform2D(0, new Vector2(scale, scale), 0, at));
        DrawPicture(layer, pics.Get(Faces[kind][b.State], 0), Vector2.Zero);
        int count = part.BadgeOf(b);
        var corner = count > 0 ? pics.PlaceOf($"{Root}/{Clips[kind].Clip}", BadgePart) ?? default : default;
        if (count > 0) DrawPicture(layer, pics.Get(BadgeOn(b.Kind), 0), corner);
        RenderingServer.CanvasItemAddSetTransform(layer.Id, Transform2D.Identity);
        if (count <= 0) return;
        // a text has a transform of its own that takes the place of the button's
        var field = badgeCount with { Rect = new Rect2(badgeCount.Rect.Position * scale, badgeCount.Rect.Size * scale), Scale = badgeCount.Scale * scale };
        DrawText(layer, field, count.ToString(System.Globalization.CultureInfo.InvariantCulture), at + corner * scale);
    }

    void WriteNotice()
    {
        Seen(noticeRoot, part.NoticeRun.Length > 0);
        Stand(noticeRoot, 0, NativeUpperHud.NoticeY + part.Lower);
        line.Clear();
        if (part.NoticeRun.Length == 0) return;
        float shorter = (float)(NativeUpperHud.NoticeW - part.NoticeLength);
        RenderingServer.CanvasItemSetTransform(noticeGround.Id, new Transform2D(0, new Vector2(1 - shorter / (float)NativeUpperHud.NoticeW, 1), 0, Vector2.Zero));
        RenderingServer.CanvasItemSetCustomRect(lane.Id, true, Lane with { Size = Lane.Size - new Vector2(shorter, 0) });
        float more = Higher(notice);
        noticeUp = more / 2;
        var laid = LayOut(notice, part.NoticeRun);
        // the movie sets where its field begins, so the field's own indent does not count
        DrawText(line, notice, laid, new Rect2(new Vector2(0, notice.Rect.Position.Y), new Vector2(laid.Width + 8, notice.Rect.Size.Y + more)));
    }
}

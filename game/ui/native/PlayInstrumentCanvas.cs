using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The instrument window drawn by the engine (<see cref="PlayInstrumentWindow"/>) from the pictures of the game's own movie. The marks of
/// the octaves, the time and the bar of the mastery have layers of their own: a key or a second draws nothing else again.</summary>
public sealed partial class PlayInstrumentCanvas : PlacedCanvas
{
    public const string Movie = "uiplayinstrumentdialog";
    const string Dialog = "playInstrumentDialog", KeyPage = "playInstrument_playDirect_tab", ScorePage = "playInstrument_playnote_tab", Slot = "playInstrument_scoreSlot",
        White = "playInstrument_btn_mkey_w", Black = "playInstrument_btn_mkey_b", LowerButton = "playInstrument_btn_musicstep_a", UpperButton = "playInstrument_btn_musicstep_b",
        FoldButton = "playInstrument_btn_fold", UnfoldButton = "playInstrument_btn_unfold", MarkOf = "UIPlayInstrumentDialog_fla.musicstep_19",
        TabButton = "export_btn_tab", Radio = "export_radio", PlayButton = "export_btn_type_b_186", StopButton = "export_btn_type_bb_186", Info = "export_btn_info",
        Active = Slot + "/activeEffect", Gauge = "m_musicExpGauge";
    const double TabWide = 72, GaugeX = 150, GaugeWidth = 430;
    static readonly StringName NodeName = "PlayInstrumentCanvas";
    static readonly Func<string, string, bool> words = static (n, _) => n is null or TextField;

    readonly PlayInstrumentWindow win;
    readonly PlayInstrumentView view;
    DrawLayer marks, gauge, active, time;

    public PlayInstrumentCanvas(PlayInstrumentWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        view = win.View;
        Name = NodeName;
    }

    protected override bool HasLight => false;

    static NativePicture Mark(NativePictures p, bool lit) => p.Get(MarkOf, p.FrameOf(MarkOf, lit ? "_octaveOn" : "_octaveOff"));
    // the shade lies under the ground, the icon over it
    const int ShadeDepth = 1;
    static NativePicture Shade(NativePictures p) => p.Part(Dialog, "shade", static (n, _) => n is null, 0, Transform2D.Identity, to: ShadeDepth);
    static NativePicture Icon(NativePictures p) => p.Part(Dialog, "icon", static (n, _) => n is null, 0, Transform2D.Identity, from: ShadeDepth + 1);
    static NativePicture Ground(NativePictures p, bool folded) => Only(p, Dialog, folded ? "m_foldBG" : "m_unfoldBG");
    static NativePicture Page(NativePictures p, string page) => p.Part(page, "frame", static (n, _) => n is null, 0, Transform2D.Identity);
    static NativePicture Keys(NativePictures p) => p.Part(KeyPage, "frame", static (n, _) => n is null, 0, new Transform2D(new Vector2((float)PlayInstrumentWindow.KeysBy, 0), new Vector2(0, 1), Vector2.Zero));
    const int ActiveFrame = 1, ActiveLight = 2;
    static NativePicture ActiveOf(NativePictures p, int depth) => p.Part(Active, depth == ActiveFrame ? "frame" : "light", static (_, _) => true, 0, Transform2D.Identity, from: depth, to: depth, nested: depth == ActiveLight ? NativePictures.Plays : 0);
    static NativePicture Detail(NativePictures p) => Only(p, ScorePage, "m_detail1");

    public static void Ask(NativePictures p)
    {
        AskPlain(p, null, 0);
        AskStretched(p, TabButton, PlayInstrumentWindow.TabWidth / TabWide, part: words);
        AskSlots(p);
        Shade(p); Icon(p);
        foreach (bool on in new[] { false, true }) { Ground(p, on); Mark(p, on); }
        foreach (string t in new[] { TextField, "m_currentInstrument", "m_foldText" }) Only(p, Dialog, t);
        foreach (string t in new[] { "m_musicRankText", "m_musicExpText", "m_timeText" }) Only(p, ScorePage, t);
        Only(p, Slot, "m_slotIndex");
        Keys(p); Page(p, ScorePage); Detail(p); Frame(p, Slot); Only(p, ScorePage, Gauge);
        foreach (string s in new[] { White, Black, LowerButton, UpperButton, FoldButton, UnfoldButton, Radio, PlayButton, StopButton, Info }) Rests(p, s);
        ActiveOf(p, ActiveFrame); ActiveOf(p, ActiveLight);
    }

    protected override void Make()
    {
        base.Make();
        marks = NewLayer(Over);
        time = NewLayer(Over);
        gauge = NewLayer(Back);
        active = NewLayer(Over);
        DrawPicture(active, ActiveOf(pics, ActiveFrame), Vector2.Zero);
        ActiveOf(pics, ActiveLight).Play(NewLayer(true, active).Id, Vector2.Zero, pics.Rate, FrameRateClock.RenderTime, add: true);
        activeAt = pics.PlaceOf(Slot, "activeEffect") ?? At(17, 0);
    }

    Vector2 activeAt;

    static readonly Vector2 page = At(PlayInstrumentWindow.PageX, PlayInstrumentWindow.PageY);
    PictureText Text(string symbol, string child) => Named(Only(pics, symbol, child), child);

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        DrawPicture(back, Shade(pics), Vector2.Zero);
        DrawPicture(back, Ground(pics, view.Folded), Vector2.Zero);
        DrawPicture(back, Icon(pics), Vector2.Zero);
        DrawText(back, Text(Dialog, TextField), assets.Str(PlayInstrumentView.TitleKey), Vector2.Zero);
        RenderingServer.CanvasItemSetVisible(active.Id, false);
        if (view.Folded) return;
        DrawText(back, Text(Dialog, "m_currentInstrument"), view.Instrument, Vector2.Zero);
        bool keys = view.Tab == PlayInstrumentView.Keyboard;
        DrawPicture(back, keys ? Keys(pics) : Page(pics, ScorePage), page);
        if (!keys) DrawScores(back, front);
    }

    void DrawScores(DrawLayer back, DrawLayer front)
    {
        DrawText(front, Text(ScorePage, "m_musicRankText"), view.Grade, page);
        DrawText(front, Text(ScorePage, "m_musicExpText"), view.MasteryText, page);
        for (int i = 0; i < view.Count; i++)
        {
            var score = view.Score(i);
            var (x, y) = PlayInstrumentWindow.SlotAt(i);
            var at = At(x, y);
            DrawPicture(back, Frame(pics, Slot), at);
            DrawText(back, Text(Slot, "m_slotIndex"), Digit(i), at);
            GroundSlot(at + At(PlayInstrumentWindow.SlotInX, PlayInstrumentWindow.SlotInY), PlayInstrumentWindow.SlotSize, view, score?.Slot);
            if (view.Playing == i)
            {
                RenderingServer.CanvasItemSetTransform(active.Id, new Transform2D(0, at + activeAt));
                RenderingServer.CanvasItemSetVisible(active.Id, true);
            }
            var (dx, dy) = PlayInstrumentWindow.DetailAt(i);
            var line = At(dx, dy) - (pics.PlaceOf(ScorePage, "m_detail1") ?? Vector2.Zero);
            var detail = Detail(pics);
            DrawPicture(back, detail, line);
            // the fields have the colour of an empty line; a score's is that of its time, and black while it is played
            Color? ink = score != null && view.Playing == i ? Colors.Black : score != null ? StyleOf(Named(detail, "m_playTimeText")).Color : null;
            DrawText(back, Named(detail, "m_indexText"), Digit(i), line, ink);
            DrawText(back, Named(detail, "m_titleText"), score?.Title ?? assets.Str(PlayInstrumentView.EmptyKey), line + At(0, 1), ink);
            if (score != null) DrawText(back, Named(detail, "m_playTimeText"), score.Time, line, ink);
        }
    }

    static string Digit(int i) => (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);

    int shownOctave = -1;
    string shownTime;
    double shownMastery = -1;
    protected override void FillMore(PlacedMarks m)
    {
        bool all = (m & PlacedMarks.Content) != 0, keys = !view.Folded && view.Tab == PlayInstrumentView.Keyboard, scores = !view.Folded && !keys;
        int octave = keys ? view.Octave : 0;
        if (all || octave != shownOctave)
        {
            shownOctave = octave;
            marks.Clear();
            for (int i = 1; keys && i <= PlayInstrumentView.Marks; i++)
            {
                var (x, y) = PlayInstrumentWindow.MarkAt(i);
                var pic = Mark(pics, view.Lit(i));
                DrawPicture(marks, pic, At(x, y));
                DrawText(marks, Named(pic, TextField), view.MarkNames[i - 1], At(x, y));
            }
        }
        string says = view.Folded ? view.FoldText : scores ? view.TimeText : "";
        if (all || says != shownTime)
        {
            shownTime = says;
            time.Clear();
            if (says.Length > 0) DrawText(time, view.Folded ? Text(Dialog, "m_foldText") : Text(ScorePage, "m_timeText"), says, view.Folded ? Vector2.Zero : page);
        }
        double mastery = scores ? view.Mastery : 0;
        if (!all && mastery == shownMastery) return;
        shownMastery = mastery;
        gauge.Clear();
        if (mastery <= 0) return;
        DrawPicture(gauge, Only(pics, ScorePage, Gauge), Vector2.Zero);
        float by = (float)mastery;
        RenderingServer.CanvasItemSetTransform(gauge.Id, new Transform2D(new Vector2(by, 0), new Vector2(0, 1), page + At(GaugeX * (1 - by), 0)));
    }

    static readonly Rect2 radioRoom = Box(25, 1, PlayInstrumentWindow.KindWidth - 25, 26);
    protected override Face? FaceOf(in Place p) => (InstrumentSpot)p.Part switch
    {
        InstrumentSpot.Close => new(Exit),
        InstrumentSpot.Fold => new(view.Folded ? UnfoldButton : FoldButton),
        InstrumentSpot.Tab => new(TabButton, PlayInstrumentView.TabLabel(p.Index)) { Wide = TabWide, Part = words, Selected = p.Index == view.Tab },
        InstrumentSpot.Lower => new(LowerButton, view.LowerName),
        InstrumentSpot.Upper => new(UpperButton, view.UpperName),
        InstrumentSpot.White or InstrumentSpot.Black => new((InstrumentSpot)p.Part == InstrumentSpot.White ? White : Black, view.KeyNames[p.Index - 1]) { State = view.Down(p.Index) ? "down" : null },
        InstrumentSpot.Kind => new(Radio, PlayInstrumentView.KindLabel(p.Index)) { Selected = p.Index == view.Kind, Room = radioRoom },
        InstrumentSpot.Help => new(Info),
        InstrumentSpot.Play => new(PlayButton, view.PlayLabel),
        InstrumentSpot.Stop => new(StopButton, view.StopLabel),
        InstrumentSpot.Slot => SlotFace(p),
        _ => null,
    };
}

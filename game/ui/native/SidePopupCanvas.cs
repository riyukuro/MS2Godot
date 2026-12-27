using System;
using System.Collections.Generic;
using Godot;
using Ms2.Ui.Hud;
using Kind = Ms2.Ui.Hud.NativeSidePopup.Kind;
using Spot = Ms2.Ui.Hud.NativeSidePopup.Spot;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// The npc talk at the screen's side, drawn from <see cref="NativeSidePopup"/> with the clips of the player's own movie file. What a
/// popup says is drawn once as it comes; then only its layers move and fade.
/// </summary>
public sealed partial class SidePopupCanvas : NativeWindowCanvas
{
    public const string Movie = "uisidepopuptalk";
    static readonly StringName NodeName = "SidePopup";
    const string Speaker = "m_illust", Message = "m_msg", Field = "m_field", Tile = "mapTile", Npc = "m_npc", Popup = "m_popup", Contents = "m_contents", Plate = "box/bg";
    const string Button = "export_btn_type_d_b", FoldButton = "export_btn_minimize_window", Toggle = "/m_toggle";
    static readonly string[] Symbols = ["UISidePopupTalk", "UISidePopupMovie", "UISidePopupCutIn", "UISidePopupTalkBottom", "UISidePopupFieldWar", "UISidePopupWedding"];
    static readonly string[] Folds = ["UISidePopupWidgetFieldWar", "UISidePopupWidgetWedding"];
    /// <summary>The bubble of a talk grows from here on; the frames before are another one's.</summary>
    const string BubbleShows = "show";
    static readonly Rect2 FilmBox = new(5, 8, 570, 355), TileRoom = new(-14.5f, -6, 230, 130);
    static readonly Vector2 SpeakerAt = new(-25, 40);
    static readonly Vector2 ButtonSize = new(70, 31), FoldSize = new(26, 27);
    /// <summary>How much wider than high, against its picture, the entry of a wedding, of several and the one for fingers is.</summary>
    static readonly float[] Wides = [100 / 70f, 200 / 70f, (float)(NativeSidePopup.PhoneEnterW / NativeSidePopup.PhoneButton) * 31 / 70f];

    static NoticeFilm.Rules RulesOf(Kind kind, bool phone) => new()
    {
        Holes = kind switch
        {
            Kind.Talk => [Speaker, Message],
            Kind.Movie => [Contents],
            Kind.CutIn => [Npc],
            Kind.Bottom => [Popup],
            Kind.FieldWar => [Speaker, Message, Field],
            _ => [Npc, Message],
        },
        // the dark plate slides in from the screen's edge; a phone's popup does not stand there
        Without = phone ? [""] : [],
    };
    static readonly NoticeFilm.Rules FieldRules = new() { Holes = [Tile], Moved = ["nameTag"] };
    static readonly NoticeFilm.Rules[] FoldRules = [new() { Loops = [""] }, new() { Loops = ["@5"] }];

    /// <summary>The bubble is drawn as high as its text needs it.</summary>
    static readonly NoticeFilm.Rules BubbleRules = new() { Holes = [Plate] };
    /// <summary>A bubble is not higher than this over its plain height: it would leave the screen.</summary>
    const float MostGrown = 170;
    /// <summary>The bubble of a field war on a phone has room for the large button.</summary>
    const float PhoneWarTaller = 45;

    /// <summary>One popup's layers, made when it first shows and used again by the next of its kind.</summary>
    sealed class Sheet
    {
        public Kind Kind;
        public DrawLayer Under, Speaker, Message, Plate, Words, Field, Tile;
        public NoticeFilm Film, Bubble, Map;
        public ShaderMaterial Flash;
        public NativeSweep.Part Flashes;
        public Part Enter, Fold;
        public int Turn;
        public string Late;
        public (double, double, double) Seat;
    }

    sealed class FoldSheet
    {
        public DrawLayer Under;
        public NoticeFilm Film, Toggle;
        public string Look;
        public int Since;
        public (double, double, double) Seat;
    }

    readonly NativeSidePopup part;
    readonly Sheet[] sheets = new Sheet[Symbols.Length];
    readonly FoldSheet[] folds = new FoldSheet[Folds.Length];
    readonly VideoPlayerNode film = new();
    NativeSidePopup.Popup filmOf;
    bool phone;
    int imagesSeen;

    public SidePopupCanvas(NativeSidePopup part, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, null, part, assets, art, image, missing)
    {
        this.part = part;
        phone = part.Phone;
        Name = NodeName;
        film.SoundBus = SoundBuses.Movie;
        film.Visible = false;
        (film.Position, film.Size) = (FilmBox.Position, FilmBox.Size);
        film.Finished += () => { if (filmOf is { } p) part.MovieEnded(p); };
        AddChild(film);
    }

    /// <summary>All the pictures of the popups but the speakers.</summary>
    public static void Ask(NativePictures pics)
    {
        foreach (var kind in Enum.GetValues<Kind>())
            foreach (bool phone in (bool[])[false, true]) NoticeFilm.Ask(pics, Symbols[(int)kind], RulesOf(kind, phone));
        NoticeFilm.Ask(pics, Bubble, BubbleRules);
        pics.Get(BubblePlate);
        NoticeFilm.Ask(pics, War + "/" + Field, FieldRules);
        pics.Get(War + "/" + Message + "/box/bg");
        Words(pics, War + "/" + Message + "/box");
        FrameOf(pics);
        Bottom(pics);
        BottomMask(pics);
        SpeakerMask(pics, Kind.Talk);
        SpeakerMask(pics, Kind.FieldWar);
        foreach (string box in Boxes) pics.Get(Wedding + "/" + Message + "/" + box);
        foreach (string label in pics.Timeline(Wedding + "/" + Npc).Labels.Keys) pics.Get(Wedding + "/" + Npc, pics.FrameOf(Wedding + "/" + Npc, label));
        for (int i = 0; i < Folds.Length; i++)
        {
            NoticeFilm.Ask(pics, Folds[i], FoldHole);
            NoticeFilm.Ask(pics, Folds[i] + Toggle, FoldRules[i]);
        }
        foreach (string s in new[] { Button, FoldButton }) for (int f = pics.Timeline(s).Frames - 1; f >= 0; f--) pics.Get(s, f);
        for (int f = pics.Timeline(Button).Frames - 1; f >= 0; f--) foreach (float wide in Wides) Wide(pics, Button, f, wide);
        pics.Tracks(Symbols[(int)Kind.CutIn]);
    }

    static readonly NoticeFilm.Rules FoldHole = new() { Holes = ["m_toggle"] };
    static readonly string[] Boxes = ["box1", "box2"];
    static string War => Symbols[(int)Kind.FieldWar];
    static string Wedding => Symbols[(int)Kind.Wedding];
    static string BubblePlate => Symbols[(int)Kind.Talk] + "/" + Message + "/@1,0/box/bg";
    static string Bubble => Symbols[(int)Kind.Talk] + "/" + Message;
    static NativePicture FrameOf(NativePictures pics) => Only(pics, Symbols[(int)Kind.Movie] + "/" + Contents, "videoFrame");
    static NativePicture Bottom(NativePictures pics) => pics.Get(Symbols[(int)Kind.Bottom] + "/" + Popup);
    static Vector2[][] BottomMask(NativePictures pics) => pics.MaskOver(Symbols[(int)Kind.Bottom] + "/" + Popup, "m_portrait");
    static Vector2[][] SpeakerMask(NativePictures pics, Kind kind) => pics.MaskOver(Symbols[(int)kind] + "/" + Speaker, "instance");

    static PictureText Words(NativePictures pics, string symbol, string name = "textField", int index = 0)
    {
        foreach (var t in pics.Get(symbol).Texts) if (t.Name == name && index-- == 0) return t;
        pics.Fail($"{symbol}: no text {name}");
        return new PictureText(name, new Rect2(0, 0, 1, 1), default, Vector2.One, default, "");
    }

    protected override void Make() { }

    protected override void Fill()
    {
        bool anew = part.Anew;
        part.Anew = false;
        if (phone != part.Phone)
        {
            phone = part.Phone;
            filmOf = null;
            film.Stop();
            RenderingServer.CanvasItemSetParent(film.GetCanvasItem(), GetCanvasItem());
            for (int i = 0; i < sheets.Length; i++) if (sheets[i] is { } old) { RenderingServer.CanvasItemSetVisible(old.Under.Id, false); sheets[i] = null; }
        }
        for (int i = 0; i < sheets.Length; i++) FillPopup((Kind)i, anew);
        for (int i = 0; i < folds.Length; i++) FillFold(i);
        part.Drawn();
    }

    // ---- the popups

    void FillPopup(Kind kind, bool anew)
    {
        ref var sheet = ref sheets[(int)kind];
        if (part.Shown(kind) is not { } p)
        {
            if (sheet is not { Turn: > 0 }) return;
            sheet.Turn = 0;
            sheet.Late = null;
            RenderingServer.CanvasItemSetVisible(sheet.Under.Id, false);
            if (kind == Kind.Movie) StopFilm();
            return;
        }
        sheet ??= NewSheet(kind);
        bool comes = sheet.Turn != p.Turn;
        if (comes)
        {
            sheet.Turn = p.Turn;
            RenderingServer.CanvasItemSetVisible(sheet.Under.Id, true);
            DrawSpeaker(sheet, p);
            if (kind == Kind.Movie) StartFilm(sheet, p);
        }
        Seat(sheet.Under, ref sheet.Seat, part.Seat(kind));
        if (comes || anew) Write(sheet, p);
        sheet.Film.Show(p.Frame, Math.Max(p.Frame, p.Age));
        sheet.Bubble?.Show(Math.Min(BubbleFirst + p.Age, sheet.Bubble.Frames - 1));
        sheet.Map?.Show(Math.Min(p.Age, sheet.Map.Frames - 1));
        if (sheet.Flash != null) Lighten(sheet, p.Frame);
        if (kind == Kind.FieldWar) ShowButtons(sheet, Spot.WarEnter, Spot.WarFold, comes || anew);
        else if (kind == Kind.Wedding) ShowButtons(sheet, Spot.WeddingEnter, Spot.WeddingFold, comes || anew);
    }

    int BubbleFirst => pics.FrameOf(Bubble, BubbleShows);

    static void Seat(DrawLayer layer, ref (double, double, double) had, (double X, double Y, double Scale) at)
    {
        if (had == at) return;
        had = at;
        Put(layer, new Transform2D(new Vector2((float)at.Scale, 0), new Vector2(0, (float)at.Scale), new Vector2((float)at.X, (float)at.Y)));
    }

    Sheet NewSheet(Kind kind)
    {
        var sheet = new Sheet { Kind = kind, Under = NewLayer() };
        sheet.Film = new NoticeFilm(this, pics, sheet.Under, Symbols[(int)kind], RulesOf(kind, phone));
        switch (kind)
        {
            case Kind.Talk:
                sheet.Speaker = SpeakerLayer(sheet);
                sheet.Bubble = new NoticeFilm(this, pics, MessageLayer(sheet, new Vector2((float)NativeSidePopup.PhoneMessageX, 8)), Bubble, BubbleRules);
                sheet.Plate = sheet.Bubble.Hole(Plate);
                break;
            case Kind.Movie:
                sheet.Speaker = NewLayer(sheet.Film.Hole(Contents));        // the film
                DrawPicture(NewLayer(sheet.Film.Hole(Contents)), FrameOf(pics), Vector2.Zero);
                break;
            case Kind.CutIn:
                sheet.Speaker = NewLayer(sheet.Film.Hole(Npc));
                break;
            case Kind.Bottom:
                DrawPicture(NewLayer(sheet.Film.Hole(Popup)), Bottom(pics), Vector2.Zero);
                sheet.Speaker = NewLayer(sheet.Film.Hole(Popup));
                sheet.Words = NewLayer(sheet.Film.Hole(Popup));
                break;
            case Kind.FieldWar:
                sheet.Speaker = SpeakerLayer(sheet);
                sheet.Message = MessageLayer(sheet, new Vector2((float)NativeSidePopup.PhoneMessageX, -36));
                sheet.Plate = NewLayer(sheet.Message);
                sheet.Words = NewLayer(sheet.Message);
                MakeButtons(sheet, Spot.WarEnter, Spot.WarFold);
                sheet.Field = NewLayer(sheet.Film.Hole(Field));
                sheet.Map = new NoticeFilm(this, pics, sheet.Field, War + "/" + Field, FieldRules);
                sheet.Tile = NewLayer(sheet.Map.Hole(Tile));
                Put(sheet.Map.Hole("nameTag"), new Transform2D(0, new Vector2(.5f, 0)));     // the movie centres it under the tile
                if (phone) RenderingServer.CanvasItemSetVisible(sheet.Field.Id, false);     // the words name the field
                break;
            case Kind.Wedding:
                sheet.Speaker = SpeakerLayer(sheet);
                sheet.Message = MessageLayer(sheet, new Vector2((float)NativeSidePopup.PhoneMessageX, 0));
                sheet.Field = NewLayer(sheet.Message);
                sheet.Words = NewLayer(sheet.Message);
                MakeButtons(sheet, Spot.WeddingEnter, Spot.WeddingFold);
                break;
        }
        string speaks = kind is Kind.CutIn or Kind.Wedding ? Npc : Speaker;
        foreach (var track in pics.Tracks(Symbols[(int)kind]).Parts) if (track.Name == speaks && track.Adds != null) sheet.Flashes = track;
        if (sheet.Flashes != null)
        {
            sheet.Flash = new ShaderMaterial { Shader = ColorMap.ShaderOf(0) };
            RenderingServer.CanvasItemSetMaterial(sheet.Speaker.Id, sheet.Flash.GetRid());
        }
        return sheet;
    }

    /// <summary>The layer a hole's contents go on; on a phone moved from the hole's place to that of the form for fingers.</summary>
    DrawLayer SpeakerLayer(Sheet sheet)
    {
        bool wedding = sheet.Kind == Kind.Wedding;
        var layer = NewLayer(sheet.Film.Hole(wedding ? Npc : Speaker));
        if (!phone) return layer;
        float s = (float)NativeSidePopup.PhoneSpeaker;
        var hole = pics.PlaceOf(Symbols[(int)sheet.Kind], wedding ? Npc : Speaker) ?? Vector2.Zero;
        // the picture's corner on the popup's
        var corner = wedding ? new Vector2(0, 47) : new Vector2(0, 0) - SpeakerAt * s;
        Put(layer, new Transform2D(new Vector2(s, 0), new Vector2(0, s), corner - hole));
        return layer;
    }

    DrawLayer MessageLayer(Sheet sheet, Vector2 onPhone)
    {
        var layer = NewLayer(sheet.Film.Hole(Message));
        // at the frame its place is the resting one
        if (phone) Put(layer, new Transform2D(0, onPhone - (pics.TransformAt(Symbols[(int)sheet.Kind], Message, StandFrame(sheet.Kind))?.Origin ?? Vector2.Zero)));
        return layer;
    }

    static int StandFrame(Kind kind) => kind switch { Kind.Wedding => 49, Kind.CutIn => 24, _ => 0 };

    // ---- who speaks

    void DrawSpeaker(Sheet sheet, NativeSidePopup.Popup p)
    {
        sheet.Late = null;
        sheet.Speaker.Clear();
        if (sheet.Kind == Kind.Movie) return;
        if (sheet.Kind == Kind.Wedding)
        {
            string npcs = Wedding + "/" + Npc;
            var labels = pics.Timeline(npcs).Labels;
            foreach (var (label, frame) in labels)
                if (label.Equals(p.Npc, StringComparison.OrdinalIgnoreCase)) { DrawPicture(sheet.Speaker, pics.Get(npcs, frame), Vector2.Zero); return; }
            DrawPicture(sheet.Speaker, pics.Get(npcs, 0), Vector2.Zero);
            return;
        }
        if (sheet.Kind == Kind.FieldWar) DrawTile(sheet, p);
        if (p.Picture.Length == 0) return;
        if (!Ready(p.Picture)) { Wait(sheet, p.Picture); return; }
        if (image(p.Picture) is not { } picture) return;
        switch (sheet.Kind)
        {
            case Kind.CutIn:
                sheet.Speaker.Pages.Add(picture);
                if (phone) DrawFaded(sheet.Speaker, picture);
                else RenderingServer.CanvasItemAddTextureRect(sheet.Speaker.Id, new Rect2(Vector2.Zero, picture.GetSize()), picture.GetRid());
                var stands = pics.TransformAt(Symbols[(int)Kind.CutIn], Npc, StandFrame(Kind.CutIn))?.Origin ?? Vector2.Zero;
                part.CutInStands(stands.X, stands.Y, picture.GetWidth(), picture.GetHeight());
                break;
            case Kind.Bottom: NativeSweep.DrawThrough(sheet.Speaker, BottomMask(pics), new Rect2(PlaceIn(Symbols[(int)Kind.Bottom] + "/" + Popup, "m_portrait"), picture.GetSize()), picture); break;
            default: NativeSweep.DrawThrough(sheet.Speaker, SpeakerMask(pics, sheet.Kind), new Rect2(SpeakerAt, picture.GetSize()), picture); break;
        }
    }

    static readonly int[] FadeQuads = [0, 1, 4, 0, 4, 3, 1, 2, 5, 1, 5, 4, 3, 4, 7, 3, 7, 6, 4, 5, 8, 4, 8, 7];
    const float FadeRim = .14f;

    /// <summary>The picture is cut off at its left and its lower side, which a PC has at the corner of the screen. On a phone it stands
    /// free, and those two sides fade out.</summary>
    static void DrawFaded(DrawLayer layer, Texture2D picture)
    {
        Vector2[] points = new Vector2[9], uvs = new Vector2[9];
        var colors = new Color[9];
        ReadOnlySpan<float> xs = [0, FadeRim, 1], ys = [0, 1 - FadeRim, 1];
        for (int i = 0; i < 9; i++)
        {
            uvs[i] = new Vector2(xs[i % 3], ys[i / 3]);
            points[i] = uvs[i] * picture.GetSize();
            colors[i] = new Color(1, 1, 1, i % 3 == 0 || i / 3 == 2 ? 0 : 1);
        }
        RenderingServer.CanvasItemAddTriangleArray(layer.Id, FadeQuads, points, colors, uvs, texture: picture.GetRid());
    }

    Vector2 PlaceIn(string symbol, string child) => pics.PlaceOf(symbol, child) ?? Vector2.Zero;

    void DrawTile(Sheet sheet, NativeSidePopup.Popup p)
    {
        sheet.Tile.Clear();
        if (p.Tile.Length == 0) return;
        if (!Ready(p.Tile)) { Wait(sheet, p.Tile); return; }
        if (image(p.Tile) is not { } tile) return;
        sheet.Tile.Pages.Add(tile);
        // whole and in the middle, never larger than it is
        var size = tile.GetSize();
        size *= Math.Min(1, TileRoom.Size.Y / size.Y);
        RenderingServer.CanvasItemAddTextureRect(sheet.Tile.Id, new Rect2(TileRoom.GetCenter() - size / 2, size), tile.GetRid());
    }

    bool Ready(string path) => As3View.PackImage(path) is not { } entry || assets.ImageReady(entry);

    void Wait(Sheet sheet, string path)
    {
        (sheet.Late, imagesSeen) = (path, -1);
        Wake();
    }

    protected override bool Moves
    {
        get
        {
            foreach (var sheet in sheets) if (sheet?.Late != null) return true;
            return false;
        }
    }

    protected override void Move(double delta)
    {
        if (imagesSeen == assets.ImagesRead) return;
        imagesSeen = assets.ImagesRead;
        foreach (var sheet in sheets)
            if (sheet?.Late is { } path && Ready(path) && part.Shown(sheet.Kind) is { } p) DrawSpeaker(sheet, p);
    }

    /// <summary>The flash a speaker comes and goes with.</summary>
    static void Lighten(Sheet sheet, int frame)
    {
        var plus = frame < sheet.Flashes.Adds.Length ? sheet.Flashes.Adds[frame] : default;
        ColorMap.Set(sheet.Flash, new ColorMap(new(1, 0, 0, 0), new(0, 1, 0, 0), new(0, 0, 1, 0), new(0, 0, 0, 1), new(plus.R, plus.G, plus.B, plus.A)));
    }

    // ---- the movie

    void StartFilm(Sheet sheet, NativeSidePopup.Popup p)
    {
        filmOf = null;
        film.Stop();
        RenderingServer.CanvasItemSetParent(film.GetCanvasItem(), sheet.Speaker.Id);
        film.SoundVolume = (float)p.Volume;
        film.Visible = true;
        filmOf = p;
        if (p.Movie.Length == 0 || !film.Play(assets.Packs, p.Movie, false)) part.MovieEnded(p);
    }

    void StopFilm()
    {
        filmOf = null;
        film.Stop();
        film.Visible = false;
    }

    // ---- words

    void Write(Sheet sheet, NativeSidePopup.Popup p)
    {
        switch (sheet.Kind)
        {
            case Kind.Talk:
                var line = sheet.Bubble.Texts[0];
                float higher = Grows(line.Field, p.Text);
                DrawPlate(sheet.Plate, BubblePlate, PlateHeight + higher, -higher);
                part.Measured(Kind.Talk, higher, part.EnterW);
                line.Say(p.Text);
                sheet.Bubble.Renew();
                sheet.Bubble.Write((words, _) => DrawRich(words.Layer, Higher(words.Field, higher), words.Text, Vector2.Zero, shrinks: true, freely: true));
                break;
            case Kind.Bottom:
                sheet.Words.Clear();
                DrawRich(sheet.Words, Words(pics, Symbols[(int)Kind.Bottom] + "/" + Popup, "m_script"), p.Text, Vector2.Zero, middle: true, shrinks: true, freely: true);
                break;
            case Kind.FieldWar:
                sheet.Words.Clear();
                string bubble = War + "/" + Message + "/box";
                var says = WarField;
                float more = Grows(says, p.Text);
                DrawPlate(sheet.Plate, bubble + "/bg", PlateHeight * .803f + more + (phone ? PhoneWarTaller : 0), PlaceIn(bubble, "bg").Y - more);
                part.Measured(Kind.FieldWar, more, FieldWidth(EnterWords(1), assets.Str(EnterLabel(Spot.WarEnter))) + 30);
                DrawRich(sheet.Words, Higher(says, more), p.Text, Vector2.Zero, middle: phone, shrinks: true, freely: true);
                sheet.Map.Texts[0].Say(p.Map);
                sheet.Map.Renew();
                sheet.Map.Write((words, _) => DrawTextWithin(words.Layer, words.Field, words.Text, Vector2.Zero, words.Field.Rect.Size.X));
                break;
            case Kind.Wedding:
                string box = Wedding + "/" + Message + "/" + Boxes[p.Several ? 1 : 0];
                var at = PlaceIn(Wedding + "/" + Message, Boxes[p.Several ? 1 : 0]);
                sheet.Field.Clear();
                DrawPicture(sheet.Field, pics.Get(box), at);
                sheet.Words.Clear();
                DrawRich(sheet.Words, Words(pics, box), assets.Str(p.Several ? "$s_weddinghall_enter_message_type2" : "$s_weddinghall_enter_message_type1"), at, shrinks: true, freely: true);
                if (p.Several) break;
                Say("hall", p.Hall);
                Say("date", p.Date);
                Say("groom", part.NameOf(p.Groom));
                Say("bride", part.NameOf(p.Bride));
                DrawText(sheet.Words, Words(pics, box, index: 1), Words(pics, box, index: 1).Initial, at);
                void Say(string name, string text) => DrawText(sheet.Words, Words(pics, box, name), text, at);
                break;
        }
    }

    const float PlateHeight = 203;
    const string Growing = "growing";       // a text whose plate grows with it
    protected override bool HasRoom(PictureText t) => t.Name == Growing;
    /// <summary>How large the line of the field war is drawn, 1 being the movie's size.</summary>
    internal float WarSize(string words) => Grown(WarField) * LaidOut(Higher(WarField, Grows(WarField, words)), words, true, true).Size;
    PictureText WarField => Words(pics, War + "/" + Message + "/box") with { Name = Growing };

    /// <summary>How much more height than its field a text needs.</summary>
    float Grows(PictureText t, string words) => Math.Clamp(MathF.Ceiling(BlockOf(t, words).Height * t.Scale.Y) + 5 - t.Rect.Size.Y, 0, MostGrown);

    static PictureText Higher(PictureText t, float by) => t with { Rect = new Rect2(t.Rect.Position - new Vector2(0, by), t.Rect.Size + new Vector2(0, by)) };

    /// <summary>A bubble's plate at another height: its corners and its tail stay as they are.</summary>
    void DrawPlate(DrawLayer layer, string plate, float height, float y)
    {
        layer.Clear();
        DrawPicture(layer, pics.Get(plate, 0, new Transform2D(new Vector2(1, 0), new Vector2(0, height / PlateHeight), Vector2.Zero)), new Vector2(0, y));
    }

    // ---- buttons

    void MakeButtons(Sheet sheet, Spot enter, Spot fold)
    {
        sheet.Enter = NewPart(Button, (int)enter, p => DrawButton(sheet, p, ButtonSize), NewLayer(sheet.Message));
        sheet.Fold = NewPart(FoldButton, (int)fold, p => DrawButton(sheet, p, FoldSize), NewLayer(sheet.Message));
    }

    void ShowButtons(Sheet sheet, Spot enter, Spot fold, bool again)
    {
        One(sheet.Enter, enter);
        One(sheet.Fold, fold);

        void One(Part p, Spot spot)
        {
            if (part.LookOf(spot) is var look && (again || p.State != look)) Show(p, look);
        }
    }

    void DrawButton(Sheet sheet, Part p, Vector2 size)
    {
        var spot = (Spot)p.Index;
        var box = part.OwnBox(spot);
        // the message box stands at its resting place in the popup
        var origin = phone ? PhoneMessage(sheet.Kind) : pics.TransformAt(Symbols[(int)sheet.Kind], Message, StandFrame(sheet.Kind))?.Origin ?? Vector2.Zero;
        float large = (float)box.H / size.Y, wide = (float)box.W / size.X / large;
        Put(p.Layer, new Transform2D(new Vector2(large, 0), new Vector2(0, large), new Vector2((float)box.X, (float)box.Y) - origin));
        DrawPicture(p.Layer, Wide(pics, p.Symbol, p.Frame, wide), Vector2.Zero);
        if (p.Symbol == Button) DrawText(p.Layer, EnterWords(wide, p.Frame), assets.Str(EnterLabel(spot)), Vector2.Zero);
    }

    /// <summary>The words' field on an entry that is drawn wider: the letters keep their shape.</summary>
    PictureText EnterWords(float wide, int frame = 0)
    {
        var t = pics.Get(Button, frame).Texts[0];
        var stretch = new Vector2(wide, 1);
        return t with { Rect = new Rect2(t.Rect.Position * stretch, t.Rect.Size * stretch) };
    }

    string EnterLabel(Spot spot) =>
        spot == Spot.WarEnter ? "$s_sidepopup_fieldwar_enter" : part.Shown(Kind.Wedding) is { Several: true } ? "$s_weddinghall_enter_button_type2" : "$s_weddinghall_enter_button_type1";

    static NativePicture Wide(NativePictures pics, string symbol, int frame, float wide) =>
        Mathf.IsEqualApprox(wide, 1) ? pics.Get(symbol, frame) : pics.Get(symbol, frame, new Transform2D(new Vector2(wide, 0), new Vector2(0, 1), Vector2.Zero));

    Vector2 PhoneMessage(Kind kind) => new((float)NativeSidePopup.PhoneMessageX, kind == Kind.FieldWar ? -36 : 0);

    // ---- the buttons they fold into

    void FillFold(int i)
    {
        var kind = i == 0 ? Kind.FieldWar : Kind.Wedding;
        ref var sheet = ref folds[i];
        if (part.FoldOf(kind) is not { } fold)
        {
            if (sheet?.Look == null) return;
            sheet.Look = null;
            RenderingServer.CanvasItemSetVisible(sheet.Under.Id, false);
            return;
        }
        if (sheet == null)
        {
            sheet = new FoldSheet { Under = NewLayer() };
            sheet.Film = new NoticeFilm(this, pics, sheet.Under, Folds[i], FoldHole);
            sheet.Toggle = new NoticeFilm(this, pics, sheet.Film.Hole(FoldHole.Holes[0]), Folds[i] + Toggle, FoldRules[i]);
        }
        if (sheet.Look == null) RenderingServer.CanvasItemSetVisible(sheet.Under.Id, true);
        if (part.LookOf(i == 0 ? Spot.WarOpen : Spot.WeddingOpen) is var look && look != sheet.Look) (sheet.Look, sheet.Since) = (look, fold.Age);
        Seat(sheet.Under, ref sheet.Seat, part.Seat(kind, true));
        sheet.Film.Show(fold.Frame);
        var span = pics.State(Folds[i] + Toggle, look);
        sheet.Toggle.Show(Math.Min(span.First + Math.Max(0, fold.Age - sheet.Since), span.End), fold.Age);
    }
}

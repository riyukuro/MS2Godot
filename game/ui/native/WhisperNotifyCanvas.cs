using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// The whisper, gift and boss notes over the chat, drawn from <see cref="NativeWhisperNotify"/> with the player's own movie file: the
/// sender's picture and the balloon that slides out from behind it, or a balloon that grows with the boss or the item in it. A note is
/// drawn once; then only its layers move, grow and fade.
/// </summary>
public sealed partial class WhisperNotifyCanvas : NativeWindowCanvas
{
    public const string Movie = "uiwhispernotifydialog";
    static readonly StringName NodeName = "WhisperNotify";
    const string Whisper = "whispernotify_movie_whisper", Boss = "whispernotify_movie_system", Gift = "whispernotify_movie_gift_item";
    const string Message = "msg", Profile = "profile", Slot = "itemSlot", Text = "textField", Balloon = "/msg/balloon", Letters = "/msg/" + Text;
    /// <summary>Where the sender's picture stands in its frame, and its size.</summary>
    static readonly Vector2 WhisperPicture = new(5, 4), BossPicture = new(1, 1);
    const float PictureSize = 40;
    static readonly NoticeFilm.Rules WithPicture = new() { Holes = [Message, Profile] }, WithSlot = new() { Holes = [Message, Slot] };
    /// <summary>What a gift can have on its slot besides its icon.</summary>
    static readonly string[] SlotParts =
    [
        "export_slot_rank_02", "export_slot_rank_03", "export_slot_rank_04", "export_slot_rank_05", "export_slot_rank_06",
        "export_slot_itemcount", "export_slot_ugc_clothes", "export_slot_ugc_build", "export_slot_ugc_ridee",
    ];

    /// <summary>One note's layers. They are made with the first note of a kind and used again by the next.</summary>
    sealed class Sheet
    {
        public NativeWhisperNotify.Kind Kind;
        public DrawLayer Under, Panel, Words, Frame, Picture;
        public NoticeFilm Film;
        public PictureText Field;
        public NativeWhisperNotify.Row Row;
        public int Version;
        public string Late;
    }

    readonly NativeWhisperNotify part;
    readonly List<Sheet> sheets = new();
    double waited;
    int iconsRead;
    const double LateStep = 0.5;

    public WhisperNotifyCanvas(NativeWhisperNotify part, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, null, part, assets, art, image, missing)
    {
        this.part = part;
        Name = NodeName;
    }

    static NativePicture GroundOf(NativePictures pics) => Only(pics, "export_slot", "m_defaultSlotBg");

    /// <summary>All the pictures of the notes.</summary>
    public static void Ask(NativePictures pics)
    {
        foreach (var (symbol, rules) in new[] { (Whisper, WithPicture), (Boss, WithPicture), (Gift, WithSlot) })
        {
            NoticeFilm.Ask(pics, symbol, rules);
            pics.Stretch(symbol + Balloon, (float)NativeWhisperNotify.LeastBalloon * 2, (float)NativeWhisperNotify.LeastBalloon);
            pics.Get(symbol + Letters, 0);
        }
        GroundOf(pics);
        pics.Get(Whisper + "/" + Profile, 0);
        pics.Get(Boss + "/" + Profile, 0);
        foreach (string piece in SlotParts) pics.Get(piece, 0);
    }

    static string SymbolOf(NativeWhisperNotify.Kind kind) => kind switch
    {
        NativeWhisperNotify.Kind.Whisper => Whisper,
        NativeWhisperNotify.Kind.System => Boss,
        _ => Gift,
    };

    protected override void Make() { }

    protected override void Fill()
    {
        bool anew = part.TakeAnew();
        if (anew && part.Rows.Count > 0) anew = TakeLetters();
        foreach (var sheet in sheets)
            if (sheet.Row != null && !Stands(sheet.Row)) Put(sheet, null);
        // the size of all of them first: it moves the others
        for (int i = 0; i < part.Rows.Count; i++)
        {
            var row = part.Rows[i];
            var sheet = SheetOf(row);
            if (!anew && sheet.Version == row.Version) continue;
            var laid = WordsOf(sheet);
            part.Holds(row, laid.Width, laid.Height);
        }
        for (int i = 0; i < part.Rows.Count; i++)
        {
            var row = part.Rows[i];
            var sheet = SheetOf(row);
            if (anew || sheet.Version != row.Version) Write(sheet);
            RenderingServer.CanvasItemSetTransform(sheet.Under.Id, new Transform2D(new Vector2((float)row.Scale, 0), new Vector2(0, (float)row.Scale), new Vector2((float)row.X, (float)row.Y)));
            RenderingServer.CanvasItemSetModulate(sheet.Under.Id, new Color(1, 1, 1, (float)row.Alpha));
            sheet.Film.Show(row.Kind == NativeWhisperNotify.Kind.Whisper ? row.Frame : sheet.Film.Frames - 1);
        }
        part.Drawn();
    }

    bool Stands(NativeWhisperNotify.Row row)
    {
        for (int i = 0; i < part.Rows.Count; i++) if (part.Rows[i] == row) return true;
        return false;
    }

    static void Put(Sheet sheet, NativeWhisperNotify.Row row)
    {
        (sheet.Row, sheet.Version, sheet.Late) = (row, -1, null);
        RenderingServer.CanvasItemSetVisible(sheet.Under.Id, row != null);
    }

    Sheet SheetOf(NativeWhisperNotify.Row row)
    {
        Sheet free = null;
        foreach (var sheet in sheets)
        {
            if (sheet.Row == row) return sheet;
            if (sheet.Row == null && sheet.Kind == row.Kind) free = sheet;
        }
        if (free == null) sheets.Add(free = NewSheet(row.Kind));
        Put(free, row);
        return free;
    }

    Sheet NewSheet(NativeWhisperNotify.Kind kind)
    {
        string symbol = SymbolOf(kind);
        var sheet = new Sheet { Kind = kind, Under = NewLayer(), Field = FieldOf(kind) };
        sheet.Film = new NoticeFilm(this, pics, sheet.Under, symbol, kind == NativeWhisperNotify.Kind.Gift ? WithSlot : WithPicture);
        var message = sheet.Film.Hole(Message);
        sheet.Panel = NewLayer(message);
        sheet.Words = NewLayer(message);
        var picture = sheet.Film.Hole(kind == NativeWhisperNotify.Kind.Gift ? Slot : Profile);
        sheet.Frame = NewLayer(picture);
        sheet.Picture = NewLayer(picture);
        DrawPicture(sheet.Frame, kind == NativeWhisperNotify.Kind.Gift ? GroundOf(pics) : pics.Get(symbol + "/" + Profile, 0), Vector2.Zero);
        return sheet;
    }

    PictureText FieldOf(NativeWhisperNotify.Kind kind)
    {
        string symbol = SymbolOf(kind);
        var texts = pics.Get(symbol + Letters, 0).Texts;
        if (texts.Count == 0 || pics.PlaceOf(symbol + "/" + Message, Text) is not { } at) throw new InvalidOperationException($"{Movie} has no text in {symbol}");
        return texts[0] with { Rect = new Rect2(texts[0].Rect.Position + at, texts[0].Rect.Size) };
    }

    /// <summary>The notes are as wide as the letters that are drawn; true: all of them are to be written again.</summary>
    bool TakeLetters()
    {
        part.Letters(StyleOf(FieldOf(part.Rows[0].Kind)).Size);
        part.TakeAnew();
        return true;
    }

    RichText WordsOf(Sheet sheet) => LayOut(sheet.Field, sheet.Row.Text, (float)part.Widest);

    void Write(Sheet sheet)
    {
        var row = sheet.Row;
        sheet.Version = row.Version;
        sheet.Panel.Clear();
        DrawPicture(sheet.Panel, pics.Stretch(SymbolOf(row.Kind) + Balloon, (float)row.BalloonW, (float)row.BalloonH), Vector2.Zero);
        sheet.Words.Clear();
        var laid = WordsOf(sheet);
        // its lines stand halfway down
        var from = sheet.Field.Rect.Position + new Vector2(0, Math.Max(0, ((float)row.FieldH - 2 * TextPainter.Gutter - laid.Height) / 2));
        DrawText(sheet.Words, sheet.Field, laid, new Rect2(from, new Vector2((float)part.Widest, (float)row.FieldH)));
        if (row.Kind == NativeWhisperNotify.Kind.Gift) DrawSlot(sheets.IndexOf(sheet));
        else DrawSender(sheet);
    }

    void DrawSender(Sheet sheet)
    {
        sheet.Picture.Clear();
        sheet.Late = null;
        string path = sheet.Row.Picture;
        if (string.IsNullOrEmpty(path)) return;
        iconsRead = assets.ImagesRead;      // before it is asked for: one that finishes meanwhile is seen in the next frame
        bool ready = assets.ImageReady(As3View.PackImage(path));
        if (!ready || image(path) is not { } tex)
        {
            if (ready && !IsDownload(path)) return;
            sheet.Late = path;
            Wake();
            return;
        }
        sheet.Picture.Pages.Add(tex);
        RenderingServer.CanvasItemAddTextureRect(sheet.Picture.Id, new Rect2(sheet.Kind == NativeWhisperNotify.Kind.Whisper ? WhisperPicture : BossPicture, new Vector2(PictureSize, PictureSize)), tex.GetRid());
    }

    protected override BagSlotLook ShownLook(int shown) => sheets[shown].Row?.Look;
    protected override void DrawSlot(int shown)
    {
        if (sheets[shown].Row?.Look is { } look) DrawSlotLook(sheets[shown].Picture, shown, look, false);
    }

    protected override bool Moves
    {
        get
        {
            foreach (var sheet in sheets) if (sheet.Late != null) return true;
            return false;
        }
    }

    protected override void Move(double delta)
    {
        // a picture of the game's files: when the readers have finished one; a player's own from the server: twice a second
        if ((waited += delta) < LateStep && iconsRead == assets.ImagesRead) return;
        waited = 0;
        foreach (var sheet in sheets) if (sheet.Late != null) DrawSender(sheet);
    }
}

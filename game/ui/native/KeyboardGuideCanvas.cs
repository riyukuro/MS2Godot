using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The key guide drawn natively: the picture of <see cref="KeyboardGuideWindow"/>. The sheet's picture holds the coloured keys;
/// a key the player bound otherwise is replaced by a key cut from the same picture.</summary>
public sealed partial class KeyboardGuideCanvas : PlacedCanvas
{
    public const string Movie = "uikeyboardguidedialog";
    const string Title = "m_title";
    static readonly StringName NodeName = "KeyboardGuideCanvas";

    readonly KeyboardGuideWindow win;
    /// <summary>What it draws (for the scripted runs).</summary>
    public KeyboardGuideWindow Window => win;
    readonly string sheet;

    public KeyboardGuideCanvas(KeyboardGuideWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing, string sheet)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        this.sheet = sheet;
        Name = NodeName;
    }

    /// <summary>What the window of one device shows. Each sheet is a picture of its own of over a thousand pixels, so only the one in
    /// use is read.</summary>
    public static Action<NativePictures> AskOf(string sheet) => p =>
    {
        p.Get(sheet, 0);
        Rests(p, Exit);
    };

    /// <summary>All four sheets (for the checks).</summary>
    public static void Ask(NativePictures p)
    {
        foreach (string s in KeySheet.All) AskOf(s)(p);
    }

    protected override bool HasLight => false;
    protected override Face? FaceOf(in Place p) => p.Part == (int)KeyboardGuidePart.Close ? new Face(Exit) : null;

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        var pic = pics.Get(sheet, 0);
        if (win.Model.Caps.Count == 0) DrawPicture(back, pic, Vector2.Zero);
        else DrawSheet(back, pic);
        foreach (var t in pic.Texts) DrawWord(front, t);
        foreach (var c in win.Model.Caps) DrawNewWords(front, pic, c);
    }

    /// <summary>The field of the word on a key: the only texts the sheet's picture holds without words.</summary>
    static bool IsWord(PictureText t) => t.Name != Title && string.IsNullOrEmpty(t.Initial);

    /// <summary>A word's field is as wide as its key; the movie draws the field out, not the letters.</summary>
    static PictureText WordField(PictureText t) => t with { Scale = Vector2.One };

    /// <summary>A text of the sheet: its own words, or what the player's pad key does now. The letter and the word of a changed key are
    /// left out; a heading stays, also where it reaches into a key.</summary>
    void DrawWord(DrawLayer l, PictureText t)
    {
        bool word = IsWord(t);
        if ((word || t.Name == Title) && ChangeAt(t) >= 0) return;
        if (word)
        {
            int cap = CapOf(t);
            if (cap >= 0 && KeySheet.CapWord(KeySheet.Caps[cap].Key, sheet == KeySheet.Mouse) is { } s) WriteWord(l, WordField(t), assets.Str(s));
            return;
        }
        string own = win.Model.PadCaption(t.Initial);
        if (own != null) { if (own.Length > 0) Write(l, t, assets.Str(own)); }
        else Write(l, t, assets.Str(t.Initial));
    }

    /// <summary>A text in its field: one line, or the rows of a field that breaks its lines. A text that breaks its lines
    /// (the title, a word on a key, all captions of a pad) stands halfway down.</summary>
    void Write(DrawLayer l, PictureText t, string s)
    {
        if (t.Style.Wrap || s.Contains('\n')) DrawRich(l, t with { Style = t.Style.Wrapped() }, s, Vector2.Zero, null, middle: t.Style.Wrap, shrinks: true, freely: true);
        else DrawText(l, t, s, Vector2.Zero);
    }

    /// <summary>The smallest letters of a word on a key, of their own size.</summary>
    const float LeastWord = 0.7f;

    /// <summary>What a key does. The movie breaks a word that is wider than its key in the middle ("Invent-ory"); here its letters
    /// get smaller first.</summary>
    void WriteWord(DrawLayer l, PictureText t, string s)
    {
        float room = t.Rect.Size.X - 2 * TextPainter.Gutter, widest = 0;
        for (int from = 0, i = 0; i <= s.Length; i++)
        {
            if (i < s.Length && s[i] >= '\u0e00') { widest = 0; break; }       // such writing breaks between any two letters
            if (i < s.Length && s[i] is not (' ' or '\n' or '-')) continue;
            widest = Math.Max(widest, TextWidth(t, s[from..Math.Min(i + 1, s.Length)].TrimEnd()));
            from = i + 1;
        }
        Write(l, widest <= room ? t : t with { Scale = t.Scale * Math.Max(LeastWord, room / widest) }, s);
    }

    /// <summary>The words belong to the picture of the keys: a larger text size would let some of them grow out of their keys and leave
    /// the others as they are. The size of the windows makes the whole sheet larger.</summary>
    protected override PaintStyle StyleOf(PictureText t) => t.Style;

    static int CapOf(PictureText t) => KeySheet.CapAt(t.Rect.GetCenter().X, t.Rect.GetCenter().Y);

    int ChangeAt(PictureText t)
    {
        if (KeySheet.IsPad(sheet)) return -1;
        int cap = CapOf(t);
        var caps = win.Model.Caps;
        for (int i = 0; cap >= 0 && i < caps.Count; i++)
            if (caps[i].Cap == cap) return i;
        return -1;
    }

    readonly List<Rect2> rest = new(), cut = new();

    /// <summary>The sheet with the player's own keys. It lets the field shine through, so a changed key is cut out of it, not drawn
    /// over: two dark keys on each other would be darker than the ones beside them.</summary>
    void DrawSheet(DrawLayer l, NativePicture pic)
    {
        int ground = -1;
        for (int i = 0; i < pic.Quads.Count; i++)
            if (pic.Quads[i] is { Turned: false, Tex: not null } q && (ground < 0 || q.Dst.Area > pic.Quads[ground].Dst.Area)) ground = i;
        if (ground < 0) { pics.Fail("no picture of the keys"); return; }
        l.Pages.Add(pic.Quads[ground].Tex);
        rest.Clear();
        rest.Add(pic.Quads[ground].Dst);
        foreach (var c in win.Model.Caps) CutOut(BoxOf(KeySheet.Caps[c.Cap]));
        for (int i = 0; i < pic.Quads.Count; i++)
        {
            if (i != ground) { pic.DrawPiece(l.Id, i); continue; }
            foreach (var r in rest) Piece(l, pic.Quads[ground], r, r);
            foreach (var c in win.Model.Caps) DrawCap(l, pic.Quads[ground], c);
        }
    }

    /// <summary>Takes a box out of <see cref="rest"/>: what lies over and under it keeps its width.</summary>
    void CutOut(Rect2 hole)
    {
        cut.Clear();
        foreach (var r in rest)
        {
            var h = r.Intersection(hole);
            if (!h.HasArea()) { cut.Add(r); continue; }
            void Keep(float x, float y, float right, float bottom) { if (right > x && bottom > y) cut.Add(new Rect2(x, y, right - x, bottom - y)); }
            Keep(r.Position.X, r.Position.Y, r.End.X, h.Position.Y);
            Keep(r.Position.X, h.End.Y, r.End.X, r.End.Y);
            Keep(r.Position.X, h.Position.Y, h.Position.X, h.End.Y);
            Keep(h.End.X, h.Position.Y, r.End.X, h.End.Y);
        }
        rest.Clear();
        rest.AddRange(cut);
    }

    static Rect2 BoxOf(KeyCap cap) => Box(cap.X - KeySheet.CapEdge, cap.Y - KeySheet.CapEdge, cap.W + 2 * KeySheet.CapEdge, KeySheet.CapSize + 2 * KeySheet.CapEdge);

    /// <summary>A key of another colour: its left and right end from the key the colour is taken from, the middle drawn out.</summary>
    void DrawCap(DrawLayer l, in PictureQuad sheetQuad, in KeyCapChange c)
    {
        var cap = KeySheet.Caps[c.Cap];
        var from = KeySheet.Donor(c.Group, sheet == KeySheet.Mouse);
        const float Edge = (float)KeySheet.CapEdge, High = (float)KeySheet.CapSize + 2 * Edge, End = High / 2 - 2;
        float wide = (float)cap.W + 2 * Edge;
        var source = At(from.X - Edge, from.Y - Edge);
        var at = At(cap.X - Edge, cap.Y - Edge);
        Piece(l, sheetQuad, new Rect2(source, End, High), new Rect2(at, End, High));
        Piece(l, sheetQuad, new Rect2(source + new Vector2(End, 0), High - 2 * End, High), new Rect2(at + new Vector2(End, 0), wide - 2 * End, High));
        Piece(l, sheetQuad, new Rect2(source + new Vector2(High - End, 0), End, High), new Rect2(at + new Vector2(wide - End, 0), End, High));
    }

    static void Piece(DrawLayer l, in PictureQuad q, Rect2 from, Rect2 to)
    {
        var scale = q.Src.Size / q.Dst.Size;
        RenderingServer.CanvasItemAddTextureRectRegion(l.Id, to, q.Tex.GetRid(),
            new Rect2(q.Src.Position + (from.Position - q.Dst.Position) * scale, from.Size * scale), q.Mul);
    }

    /// <summary>The letter of a changed key (the sheet's own where it has one) and the word for what it does now.</summary>
    void DrawNewWords(DrawLayer l, NativePicture pic, in KeyCapChange c)
    {
        if (c.Group == KeyGroup.None) return;
        PictureText letter = null, anyLetter = null, word = null;
        foreach (var t in pic.Texts)
        {
            int cap = CapOf(t);
            if (cap < 0) continue;
            if (IsWord(t)) { if (KeySheet.Caps[cap].W == KeySheet.CapSize) word ??= WordField(t); continue; }
            if (t.Name != Title) continue;
            if (cap == c.Cap) letter = t;
            else if (KeySheet.Caps[cap].W == KeySheet.CapSize) anyLetter ??= t;
        }
        var box = KeySheet.Caps[c.Cap];
        if (letter != null) Write(l, letter, assets.Str(letter.Initial));
        else if (anyLetter != null) Write(l, anyLetter with { Rect = Box(box.X + KeySheet.LetterX, box.Y + KeySheet.LetterY, box.W - 2 * KeySheet.LetterX, anyLetter.Rect.Size.Y) }, assets.Str(c.Name));
        if (c.Label.Length > 0 && word != null) WriteWord(l, word with { Rect = Box(box.X + KeySheet.WordX, box.Y + KeySheet.WordY, box.W - 2 * KeySheet.WordX, word.Rect.Size.Y) }, assets.Str(c.Label));
    }
}

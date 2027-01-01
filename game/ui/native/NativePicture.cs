using System.Runtime.CompilerServices;
using Godot;
using Ms2.Swf;

namespace Ms2Godot.Ui.Native;

/// <summary>One atlas rectangle of a flattened symbol. <see cref="Xf"/> only counts when <see cref="Turned"/> (a turned or
/// mirrored placement); a plain one is baked into <see cref="Dst"/>, so neighbouring pieces stay in one batch.
/// A piece without a texture is a filled rectangle.</summary>
public struct PictureQuad
{
    public Texture2D Tex;
    /// <summary>The atlas page the piece lies in, for a piece found before its texture is asked for.</summary>
    public string File;
    public Rect2 Src, Dst;
    /// <summary>Where <see cref="Src"/> began in its atlas, when it is <see cref="Paged"/>: moved to its place in a page of
    /// <see cref="SignSheet"/>. Kept, not reckoned back: a sum a hair off names other texels.</summary>
    internal Vector2 Origin;
    internal bool Paged;
    public Transform2D Xf;
    /// <summary><see cref="Grey"/>: the movie takes its colours out; a canvas that shows such a state draws it with a material.</summary>
    public bool Turned, Add, Grey;
    public Color Mul;
    /// <summary>What few pieces have, apart so that the others stay small. Null for a plain rectangle.</summary>
    public PictureShape Shape;
    /// <summary>A filled outline instead of a rectangle, in the picture's place; <see cref="Dst"/> is the box around it.</summary>
    public readonly Vector2[] Outline => Shape?.Outline;
    internal readonly Vector2[] Uvs => Shape?.Uvs;
    internal readonly Color Plus => Shape?.Plus ?? default;
    internal readonly bool Tinted => Shape is { } s && (s.Plus.R != 0 || s.Plus.G != 0 || s.Plus.B != 0);

    internal readonly bool Same(in PictureQuad o) => Tex == o.Tex && File == o.File && Src == o.Src && Dst == o.Dst && Turned == o.Turned && Add == o.Add && Grey == o.Grey
        && Mul == o.Mul && (!Turned || Xf == o.Xf) && PictureShape.Same(Shape, o.Shape);
}

/// <summary>The form and the added colour of a piece that is more than a plain rectangle.</summary>
/// <param name="Outline">The points of a filled outline, null for a rectangle.</param>
/// <param name="Uvs">Where the outline's points lie in the page (0 to 1), null for a filled one.</param>
/// <param name="Plus">Added to the colours, for a canvas with <see cref="NativeTint"/>; only in pictures whose clips play.</param>
public sealed record PictureShape(Vector2[] Outline, Vector2[] Uvs, Color Plus)
{
    public static PictureShape Of(Vector2[] outline, Vector2[] uvs, Color plus) =>
        outline == null && plus.R == 0 && plus.G == 0 && plus.B == 0 ? null : new PictureShape(outline, uvs, plus);

    public static bool Same(PictureShape a, PictureShape b) =>
        ReferenceEquals(a, b) || a != null && b != null && a.Plus == b.Plus && Same(a.Outline, b.Outline) && Same(a.Uvs, b.Uvs);
    static bool Same(Vector2[] a, Vector2[] b) => a == b || a != null && b != null && a.AsSpan().SequenceEqual(b);
}

/// <summary>A clip inside a picture that plays on its own (<see cref="NativePictures.Playing"/>): it is drawn before the picture's quad
/// <see cref="At"/>. Each run is what it shows from one frame up to the next run's.</summary>
public sealed class PictureLoop
{
    public int At;
    public int Frames;
    public readonly List<(int From, int To, PictureQuad[] Quads)> Runs = new();
}

/// <summary>A text field of a flattened symbol: its rect in the picture's space, its placement scale and its format.</summary>
public sealed record PictureText(string Name, Rect2 Rect, Vector2 Start, Vector2 Scale, PaintStyle Style, string Initial)
{
    /// <summary>A field that stands turned: its own box and how it is placed; <see cref="Rect"/> is only the box around it.</summary>
    public (Rect2 Box, Transform2D Place)? Turned { get; init; }
    /// <summary>The room the field's format keeps free left and right of its text, in the field's own units. A window that draws
    /// such a field takes <see cref="Inside"/>.</summary>
    public Vector2 Margins { get; init; }
    /// <summary>The field without its margins.</summary>
    public PictureText Inside => Margins == Vector2.Zero ? this : this with
    {
        Rect = new Rect2(Rect.Position + new Vector2(Margins.X * Scale.X, 0), Rect.Size - new Vector2((Margins.X + Margins.Y) * Scale.X, 0)),
        Start = Start + new Vector2(Margins.X, 0),
        Margins = Vector2.Zero,
    };
}

/// <summary>
/// One frame of a movie symbol as a flat list of atlas rectangles, for a window that draws itself. Nothing is baked into a
/// new texture and no node is made: the rectangles name the player's own atlas pages, so all of a window's art draws from
/// the textures that are loaded anyway. Scale-9 sprites come out as their cells at the placed size, masks as cut rectangles.
/// Text fields are listed in <see cref="Texts"/>, not drawn.
/// </summary>
public sealed class NativePicture
{
    public readonly List<PictureQuad> Quads = new();
    public readonly List<PictureText> Texts = new();
    /// <summary>The clips in it that play on, in drawing order; null in a picture that stands still.</summary>
    public List<PictureLoop> Loops;

    /// <summary>What the flattening could not express (a turned mask, an outline a mask cuts), for the scene test.</summary>
    public readonly List<string> Left = new();

    /// <summary>The box a mask cuts turned pieces to, in the picture's place: a rectangle cannot be cut there, so the canvas item
    /// that draws the picture has to.</summary>
    public Rect2? Cut;

    /// <summary>Its pieces have their textures (they are made on the main thread only).</summary>
    internal bool Ready;
    /// <summary>Drawn from the signs' pages (<see cref="SignSheet"/>): its pieces go there when it is drawn first.</summary>
    internal bool OnSheet;
    bool moved;
    int sheet;          // the sheet its pieces went to
    /// <summary>The signs' pages were begun anew since its pieces went there: they go to the new ones when it is drawn next.</summary>
    bool Stale => moved && sheet != SignSheet.Edition;
    /// <summary>It has a whole image as a piece whose size the movie does not tell, only the texture.</summary>
    internal bool NeedsTexture;
    /// <summary>Whether the symbol had a child the picture was to show.</summary>
    internal bool Took;
    /// <summary>The outlines of its clips as meshes, while there are any.</summary>
    internal ClipShapes Shapes;
    bool? outlined;
    /// <summary>Its clips have outlines that could be drawn as meshes, and those are not there.</summary>
    internal bool LacksShapes => Shapes == null && !ClipShapes.Off && (outlined ??= Moving().Any(static quads => quads.Any(static q => ClipShapes.Takes(q))));

    internal void TakeTextures(Func<string, Texture2D> page)
    {
        Ready = true;
        int kept = 0;
        for (int i = 0; i < Quads.Count; i++)
        {
            var q = Quads[i];
            if (!Take(ref q, page)) { Left.Add("no bitmap"); Drop(kept); continue; }
            Quads[kept++] = q;
        }
        if (kept < Quads.Count) Quads.RemoveRange(kept, Quads.Count - kept);
        foreach (var quads in Moving())
            for (int i = 0; i < quads.Length; i++)
                if (!Take(ref quads[i], page)) { Left.Add("no bitmap"); quads[i].Mul = default; }
    }

    // a piece that lies in the signs' pages already needs no atlas
    bool Take(ref PictureQuad q, Func<string, Texture2D> page) =>
        q.Tex != null || q.File == null || OnSheet && ToSheet(ref q, true) || (q.Tex = page(q.File)) != null;

    /// <summary>The atlases <see cref="TakeTextures"/> would ask for.</summary>
    internal List<string> FilesToTake()
    {
        var files = new List<string>();
        foreach (var q in AllQuads())
            if (q.Tex == null && !string.IsNullOrEmpty(q.File) && !files.Contains(q.File) && !(OnSheet && q.Outline == null && SignSheet.Holds(q.Src, q.File))) files.Add(q.File);
        return files;
    }

    /// <summary>Takes the pieces of a walk, with no room for more: most pictures have one, and a list begins with room for four.</summary>
    internal void Take(List<PictureQuad> pieces)
    {
        Quads.Capacity = Quads.Count + pieces.Count;
        Quads.AddRange(pieces);
        Texts.TrimExcess();
    }

    /// <summary>It shows what <paramref name="o"/> shows, both without textures yet. One that plays is taken for another.</summary>
    internal bool Same(NativePicture o)
    {
        if (Loops != null || o.Loops != null || Ready || o.Ready || Quads.Count != o.Quads.Count || Texts.Count != o.Texts.Count || Left.Count + o.Left.Count > 0
            || Cut != o.Cut || OnSheet != o.OnSheet || NeedsTexture != o.NeedsTexture || Took != o.Took) return false;
        for (int i = 0; i < Quads.Count; i++) if (!Quads[i].Same(o.Quads[i])) return false;
        for (int i = 0; i < Texts.Count; i++) if (!Texts[i].Equals(o.Texts[i])) return false;
        return true;
    }

    void Drop(int at)
    {
        if (Loops != null) foreach (var l in Loops) if (l.At > at) l.At--;
    }

    IEnumerable<PictureQuad[]> Moving() => Loops == null ? [] : Loops.SelectMany(l => l.Runs).Select(r => r.Quads);
    /// <summary>Every piece, those of the clips that play included.</summary>
    internal IEnumerable<PictureQuad> AllQuads() => Loops == null ? Quads : Quads.Concat(Moving().SelectMany(q => q));

    /// <summary>Holds no texture until it is asked for again (<see cref="TakeTextures"/>).</summary>
    internal void LetGoTextures()
    {
        Ready = moved = false;
        Shapes?.LetGo();
        for (int i = 0; i < Quads.Count; i++)
        {
            var q = Quads[i];
            Release(ref q);
            Quads[i] = q;
        }
        foreach (var quads in Moving())
            for (int i = 0; i < quads.Length; i++) Release(ref quads[i]);
    }

    static void Release(ref PictureQuad q)
    {
        q.Tex = null;
        if (q.Paged) q.Src.Position = q.Origin;
        (q.Origin, q.Paged) = (default, false);
    }

    /// <summary>The quads as they are drawn, in the signs' pages when the picture is drawn from there: for who draws them on their own.</summary>
    internal List<PictureQuad> Drawn
    {
        get
        {
            if (OnSheet) ToSheet();
            return Quads;
        }
    }

    /// <summary>Its pieces go to the signs' pages, when it is drawn from there.</summary>
    internal void ToSheet()
    {
        if (!OnSheet || !Ready || moved && !Stale) return;
        (moved, sheet) = (true, SignSheet.Edition);
        for (int i = 0; i < Quads.Count; i++)
        {
            var q = Quads[i];
            if (!Again(ref q)) ToSheet(ref q, false);
            Quads[i] = q;
        }
        foreach (var quads in Moving())
            for (int i = 0; i < quads.Length; i++) if (!Again(ref quads[i])) ToSheet(ref quads[i], false);
    }

    // a piece in a page is copied on from there: its atlas may be gone
    static bool Again(ref PictureQuad q)
    {
        if (!q.Paged) return false;
        var place = new Rect2(q.Origin, q.Src.Size);
        if (SignSheet.Take(q.Tex, place, q.File, (Vector2I)(q.Src.Position - q.Origin).Round()) is not { Page: { } page } slot) return true;
        (q.Tex, q.Src.Position) = (page, q.Origin + slot.Shift);
        return true;
    }

    // with held only when the piece lies there already
    static bool ToSheet(ref PictureQuad q, bool held)
    {
        if (q.Paged || q.Tex == null && !held || q.Outline != null || string.IsNullOrEmpty(q.File)) return false;
        if ((held ? SignSheet.Held(q.Src, q.File) : SignSheet.Take(q.Tex, q.Src, q.File)) is not { Page: { } page } slot) return false;
        q.Tex = page;
        (q.Origin, q.Paged) = (q.Src.Position, true);
        q.Src.Position += slot.Shift;
        return true;
    }

    public bool HasAdd
    {
        get
        {
            foreach (var q in Quads) if (q.Add) return true;
            foreach (var quads in Moving()) foreach (var q in quads) if (q.Add) return true;
            return false;
        }
    }

    /// <summary>Whether a colour offset is in it: its canvas needs <see cref="NativeTint"/>.</summary>
    internal bool HasTint
    {
        get
        {
            foreach (var quads in Moving()) foreach (var q in quads) if (q.Tinted) return true;
            foreach (var q in Quads) if (q.Tinted) return true;
            return false;
        }
    }

    public Rect2 Bounds
    {
        get
        {
            Rect2 r = default;
            bool any = false;
            foreach (var q in Quads)
            {
                var d = q.Turned ? q.Xf * q.Dst : q.Dst;
                r = any ? r.Merge(d) : d;
                any = true;
            }
            return r;
        }
    }

    static readonly Color[] fill = new Color[1];
    /// <summary>For the checks: what was listed for playing clips so far, and how many outlines were drawn by themselves.</summary>
    internal static int Listed, Alone;

    /// <summary>Issues the quads of one blend mode into <paramref name="ci"/>, moved by <paramref name="at"/>.</summary>
    public void Draw(Rid ci, Vector2 at, Color modulate, bool add = false)
    {
        if (OnSheet) ToSheet();
        foreach (var q in Quads) if (q.Add == add) Issue(ci, q, at, modulate);
    }

    /// <summary>Issues the quads from <paramref name="from"/> on that share one blend mode, whichever it is, and gives the first one of the
    /// other: a canvas with an item for each such run keeps the order of a picture whose lights lie between its pieces.</summary>
    internal int DrawRun(Rid ci, int from)
    {
        if (OnSheet) ToSheet();
        int i = from;
        for (; i < Quads.Count && Quads[i].Add == Quads[from].Add; i++) Issue(ci, Quads[i], Vector2.Zero, Colors.White);
        return i;
    }

    /// <summary>One piece alone, for a canvas that draws another one of them itself.</summary>
    internal void DrawPiece(Rid ci, int i)
    {
        if (OnSheet) ToSheet();
        Issue(ci, Quads[i], Vector2.Zero, Colors.White);
    }

    static void Issue(Rid ci, in PictureQuad q, Vector2 at, Color modulate)
    {
        var color = q.Mul * modulate;
        if (color.A <= 0) return;
        if (q.Tinted) color = NativeTint.Pack(color, q.Plus);
        var dst = q.Dst;
        if (q.Outline != null)
        {
            Alone++;
            fill[0] = color;
            RenderingServer.CanvasItemAddSetTransform(ci, new Transform2D(0, at));
            if (q.Uvs != null) RenderingServer.CanvasItemAddPolygon(ci, q.Outline, fill, q.Uvs, q.Tex.GetRid());
            else RenderingServer.CanvasItemAddPolygon(ci, q.Outline, fill);
            RenderingServer.CanvasItemAddSetTransform(ci, Transform2D.Identity);
            return;
        }
        if (q.Turned) RenderingServer.CanvasItemAddSetTransform(ci, new Transform2D(q.Xf.X, q.Xf.Y, q.Xf.Origin + at));
        else dst.Position += at;
        if (q.Tex != null) q.Tex.DrawRectRegion(ci, dst, q.Src, color);
        else RenderingServer.CanvasItemAddRect(ci, dst, color, false);
        if (q.Turned) RenderingServer.CanvasItemAddSetTransform(ci, Transform2D.Identity);
    }

    /// <summary>Draws the picture with its clips playing: all their frames are issued now, the renderer shows the one whose time it is.
    /// <paramref name="start"/> is the second they begin at; with <paramref name="still"/> they stand at that frame instead.</summary>
    public void Play(Rid ci, Vector2 at, double fps, double start, bool add = false, int still = -1) => Play(ci, at, fps, start, add, still, null);

    /// <summary>With the meshes the caller holds.</summary>
    internal void Play(Rid ci, Vector2 at, double fps, double start, bool add, int still, ClipShapes shapes)
    {
        if (OnSheet) ToSheet();
        int next = 0;
        for (int i = 0; i <= Quads.Count; i++)
        {
            for (; Loops != null && next < Loops.Count && Loops[next].At == i; next++) Play(ci, Loops[next], at, fps, start, add, still, shapes);
            if (i < Quads.Count && Quads[i].Add == add) Issue(ci, Quads[i], at, Colors.White);
        }
    }

    /// <summary>As <see cref="Play(Rid, Vector2, double, double, bool, int)"/>, with what adds its colours in its place between the rest:
    /// <paramref name="item"/> gives the item to draw in from now on, for the pieces that add their colours or for the others.</summary>
    public void PlayInOrder(Func<bool, Rid> item, Vector2 at, double fps, double start, int still = -1) => PlayInOrder(item, at, fps, start, still, null);

    internal void PlayInOrder(Func<bool, Rid> item, Vector2 at, double fps, double start, int still, ClipShapes shapes)
    {
        if (OnSheet) ToSheet();
        int next = 0;
        for (int i = 0; i <= Quads.Count; i++)
        {
            for (; Loops != null && next < Loops.Count && Loops[next].At == i; next++)
                for (int step = 0, steps = Steps(Loops[next]); step < steps; step++) Play(item(step % 2 == 1), Loops[next], at, fps, start, step % 2 == 1, still, shapes, step);
            if (i < Quads.Count) Issue(item(Quads[i].Add), Quads[i], at, Colors.White);
        }
    }

    /// <summary>How many times the pieces of a frame of the clip change between adding their colours and not, the first that do not.</summary>
    static int Steps(PictureLoop loop)
    {
        int most = 0;
        foreach (var run in loop.Runs)
        {
            int step = 0;
            foreach (var q in run.Quads) if (q.Add != (step % 2 == 1)) step++;
            most = Math.Max(most, step);
        }
        return most + 1;
    }

    static void Play(Rid ci, PictureLoop loop, Vector2 at, double fps, double start, bool add, int still, ClipShapes shapes, int only = -1)
    {
        bool sliced = false;
        foreach (var (from, to, quads) in loop.Runs)
        {
            if (still >= 0 && (still % loop.Frames < from || still % loop.Frames >= to)) continue;
            bool begun = still >= 0;
            int step = 0, group = 0;
            var meshes = shapes?[quads];
            for (int i = 0; i < quads.Length; i++)
            {
                ref readonly var q = ref quads[i];
                ClipShapes.Group mesh = default;
                if (meshes != null && group < meshes.Length && meshes[group].From == i)
                {
                    mesh = meshes[group++];
                    i += mesh.Count - 1;
                }
                if (q.Add != (step % 2 == 1)) step++;
                if (q.Add != add || only >= 0 && step != only) continue;
                if (!begun) RenderingServer.CanvasItemAddAnimationSlice(ci, loop.Frames / fps, from / fps, to / fps, start);
                sliced |= !begun;
                begun = true;
                Listed++;
                if (mesh.Count == 0) Issue(ci, q, at, Colors.White);
                else if (q.Mul.A > 0) RenderingServer.CanvasItemAddMesh(ci, mesh.Mesh, new Transform2D(0, at), q.Mul, q.Uvs == null ? default : q.Tex.GetRid());
            }
        }
        if (sliced) RenderingServer.CanvasItemAddAnimationSlice(ci, 1, 0, 1);      // what follows shows all the time
    }

    public void Draw(Rid ci, Vector2 at) => Draw(ci, at, Colors.White);
}

/// <summary>Makes <see cref="NativePicture"/>s from the layouts <see cref="NativeArt"/> finds symbols in, and keeps them. One thread at a
/// time: a window's pictures can be flattened on a worker (<see cref="Prepare"/>) before the main thread has any use for them.</summary>
public sealed partial class NativePictures
{
    /// <summary>The shapes that mask playing clips, as pieces (<see cref="MaskShape"/>).</summary>
    readonly Dictionary<LayoutSymbol, Vector2[][]> maskPieces = new();

    readonly NativeArt art;
    readonly string movie;
    /// <summary>The data is the global client's.</summary>
    public bool Global => Ms2.Ui.LobbyFeatures.RegionOf(art.Assets.Packs) == 2;
    readonly Dictionary<(string Symbol, int Frame, Transform2D Place, int Nested, string Part, string Within, int Outer), NativePicture> cache = new(), whole = new();
    readonly List<PictureQuad> pieces = new();      // the ones of the picture being flattened

    public NativePictures(NativeArt art, string movie) { this.art = art; this.movie = movie; }

    /// <summary>The symbol's frame placed by <paramref name="place"/>; an empty picture when the data has no such symbol.
    /// <paramref name="nested"/> is the frame of the clips inside it (they loop on their own).</summary>
    public NativePicture Get(string symbol, int frame, Transform2D place, int nested = 0) => Get(symbol, frame, place, nested, "", null);

    /// <summary>For <see cref="Part"/>'s nested: the clips inside play.</summary>
    public const int Plays = Walker.Plays;

    /// <summary>The symbol with every clip in it playing, itself included, as a movie without frame scripts does
    /// (<see cref="NativePicture.Play"/> draws it).</summary>
    public NativePicture Playing(string symbol, Transform2D place) => Get(symbol, 0, place, Walker.Plays, "", null);

    /// <summary>Some of the symbol's own children only: those <paramref name="keep"/> takes by instance name and class
    /// (<paramref name="part"/> names the choice, for the cache). With <paramref name="within"/> the choice and the frame are
    /// those of that child, drawn where the symbol has it and through the symbol's grid. <paramref name="from"/> and
    /// <paramref name="to"/> take the children of these depths only: what lies under or over something the window draws itself.
    /// <paramref name="nested"/> is the frame of the clips inside, as in Get; <paramref name="outer"/> is the symbol's own frame
    /// while <paramref name="frame"/> is the child's.</summary>
    public NativePicture Part(string symbol, string part, Func<string, string, bool> keep, int frame, Transform2D place, string within = null,
        int from = int.MinValue, int to = int.MaxValue, int outer = 0, int nested = 0) =>
        Get(symbol, frame, place, nested, part, keep, within, from, to, outer);

    NativePicture Get(string symbol, int frame, Transform2D place, int nested, string part, Func<string, string, bool> keep, string within = null,
        int from = int.MinValue, int to = int.MaxValue, int outer = 0)
    {
        var key = (symbol, frame, place, nested, part, within, outer);
        if (!cache.TryGetValue(key, out var p))
        {
            if (preparing && whole.TryGetValue(key, out p)) return p;
            p = Flatten(symbol, frame, place, nested, keep, within, from, to, null, outer);
            if (!preparing)
            {
                Late.Add(symbol);
                if (!named.Contains((symbol, frame, part, within ?? ""))) InFrame.Add($"{movie}: {symbol} {frame}{(part.Length > 0 ? " " + part : "")}");
            }
            else if (p.NeedsTexture) return whole[key] = p;      // the main thread flattens it when it is first drawn
            else named.Add((symbol, frame, part, within ?? ""));
            cache[key] = p;
        }
        Textured(p);
        if (p.Left.Count > 0) Fail(symbol + ": " + p.Left[0]);
        return p;
    }

    void Textured(NativePicture p)
    {
        if (preparing) return;
        if (!p.Ready) p.TakeTextures(Page);
    }

    /// <summary>The first thing the window needs that the player's UI packs do not have, null when nothing was missed so far. A
    /// window with such a gap is not shown: the movie's own window opens instead.</summary>
    public string Broken { get; private set; }
    public void Fail(string what) => Broken ??= what;

    /// <summary>The pictures are drawn from the signs' pages (<see cref="SignSheet"/>), not from their atlases.</summary>
    internal void DrawFromSheet()
    {
        onSheet = true;
        foreach (var p in AllPictures()) p.OnSheet = true;
    }
    bool onSheet;

    bool preparing;
    /// <summary>A part that stays on the screen: its buttons run through their frames in the middle of play.</summary>
    internal bool EveryFrame;
    // what Prepare was asked for, in any size: another size is the same pieces of the same atlases at other places
    readonly HashSet<(string Symbol, int Frame, string Part, string Within)> named = new();
    /// <summary>The symbols flattened when they were drawn, not by <see cref="Prepare"/>.</summary>
    public readonly List<string> Late = new();
    /// <summary>The pictures made so far (for the scene test).</summary>
    internal IEnumerable<(string Name, NativePicture Picture)> Made =>
        cache.Select(p => ($"{p.Key.Symbol} {p.Key.Frame} {p.Key.Place} {p.Key.Nested} {p.Key.Part} {p.Key.Within} {p.Key.Outer}", p.Value));

    /// <summary>One of them has a whole image as a piece (<see cref="NativePicture.NeedsTexture"/>): it is made again when it is first drawn.</summary>
    internal bool AnyWhole => whole.Count > 0;
    /// <summary>How many of them there are, without making their names.</summary>
    public int MadeCount => cache.Count;

    /// <summary>Runs <paramref name="ask"/>, which asks for the pictures a window will draw, without making a texture.</summary>
    public void Prepare(Action<NativePictures> ask)
    {
        preparing = true;
        try
        {
            ask(this);
            ask(this);      // finds every picture made: a release build compiles the finding here too, not at the first open
        }
        finally { preparing = false; art.Assets.SymbolsRead(); }
    }

    // pages no picture tells of: those of images in texts, and of the whole images only the main thread can flatten (NeedsTexture)
    readonly List<string> besides = new();

    void ReadsAhead(string file)
    {
        if (!string.IsNullOrEmpty(file) && !besides.Contains(file)) besides.Add(file);
    }

    /// <summary>An image that stands in the window's texts (an IMG tag's name, <see cref="TextNode.BoxOf"/>): its page is read ahead
    /// with those of the pictures, not by the main thread at the first text that shows it.</summary>
    public void InText(string name)
    {
        if (art.Assets.ExportedImageRegion(movie, movie, name) is (var file, _)) ReadsAhead(file);
    }

    /// <summary>The atlas files the pictures made so far lie in, those of whole images, and those of the images in texts.</summary>
    public List<string> AtlasFiles()
    {
        var files = new List<string>(besides);
        foreach (var p in AllPictures())
            foreach (var q in p.AllQuads())
                if (!string.IsNullOrEmpty(q.File) && !files.Contains(q.File)) files.Add(q.File);
        return files;
    }

    IEnumerable<NativePicture> AllPictures() =>
        cache.Values.Concat(StretchedPictures()).Concat(MadeLater()).Concat(sweeps.Values.Concat(tracks.Values).SelectMany(s => s.Parts.Where(q => q.Pictures != null).SelectMany(q => q.Pictures)));

    /// <summary>The files of the pages the pictures hold now.</summary>
    internal List<string> HeldFiles() => pages.Keys.ToList();

    /// <summary>Lets go of every page: the pictures stay flattened and take their pages again when they are asked for. A page
    /// something else draws stays loaded (<see cref="UiAssets.Atlas"/> shares it).</summary>
    internal void LetGoPages()
    {
        foreach (var p in AllPictures()) p.LetGoTextures();
        pages.Clear();
    }

    // the pages the pictures lie in; a picture keeps its page's texture as long as this one does
    readonly Dictionary<string, Texture2D> pages = new();
    /// <summary>The sizes of the pages, from the layouts: a worker has no texture to ask.</summary>
    internal IReadOnlyDictionary<string, Vector2> PageSizes => sizes;
    readonly Dictionary<string, Vector2> sizes = new();
    Vector2 SizeOf(Texture2D tex, string file) => tex?.GetSize() ?? (sizes.TryGetValue(file, out var size) ? size : default);

    /// <summary>The atlases a worker was asked to read for these pictures and that were not let go since.</summary>
    internal readonly HashSet<string> Ahead = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>What frames did themselves because nobody had asked a worker for it: "movie: symbol frame part" of the pictures they
    /// flattened (not of another size of one that was asked for), "movie: file" of the atlases they took and so read, unless something else drew from those at that moment. The checks.</summary>
    internal static readonly HashSet<string> InFrame = new(StringComparer.OrdinalIgnoreCase);

    Texture2D Page(string file)
    {
        if (pages.TryGetValue(file, out var t)) return t;
        if (!Ahead.Contains(file)) InFrame.Add(movie + ": " + file);
        t = art.Assets.Atlas(file);
        if (t != null) pages[file] = t;
        return t;
    }

    /// <summary>Takes a page before a picture asks for it.</summary>
    internal void TakePage(string file) => Page(file);

    /// <summary>How many times a symbol was walked into a picture so far (for the cost check).</summary>
    internal int Flattened { get; private set; }

    NativePicture Flatten(string symbol, int frame, Transform2D place, int nested, Func<string, string, bool> keep, string within, int from, int to,
        Vector2? fit = null, int outer = 0)
    {
        var p = new NativePicture { OnSheet = onSheet };
        if (Found(symbol) is { } f)
            Walk(new Walker { Owner = this, To = p, Nested = nested, Keep = keep, Within = within, From = from, UpTo = to, Frame = frame, Fit = fit }, f.Scope, f.Id, within == null ? frame : outer, place);
        else p.Left.Add("no symbol " + symbol);
        return p;
    }

    /// <summary>Walks the symbol into the walker's picture, whose list is then as long as its pieces.
    /// <paramref name="own"/> is the scale the symbol's grid works by, <paramref name="place"/>'s when null.</summary>
    void Walk(Walker w, UiScope scope, int id, int frame, Transform2D place, Transform2D? own = null, Grid grid = null)
    {
        Flattened++;
        pieces.Clear();
        if (w.Nested != Walker.Plays || !w.Loop(scope, id, place, own ?? place, Colors.White, false, grid, null, 0))
            w.Symbol(scope, id, frame, place, own ?? place, Colors.White, false, grid, null, 0);
        w.To.Take(pieces);
    }

    /// <summary>A picture that is one image of the packs.</summary>
    void Walk(Walker w, string file, Rect2 region)
    {
        Flattened++;
        pieces.Clear();
        w.Image(file, region);
        w.To.Take(pieces);
    }

    LayoutSymbol Read(string symbol) => Found(symbol) is { } f ? f.Scope.Read(f.Id) : null;
    static string ClassOf(UiScope scope, LayoutSymbol.Child k) => k.Class ?? (k.Id < 0 ? null : scope.Read(k.Id)?.Class);

    readonly Dictionary<string, (UiScope Scope, int Id)?> found = new();
    (UiScope Scope, int Id)? Found(string symbol) => found.TryGetValue(symbol, out var f) ? f : found[symbol] = art.Find(movie, symbol);
    readonly Dictionary<string, (UiScope Scope, int Id)?> classes = new();
    (UiScope Scope, int Id)? FoundClass(string cls) => cls == null ? null : classes.TryGetValue(cls, out var f) ? f : classes[cls] = art.FindClass(movie, cls);

    public NativePicture Get(string symbol, int frame = 0) => Get(symbol, frame, Transform2D.Identity);

    /// <summary>Where the symbol's first frame has a child, null when it has none of that name.</summary>
    public Vector2? PlaceOf(string symbol, string child) => TransformOf(symbol, child)?.Origin;

    /// <summary>The depth of a child in the symbol's first frame, null when it has none of that name.</summary>
    public int? DepthOf(string symbol, string child)
    {
        foreach (var k in Read(symbol)?.Children ?? [])
            if (k.Name == child && k.First == 0) return k.Depth;
        return null;
    }

    /// <summary>How the symbol's first frame places a child, null when it has none of that name.</summary>
    public Transform2D? TransformOf(string symbol, string child)
    {
        foreach (var k in Read(symbol)?.Children ?? [])
            if (k.Name == child && k.First == 0) return NativeArt.Matrix(k.Place);
        return null;
    }

    /// <summary>How a frame of the symbol (from 0) places a child, null when that frame has none of that name.</summary>
    public Transform2D? TransformAt(string symbol, string child, int frame) => PlaceAt(symbol, child, frame)?.At;

    /// <summary>How a frame of the symbol (from 0) places a child and how much of it shows (0 to 1), null when that frame has none of
    /// that name. Of several with one name, or with none (null), <paramref name="index"/> counts from the bottom.</summary>
    public (Transform2D At, float Alpha)? PlaceAt(string symbol, string child, int frame, int index = 0)
    {
        foreach (var k in Read(symbol)?.Children ?? [])
        {
            if (k.Name != child || k.First > frame || k.Last < frame || index-- > 0) continue;
            var (xf, alpha, visible) = (k.Place, k.Color.MulA, k.Visible);
            foreach (var mv in k.Moves)
            {
                if (mv.Frame > frame) break;
                if (mv.Place is { } to) xf = to;
                if (mv.Color is { } color) alpha = color.MulA;
                if (mv.Visible is { } shown) visible = shown;
            }
            return (NativeArt.Matrix(xf), visible ? alpha : 0);
        }
        return null;
    }

    /// <summary>The outline of the first shape that masks other children of the symbol, in the symbol's coordinates; null without one.
    /// A mask that is a sprite (a fill's sliding box) does not count.</summary>
    public Vector2[] MaskOf(string symbol)
    {
        if (Found(symbol) is not { } f) return null;
        foreach (var k in f.Scope.Read(f.Id)?.Children ?? [])
        {
            if (k.Clip < 0 || k.Id < 0 || f.Scope.Read(k.Id) is not { Kind: LayoutSymbol.Kinds.Shape, Paths.Length: > 0 } mask) continue;
            var pts = Points(mask.Paths[0]);
            var xf = NativeArt.Matrix(k.Place);
            for (int i = 0; i < pts.Length; i++) pts[i] = xf * pts[i];
            return pts;
        }
        return null;
    }

    /// <summary>The colour a frame of the symbol (from 0) gives a child, null when that frame has none of that name.</summary>
    public Color? ColorAt(string symbol, string child, int frame)
    {
        if (Read(symbol) is not { } sym) return null;
        foreach (var k in sym.Children)
        {
            if (k.Name != child || k.First > frame || k.Last < frame) continue;
            var color = k.Color;
            foreach (var mv in k.Moves)
                if (mv.Frame <= frame && mv.Color is { } to) color = to;
            return NativeArt.Mul(color);
        }
        return null;
    }

    /// <summary>The colour the symbol gives its first child that is a <paramref name="cls"/>, null when it has none.</summary>
    public Color? ColorOf(string symbol, string cls)
    {
        if (Found(symbol) is { } f)
            foreach (var k in f.Scope.Read(f.Id)?.Children ?? [])
                if (ClassOf(f.Scope, k) == cls) return NativeArt.Mul(k.Color);
        return null;
    }

    /// <summary>The symbol's own box, null when the data has no such symbol.</summary>
    public Rect2? BoundsOf(string symbol) => Read(symbol) is { } s ? NativeArt.Box(s.Bounds) : null;

    /// <summary>The box of what the symbol has in its first frame, which is the size a movie finds as it comes: what is still
    /// transparent counts, what comes later does not. Empty when it has nothing or there is no such symbol.</summary>
    public Rect2 BoxAtFirst(string symbol) => Found(symbol) is { } f ? AtFirst(f.Scope, f.Id) : default;

    static Rect2 AtFirst(UiScope scope, int id)
    {
        if (scope.Read(id) is not { } s) return default;
        if (s.Children is not { Length: > 0 }) return NativeArt.Box(s.Bounds);
        Rect2 all = default;
        foreach (var k in s.Children)
        {
            if (k.First != 0 || k.Id < 0) continue;
            var box = NativeArt.Matrix(k.Place) * AtFirst(scope, k.Id);
            if (!box.HasArea()) continue;
            all = all.HasArea() ? all.Merge(box) : box;
        }
        return all;
    }

    /// <summary>The middle cell of the symbol's scale-9 grid, null without one.</summary>
    public Rect2? GridOf(string symbol) => NativeArt.Box(Read(symbol)?.Scale9) is var g && g.HasArea() ? g : null;

    /// <summary>The box a child of the symbol's first frame takes, null when it has none of that name.</summary>
    public Rect2? BoundsOf(string symbol, string child)
    {
        if (Found(symbol) is { } f)
            foreach (var k in f.Scope.Read(f.Id)?.Children ?? [])
                if (k.Name == child && k.First == 0 && (k.Id >= 0 ? (f.Scope, k.Id) : FoundClass(k.Class)) is { } c)   // a child of the shared library has only its class
                    return NativeArt.Matrix(k.Place) * NativeArt.Box(c.Item1.Read(c.Item2)?.Bounds);
        return null;
    }

    /// <summary>The number of frames of a child of the symbol's first frame, 0 when it has none of that name. A child without a class
    /// of its own can only be reached this way.</summary>
    public int FramesOf(string symbol, string child)
    {
        if (Found(symbol) is { } f)
            foreach (var k in f.Scope.Read(f.Id)?.Children ?? [])
                if (k.Name == child && k.First == 0) return k.Id < 0 ? Timeline(k.Class).Frames : f.Scope.Read(k.Id)?.Frames ?? 1;
        return 0;
    }

    /// <summary>The class of a named child, null when it has none: the number in a generated name differs between the data sets.</summary>
    public string ClassOf(string symbol, string child)
    {
        if (Found(symbol) is { } f)
            foreach (var k in f.Scope.Read(f.Id)?.Children ?? [])
                if (k.Name == child && ClassOf(f.Scope, k) is { } c) return c;
        return null;
    }

    /// <summary>The colour matrix filter (4 rows of 5) on the child a part of <see cref="Tracks"/> was made from, null without one.</summary>
    internal float[] ColorMatrixOf(string symbol, NativeSweep.Part part)
    {
        if (Found(symbol) is not { } f) return null;
        foreach (var k in f.Scope.Read(f.Id)?.Children ?? [])
        {
            if (k.Depth != part.Depth || k.First != part.First || k.Filters is not System.Text.Json.Nodes.JsonArray filters) continue;
            foreach (var filter in filters)
                if (filter?["matrix"] is System.Text.Json.Nodes.JsonArray { Count: 20 } m)
                    return m.Select(static v => float.Parse(v.ToJsonString(), System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        }
        return null;
    }

    public bool Has(string symbol) => Found(symbol) != null;

    /// <summary>The classes of the movie's own symbols whose name begins so.</summary>
    public IEnumerable<string> ClassesOf(string prefix) => art.ClassesOf(movie, prefix);

    /// <summary>The shortest name of what a path leads to: whatever shows it has the same pictures.</summary>
    public string Short(string path) => Found(path) is { } f && f.Scope == art.OwnScope(movie) ? "#" + f.Id : path;

    /// <summary>The movie a symbol is defined in: an IMG tag's name in its texts is looked up there first.</summary>
    public string MovieOf(string symbol) => Found(symbol)?.Scope.MovieKey ?? movie;

    /// <summary>The movie the pictures are from.</summary>
    public string Movie => movie;

    /// <summary>A sprite with a scale-9 grid, whose corners keep their size.</summary>
    public bool HasGrid(string symbol) => Read(symbol)?.Scale9 is { } g && NativeArt.Box(g).HasArea();
    /// <summary>A text field.</summary>
    public bool IsText(string symbol) => Read(symbol)?.Kind == LayoutSymbol.Kinds.Text;
    /// <summary>A shape, nothing that has children.</summary>
    public bool IsShape(string symbol) => Read(symbol)?.Kind == LayoutSymbol.Kinds.Shape;
    /// <summary>The text field a symbol has at a depth from a frame on, at its own place, with the shadow it gets there.</summary>
    public PictureText FieldAt(string parent, int depth, int first)
    {
        if (Read($"{parent}/@{depth},{first}") is not { Kind: LayoutSymbol.Kinds.Text, Bounds: not null } text) return null;
        foreach (var k in Read(parent).Children)
            if (k.Depth == depth && k.First == first) return FieldOf(text, k.Name, k.Filters, Transform2D.Identity);
        return null;
    }
    static PictureText FieldOf(LayoutSymbol text, string name, System.Text.Json.Nodes.JsonNode filters, Transform2D at)
    {
        var tb = NativeArt.Box(text.Bounds);
        return new PictureText(name, at * tb, tb.Position, new Vector2(at.X.Length(), at.Y.Length()), new PaintStyle(text.Text, filters), (string)text.Text?["initial"] ?? "")
        {
            Turned = at.X.Y != 0 || at.Y.X != 0 ? (tb, at) : null,
            Margins = new Vector2(UiBuilder.F(text.Text?["leftMargin"], 0), UiBuilder.F(text.Text?["rightMargin"], 0)),
        };
    }

    /// <summary>One of its children is a mask.</summary>
    public bool HasMask(string symbol)
    {
        foreach (var k in Read(symbol)?.Children ?? []) if (k.Clip >= 0) return true;
        return false;
    }

    /// <summary>A clip that shows a picture of its own in each of many frames.</summary>
    public bool IsBook(string symbol)
    {
        if (Read(symbol) is not { Children.Length: > 24 } sym) return false;
        foreach (var k in sym.Children)
            if (!string.IsNullOrEmpty(k.Name) || k.Clip >= 0 || k.Moves.Length > 0 || k.First != k.Last && k.Last - k.First > 8) return false;
        return true;
    }

    /// <summary>The frame rate of the window's own movie: everything on its stage runs at it.</summary>
    public double Rate => art.Fps(movie);

    /// <summary>The rate a symbol plays at in this movie (<see cref="NativeArt.Fps"/>).</summary>
    public double Fps(string symbol) => art.Fps(movie, symbol);

    /// <summary>The frame of a label, 0 when the symbol has none of that name.</summary>
    public int FrameOf(string symbol, string label) => Timeline(symbol).Labels.TryGetValue(label, out int f) ? f : 0;

    const int MaxStretched = 128;
    int stretchedCount;
    readonly Dictionary<string, Stretched> stretched = new();     // by symbol, the last made first

    /// <summary>A symbol at one size. By the symbol's name alone, so that the release build holds the dictionary's code.</summary>
    sealed record Stretched(string Part, int Frame, float W, float H, NativePicture Picture, Stretched Next);

    IEnumerable<NativePicture> StretchedPictures()
    {
        foreach (var last in stretched.Values)
            for (var s = last; s != null; s = s.Next) yield return s.Picture;
    }

    /// <summary>The symbol stretched to a size, its grid's corners kept: a box whose size follows its content. The last sizes stay
    /// made. <paramref name="keep"/> as in <see cref="Part"/>, <paramref name="frame"/> the symbol's own.</summary>
    public NativePicture Stretch(string symbol, float w, float h, string part = "", Func<string, string, bool> keep = null, int frame = 0)
    {
        stretched.TryGetValue(symbol, out var last);
        NativePicture p = null;
        for (var s = last; s != null && p == null; s = s.Next) if (s.W == w && s.H == h && s.Frame == -1 - frame && s.Part == part) p = s.Picture;
        if (p == null)
        {
            if (stretchedCount >= MaxStretched) { stretched.Clear(); stretchedCount = 0; last = null; }
            var natural = NativeArt.Box(Read(symbol)?.Bounds) is var b && b.Size.X > 0 && b.Size.Y > 0 ? b.Size : new Vector2(w, h);
            p = Flatten(symbol, frame, new Transform2D(new Vector2(w / natural.X, 0), new Vector2(0, h / natural.Y), Vector2.Zero), 0, keep, null, int.MinValue, int.MaxValue);
            stretched[symbol] = new Stretched(part, -1 - frame, w, h, p, last);
            stretchedCount++;
        }
        Textured(p);
        if (p.Left.Count > 0) Fail(symbol + ": " + p.Left[0]);
        return p;
    }

    /// <summary>The class <paramref name="content"/> put into <paramref name="symbol"/>'s child <paramref name="child"/> and the symbol
    /// then made <paramref name="width"/> wide: the class is cut by the symbol's grid, whose reach is the class's own box, and keeps
    /// its height. In the symbol's own units, its place left out. The last widths stay made; null when the movies lack the class.</summary>
    public NativePicture Through(string symbol, string child, string content, float width)
    {
        if (Found(symbol) is not { } outer || Found(content) is not { } f) return null;
        stretched.TryGetValue(content, out var last);
        for (var s = last; s != null; s = s.Next)
            if (s.W == width && s.H == 0 && s.Part == symbol)
            {
                Textured(s.Picture);
                return s.Picture;
            }
        if (stretchedCount >= MaxStretched) { stretched.Clear(); stretchedCount = 0; last = null; }
        var inner = TransformOf(symbol, child) ?? Transform2D.Identity;
        var box = (inner * Get(content).Bounds).Abs();
        float sx = box.Size.X > 0.0001f ? width / box.Size.X : 1;
        var p = new NativePicture { OnSheet = onSheet };
        var walker = new Walker { Owner = this, To = p, Nested = Walker.Plays, From = int.MinValue, UpTo = int.MaxValue };
        if (NativeArt.Box(outer.Scope.Read(outer.Id)?.Scale9) is var g && g.HasArea())
            Walk(walker, f.Scope, f.Id, 0, inner, Transform2D.Identity, new Grid
            {
                Nine = new NineCtx { Grid = g, Bounds = box, Sx = sx, Sy = 1 },
                Outer = Transform2D.Identity,
                Shift = new Vector2(box.Position.X * (sx - 1), 0),
                Inner = inner,
            });
        else Walk(walker, f.Scope, f.Id, 0, new Transform2D(new Vector2(sx, 0), new Vector2(0, 1), Vector2.Zero) * inner);
        stretched[content] = new Stretched(symbol, 0, width, 0, p, last);
        stretchedCount++;
        Textured(p);
        if (p.Left.Count > 0) Fail(content + ": " + p.Left[0]);
        return p;
    }

    /// <summary>One child of the symbol's frame alone, made as large as <paramref name="size"/> through its own grid, from the
    /// picture's corner: what a window does that sets the child's width and height. The last sizes stay made.</summary>
    /// <param name="within">The child whose own child it is; it is then drawn where the symbol's first frame has that one.</param>
    public NativePicture Fitted(string symbol, string child, int frame, Vector2 size, string within = null)
    {
        stretched.TryGetValue(symbol, out var last);
        NativePicture p = null;
        for (var s = last; s != null && p == null; s = s.Next) if (s.W == size.X && s.H == size.Y && s.Frame == frame && s.Part == child) p = s.Picture;
        if (p == null)
        {
            if (stretchedCount >= MaxStretched) { stretched.Clear(); stretchedCount = 0; last = null; }
            p = Flatten(symbol, frame, Transform2D.Identity, 0, (n, _) => n == child, within, int.MinValue, int.MaxValue, size);
            stretched[symbol] = new Stretched(child, frame, size.X, size.Y, p, last);
            stretchedCount++;
        }
        Textured(p);
        if (p.Left.Count > 0) Fail(symbol + ": " + p.Left[0]);
        return p;
    }

    /// <summary>What of the pictures made so far could not be drawn.</summary>
    public IEnumerable<string> Missing => cache.SelectMany(p => p.Value.Left.Select(l => p.Key.Symbol + ": " + l)).Distinct();

    /// <summary>The parts asked of a symbol that has children, where no picture made so far took one of them: a name the symbol does not
    /// have (for the scene test).</summary>
    internal IEnumerable<string> Unknown => cache.Where(p => p.Key.Part != null && Read(p.Key.Symbol) is { Children.Length: > 0 })
        .GroupBy(p => (p.Key.Symbol, p.Key.Part, p.Key.Within)).Where(g => !g.Any(p => p.Value.Took)).Select(g => $"{g.Key.Symbol} {g.Key.Part} {g.Key.Within}".TrimEnd())
        .Concat(stretched.Where(p => Read(p.Key) is { Children.Length: > 0 }).SelectMany(p => Fits(p.Value).GroupBy(s => s.Part).Where(g => !g.Any(s => s.Picture.Took)).Select(g => p.Key + " " + g.Key)));

    // the pictures of one child alone
    static IEnumerable<Stretched> Fits(Stretched last)
    {
        for (var s = last; s != null; s = s.Next) if (s.Frame >= 0) yield return s;
    }

    /// <summary>The frames of a part's state: the label's, and the one its animation rests at.</summary>
    public sealed record StateSpan(int First, int End);
    readonly Dictionary<string, Dictionary<string, StateSpan>> states = new();

    /// <summary>The frames of a state of the symbol; a "selected_" state the symbol does not have is the plain one, any other its first frame.</summary>
    public StateSpan State(string symbol, string state)
    {
        if (!states.TryGetValue(symbol, out var spans)) states[symbol] = spans = new();
        if (spans.TryGetValue(state, out var span)) return span;
        var (labels, frames) = Timeline(symbol);
        if (labels.TryGetValue(state, out int first)) span = new(first, Math.Max(first, NativeArt.RestFrame(labels, frames, state)));
        else span = state.StartsWith("selected_") ? State(symbol, state["selected_".Length..]) : new(0, 0);
        return spans[state] = span;
    }

    /// <summary>A symbol without labels whose whole film is that state.</summary>
    public void PlaysAs(string symbol, string state)
    {
        if (!states.TryGetValue(symbol, out var spans)) states[symbol] = spans = new();
        spans[state] = new(0, Math.Max(0, Timeline(symbol).Frames - 1));
    }

    /// <summary>A clip without code on its frames: nothing stops it.</summary>
    public bool PlaysOn(string symbol) => Read(symbol) is { Frames: > 1, Stops: false };

    readonly Dictionary<string, (Dictionary<string, int> Labels, int Frames)> timelines = new();
    public (Dictionary<string, int> Labels, int Frames) Timeline(string symbol)
    {
        if (!timelines.TryGetValue(symbol, out var t)) timelines[symbol] = t = art.Timeline(movie, symbol);
        return t;
    }

    /// <summary>A shape's paths as rectangles in their colours and its fills' matrices, worked out once for every picture (of any
    /// window) that has the shape in it. A path that no rectangle draws has no box (<see cref="PictureQuad.Outline"/>).</summary>
    sealed class Filled
    {
        public (Color Color, Rect2? Box)[] Paths;
        public Transform2D[] Fills;

        static readonly ConditionalWeakTable<LayoutSymbol, Filled> made = new();
        public static Filled Of(LayoutSymbol shape) => made.GetValue(shape, static s => new Filled
        {
            Paths = Array.ConvertAll(s.Paths, static p => (UiBuilder.ParseColor(p.Fill, Colors.White), ShapeDraw.FillRect(Points(p)))),
            Fills = Array.ConvertAll(s.Fills, static f => new Transform2D(new Vector2(f.Place.A, f.Place.B) / 20f, new Vector2(f.Place.C, f.Place.D) / 20f,
                new Vector2(f.Place.X, f.Place.Y))),
        });
    }

    static Vector2[] Points(in LayoutSymbol.Path p)
    {
        var pts = new Vector2[p.Points.Length / 2];
        for (int i = 0; i < pts.Length; i++) pts[i] = new Vector2(p.Points[2 * i], p.Points[2 * i + 1]);
        return pts;
    }

    /// <summary>What a symbol's timeline does with one of its children, for a window that keeps the child in a layer of its own and
    /// moves that instead of drawing the symbol again.</summary>
    public sealed class Placed
    {
        readonly LayoutSymbol.Child kid;
        internal Placed(LayoutSymbol.Child kid) { this.kid = kid; Symbol = "#" + kid.Id; }
        /// <summary>The child's symbol, for <see cref="Get(string, int)"/>.</summary>
        public string Symbol { get; }
        public string Name => kid.Name;
        public bool Add => kid.Blend == 8;   // SWF blend mode 8: add
        /// <summary>Where a frame has the child, and how strong; a strength of 0 where it has none.</summary>
        public (Transform2D Place, float Alpha) At(int frame)
        {
            var (place, color, visible) = (kid.Place, kid.Color, kid.Visible);
            if (frame < kid.First || frame > kid.Last) return (NativeArt.Matrix(place), 0);
            foreach (var mv in kid.Moves)
            {
                if (mv.Frame > frame) break;
                if (mv.Place is { } to) place = to;
                if (mv.Color is { } c) color = c;
                if (mv.Visible is { } v) visible = v;
            }
            return (NativeArt.Matrix(place), visible ? NativeArt.Mul(color).A : 0);
        }
    }

    /// <summary>The children a symbol's timeline places by their id, from the back to the front.</summary>
    public Placed[] PlacedIn(string symbol)
    {
        if (Read(symbol) is { } sym) return sym.Children.Where(k => k.Id >= 0).Select(k => new Placed(k)).ToArray();
        Fail("no symbol " + symbol);
        return [];
    }

    /// <summary>A scale-9 sprite's grid at one placement: the placement's lengths stretch the grid, its turn stays outside.</summary>
    sealed class Grid
    {
        public NineCtx Nine;
        public Transform2D Outer;      // the grid sprite's turn and place, over the stretched size
        public Vector2 Shift;          // from the mapped point to the point the placement gives
        public Transform2D Inner = Transform2D.Identity;   // content to the grid sprite
        public Vector2 Point(float x, float y) => new Vector2(Nine.MapX(x), Nine.MapY(y)) + Shift;
        /// <summary>The points of an outline and those where it goes over a line of the grid: between two of them the grid stretches
        /// all alike, so the edges stay straight.</summary>
        public List<Vector2> Parted(Vector2[] points, int count)
        {
            var g = Nine.Grid;
            var all = new List<Vector2>(count + 8);
            Span<float> cuts = stackalloc float[4];
            for (int i = 0; i < count; i++)
            {
                Vector2 a = Inner * points[i], b = Inner * points[(i + 1) % count];
                cuts[0] = (g.Position.X - a.X) / (b.X - a.X);
                cuts[1] = (g.End.X - a.X) / (b.X - a.X);
                cuts[2] = (g.Position.Y - a.Y) / (b.Y - a.Y);
                cuts[3] = (g.End.Y - a.Y) / (b.Y - a.Y);
                cuts.Sort();
                all.Add(a);
                float last = 0;
                foreach (float t in cuts) if (t > last + 1e-4f && t < 1 - 1e-4f) { all.Add(a.Lerp(b, t)); last = t; }
            }
            return all;
        }
    }

    sealed class Walker
    {
        public NativePictures Owner;
        public NativePicture To;
        public int Nested;
        public Func<string, string, bool> Keep;
        /// <summary>The one child to draw, <see cref="Keep"/> and <see cref="Frame"/> are then its; null for the symbol itself.</summary>
        public string Within;
        /// <summary>The depths <see cref="Keep"/> chooses from.</summary>
        public int From, UpTo;
        public int Frame;
        /// <summary>The size the symbol's own children get instead of their placement; null leaves them where they are.</summary>
        public Vector2? Fit;
        /// <summary>A whole image has the size the movie tells: for a picture made where no texture may be read.</summary>
        public bool Told;
        bool grey, inLoop;
        Color plus = new(0, 0, 0, 0);
        /// <summary>The outlines of the mask over the children being walked, in a loop only: its pieces are cut to them one by one,
        /// because the pictures of a loop share their layer with others.</summary>
        Vector2[][] stencil;

        /// <summary><see cref="Nested"/>: the clips play on their own (<see cref="NativePicture.Loops"/>).</summary>
        public const int Plays = -1;

        // the mask of a playing clip mostly stands still: one set of points for all its frames
        LayoutSymbol lastMask;
        Transform2D lastMaskAt;
        Vector2[][] lastOutlines;

        // apart from the walk, whose every child would make the lambda's object
        Vector2[][] Outlines(LayoutSymbol shape, Transform2D at)
        {
            if (lastMask == shape && lastMaskAt == at) return lastOutlines;
            if (!Owner.maskPieces.TryGetValue(shape, out var pieces)) Owner.maskPieces[shape] = pieces = MaskShape.Pieces(Array.ConvertAll(shape.Paths, static path => Points(path)));
            (lastMask, lastMaskAt) = (shape, at);
            return lastOutlines = Array.ConvertAll(pieces, piece => Array.ConvertAll(piece, v => at * v));
        }

        /// <summary>Takes a clip that plays as a loop of the picture; false when it is none. The clips inside a loop step with it.</summary>
        public bool Loop(UiScope scope, int id, Transform2D xf, Transform2D own, Color mul, bool add, Grid grid, Rect2? clip, int depth)
        {
            if (scope.Read(id) is not { Kind: LayoutSymbol.Kinds.Sprite, Frames: > 1, Stops: false } sym) return false;
            int before = Owner.pieces.Count, texts = To.Texts.Count;
            var loop = new PictureLoop { At = before, Frames = sym.Frames };
            inLoop = true;
            foreach (int n in Steps(scope, sym))
            {
                Nested = n;
                Symbol(scope, id, n, xf, own, mul, add, grid, clip, depth);
                var shown = Owner.pieces.GetRange(before, Owner.pieces.Count - before).ToArray();
                Owner.pieces.RemoveRange(before, shown.Length);
                if (loop.Runs.Count > 0 && loop.Runs[^1] is var (from, _, last))
                {
                    To.Texts.RemoveRange(texts, To.Texts.Count - texts);
                    if (Same(last, shown)) { loop.Runs[^1] = (from, sym.Frames, last); continue; }
                    loop.Runs[^1] = (from, n, last);
                }
                else texts = To.Texts.Count;
                loop.Runs.Add((n, sym.Frames, shown));
            }
            inLoop = false;
            Nested = Plays;
            if (loop.Runs.Count == 1) Owner.pieces.AddRange(loop.Runs[0].Quads);      // nothing in it moves
            else (To.Loops ??= new()).Add(loop);
            return true;
        }

        static bool Same(PictureQuad[] a, PictureQuad[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (!a[i].Same(b[i])) return false;
            return true;
        }

        // the frames in which something of the clip may change: all of them when a clip in it plays too
        IEnumerable<int> Steps(UiScope scope, LayoutSymbol sym)
        {
            var steps = new SortedSet<int> { 0 };
            foreach (var c in sym.Children)
            {
                if (HoldsClips(scope, c, 0)) return Enumerable.Range(0, sym.Frames);
                steps.Add(c.First);
                if (c.Last < sym.Frames) steps.Add(c.Last + 1);
                foreach (var mv in c.Moves) steps.Add(mv.Frame);
            }
            return steps.Where(n => n >= 0 && n < sym.Frames);
        }

        bool HoldsClips(UiScope scope, LayoutSymbol.Child c, int depth)
        {
            int id = c.Id;
            if (id < 0)
            {
                if (Owner.FoundClass(c.Class) is not { } r) return false;
                (scope, id) = r;
            }
            return depth < MaxDepth && scope.Read(id) is { Kind: LayoutSymbol.Kinds.Sprite } sym
                && (sym.Frames > 1 && !sym.Stops || Array.Exists(sym.Children, k => HoldsClips(scope, k, depth + 1)));
        }

        /// <summary>Deeper than any symbol of the game's movies nests; a loop in broken data ends here.</summary>
        const int MaxDepth = 24;

        public void Symbol(UiScope scope, int id, int frame, Transform2D xf, Transform2D own, Color mul, bool add, Grid grid, Rect2? clip, int depth)
        {
            var sym = scope.Read(id);
            // an image a clip has for a child, asked for by itself
            if (sym == null && depth == 0 && scope.AtlasPiece(id) is { } image) Bitmap(null, image.File, image.Region, Transform2D.Identity, xf, mul, add, grid, clip);
            if (sym == null || depth > MaxDepth) return;
            if (NativeArt.Box(sym.Scale9) is var g && g.Size.X > 0 && g.Size.Y > 0)
            {
                var b = NativeArt.Box(sym.Bounds);
                // as in the view: a grid ends the reach of the grid around it, and maps by its sprite's own scale only
                grid = null;
                float sx = own.X.Length(), sy = own.Y.Length();
                if (Math.Abs(sx - 1) > 1e-4f || Math.Abs(sy - 1) > 1e-4f)
                    grid = new Grid
                    {
                        Nine = new NineCtx { Grid = g, Bounds = b, Sx = sx, Sy = sy },
                        Outer = new Transform2D(sx > 0 ? xf.X / sx : Vector2.Right, sy > 0 ? xf.Y / sy : Vector2.Down, xf.Origin),
                        Shift = b.Position * new Vector2(sx, sy) - b.Position,
                    };
            }
            switch (sym.Kind)
            {
                case LayoutSymbol.Kinds.Shape: Shape(sym, scope, xf, mul, add, grid, clip); break;
                case LayoutSymbol.Kinds.Sprite: Sprite(sym, scope, frame, xf, mul, add, grid, clip, depth); break;
                case LayoutSymbol.Kinds.Text when sym.Bounds != null: Field(sym, null, null, xf); break;      // a field asked for by its own path
            }
        }

        void Sprite(LayoutSymbol sym, UiScope scope, int frame, Transform2D xf, Color mul, bool add, Grid grid, Rect2? clip, int depth)
        {
            List<(int Until, Rect2 Rect)> masks = null;
            Vector2[][] outlines = null, outer = stencil;
            int outlined = -1;
            foreach (var c in sym.Children)
            {
                if (c.First > frame || c.Last < frame) continue;
                if (depth == 0 && Within != null && c.Name != Within) continue;
                if (depth == (Within == null ? 0 : 1))
                {
                    if (Keep != null && (c.Depth < From || c.Depth > UpTo || !Keep(c.Name, c.Class))) continue;
                    To.Took = true;
                }
                var placed = c.Place;
                var col = c.Color;
                bool visible = c.Visible, lights = c.Blend == 8, takes = c.Grey, before = grey;
                foreach (var mv in c.Moves)
                {
                    if (mv.Frame > frame) break;
                    if (mv.Place is { } mx) placed = mx;
                    if (mv.Color is { } mc) col = mc;
                    if (mv.Visible is { } v) visible = v;
                    if (mv.Blend is { } a) lights = a == 8;
                    if (mv.Grey is { } g) takes = g;
                }
                var m = NativeArt.Matrix(placed);
                var childScope = scope;
                int id = c.Id;
                // an image a movie exports, placed by its name (the "new" mark's icon_new.png): the sprite's own movie is asked
                // first, then the window's (As3View does the same); or one of the sprite's own movie, placed by its id
                (string File, Rect2 Region)? image = null;
                if (id < 0)
                {
                    if (Owner.FoundClass(c.Class) is { } r) (childScope, id) = r;
                    else if (c.Class != null && Owner.art.Assets.ExportedImageRegion(scope.MovieKey, Owner.movie, c.Class) is { File: not null } named) image = named;
                    else { if (c.Class != null) To.Left.Add("no class " + c.Class); continue; }
                }
                var cs = image == null ? childScope.Read(id) : null;
                if (cs == null && image == null && (image = childScope.AtlasPiece(id)) == null) continue;
                if (depth == (Within == null ? 0 : 1) && Fit is { } fit && cs != null && NativeArt.Box(cs.Bounds) is var natural && natural.HasArea())
                {
                    var k = fit / natural.Size;
                    m = new Transform2D(new Vector2(k.X, 0), new Vector2(0, k.Y), -natural.Position * k);
                }
                var at = xf * m;
                if (c.Clip >= 0)
                {
                    Rect2? box = image is { } mask ? new Rect2(Vector2.Zero, mask.Region.Size) : cs.Bounds != null ? NativeArt.Box(cs.Bounds) : null;
                    if (box is not { } mb || !Straight(at)) { To.Left.Add("mask"); continue; }
                    (masks ??= new()).Add((c.Clip, (at * mb).Abs()));
                    if (inLoop && grid == null && cs is { Kind: LayoutSymbol.Kinds.Shape, Fills.Length: 0 })
                        (outlines, outlined) = (Outlines(cs, at), c.Clip);
                    continue;
                }
                if (!visible || col.MulA <= 0) continue;
                bool childAdd = add || lights;       // SWF blend mode 8: add
                // an additive light painted over by one colour: the lights of the packs are white, so that colour is what is left
                if (childAdd && col is { MulR: 0, MulG: 0, MulB: 0, AddA: 0 }) col = new(col.AddR / 255, col.AddG / 255, col.AddB / 255, col.MulA, 0, 0, 0, 0);
                var untinted = plus;
                if (col.AddA == 0 && (Nested == Plays || inLoop))
                {
                    plus += NativeArt.Plus(col) * mul with { A = 0 };
                    col = col with { AddR = 0, AddG = 0, AddB = 0 };
                }
                // one step of 255 is the rounding of a tint that says "white, almost not"
                if (Math.Abs(col.AddR) > 1 || Math.Abs(col.AddG) > 1 || Math.Abs(col.AddB) > 1 || Math.Abs(col.AddA) > 1) To.Left.Add(c.Name is { Length: > 0 } ? $"colour offset on {c.Name}" : $"colour offset at depth {c.Depth}");
                var tint = mul * NativeArt.Mul(col);
                var cut = clip;
                if (masks != null)
                    foreach (var (until, rect) in masks)
                        if (c.Depth <= until) cut = cut is { } old ? old.Intersection(rect) : rect;
                if (cs is { Kind: LayoutSymbol.Kinds.Text })
                {
                    if (cs.Bounds != null) Field(cs, c.Name, c.Filters, at);
                    continue;
                }
                stencil = c.Depth <= outlined ? outlines : outer;
                var inner = grid == null ? null : new Grid { Nine = grid.Nine, Outer = grid.Outer, Shift = grid.Shift, Inner = grid.Inner * m };
                grey |= takes;
                if (image is { } im) { Bitmap(null, im.File, im.Region, Transform2D.Identity, at, tint, childAdd, inner, cut); (grey, plus) = (before, untinted); continue; }
                if (Nested == Plays && Loop(childScope, id, at, m, tint, childAdd, inner, cut, depth + 1)) { (grey, plus) = (before, untinted); continue; }
                int frames = Nested <= 0 || inLoop && cs.Stops ? 1 : cs.Frames;
                Symbol(childScope, id, depth == 0 && Within != null ? Frame : frames > 1 ? Nested % frames : 0, at, m, tint, childAdd, inner, cut, depth + 1);
                (grey, plus) = (before, untinted);
            }
            stencil = outer;
        }

        void Field(LayoutSymbol text, string name, System.Text.Json.Nodes.JsonNode filters, Transform2D at) => To.Texts.Add(FieldOf(text, name, filters, at));

        static bool Straight(Transform2D t) => Math.Abs(t.X.Y) < 1e-4f && Math.Abs(t.Y.X) < 1e-4f;

        void Shape(LayoutSymbol sym, UiScope scope, Transform2D xf, Color mul, bool add, Grid grid, Rect2? clip)
        {
            var filled = Filled.Of(sym);
            for (int n = 0; n < filled.Paths.Length; n++)
            {
                var (fill, box) = filled.Paths[n];
                var color = fill * mul;
                if (color.A < 1.5f / 255) continue;      // hit areas
                if (box is not { } r) { Outline(Points(sym.Paths[n]), xf, color, add, grid, clip); continue; }
                r = r.Abs();
                if (grid != null)
                {
                    var gr = (grid.Inner * r).Abs();
                    Vector2 p0 = grid.Point(gr.Position.X, gr.Position.Y), p1 = grid.Point(gr.End.X, gr.End.Y);
                    Put(null, null, default, new Rect2(p0, p1 - p0), grid.Outer, color, add, clip);
                }
                else Put(null, null, default, r, xf, color, add, clip);
            }
            for (int i = 0; i < sym.Fills.Length; i++)
            {
                int id = sym.Fills[i].Bitmap;
                Texture2D tex = null;
                string file = null;
                Rect2 region;
                if (scope.AtlasPiece(id) is { } piece)
                {
                    (file, region) = piece;
                    if (!Owner.sizes.ContainsKey(file)) Owner.sizes[file] = scope.AtlasSize(id);
                }
                else if ((Told || Owner.preparing) && scope.WholeImage(id) is { } told)
                {
                    (file, region) = told;
                    Owner.sizes.TryAdd(file, region.Size);
                }
                else if (Owner.preparing) { To.NeedsTexture = true; Owner.ReadsAhead(scope.AtlasFile(id)); continue; }
                else if (scope.Bitmap(id) is { } whole)
                {
                    (tex, region) = whole;
                    Owner.pages[file = scope.AtlasFile(id)] = tex;
                }
                else { To.Left.Add("no bitmap"); continue; }
                Bitmap(tex, file, region, filled.Fills[i], xf, mul, add, grid, clip);
            }
        }

        /// <summary>A path that is no rectangle: its points at their places, through a grid as well; not where a mask cuts it.</summary>
        void Outline(Vector2[] points, Transform2D xf, Color color, bool add, Grid grid, Rect2? clip)
        {
            int count = points.Length;
            if (count > 1 && points[0].IsEqualApprox(points[count - 1])) count--;    // closed by its first point again
            if (count < 3) { To.Left.Add("polygon of two points"); return; }
            Vector2[] at;
            if (grid != null)
            {
                var parted = grid.Parted(points, count);
                at = new Vector2[parted.Count];
                for (int i = 0; i < at.Length; i++) at[i] = grid.Outer * grid.Point(parted[i].X, parted[i].Y);
            }
            else
            {
                at = new Vector2[count];
                for (int i = 0; i < count; i++) at[i] = xf * points[i];
            }
            var box = new Rect2(at[0], Vector2.Zero);
            foreach (var p in at) box = box.Expand(p);
            if (clip is { } c && !c.Encloses(box)) { To.Left.Add("polygon cut by a mask"); return; }
            Owner.pieces.Add(new PictureQuad { Dst = box, Mul = color, Add = add, Grey = grey, Shape = PictureShape.Of(at, null, plus) });
        }

        public void Image(string file, Rect2 region) => Bitmap(null, file, region, Transform2D.Identity, Transform2D.Identity, Colors.White, false, null, null);

        void Bitmap(Texture2D tex, string file, Rect2 region, Transform2D fm, Transform2D xf, Color mul, bool add, Grid grid, Rect2? clip)
        {
            var size = region.Size;
            if (grid == null) { Put(tex, file, region, new Rect2(Vector2.Zero, size), xf * fm, mul, add, clip); return; }
            var inGrid = grid.Inner * fm;
            // a turn that moves no pixel over the bitmap is dropped, as the shape drawing does
            if (Math.Abs(inGrid.X.Y) * size.X > 0.5f || Math.Abs(inGrid.Y.X) * size.Y > 0.5f) { Turned(tex, file, region, inGrid, grid, mul, add, clip); return; }
            Cells(tex, file, region, new Rect2(inGrid.Origin, size * new Vector2(inGrid.X.X, inGrid.Y.Y)), grid, mul, add, clip);
        }

        /// <summary>A bitmap that stands turned in a grid sprite: its points go through the turn, their cell and the sprite's place
        /// (Scale9GridInfo::Transform, sfr_render_05e.cpp:162), so within one cell it stays whole and over a line it is parted.</summary>
        void Turned(Texture2D tex, string file, Rect2 region, Transform2D inGrid, Grid grid, Color mul, bool add, Rect2? clip)
        {
            var g = grid.Nine.Grid;
            var size = region.Size;
            var corners = new[] { inGrid.Origin, inGrid * new Vector2(size.X, 0), inGrid * size, inGrid * new Vector2(0, size.Y) };
            var box = new Rect2(corners[0], Vector2.Zero);
            foreach (var c in corners) box = box.Expand(c);
            bool Over(float line, float from, float to) => from < line - 0.01f && to > line + 0.01f;
            Vector2 At(Vector2 p) => grid.Outer * grid.Point(p.X, p.Y);
            if (!Over(g.Position.X, box.Position.X, box.End.X) && !Over(g.End.X, box.Position.X, box.End.X)
                && !Over(g.Position.Y, box.Position.Y, box.End.Y) && !Over(g.End.Y, box.Position.Y, box.End.Y))
            {
                Vector2 o = At(corners[0]);
                Put(tex, file, region, new Rect2(Vector2.Zero, size), new Transform2D((At(corners[1]) - o) / size.X, (At(corners[3]) - o) / size.Y, o), mul, add, clip);
                return;
            }
            if (Owner.SizeOf(tex, file) is not { X: > 0, Y: > 0 } page) { To.Left.Add("no bitmap"); return; }       // it tells where the points lie in the page
            var back = inGrid.AffineInverse();
            float[] xs = { Math.Min(box.Position.X, g.Position.X) - 1, g.Position.X, g.End.X, Math.Max(box.End.X, g.End.X) + 1 };
            float[] ys = { Math.Min(box.Position.Y, g.Position.Y) - 1, g.Position.Y, g.End.Y, Math.Max(box.End.Y, g.End.Y) + 1 };
            var near = box.Grow(0.01f);        // a cell outside it has nothing of the bitmap
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++)
                {
                    if (!near.Intersects(new Rect2(xs[i], ys[j], xs[i + 1] - xs[i], ys[j + 1] - ys[j]))) continue;
                    var cell = new Vector2[] { new(xs[i], ys[j]), new(xs[i + 1], ys[j]), new(xs[i + 1], ys[j + 1]), new(xs[i], ys[j + 1]) };
                    foreach (var piece in Polygons.Common(corners, cell))
                    {
                        if (piece.Length < 3) continue;
                        var uvs = new Vector2[piece.Length];
                        for (int k = 0; k < piece.Length; k++) (uvs[k], piece[k]) = ((region.Position + back * piece[k]) / page, At(piece[k]));
                        var dst = new Rect2(piece[0], Vector2.Zero);
                        foreach (var p in piece) dst = dst.Expand(p);
                        if (clip is { } c && !c.Encloses(dst)) To.Cut = To.Cut is { } old ? old.Merge(c) : c;
                        Owner.pieces.Add(new PictureQuad { Tex = tex, File = file, Src = region, Dst = dst, Mul = mul, Add = add, Grey = grey, Shape = PictureShape.Of(piece, uvs, plus) });
                    }
                }
        }

        /// <summary>A grid shape's bitmap cut at the grid's lines, each cell at its stretched place.</summary>
        void Cells(Texture2D tex, string file, Rect2 src, Rect2 dest, Grid grid, Color mul, bool add, Rect2? clip)
        {
            var g = grid.Nine.Grid;
            Span<float> xs = stackalloc float[] { float.NegativeInfinity, g.Position.X, g.End.X, float.PositiveInfinity };
            Span<float> ys = stackalloc float[] { float.NegativeInfinity, g.Position.Y, g.End.Y, float.PositiveInfinity };
            bool mx = dest.Size.X < 0, my = dest.Size.Y < 0;
            var d = dest.Abs();
            float fx = src.Size.X / d.Size.X, fy = src.Size.Y / d.Size.Y;
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++)
                {
                    float x0 = Math.Max(d.Position.X, xs[i]), x1 = Math.Min(d.End.X, xs[i + 1]);
                    float y0 = Math.Max(d.Position.Y, ys[j]), y1 = Math.Min(d.End.Y, ys[j + 1]);
                    if (x1 <= x0 || y1 <= y0) continue;
                    float u = mx ? d.End.X - x1 : x0 - d.Position.X, v = my ? d.End.Y - y1 : y0 - d.Position.Y;
                    var s = new Rect2(src.Position.X + u * fx, src.Position.Y + v * fy, (x1 - x0) * fx, (y1 - y0) * fy);
                    Vector2 p0 = grid.Point(x0, y0), p1 = grid.Point(x1, y1);
                    var size = p1 - p0;
                    // a mirrored bitmap: the cell drawn through a mirror about its own far edge
                    var turn = new Transform2D(new Vector2(mx ? -1 : 1, 0), new Vector2(0, my ? -1 : 1), new Vector2(mx ? p1.X : p0.X, my ? p1.Y : p0.Y));
                    Put(tex, file, s, new Rect2(Vector2.Zero, size), grid.Outer * turn, mul, add, clip);
                }
        }

        /// <summary>What a mask leaves of a bitmap, as polygons.</summary>
        void CutOut(Texture2D tex, string file, Rect2 src, Rect2 local, Transform2D xf, Color mul, bool add, Rect2 room)
        {
            if (!(xf * local).Intersects(room)) return;
            if (Owner.SizeOf(tex, file) is not { X: > 0, Y: > 0 } page) { To.Left.Add("no bitmap"); return; }       // it tells where the points lie in the page
            var back = xf.AffineInverse();
            var scale = src.Size / local.Size;
            var corners = new[] { xf * local.Position, xf * new Vector2(local.End.X, local.Position.Y), xf * local.End, xf * new Vector2(local.Position.X, local.End.Y) };
            foreach (var hole in stencil ?? new[] { new[] { room.Position, new(room.End.X, room.Position.Y), room.End, new(room.Position.X, room.End.Y) } })
                foreach (var piece in Polygons.Common(corners, hole))
                {
                    if (piece.Length < 3) continue;
                    var dst = new Rect2(piece[0], Vector2.Zero);
                    foreach (var v in piece) dst = dst.Expand(v);
                    if (dst.Size.X < 0.05f || dst.Size.Y < 0.05f) continue;      // a sliver no pixel shows
                    var uvs = Array.ConvertAll(piece, v => (src.Position + (back * v - local.Position) * scale) / page);
                    Owner.pieces.Add(new PictureQuad { Tex = tex, File = file, Src = src, Dst = dst, Mul = mul, Add = add, Grey = grey, Shape = PictureShape.Of(piece, uvs, plus) });
                }
        }

        void Put(Texture2D tex, string file, Rect2 src, Rect2 local, Transform2D xf, Color mul, bool add, Rect2? clip)
        {
            bool plain = Straight(xf) && xf.X.X > 0 && xf.Y.Y > 0;
            var q = new PictureQuad { Tex = tex, File = file, Src = src, Mul = mul, Add = add, Grey = grey, Shape = PictureShape.Of(null, null, plus), Turned = !plain, Xf = xf, Dst = local };
            if (plain) q.Dst = new Rect2(xf.Origin + local.Position * new Vector2(xf.X.X, xf.Y.Y), local.Size * new Vector2(xf.X.X, xf.Y.Y));
            if (inLoop && clip is { } room && (stencil != null || !plain) && tex != null | file != null && (stencil != null || !room.Encloses(xf * local)))
            {
                CutOut(tex, file, src, local, xf, mul, add, room);
                return;
            }
            if (clip is { } c)
            {
                if (!plain) { if (!c.Encloses(xf * local)) To.Cut = To.Cut is { } old ? old.Merge(c) : c; }
                else
                {
                    var d = q.Dst.Intersection(c);
                    if (d.Size.X <= 0 || d.Size.Y <= 0) return;
                    var k = src.Size / q.Dst.Size;
                    q.Src = new Rect2(src.Position + (d.Position - q.Dst.Position) * k, d.Size * k);
                    q.Dst = d;
                }
            }
            if (q.Dst.Size.X != 0 && q.Dst.Size.Y != 0) Owner.pieces.Add(q);
        }
    }
}

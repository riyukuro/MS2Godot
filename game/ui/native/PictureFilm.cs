using Godot;
using Ms2.Swf;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// A movie of pictures that move, turn and fade, laid out once so that the graphics card plays it: every picture is a few corners of
/// one mesh, the places and colours of all frames lie in a texture, and the shader looks up the frame whose time it is. What changes
/// from frame to frame is one number, which an engine tween counts. Clips in clips run as in Flash: one that comes in at a later frame
/// begins there, and anew each time its parent begins again.
/// </summary>
public sealed class PictureFilm
{
    /// <summary>The corners that draw from one atlas page (null: plain colour), in the order they lie on each other.</summary>
    internal sealed class Run
    {
        public string File;
        public readonly List<Vector2> At = new(), Uv = new();
        /// <summary>Where in the texture the picture's description begins, and the part of the page it may show.</summary>
        public readonly List<float> Head = new(), Region = new();
        public readonly List<int> Order = new();
    }

    internal readonly List<Run> Runs = new();
    /// <summary>Four numbers for each point of the texture: how the pictures move, then their descriptions.</summary>
    internal float[] Data = [];
    internal int Moves;
    /// <summary>The first clip's frames: it plays once and stands on its last.</summary>
    public int Frames;
    public double Fps;
    public string TitleClass;
    /// <summary>The box of the first frame, and of the child that says how large the picture is.</summary>
    public LoginBackground.Measure Size;
    /// <summary>What it cannot show, null when it is whole.</summary>
    public string Broken;
    /// <summary>The pictures drawn, for the checks.</summary>
    public int Pictures;

    public List<string> Files()
    {
        var files = new List<string>();
        foreach (var r in Runs) if (r.File != null && !files.Contains(r.File)) files.Add(r.File);
        return files;
    }

    internal const int Width = 1024;

    /// <summary>The texture's points as bytes, whole rows.</summary>
    internal byte[] Bytes()
    {
        int rows = Math.Max(1, (Data.Length / 4 + Width - 1) / Width);
        var bytes = new byte[rows * Width * 16];
        Buffer.BlockCopy(Data, 0, bytes, 0, Data.Length * 4);
        return bytes;
    }
}

/// <summary>Lays a movie out as a <see cref="PictureFilm"/>. On a worker: no texture is made.</summary>
sealed class FilmMaker(NativePictures pictures)
{
    const int MostLevels = 6;

    /// <summary>One clip on the way to a picture: how it places and colours the next one, frame by frame.</summary>
    struct Level
    {
        public int Frames, First, Last, Start, Stored, Stride;
        /// <summary>It stands on its last frame, instead of beginning again.</summary>
        public bool Once;
        /// <summary>What it holds begins anew with it.</summary>
        public bool Anew;
    }

    readonly PictureFilm film = new();
    readonly List<float> moves = new(), heads = new();
    readonly List<Level> levels = new();

    public PictureFilm Make(string movie)
    {
        var scope = pictures.OwnScope;
        var root = LayoutPart.Of(scope?.Layout["root"])?["children"] as System.Text.Json.Nodes.JsonArray;
        if (root is not [{ } only] || only["id"] == null || only["matrix"] != null || scope.Read((int)only["id"]) is not { Kind: LayoutSymbol.Kinds.Sprite } title)
        {
            film.Broken = movie + ": not one clip";
            return film;
        }
        film.Frames = title.Frames;
        film.Fps = pictures.MovieFps;
        film.TitleClass = title.Class;
        film.Size = Measured(scope, title);
        Sprite(scope, title, Transform2D.Identity, Colors.White, default, false, true);
        int first = film.Moves = moves.Count / 4;
        foreach (var run in film.Runs) for (int i = 0; i < run.Head.Count; i++) run.Head[i] += first;
        moves.AddRange(heads);
        film.Data = moves.ToArray();
        return film;
    }

    void Fail(string what) => film.Broken ??= what;

    // what stands still on the way to a picture is reckoned into the next thing that moves, or into its corners
    void Sprite(UiScope scope, LayoutSymbol sym, Transform2D place, Color mul, Color plus, bool add, bool top = false)
    {
        bool once = sym.Stops || top;
        foreach (var c in sym.Children)
        {
            if (c.Clip >= 0) { Fail("a mask"); continue; }
            if (top && c.Name == SizeName) continue;
            if (c.First >= sym.Frames) continue;
            var (inner, id) = (scope, c.Id);
            if (id < 0)
            {
                if (pictures.ClassSymbol(c.Class) is not { } r) { Fail("no class " + c.Class); continue; }
                (inner, id) = r;
            }
            foreach (var mv in c.Moves) if (mv.Blend != null || mv.Grey != null) Fail("a blend that changes");
            bool lights = add || c.Blend == 8;
            var (frames, adds) = NativePictures.FramesOf(c, sym.Frames);
            int before = levels.Count;
            bool still = c.First == 0 && frames.Length == sym.Frames && Still(frames, adds);
            var (xf, by, and) = (place, mul, plus);
            if (still) (xf, by, and) = (place * frames[0].Xf, Times(mul, frames[0].Mul), Added(mul, plus, adds == null ? default : adds[0]));
            else
            {
                if (levels.Count == MostLevels) { Fail("clips too deep"); continue; }
                levels.Add(Keep(frames, adds, c.First, sym.Frames, once, place, mul, plus));
                (xf, by, and) = (Transform2D.Identity, Colors.White, default);
            }
            if (by.A > 0)
            {
                var held = inner.Read(id);
                if (held is { Kind: LayoutSymbol.Kinds.Sprite } clip && Moving(inner, clip, 0)) Sprite(inner, clip, xf, by, and, lights);
                else Leaf(inner, id, xf, by, and, lights);
            }
            if (levels.Count > before) levels.RemoveRange(before, levels.Count - before);
        }
    }

    const string SizeName = "m_size";

    static Color Times(Color a, Color b) => new(a.R * b.R, a.G * b.G, a.B * b.B, a.A * b.A);
    static Color Added(Color mul, Color plus, Color more) => new(plus.R + mul.R * more.R, plus.G + mul.G * more.G, plus.B + mul.B * more.B, 0);

    static bool Still((Transform2D Xf, Color Mul)[] frames, Color[] adds)
    {
        foreach (var f in frames) if (f != frames[0]) return false;
        if (adds != null) foreach (var a in adds) if (a != adds[0]) return false;
        return true;
    }

    bool Moving(UiScope scope, LayoutSymbol sym, int depth)
    {
        if (sym.Frames > 1) return true;
        if (depth > MostLevels * 4) return false;
        foreach (var c in sym.Children)
        {
            var (inner, id) = (scope, c.Id);
            if (id < 0)
            {
                if (pictures.ClassSymbol(c.Class) is not { } r) continue;
                (inner, id) = r;
            }
            if (inner.Read(id) is { Kind: LayoutSymbol.Kinds.Sprite } clip && Moving(inner, clip, depth + 1)) return true;
        }
        return false;
    }

    Level Keep((Transform2D Xf, Color Mul)[] frames, Color[] adds, int first, int count, bool once, Transform2D place, Color mul, Color plus)
    {
        var shown = frames.AsSpan(Math.Min(first, frames.Length));
        var level = new Level { Frames = count, First = first, Last = frames.Length - 1, Start = moves.Count / 4, Once = once, Anew = !once && !(first == 0 && frames.Length == count), Stride = 2, Stored = shown.Length };
        bool tinted = plus.R != 0 || plus.G != 0 || plus.B != 0;
        bool same = true;
        for (int i = 0; i < shown.Length; i++)
        {
            var m = Times(mul, shown[i].Mul);
            tinted |= m.R != 1 || m.G != 1 || m.B != 1 || adds != null && adds[first + i] is var a && (a.R != 0 || a.G != 0 || a.B != 0);
            same &= shown[i] == shown[0] && (adds == null || adds[first + i] == adds[first]);
        }
        if (tinted) level.Stride = 4;
        if (same) level.Stored = 1;
        for (int i = 0; i < level.Stored; i++)
        {
            var xf = place * shown[i].Xf;
            var m = Times(mul, shown[i].Mul);
            moves.AddRange([xf.X.X, xf.X.Y, xf.Y.X, xf.Y.Y, xf.Origin.X, xf.Origin.Y, m.A, 0]);
            if (!tinted) continue;
            var p = Added(mul, plus, adds == null ? default : adds[first + i]);
            moves.AddRange([m.R, m.G, m.B, 0, p.R, p.G, p.B, 0]);
        }
        return level;
    }

    void Leaf(UiScope scope, int id, Transform2D place, Color mul, Color plus, bool add)
    {
        var picture = pictures.Flat(scope, id, place);
        if (picture.Left.Count > 0) Fail(picture.Left[0]);
        if (picture.NeedsTexture) Fail("an image without a size");
        if (picture.Texts.Count > 0) Fail("a text");
        (Color Mul, Color Plus, bool Add)? last = null;
        int head = 0;
        foreach (var q in picture.Quads)
        {
            if (q.Grey) Fail("a grey picture");
            var look = (Times(mul, q.Mul), Added(mul, plus, q.Plus), add || q.Add);
            if (look.Item1.A <= 0) continue;
            if (last != look) (last, head) = (look, Head(look));
            Corners(q, head);
            film.Pictures++;
        }
    }

    int Head((Color Mul, Color Plus, bool Add) look)
    {
        int at = heads.Count / 4;
        heads.AddRange([look.Mul.R, look.Mul.G, look.Mul.B, look.Mul.A, look.Plus.R, look.Plus.G, look.Plus.B, look.Add ? 1 : 0, levels.Count, 0, 0, 0]);
        foreach (var l in levels) heads.AddRange([l.Frames, l.First, l.Last, l.Once ? 1 : 0, l.Start, l.Stride, l.Stored, l.Anew ? 1 : 0]);
        return at;
    }

    void Corners(in PictureQuad q, int head)
    {
        var size = q.File == null ? Vector2.One : pictures.SizeOfPage(q.File);
        if (size.X <= 0) { Fail("a page without a size"); return; }
        if (film.Runs.Count == 0 || film.Runs[^1].File != q.File) film.Runs.Add(new PictureFilm.Run { File = q.File });
        var run = film.Runs[^1];
        int from = run.At.Count;
        var region = new Rect2(0, 0, 1, 1);
        if (q.Outline is { } line)
        {
            for (int i = 0; i < line.Length; i++) { run.At.Add(line[i]); run.Uv.Add(q.Uvs?[i] ?? Vector2.Zero); }
            foreach (int i in Geometry2D.TriangulatePolygon(line)) run.Order.Add(from + i);
        }
        else
        {
            var (d, s) = (q.Dst, q.Src);
            foreach (var k in Square)
            {
                var p = d.Position + d.Size * k;
                run.At.Add(q.Turned ? q.Xf * p : p);
                run.Uv.Add(q.File == null ? Vector2.Zero : (s.Position + s.Size * k) / size);
            }
            foreach (int i in Halves) run.Order.Add(from + i);
            // a picture drawn larger does not take in its neighbours in the page: as the engine keeps a rectangle to its part
            if (q.File != null) region = new Rect2((s.Position + new Vector2(0.5f, 0.5f)) / size, (s.Size - Vector2.One) / size);
        }
        for (int i = from; i < run.At.Count; i++)
        {
            run.Head.Add(head);
            run.Region.AddRange([region.Position.X, region.Position.Y, region.End.X, region.End.Y]);
        }
    }

    static readonly Vector2[] Square = [Vector2.Zero, Vector2.Right, Vector2.One, Vector2.Down];
    static readonly int[] Halves = [0, 1, 2, 0, 2, 3];

    // ---- how large it is, as the movie's own script asks

    LoginBackground.Measure Measured(UiScope scope, LayoutSymbol title)
    {
        var raw = Box(scope, title, 0)?.Size ?? new Vector2(1920, 1200);
        foreach (var c in title.Children)
        {
            if (c.Name != SizeName || c.Id < 0 || scope.Read(c.Id) is not { } sized) continue;
            var xf = NativeArt.Matrix(c.Place);
            return new(raw, NativeArt.Box(sized.Bounds).Size * new Vector2(xf.X.Length(), xf.Y.Length()));
        }
        return new(raw, raw);
    }

    // the box of what a clip's first frame shows
    Rect2? Box(UiScope scope, LayoutSymbol sym, int depth)
    {
        if (sym.Kind != LayoutSymbol.Kinds.Sprite) return sym.Bounds == null ? null : NativeArt.Box(sym.Bounds);
        Rect2? all = null;
        if (depth > 24) return null;
        foreach (var c in sym.Children)
        {
            if (c.First > 0 || !c.Visible || c.Clip >= 0) continue;
            var (inner, id) = (scope, c.Id);
            if (id < 0)
            {
                if (pictures.ClassSymbol(c.Class) is not { } r) continue;
                (inner, id) = r;
            }
            if (inner.Read(id) is not { } held || Box(inner, held, depth + 1) is not { } box) continue;
            var there = NativeArt.Matrix(c.Place) * box;
            all = all?.Merge(there) ?? there;
        }
        return all;
    }
}

public sealed partial class NativePictures
{
    internal UiScope OwnScope => art.OwnScope(movie);
    internal (UiScope Scope, int Id)? ClassSymbol(string cls) => FoundClass(cls);
    internal double MovieFps => art.Fps(movie);
    internal Vector2 SizeOfPage(string file) => SizeOf(null, file);

    /// <summary>One still symbol as it lies in <paramref name="place"/>, not kept.</summary>
    internal NativePicture Flat(UiScope scope, int id, Transform2D place)
    {
        var picture = new NativePicture();
        if (scope.Read(id) == null && scope.AtlasPiece(id) == null) picture.Left.Add("no symbol " + id);
        else Walk(new Walker { Owner = this, To = picture, Told = true }, scope, id, 0, place);
        return picture;
    }

    /// <summary>The whole movie for the graphics card to play. On a worker.</summary>
    internal static PictureFilm FilmOf(UiAssets assets, string movie)
    {
        long bytes = GC.GetAllocatedBytesForCurrentThread(), from = System.Diagnostics.Stopwatch.GetTimestamp();
        var film = new FilmMaker(new NativePictures(new NativeArt(assets), movie) { preparing = true }).Make(movie);
        NativeWindowArt.CountWork(movie, film.Pictures, bytes, from);
        return film;
    }
}

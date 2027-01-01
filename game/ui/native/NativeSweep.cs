using Godot;
using Ms2.Swf;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// A looping clip whose moving pictures show through a masking shape (the shine over a tooltip's item type mark). A canvas item can
/// clip to a rectangle only, so each frame's picture is cut to the shape as a polygon here; the frames are slices of one canvas item
/// that the renderer plays, with no work per frame on our side. A moving picture no mask covers is drawn whole.
/// </summary>
public sealed class NativeSweep
{
    public sealed class Part
    {
        /// <summary>The child's instance name, null when it has none, and its depth.</summary>
        public string Name;
        public int Depth;
        /// <summary>The shape it shows through in convex pieces, null for a picture no mask covers.</summary>
        public Vector2[][] Mask;
        /// <summary>How many times the masking shape's own area those pieces cover (1 = they are the shape).</summary>
        public float Spill;
        /// <summary>The corners of a mask's triangles that no few pieces make up (letters). A layer that lets its children through where it
        /// is filled does that cut (<see cref="FillStencil"/>); <see cref="DrawPart"/> does not.</summary>
        public Vector2[] Stencil;
        /// <summary>What it shows: one picture, or those of a clip with frames of its own, which plays from the frame it comes in on; null in a
        /// track the canvas draws itself (<see cref="NativePictures.Tracks"/>).</summary>
        public NativePicture[] Pictures;
        public int First;
        public NativePicture At(int frame) => Pictures[Pictures.Length == 1 ? 0 : Math.Max(0, frame - First) % Pictures.Length];
        /// <summary>Added light at the first frame; <see cref="Lights"/> has it for every frame when it changes, else null.</summary>
        public bool Add;
        public bool[] Lights;
        public (Transform2D Xf, Color Mul)[] Frames;
        /// <summary>What each frame adds to the picture's colours, null when none does. <see cref="Draw"/> has no use for it: a canvas
        /// item's colour only multiplies.</summary>
        public Color[] Adds;
        /// <summary>It darkens what is under it (the movie's "multiply").</summary>
        public bool Multiplies;
        /// <summary>In a clip's tracks (<see cref="NativePictures.Tracks"/>): what a mask lets it show in, and how that one moves.</summary>
        public Cover Behind;
        /// <summary>It stays as it is in every frame of a clip of <paramref name="frames"/>.</summary>
        public bool Stands(int frames)
        {
            if (Frames.Length < frames || Pictures is { Length: > 1 }) return false;
            foreach (var f in Frames) if (f != Frames[0]) return false;
            return true;
        }
    }

    /// <summary>A mask: a rectangle, or another shape (<paramref name="Id"/> in the layout; -1 for a rectangle).</summary>
    public sealed record Cover(Rect2 Box, Transform2D[] Frames, int Id = -1)
    {
        /// <summary>The corners of the other shape's triangles, for who asked for them: letters have thousands.</summary>
        public Vector2[] Shape { get; internal set; }
        /// <summary>The order of those corners for the renderer, made once.</summary>
        internal int[] Order => order ??= InOrder(Shape.Length);
        int[] order;
    }

    const float NoArea = 0.01f;

    public readonly List<Part> Parts = new();
    public int Frames;
    public double Fps;

    /// <summary>Makes <paramref name="layer"/> let the layers under it through in the triangles of <paramref name="stencil"/> only, showing
    /// nothing itself.</summary>
    public static void FillStencil(DrawLayer layer, Vector2[] stencil)
    {
        RenderingServer.CanvasItemSetCanvasGroupMode(layer.Id, RenderingServer.CanvasGroupMode.ClipOnly);
        RenderingServer.CanvasItemAddTriangleArray(layer.Id, InOrder(stencil.Length), stencil, white);
    }

    /// <summary>The same with a mask that stands still, in <paramref name="count"/> places at once: the triangles are the art's own, which
    /// every place only moves.</summary>
    public static void FillStencil(DrawLayer layer, Cover mask, int count, Func<int, Vector2> at)
    {
        RenderingServer.CanvasItemSetCanvasGroupMode(layer.Id, RenderingServer.CanvasGroupMode.ClipOnly);
        var xf = mask.Frames is [var first, ..] ? first : Transform2D.Identity;
        for (int i = 0; i < count; i++)
        {
            RenderingServer.CanvasItemAddSetTransform(layer.Id, new Transform2D(xf.X, xf.Y, xf.Origin + at(i)));
            if (mask.Shape == null) RenderingServer.CanvasItemAddRect(layer.Id, mask.Box, Colors.White);
            else RenderingServer.CanvasItemAddTriangleArray(layer.Id, mask.Order, mask.Shape, white);
        }
        RenderingServer.CanvasItemAddSetTransform(layer.Id, Transform2D.Identity);
    }

    static readonly Color[] white = [Colors.White];

    static int[] InOrder(int count)
    {
        var all = new int[count];
        for (int i = 0; i < all.Length; i++) all[i] = i;
        return all;
    }

    static readonly StringName CurveName = "curve", CountName = "count";
    const int LongestCurve = 128;
    static Shader pulse, pulseAdded;

    /// <summary>A clip that only fades, over and over: its own fading, played by the renderer. The caller keeps the material as long as the layer lives.</summary>
    public static ShaderMaterial Breathe(DrawLayer l, Part part)
    {
        var curve = new float[LongestCurve];
        int count = Math.Min(part.Frames.Length, LongestCurve);
        for (int i = 0; i < count; i++) curve[i] = part.Frames[i].Mul.A;
        ref Shader shader = ref part.Add ? ref pulseAdded : ref pulse;
        shader ??= new Shader
        {
            Code = "shader_type canvas_item; " + (part.Add ? "render_mode blend_add; " : "") + "uniform float curve[128]; uniform int count = 1;"
                + " void vertex() { COLOR.a *= curve[int(mod(TIME * 60.0, float(count)))]; }",
        };
        var material = new ShaderMaterial { Shader = shader };
        material.SetShaderParameter(CurveName, curve);
        material.SetShaderParameter(CountName, count);
        RenderingServer.CanvasItemSetMaterial(l.Id, material.GetRid());
        return material;
    }

    /// <summary>One frame alone, for a clip that plays once: the pictures no mask covers.</summary>
    public void DrawFrame(DrawLayer layer, int frame, Vector2 at = default)
    {
        foreach (var part in Parts)
            if (part.Mask == null && frame < part.Frames.Length) DrawPart(layer, part, frame, part.At(frame), at);
    }

    /// <summary>A piece of a picture that a mask lets through.</summary>
    public readonly record struct Piece(Vector2[] Points, Color[] Color, Vector2[] Uvs, Texture2D Page);

    /// <summary>Draws again what <see cref="DrawPart"/> has cut before.</summary>
    public static void DrawCut(DrawLayer layer, List<Piece> cut)
    {
        foreach (var p in cut)
        {
            RenderingServer.CanvasItemAddPolygon(layer.Id, p.Points, p.Color, p.Uvs, p.Page.GetRid());
            if (!layer.Pages.Contains(p.Page)) layer.Pages.Add(p.Page);
        }
    }

    /// <summary>One child in one frame of the clip, cut to its mask, showing <paramref name="picture"/>: a canvas that steps through the
    /// clip itself says which frame the child's own clip is in. <paramref name="before"/> comes ahead of each piece that is drawn;
    /// <paramref name="cut"/> gets what the mask left, for <see cref="DrawCut"/>.</summary>
    public static void DrawPart(DrawLayer layer, Part part, int frame, NativePicture picture, Vector2 at = default, Action before = null, List<Piece> cut = null)
    {
        var (xf, mul) = part.Frames[frame];
        if (mul.A <= 0) return;
        foreach (var q in picture.Quads)
        {
            if (q.Tex == null && q.File != null) continue;
            var to = q.Turned ? xf * q.Xf : xf;
            if (q.Tex == null)
            {
                DrawFill(layer, part, q, new Transform2D(to.X, to.Y, to.Origin + at), mul * q.Mul, before);
                continue;
            }
            if (part.Mask == null)
            {
                before?.Invoke();
                RenderingServer.CanvasItemAddSetTransform(layer.Id, new Transform2D(to.X, to.Y, to.Origin + at));
                q.Tex.DrawRectRegion(layer.Id, q.Dst, q.Src, mul * q.Mul);
                RenderingServer.CanvasItemAddSetTransform(layer.Id, Transform2D.Identity);
                if (!layer.Pages.Contains(q.Tex)) layer.Pages.Add(q.Tex);
                continue;
            }
            var corners = new[] { to * q.Dst.Position, to * new Vector2(q.Dst.End.X, q.Dst.Position.Y), to * q.Dst.End, to * new Vector2(q.Dst.Position.X, q.Dst.End.Y) };
            foreach (var shape in part.Mask) foreach (var piece in Polygons.Common(corners, shape))
            {
                if (piece.Length < 3 || NativePictures.Area(piece, 0) < NoArea) continue;     // the renderer has no triangles for a mere edge
                var back = to.AffineInverse();
                var size = q.Tex.GetSize();
                var uvs = new Vector2[piece.Length];
                for (int i = 0; i < piece.Length; i++)
                    uvs[i] = (q.Src.Position + (back * piece[i] - q.Dst.Position) / q.Dst.Size * q.Src.Size) / size;
                if (at != Vector2.Zero) for (int i = 0; i < piece.Length; i++) piece[i] += at;
                before?.Invoke();
                Color[] color = [mul * q.Mul];
                RenderingServer.CanvasItemAddPolygon(layer.Id, piece, color, uvs, q.Tex.GetRid());
                cut?.Add(new Piece(piece, color, uvs, q.Tex));
                if (!layer.Pages.Contains(q.Tex)) layer.Pages.Add(q.Tex);
            }
        }
    }

    /// <summary>A piece without a picture: one colour in the shape's outline.</summary>
    static void DrawFill(DrawLayer layer, Part part, in PictureQuad q, Transform2D to, Color color, Action before)
    {
        if (part.Mask != null || color.A <= 0) return;
        before?.Invoke();
        RenderingServer.CanvasItemAddSetTransform(layer.Id, to);
        if (q.Outline != null) RenderingServer.CanvasItemAddPolygon(layer.Id, q.Outline, [color]);
        else RenderingServer.CanvasItemAddRect(layer.Id, q.Dst, color, false);
        RenderingServer.CanvasItemAddSetTransform(layer.Id, Transform2D.Identity);
    }

    /// <summary>A picture on its box, only where <paramref name="mask"/> lets it through (<see cref="NativePictures.MaskOver"/>).</summary>
    public static void DrawThrough(DrawLayer layer, Vector2[][] mask, Rect2 box, Texture2D picture)
    {
        layer.Pages.Add(picture);
        var corners = new[] { box.Position, new Vector2(box.End.X, box.Position.Y), box.End, new Vector2(box.Position.X, box.End.Y) };
        foreach (var shape in mask) foreach (var piece in Polygons.Common(corners, shape))
            if (piece.Length >= 3)
                RenderingServer.CanvasItemAddPolygon(layer.Id, piece, new[] { Colors.White }, Array.ConvertAll(piece, p => (p - box.Position) / box.Size), picture.GetRid());
    }

    /// <summary>The clip without end in layers of its own under <paramref name="under"/>, a mask of many pieces with it (made once: the
    /// layers stay). With <paramref name="add"/> every part is added.</summary>
    public void Run(NativeWindowCanvas canvas, DrawLayer under, bool add = false)
    {
        foreach (var part in Parts)
        {
            var to = under;
            if (part.Stencil != null) FillStencil(to = canvas.NewLayer(under), part.Stencil);
            Draw(canvas.NewLayer(to, add || part.Add), only: part);
        }
    }

    /// <summary>Issues every frame into <paramref name="layer"/>, moved by <paramref name="at"/>; with <paramref name="add"/> only the
    /// parts of that blend mode, with <paramref name="child"/> only the child of that name, with <paramref name="only"/> that part, which can be
    /// the canvas's own version of one of the clip's. <paramref name="start"/> is the second the clip begins at.</summary>
    public void Draw(DrawLayer layer, Vector2 at = default, bool? add = null, string child = null, Part only = null, double start = 0)
    {
        List<Part> parts = only == null ? Parts : [only];
        double length = Frames / Fps;
        bool sliced = false;
        int f = 0;
        Action slice = () =>
        {
            if (!sliced) RenderingServer.CanvasItemAddAnimationSlice(layer.Id, length, f / Fps, (f + 1) / Fps, start);
            sliced = true;
        };
        for (; f < Frames; f++)
        {
            sliced = false;
            foreach (var part in parts)
                if (f < part.Frames.Length && (add == null || part.Add == add) && (child == null || part.Name == child))
                    DrawPart(layer, part, f, part.At(f), at, slice);
        }
    }
}

public sealed partial class NativePictures
{
    readonly Dictionary<string, NativeSweep> sweeps = new();

    /// <summary>Every masked picture asked for so far.</summary>
    public IEnumerable<(string Symbol, NativeSweep.Part Part)> Masked
    {
        get { foreach (var (symbol, s) in sweeps) foreach (var part in s.Parts) if (part.Mask != null) yield return (symbol, part); }
    }

    /// <summary>The masked clips that a still picture of their parent holds too, where it shows: a still picture cuts by the mask's box
    /// only, so what the clip has in its first frame inside that box and beside the mask is there all the time (for the scene test).</summary>
    public IEnumerable<string> DrawnTwice()
    {
        foreach (var (symbol, s) in sweeps)
        {
            int cut = symbol.LastIndexOf("/@", StringComparison.Ordinal);
            if (cut <= 0 || s.Parts.Sum(Beside) is var beside && beside < 1) continue;
            int first = int.Parse(symbol.AsSpan(symbol.LastIndexOf(',') + 1));
            foreach (var k in cache.Keys)
                if (k.Symbol == symbol[..cut] && k.Part == "" && k.Frame >= first) { yield return $"{symbol} ({beside:0} px²)"; break; }
        }
    }

    /// <summary>How much of a part's first frame lies in its mask's box and not in the mask.</summary>
    static float Beside(NativeSweep.Part part)
    {
        if (part.Mask == null || part.First > 0 || part.Frames[0].Mul.A <= 0) return 0;
        var box = new Rect2(part.Mask[0][0], Vector2.Zero);
        foreach (var piece in part.Mask) foreach (var p in piece) box = box.Expand(p);
        float sum = 0;
        foreach (var q in part.At(0).Quads)
        {
            var to = q.Turned ? part.Frames[0].Xf * q.Xf : part.Frames[0].Xf;
            var corners = new[] { to * q.Dst.Position, to * new Vector2(q.Dst.End.X, q.Dst.Position.Y), to * q.Dst.End, to * new Vector2(q.Dst.Position.X, q.Dst.End.Y) };
            sum += Shared(corners, new[] { box.Position, new Vector2(box.End.X, box.Position.Y), box.End, new Vector2(box.Position.X, box.End.Y) });
            foreach (var piece in part.Mask) sum -= Shared(corners, piece);
        }
        return sum;
    }

    static float Shared(Vector2[] a, Vector2[] b)
    {
        float sum = 0;
        foreach (var p in Polygons.Common(a, b)) sum += Area(p, 0);
        return sum;
    }

    /// <summary>The symbol's moving pictures, those under a mask with its shape (<see cref="Outline"/>). With
    /// <paramref name="added"/> every part that has a picture must be an added one: the caller draws them all into one additive layer. A mask of many pieces
    /// is for a caller with <paramref name="stencils"/> only; with <paramref name="exact"/> every mask comes that way, for one of few
    /// pieces that are letters and not a frame.</summary>
    public NativeSweep Sweep(string symbol, bool added = false, bool stencils = false, bool exact = false)
    {
        if (!sweeps.TryGetValue(symbol, out var s)) sweeps[symbol] = s = ReadSweep(symbol, exact);
        if (added && s.Parts.Exists(p => !p.Add && Array.Exists(p.Pictures, x => x.Quads.Count > 0))) Fail(symbol + ": a picture that is not added");
        if (!stencils && s.Parts.Exists(p => p.Stencil != null)) Fail(symbol + ": a mask of many pieces");
        if (!preparing) foreach (var part in s.Parts) foreach (var p in part.Pictures)
        {
            if (!p.Ready) p.TakeTextures(Page);
            if (p.Left.Count > 0) Fail(symbol + ": " + p.Left[0]);
        }
        return s;
    }

    NativeSweep ReadSweep(string symbol, bool exact)
    {
        var s = new NativeSweep { Fps = art.Fps(movie, symbol) };
        if (Found(symbol) is not { } f || f.Scope.Read(f.Id) is not { } sym) { Fail("no symbol " + symbol); return s; }
        s.Frames = Math.Max(1, sym.Frames);
        Vector2[][] mask = null;
        Vector2[] stencil = null;
        float spill = 0;
        int over = -1, until = -1;
        foreach (var c in sym.Children)
        {
            if (c.Clip >= 0)
            {
                var (shape, to) = (f.Scope.Read(c.Id), NativeArt.Matrix(c.Place));
                bool many = shape?.Paths.Length > (exact ? 0 : MostMaskPaths);
                spill = 0;
                (mask, stencil) = (many ? null : Outline(shape, to, out spill), many ? Triangles(shape, to) : null);
                (over, until) = (c.Depth, c.Clip);
                continue;
            }
            var (scope, id, count) = (f.Scope, c.Id, 1);
            (string File, Rect2 Region)? image = null;
            if (id < 0)         // a clip of the shared library, placed by its class: it has no script and plays its frames
            {
                if (FoundClass(c.Class) is { } shared)
                {
                    (scope, id) = shared;
                    count = Math.Max(1, scope.Read(id)?.Frames ?? 1);
                }
                // or an image a movie exports, as in Walker.Symbol
                else if (c.Class != null && art.Assets.ExportedImageRegion(scope.MovieKey, movie, c.Class) is { File: not null } named) image = named;
                else { Fail(symbol + ": no class " + c.Class); continue; }
            }
            // a clip of the movie's own plays its frames too, unless it has a script or a name a script may stop it by
            else if (c.Name == null && scope.Read(id) is { Frames: > 1, Stops: false } own) count = own.Frames;
            var pictures = new NativePicture[count];
            for (int i = 0; i < count; i++)
            {
                var picture = pictures[i] = new NativePicture { OnSheet = onSheet };
                var walker = new Walker { Owner = this, To = picture };
                if (image is { } whole) Walk(walker, whole.File, whole.Region);
                // its own scale goes along for a picture with a grid, whose corners that scale leaves as they are
                else Walk(walker, scope, id, i, Transform2D.Identity, NativeArt.Matrix(c.Place));
                if (picture.Left.Count > 0) Fail(symbol + ": " + picture.Left[0]);
                // a clip that rests shows one picture for many frames
                if (i > 0 && pictures[i - 1].Same(picture)) pictures[i] = pictures[i - 1];
            }
            var (frames, adds) = FramesOf(c, s.Frames);
            bool masked = c.Depth > over && c.Depth <= until;
            s.Parts.Add(new NativeSweep.Part { Name = c.Name, Depth = c.Depth, Mask = masked ? mask : null, Spill = masked ? spill : 0, Stencil = masked ? stencil : null, Pictures = pictures, First = c.First, Add = c.Blend == 8, Multiplies = c.Blend == 3, Frames = frames, Adds = adds });
        }
        if (s.Frames == 1) PlayWhatStands(s);
        return s;
    }

    /// <summary>A clip of one frame whose own clips play lasts as long as the longest of them; what stands in it stays. A part with a name
    /// is one its window sets itself.</summary>
    void PlayWhatStands(NativeSweep s)
    {
        foreach (var part in s.Parts) if (part.Name == null) s.Frames = Math.Max(s.Frames, part.Pictures.Length);
        if (s.Frames == 1) return;
        foreach (var part in s.Parts)
        {
            part.Frames = sameFrames.Of(Repeated(part.Frames, s.Frames));
            part.Lights = Repeated(part.Lights, s.Frames);
            part.Adds = Repeated(part.Adds, s.Frames);
        }
    }

    static T[] Repeated<T>(T[] one, int count)
    {
        if (one == null) return null;
        var all = new T[count];
        Array.Fill(all, one[0]);
        return all;
    }

    // most children stand still or are the same in several windows: one array for all of those, which nobody writes to
    static readonly Ms2.Formats.Cache.SameArrays<(Transform2D Xf, Color Mul)> sameFrames = new();
    static readonly Ms2.Formats.Cache.SameArrays<Transform2D> sameBoxes = new();

    /// <summary>The place and the colour a child has in each frame, up to its last, and what each adds to the colours
    /// (<see cref="NativeSweep.Part.Adds"/>).</summary>
    internal static ((Transform2D Xf, Color Mul)[] Frames, Color[] Adds) FramesOf(LayoutSymbol.Child c, int count)
    {
        int length = Math.Min(count - 1, c.Last) + 1;
        var room = System.Buffers.ArrayPool<(Transform2D Xf, Color Mul)>.Shared.Rent(length);
        var frames = room.AsSpan(0, length);
        Color[] adds = null;
        var none = new Color(0, 0, 0, 0);
        var (xf, col, plus, shown) = (NativeArt.Matrix(c.Place), NativeArt.Mul(c.Color), NativeArt.Plus(c.Color), c.Visible);
        int next = 0;
        for (int i = 0; i < frames.Length; i++)
        {
            for (; next < c.Moves.Length && c.Moves[next].Frame <= i; next++)
            {
                if (c.Moves[next].Place is { } mx) xf = NativeArt.Matrix(mx);
                if (c.Moves[next].Color is { } mc) (col, plus) = (NativeArt.Mul(mc), NativeArt.Plus(mc));
                if (c.Moves[next].Visible is { } v) shown = v;
            }
            frames[i] = (xf, i < c.First || !shown ? Colors.Transparent : col);
            if (plus != none) (adds ??= new Color[frames.Length])[i] = plus;
        }
        var kept = sameFrames.Of(frames);
        System.Buffers.ArrayPool<(Transform2D Xf, Color Mul)>.Shared.Return(room);
        return (kept, adds);
    }

    /// <summary>The shape a child of the symbol shows through (<see cref="Outline"/>), for what the canvas puts into it.</summary>
    public Vector2[][] MaskOver(string symbol, string child)
    {
        if (Found(symbol) is { } f && f.Scope.Read(f.Id) is { } sym && Array.Find(sym.Children, c => c.Name == child) is { } over)
            foreach (var c in sym.Children)
                if (c.Clip >= over.Depth && c.Depth < over.Depth && f.Scope.Read(c.Id) is { } shape) return Outline(shape, NativeArt.Matrix(c.Place), out _);
        Fail($"{symbol}: no mask over {child}");
        return [];
    }

    static bool[] LightsOf(LayoutSymbol.Child c, int count)
    {
        bool[] lights = null;
        foreach (var move in c.Moves)
        {
            if (move.Blend is not { } blend) continue;
            if (lights == null) Array.Fill(lights = new bool[count], c.Blend == 8);
            if (move.Frame < count) Array.Fill(lights, blend == 8, move.Frame, count - move.Frame);
        }
        return lights;
    }

    readonly Dictionary<string, NativeSweep> tracks = new();

    /// <summary>How each child of the symbol moves and fades, for a canvas that steps through the frames itself. A child without a
    /// name that is one still picture comes with it; the others (<see cref="NativeSweep.Part.Pictures"/> null) the canvas draws.</summary>
    /// <param name="stencils">The caller cuts by masks that are no rectangles.</param>
    public NativeSweep Tracks(string symbol, bool stencils = false)
    {
        if (!tracks.TryGetValue(symbol, out var s)) tracks[symbol] = s = ReadTracks(symbol);
        if (stencils) foreach (var p in s.Parts)
            if (p.Behind is { Id: >= 0, Shape: null } mask && Found(symbol)?.Scope.Read(mask.Id) is { } shape) mask.Shape = Triangles(shape, Transform2D.Identity);
        if (!preparing) foreach (var p in s.Parts)
        {
            if (p.Pictures == null) continue;
            if (!p.Pictures[0].Ready) p.Pictures[0].TakeTextures(Page);
            if (p.Pictures[0].Left.Count > 0) Fail(symbol + ": " + p.Pictures[0].Left[0]);
        }
        return s;
    }

    NativeSweep ReadTracks(string symbol)
    {
        var s = new NativeSweep { Fps = art.Fps(movie, symbol) };
        if (Found(symbol) is not { } f || f.Scope.Read(f.Id) is not { } sym) { Fail("no symbol " + symbol); return s; }
        s.Frames = Math.Max(1, sym.Frames);
        // the masks over the children that follow; those of one depth come one after the other in time
        var over = new List<(LayoutSymbol.Child Of, NativeSweep.Cover Cover)>();
        foreach (var c in sym.Children)
        {
            if (c.Clip >= 0)                    // a mask shows nothing itself; the canvas clips
            {
                NativeSweep.Cover cover = null;
                if (f.Scope.Read(c.Id) is { Paths: [{ To.Length: > 0 }] } moving) cover = Changing(moving, c, s.Frames);
                else if (Plain(f.Scope, c.Id) is { Bounds: not null } shape && NativeArt.Box(shape.Bounds) is var box && (shape.Paths.Length == 0 || Area(Points(shape.Paths[0]), 0) > .98f * box.Area))
                    cover = Steady(box);
                else
                {
                    int id = c.Id;
                    // one the movie's code changes is a clip of its own round its shape
                    if (f.Scope.Read(id) is { Paths.Length: 0, Children: [{ Id: >= 0 } only] } && only.Place == LayoutSymbol.Matrix.Identity) id = only.Id;
                    if (f.Scope.Read(id) is { Paths.Length: > 0, Bounds: not null } other) cover = Steady(NativeArt.Box(other.Bounds), id);
                }
                over.RemoveAll(o => o.Of.Depth != c.Depth);
                over.Add((c, cover));

                NativeSweep.Cover Steady(Rect2 box, int id = -1) => new(box, sameBoxes.Of(Array.ConvertAll(FramesOf(c, s.Frames).Frames, static at => at.Item1)), id);
                continue;
            }
            NativePicture[] pictures = null;
            if (string.IsNullOrEmpty(c.Name) && c.Id >= 0 && (f.Scope.Read(c.Id)?.Frames ?? 1) <= 1)
            {
                var picture = new NativePicture { OnSheet = onSheet };
                Walk(new Walker { Owner = this, To = picture }, f.Scope, c.Id, 0, Transform2D.Identity);
                if (picture.Left.Count > 0) Fail(symbol + ": " + picture.Left[0]);
                pictures = new[] { picture };
            }
            var (frames, adds) = FramesOf(c, s.Frames);
            s.Parts.Add(new NativeSweep.Part { Name = string.IsNullOrEmpty(c.Name) ? null : c.Name, Depth = c.Depth, Pictures = pictures, First = c.First, Add = c.Blend == 8, Multiplies = c.Blend == 3, Lights = LightsOf(c, frames.Length), Frames = frames, Adds = adds,
                Behind = Over(c) });
        }
        return s;

        NativeSweep.Cover Over(LayoutSymbol.Child c)
        {
            int at = over.FindIndex(o => o.Of.First <= c.First && c.First <= o.Of.Last);
            if (at < 0) at = over.Count - 1;
            return at >= 0 && c.Depth > over[at].Of.Depth && c.Depth <= over[at].Of.Clip ? over[at].Cover : null;
        }
    }

    /// <summary>A mask that changes from one rectangle into another: the first one, moved and stretched as far as each frame has it.
    /// Null for any other form.</summary>
    static NativeSweep.Cover Changing(LayoutSymbol shape, LayoutSymbol.Child c, int count)
    {
        var path = shape.Paths[0];
        if (Whole(path.Points) is not { } from || Whole(path.To) is not { } to) return null;
        var frames = Array.ConvertAll(FramesOf(c, count).Frames, static at => at.Item1);
        int ratio = c.Ratio, next = 0;
        for (int i = 0; i < frames.Length; i++)
        {
            for (; next < c.Moves.Length && c.Moves[next].Frame <= i; next++) ratio = c.Moves[next].Ratio ?? ratio;
            float way = ratio / 65535f;
            var (at, size) = (from.Position.Lerp(to.Position, way), from.Size.Lerp(to.Size, way) / from.Size);
            frames[i] *= new Transform2D(new Vector2(size.X, 0), new Vector2(0, size.Y), at - from.Position * size);
        }
        return new(from, sameBoxes.Of(frames));

        static Rect2? Whole(float[] points)
        {
            if (points.Length < 8) return null;
            var line = Points(new LayoutSymbol.Path(null, points, null));
            var box = new Rect2(line[0], Vector2.Zero);
            foreach (var p in line) box = box.Expand(p);
            return box.HasArea() && Area(line, 0) > .98f * box.Area ? box : null;
        }
    }

    /// <summary>The only shape of a mask, which may stand in a clip of its own, when it has one outline or is one picture; null for any other.</summary>
    static LayoutSymbol Plain(UiScope scope, int id)
    {
        for (var s = scope.Read(id); s != null; s = scope.Read(s.Children[0].Id))
        {
            if (s.Kind == LayoutSymbol.Kinds.Shape) return s.Paths.Length + s.Fills.Length == 1 ? s : null;
            if (s.Children.Length != 1 || s.Frames > 1 || s.Children[0].Clip >= 0) return null;
            if (s.Children[0].Place is { } at && at != LayoutSymbol.Matrix.Identity) return null;
        }
        return null;
    }

    /// <summary>A mask of more paths than this is no frame and no outline but a lot of small shapes.</summary>
    const int MostMaskPaths = 8;

    /// <summary>The corners of the triangles that fill the shape.</summary>
    static Vector2[] Triangles(LayoutSymbol shape, Transform2D xf)
    {
        var all = new List<Vector2>();
        foreach (var p in shape.Paths) Strips(Points(p), all);
        var corners = all.ToArray();
        for (int i = 0; i < corners.Length; i++) corners[i] = xf * corners[i];
        return corners;
    }

    /// <summary>The triangles of an outline: it is cut at the height of each of its points, and what is inside it between two cuts are
    /// pieces with four corners. A box that goes on below the next cut stays one. Letters are traced along their pixels, thousands of
    /// steps each: <see cref="Geometry2D.TriangulatePolygon"/> takes tens of milliseconds for them, this a fraction of one.</summary>
    static void Strips(Vector2[] line, List<Vector2> into)
    {
        var edges = new List<(Vector2 Top, Vector2 End)>(line.Length);
        var cuts = new List<float>(line.Length);
        for (int i = 0; i < line.Length; i++)
        {
            var (a, b) = (line[i], line[i + 1 < line.Length ? i + 1 : 0]);
            cuts.Add(a.Y);
            if (a.Y != b.Y) edges.Add(a.Y < b.Y ? (a, b) : (b, a));
        }
        edges.Sort(static (a, b) => a.Top.Y.CompareTo(b.Top.Y));
        cuts.Sort();
        var here = new List<(Vector2 Top, Vector2 End)>();
        var sides = new List<(float Up, float Down)>();
        List<(float Left, float Right, float Top)> boxes = new(), next = new();
        int come = 0;
        for (int i = 0; i + 1 < cuts.Count; i++)
        {
            var (y, to) = (cuts[i], cuts[i + 1]);
            if (y == to) continue;
            for (int n = here.Count - 1; n >= 0; n--) if (here[n].End.Y <= y) here.RemoveAt(n);
            for (; come < edges.Count && edges[come].Top.Y <= y; come++) here.Add(edges[come]);
            sides.Clear();
            foreach (var e in here) sides.Add((At(e, y), At(e, to)));
            sides.Sort(static (a, b) => (a.Up + a.Down).CompareTo(b.Up + b.Down));
            next.Clear();
            for (int n = 0; n + 1 < sides.Count; n += 2)
            {
                var (l, r) = (sides[n], sides[n + 1]);
                if (l.Up != l.Down || r.Up != r.Down) { Piece(l.Up, r.Up, y, l.Down, r.Down, to); continue; }
                int same = boxes.Count - 1;
                while (same >= 0 && (boxes[same].Left != l.Up || boxes[same].Right != r.Up)) same--;
                next.Add((l.Up, r.Up, same < 0 ? y : boxes[same].Top));
                if (same >= 0) boxes.RemoveAt(same);
            }
            foreach (var b in boxes) Piece(b.Left, b.Right, b.Top, b.Left, b.Right, y);
            (boxes, next) = (next, boxes);
        }
        foreach (var b in boxes) Piece(b.Left, b.Right, b.Top, b.Left, b.Right, cuts[^1]);

        static float At((Vector2 Top, Vector2 End) e, float y) =>
            e.Top.X == e.End.X ? e.Top.X : e.Top.X + (e.End.X - e.Top.X) * ((y - e.Top.Y) / (e.End.Y - e.Top.Y));

        void Piece(float left, float right, float top, float leftEnd, float rightEnd, float end)
        {
            into.Add(new Vector2(left, top)); into.Add(new Vector2(right, top)); into.Add(new Vector2(rightEnd, end));
            into.Add(new Vector2(left, top)); into.Add(new Vector2(rightEnd, end)); into.Add(new Vector2(leftEnd, end));
        }
    }

    /// <summary>A mask's shape in convex or simple pieces: the hull of its outline, which has far fewer corners than the outline's pixel
    /// steps. A frame is taken as the four sides round its hole, or as a band along its outline when it is not square (the six sides of the
    /// search sign), a single outline that leaves much of its hull free (the plus of a pad's cross button) as it is, and outlines that lie
    /// apart each by itself: nothing shows between them. <paramref name="spill"/>: <see cref="NativeSweep.Part.Spill"/>.</summary>
    static Vector2[][] Outline(LayoutSymbol shape, Transform2D xf, out float spill)
    {
        var paths = shape?.Paths ?? [];
        var pieces = new List<Vector2[]>();
        float filled = 0;
        if (paths.Length < 2 || !Apart(paths, xf)) pieces.AddRange(Outline(paths, xf, ref filled));
        else foreach (var p in paths) pieces.AddRange(Outline([p], xf, ref filled));
        var all = pieces.ToArray();
        spill = filled > 0 ? Covered(all) / filled : 0;
        return all;
    }

    static bool Apart(LayoutSymbol.Path[] paths, Transform2D xf)
    {
        var boxes = new Rect2[paths.Length];
        for (int i = 0; i < boxes.Length; i++)
        {
            var line = Points(paths[i]);
            if (line.Length == 0) return false;
            boxes[i] = new Rect2(xf * line[0], Vector2.Zero);
            foreach (var at in line) boxes[i] = boxes[i].Expand(xf * at);
            for (int k = 0; k < i; k++) if (boxes[i].Intersects(boxes[k])) return false;
        }
        return true;
    }

    /// <summary><paramref name="area"/> grows by the outlines' own area.</summary>
    static Vector2[][] Outline(LayoutSymbol.Path[] paths, Transform2D xf, ref float area)
    {
        var all = new List<Vector2>();
        float filled = 0;
        foreach (var p in paths)
        {
            int first = all.Count;
            foreach (var at in Points(p)) all.Add(xf * at);
            filled += Area(all, first);
        }
        var hull = Open(Geometry2D.ConvexHull(all.ToArray()));
        float full = Area(hull, 0);
        var pieces = filled < full / 2 ? Sides(hull, all) : new[] { paths.Length == 1 && filled < full * 0.85f ? Open(all.ToArray()) : hull };
        if (pieces.Length > 1 && Covered(pieces) > filled * MostSpill) pieces = Band(hull, filled);
        area += filled;
        return pieces;

        // closed: its first point is its last again
        static Vector2[] Open(Vector2[] line) => line.Length > 1 && line[0] == line[^1] ? line[..^1] : line;
    }

    /// <summary>Pieces that cover this many times their shape show light where the shape has none.</summary>
    public const float MostSpill = 1.25f;

    static float Covered(Vector2[][] pieces)
    {
        float sum = 0;
        foreach (var p in pieces) sum += Area(p, 0);
        return sum;
    }

    internal static float Area(IReadOnlyList<Vector2> points, int first)
    {
        float twice = 0;
        for (int i = first; i < points.Count; i++) twice += points[i].Cross(points[i + 1 < points.Count ? i + 1 : first]);
        return Math.Abs(twice) / 2;
    }

    /// <summary>The sides of a frame: its outline cut along the hole, whose points are those away from the outline.</summary>
    static Vector2[][] Sides(Vector2[] hull, List<Vector2> all)
    {
        const float Far = 5000;
        Rect2? hole = null;
        foreach (var p in all)
        {
            float near = float.MaxValue;
            for (int i = 0; i < hull.Length; i++)
                near = Math.Min(near, p.DistanceTo(Geometry2D.GetClosestPointToSegment(p, hull[i], hull[(i + 1) % hull.Length])));
            if (near > 1) hole = hole?.Expand(p) ?? new Rect2(p, Vector2.Zero);
        }
        if (hole is not { } h) return new[] { hull };
        var sides = new List<Vector2[]>();
        foreach (var side in new[] { new Rect2(-Far, -Far, h.Position.X + Far, 2 * Far), new Rect2(h.End.X, -Far, Far, 2 * Far),
            new Rect2(h.Position.X, -Far, h.Size.X, h.Position.Y + Far), new Rect2(h.Position.X, h.End.Y, h.Size.X, Far) })
            sides.AddRange(Polygons.Common(hull, new[] { side.Position, new(side.End.X, side.Position.Y), side.End, new(side.Position.X, side.End.Y) }));
        return sides.ToArray();
    }

    /// <summary>A band of one width along the inside of <paramref name="hull"/> that covers <paramref name="area"/>: one piece a side.</summary>
    static Vector2[][] Band(Vector2[] hull, float area)
    {
        // the corners that are only pixel steps go
        var line = new List<Vector2>(hull);
        for (int i = 0; i < line.Count && line.Count > 3;)
        {
            var (a, b) = (line[(i + line.Count - 1) % line.Count], line[(i + 1) % line.Count]);
            if (line[i].DistanceTo(Geometry2D.GetClosestPointToSegment(line[i], a, b)) < 1.5f) { line.RemoveAt(i); i = 0; }
            else i++;
        }
        int n = line.Count;
        float round = 0, turn = 0;
        for (int i = 0; i < n; i++)
        {
            round += line[i].DistanceTo(line[(i + 1) % n]);
            turn += (line[(i + 1) % n] - line[i]).Cross(line[(i + 2) % n] - line[(i + 1) % n]);
        }
        // the step from each corner to the inner one, for a width of 1: both sides moved in by it
        var steps = new Vector2[n];
        for (int i = 0; i < n; i++)
        {
            var (from, to) = ((line[i] - line[(i + n - 1) % n]).Normalized(), (line[(i + 1) % n] - line[i]).Normalized());
            var (u, v) = (from.Orthogonal() * -Math.Sign(turn), to.Orthogonal() * -Math.Sign(turn));
            steps[i] = (u + v) / (1 + u.Dot(v));
        }
        var pieces = new Vector2[n][];
        float width = area / round;
        for (int pass = 0; pass < 6; pass++)
        {
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                pieces[i] = new[] { line[i], line[j], line[j] + steps[j] * width, line[i] + steps[i] * width };
            }
            width *= area / Covered(pieces);
        }
        return pieces;
    }
}

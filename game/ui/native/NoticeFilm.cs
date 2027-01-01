using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// A clip that plays once over the field (a line, a toast), from the layout of the player's own movie file: each child is a layer that
/// follows the clip's frames, a clip inside it plays from the frame it comes in on, and its texts are drawn when they change. The
/// canvas says which frame shows; nothing runs or is drawn between two frames, and nothing at all while the clip does not show.
/// </summary>
/// <remarks>Measured on the running movies: the clips inside run with the one they are in, go on to their last frame and stand there.
/// The few that go round for ever are named by the canvas; their clock runs on over the turn of the one around them.</remarks>
sealed class NoticeFilm
{
    /// <summary>What the canvas says about a clip, by the names on the way down to a child (<c>step1/textField</c>; children without
    /// a name do not count).</summary>
    public sealed class Rules
    {
        /// <summary>Clips that go round; an empty name is every clip without one, <c>@19</c> the one at that depth.</summary>
        public string[] Loops = [];
        /// <summary>So does every clip that has no code on its frames, as in the movie.</summary>
        public bool GoesOn;
        /// <summary>The clips that go round do so on the renderer's own clock, which costs nothing from frame to frame but starts at any of their frames.</summary>
        public bool Free;
        /// <summary>So do those that come in later, if they come in out of nothing: nobody sees at which of their frames.</summary>
        public bool FreeLate;
        /// <summary>Children the canvas draws itself (<see cref="Hole"/>).</summary>
        public string[] Holes = [];
        /// <summary>Children the canvas moves: <see cref="Hole"/> is then a layer around them.</summary>
        public string[] Moved = [];
        /// <summary>Children that are not there; <c>@19</c> is the one without a name at that depth.</summary>
        public string[] Without = [];
        /// <summary>Clips that begin again at a frame of the one they are in.</summary>
        public (string Name, int At)[] Begins = [];
        /// <summary>Looks: a clip that has one of these labels stands at it.</summary>
        public string[] Looks = [];
        /// <summary>The clips of the movie that have a look in them, as far as they were asked for: the layout does not change.</summary>
        internal readonly ConcurrentDictionary<string, bool> Stands = new();
        /// <summary>The clip's own masks cut what lies behind them, where they are rectangles.</summary>
        public bool Cuts;
        /// <summary>They cut as well where they are other shapes.</summary>
        public bool CutsShapes;
        /// <summary>A colour that is added to a child changes from frame to frame.</summary>
        public bool Flashes;
        /// <summary>Clips that stand in one of their labelled states: <see cref="Pose"/> says in which. One without a name goes by the
        /// name of the clip it is in.</summary>
        public string[] States = [];
        public static readonly Rules None = new();
    }

    enum Kind { Still, Grid, Words, Lights, Clip, Hole, Spin, Book, State }

    /// <summary>A text of the clip.</summary>
    public sealed class Words
    {
        public string Name { get; init; }
        public DrawLayer Layer { get; init; }
        /// <summary>The field in the movie's layout.</summary>
        public PictureText Field { get; init; }
        /// <summary>Where the layout puts the field on its clip, when the words are a child of their own.</summary>
        public Vector2 At { get; init; }
        public string Text { get; private set; } = "";
        Color? color;
        bool drawn = true;
        float zoom = 1;

        public void Say(string text, Color? inColor = null)
        {
            if (text == Text && color == inColor) return;
            (Text, color, drawn) = (text, inColor, false);
        }

        internal void Renew() => drawn = false;

        /// <summary>The clip shows the text this much larger than it stands: its letters are drawn for a size from there up, in a few
        /// steps, not again on every frame.</summary>
        internal void Magnify(float by)
        {
            float step = by <= 1.05f ? 1 : by <= 1.4f ? 1.4f : by <= 2 ? 2 : MathF.Ceiling(by);
            if (step == zoom) return;
            (zoom, drawn) = (step, false);
        }

        internal void Draw(TextPainter painter, Action<Words, Color?> write)
        {
            if (drawn) return;
            drawn = true;
            Layer.Clear();
            if (Text.Length == 0) return;
            float around = painter.Zoom;        // of what the canvas has the clip in
            painter.Zoom = around * zoom;
            try { write(this, color); }
            finally { painter.Zoom = around; }
        }
    }

    sealed class Child
    {
        public NativeSweep.Part Part;
        /// <summary>How it stands on the clip itself, also when a mask is in between.</summary>
        public NativeSweep.Part Own;
        public DrawLayer Layer;
        public LayerTrack Track;
        public SweepSteps Lights;
        public NoticeFilm Film;
        public Words Words;
        public int FirstText, Texts;        // the texts of its picture
        public string Grid, Book;
        public int Page = -1, Begins;
        public bool Loops, Adds;
        public (Vector2 X, Vector2 Y) Stretched;
    }

    /// <summary>A clip that stands in a state.</summary>
    sealed class Posed
    {
        public string Name, Path, State;
        public DrawLayer Layer, Light;
        public bool Adds;
    }

    readonly NativeWindowCanvas canvas;
    readonly NativePictures pics;
    readonly List<Child> children = new();
    readonly List<Words> words;
    readonly Dictionary<string, DrawLayer> holes;
    readonly List<Posed> posed;
    readonly int frames;
    readonly bool runs;
    readonly int look;
    readonly List<LayerTrack> covers = new();
    NativeSweep.Cover cover;
    DrawLayer covered;
    int shown = -1, shownClock = -1, shownRan = -1;
    float shownSize;

    /// <summary>The frames of the clip.</summary>
    public int Frames => frames;
    public IReadOnlyList<Words> Texts => words;

    public NoticeFilm(NativeWindowCanvas canvas, NativePictures pics, DrawLayer under, string symbol, Rules rules = null, bool add = false)
        : this(canvas, pics, under, symbol, rules ?? Rules.None, add, "", new(), new(), new()) { }

    NoticeFilm(NativeWindowCanvas canvas, NativePictures pics, DrawLayer under, string symbol, Rules rules, bool add, string way, List<Words> words, Dictionary<string, DrawLayer> holes, List<Posed> posed)
    {
        (this.canvas, this.pics, this.words, this.holes, this.posed) = (canvas, pics, words, holes, posed);
        frames = Math.Max(1, pics.Timeline(symbol).Frames);
        runs = frames > 1;
        look = LookOf(pics, symbol, rules);
        foreach (var part in Children(pics, symbol, rules.CutsShapes && way.Length == 0))
        {
            if (!Within(part, look)) continue;
            string path = PathOf(pics, symbol, part), name = NameOf(way, part);
            if (Out(rules, way, part, name)) continue;
            bool added = add || part.Add;
            var around = under;
            if (part.Name != null && Array.IndexOf(rules.Moved, name) >= 0) holes[name] = around = canvas.NewLayer(under);
            var moves = part;
            if ((rules.Cuts || rules.CutsShapes) && way.Length == 0 && part.Behind is { } mask && (mask.Id < 0 || rules.CutsShapes)) (around, moves) = Covered(mask, part, around);
            var child = new Child { Part = moves, Own = part, Layer = canvas.NewLayer(around, added), Adds = added, Loops = Turns(rules, way, part, name) || rules.GoesOn && part.Name == null && pics.PlaysOn(path) };
            bool flashes = rules.Flashes && AddedColour.Changes(part);
            if (!flashes && Material(part, added) is { } tint) RenderingServer.CanvasItemSetMaterial(child.Layer.Id, tint.GetRid());
            foreach (var (clip, start) in rules.Begins) if (part.Name != null && clip == name) child.Begins = start;
            var kind = KindOf(pics, part, path, name, rules, look);
            if (kind != Kind.Grid) child.Track = new LayerTrack(child.Layer, moves, flashes);
            switch (kind)
            {
                case Kind.Still:
                    var picture = part.Pictures != null ? part.Pictures[0] : pics.Get(path);
                    DrawWhole(child.Layer, picture, added);
                    if (!added && picture.HasAdd) NativeWindowCanvas.DrawPicture(canvas.NewLayer(child.Layer, true), picture, Vector2.Zero, true);
                    (child.FirstText, child.Texts) = (words.Count, picture.Texts.Count);
                    foreach (var t in picture.Texts) words.Add(new Words { Name = Join(name, t.Name), Layer = canvas.NewLayer(child.Layer), Field = t });
                    break;
                case Kind.Words: words.Add(child.Words = new Words { Name = name, Layer = canvas.NewLayer(child.Layer), Field = pics.FieldAt(symbol, part.Depth, part.First), At = part.Frames[part.First].Xf.Origin }); break;
                case Kind.Lights:
                    child.Lights = new SweepSteps(canvas, child.Layer, pics.Sweep(path, stencils: true), added, moves: true);
                    runs |= child.Lights.Frames > 1;
                    break;
                case Kind.Clip:
                    child.Film = new NoticeFilm(canvas, pics, child.Layer, path, rules, added, name, words, holes, posed);
                    runs |= child.Film.runs;
                    break;
                case Kind.Grid: child.Grid = path; break;
                case Kind.Spin when pics.IsBook(path): SpinBook(child.Layer, path, added); break;
                case Kind.Spin: Spin(child.Layer, pics.Sweep(path, stencils: true), added); break;
                case Kind.Book: child.Book = path; runs = true; break;
                case Kind.Hole: holes[name] = child.Layer; break;
                case Kind.State: posed.Add(new Posed { Name = name, Path = path, Layer = child.Layer, Adds = added }); break;
            }
            children.Add(child);
        }
    }

    /// <summary>The layer a mask cuts, for the children behind it, and how one of them moves in it.</summary>
    (DrawLayer, NativeSweep.Part) Covered(NativeSweep.Cover mask, NativeSweep.Part part, DrawLayer under)
    {
        if (cover != mask)
        {
            (cover, covered) = (mask, canvas.NewLayer(under));
            if (mask.Shape != null) NativeSweep.FillStencil(covered, mask.Shape);
            else
            {
                RenderingServer.CanvasItemSetCustomRect(covered.Id, true, mask.Box);
                RenderingServer.CanvasItemSetClip(covered.Id, true);
            }
            covers.Add(new LayerTrack(covered, new NativeSweep.Part { Frames = Array.ConvertAll(mask.Frames, static xf => (xf, Colors.White)) }));
        }
        var inside = new (Transform2D, Color)[part.Frames.Length];
        for (int i = 0; i < inside.Length; i++) inside[i] = (i < mask.Frames.Length ? mask.Frames[i].AffineInverse() * part.Frames[i].Xf : part.Frames[i].Xf, part.Frames[i].Mul);
        return (covered, new NativeSweep.Part { Name = part.Name, Depth = part.Depth, First = part.First, Add = part.Add, Frames = inside, Adds = part.Adds });
    }

    /// <summary>The clip's mask is so large, in its own units: the movie's code changes it.</summary>
    public void Cut(Rect2 box)
    {
        if (covered == null || box == cut) return;
        cut = box;
        if (cover.Shape == null) { RenderingServer.CanvasItemSetCustomRect(covered.Id, true, box); return; }
        Vector2 a = box.Position, b = a + new Vector2(box.Size.X, 0), c = box.End, d = a + new Vector2(0, box.Size.Y);
        covered.Clear();
        NativeSweep.FillStencil(covered, [a, b, c, a, c, d]);
    }
    Rect2 cut;

    readonly List<ShaderMaterial> tints = new();

    /// <summary>What a child's layer needs besides its light: it darkens, or one colour is added to it all the time it shows.</summary>
    Material Material(NativeSweep.Part part, bool added)
    {
        if (part.Adds == null) return part.Multiplies ? MultiplyBlend.Material : null;
        var plus = part.Adds[Math.Min(part.First, part.Adds.Length - 1)];
        var tint = new ShaderMaterial { Shader = ColorMap.ShaderOf(added ? 1 : part.Multiplies ? 2 : 0) };
        ColorMap.Set(tint, new ColorMap(new(1, 0, 0, 0), new(0, 1, 0, 0), new(0, 0, 1, 0), new(0, 0, 0, 1), new(plus.R, plus.G, plus.B, plus.A)));
        tints.Add(tint);
        return tint;
    }

    /// <summary>A clip that goes round all the time is played by the renderer: what stands still in it as one picture, the others in as
    /// few layers as their order and their lights allow.</summary>
    void Spin(DrawLayer under, NativeSweep clip, bool added)
    {
        DrawLayer l = null, around = under;
        Vector2[] cut = null;
        bool adds = false, moving = false;
        foreach (var part in clip.Parts.OrderBy(static p => p.Depth).ThenBy(static p => p.First))
        {
            bool lights = added || part.Add, changes = AddedColour.Changes(part), stands = !changes && part.Mask == null && part.Stands(clip.Frames);
            var own = changes ? null : Material(part, lights);
            if (part.Stencil != cut)
            {
                (cut, around, l) = (part.Stencil, part.Stencil == null ? under : canvas.NewLayer(under), null);
                if (cut != null) NativeSweep.FillStencil(around, cut);
            }
            if (l == null || own != null || changes || lights != adds || stands && moving)
            {
                (l, adds, moving) = (canvas.NewLayer(around, lights), lights, false);
                if (own != null) RenderingServer.CanvasItemSetMaterial(l.Id, own.GetRid());
            }
            if (stands) NativeSweep.DrawPart(l, part, 0, part.At(0));
            else if (changes) DrawAdded(l, around, clip, part);
            else clip.Draw(l, only: part);
            moving |= !stands;
            if (own != null || changes) l = null;
        }
    }

    void DrawAdded(DrawLayer l, DrawLayer around, NativeSweep clip, NativeSweep.Part part)
    {
        var (picture, added) = AddedColour.Split(part);
        clip.Draw(l, only: picture);
        var over = canvas.NewLayer(around);
        RenderingServer.CanvasItemSetMaterial(over.Id, AddedColour.Material.GetRid());
        clip.Draw(over, only: added);
    }

    void SpinBook(DrawLayer l, string path, bool added)
    {
        int all = pics.Timeline(path).Frames;
        for (int f = 0; f < all; f++)
        {
            RenderingServer.CanvasItemAddAnimationSlice(l.Id, all / pics.Rate, f / pics.Rate, (f + 1) / pics.Rate);
            DrawWhole(l, pics.Get(path, f), added);
        }
    }

    /// <summary>The frame of the look a clip stands at, -1 for one that plays.</summary>
    static int LookOf(NativePictures pics, string symbol, Rules rules)
    {
        foreach (string label in rules.Looks)
            if (pics.Timeline(symbol).Labels.TryGetValue(label, out int frame)) return frame;
        return -1;
    }

    /// <summary>A clip has a look, or one further down in it does.</summary>
    static bool Stands(NativePictures pics, string path, Rules rules)
    {
        if (rules.Looks.Length == 0 || pics.IsShape(path) || pics.IsText(path)) return false;
        if (rules.Stands.TryGetValue(path, out bool stands)) return stands;
        return rules.Stands[path] = LookOf(pics, path, rules) >= 0 || Children(pics, path).Any(part => Stands(pics, PathOf(pics, path, part), rules));
    }

    static bool Within(NativeSweep.Part part, int look) => look < 0 || part.First <= look && look < part.Frames.Length && part.Frames[look].Mul.A > 0;

    /// <summary>Asks for all the clip shows, before it is made.</summary>
    public static void Ask(NativePictures pics, string symbol, Rules rules = null) => Ask(pics, symbol, rules ?? Rules.None, "");

    static void Ask(NativePictures pics, string symbol, Rules rules, string way)
    {
        pics.Timeline(symbol);
        int look = LookOf(pics, symbol, rules);
        foreach (var part in Children(pics, symbol, rules.CutsShapes && way.Length == 0))
        {
            if (!Within(part, look)) continue;
            string path = PathOf(pics, symbol, part), name = NameOf(way, part);
            if (Out(rules, way, part, name)) continue;
            switch (KindOf(pics, part, path, name, rules, look))
            {
                case Kind.Still when part.Pictures == null: pics.Get(path); break;
                case Kind.Lights: pics.Sweep(path, stencils: true); break;
                case Kind.Spin when !pics.IsBook(path): pics.Sweep(path, stencils: true); break;
                case Kind.Book or Kind.Spin: for (int f = pics.Timeline(path).Frames - 1; f >= 0; f--) pics.Get(path, f); break;
                case Kind.Clip: Ask(pics, path, rules, name); break;
                case Kind.State:
                    foreach (string label in pics.Timeline(path).Labels.Keys) pics.Get(path, pics.State(path, label).First);
                    break;
                case Kind.Grid:
                    foreach (var (xf, mul) in part.Frames) if (mul.A > 0) pics.Get(path, 0, xf.Basis());
                    break;
            }
        }
    }

    static IEnumerable<NativeSweep.Part> Children(NativePictures pics, string symbol, bool stencils = false) => pics.Tracks(symbol, stencils).Parts.OrderBy(static p => p.Depth).ThenBy(static p => p.First);

    static string PathOf(NativePictures pics, string symbol, NativeSweep.Part part) => pics.Short($"{symbol}/@{part.Depth},{part.First}");
    static string NameOf(string way, NativeSweep.Part part) => part.Name == null ? way : Join(way, part.Name);
    /// <summary>What has no name of its own goes by the name of the clip it is in.</summary>
    static string Join(string way, string name) => string.IsNullOrEmpty(name) ? way : way.Length == 0 ? name : way + "/" + name;

    static Kind KindOf(NativePictures pics, NativeSweep.Part part, string path, string name, Rules rules, int look)
    {
        if (part.Name != null && Array.IndexOf(rules.Holes, name) >= 0) return Kind.Hole;
        if (Array.IndexOf(rules.States, name) >= 0 && pics.Timeline(path).Labels.Count > 0) return Kind.State;
        if (pics.HasGrid(path))
        {
            // a box with words that is never stretched is a picture like any other: the words of a stretched one are not the film's
            foreach (var (xf, _) in part.Frames) if (xf.Basis() != Transform2D.Identity) return Kind.Grid;
            if (pics.Get(path).Texts.Count == 0) return Kind.Grid;
            return Kind.Still;
        }
        // what stands at a look does so whatever the clips around it do, which then are not one picture
        if (Stands(pics, path, rules)) return Kind.Clip;
        if (part.Pictures != null && (!Below(name, rules) || One(pics, path))) return Kind.Still;
        if (pics.IsText(path)) return Kind.Words;
        if (rules.Free && (part.First == 0 || look >= 0 || rules.FreeLate && part.First < part.Frames.Length && part.Frames[part.First].Mul.A == 0) && Turns(rules, name, part, name) && pics.Timeline(path).Frames > 1 && (pics.IsBook(path) || Flat(pics, path))) return Kind.Spin;
        if (pics.IsBook(path)) return Kind.Book;
        // the shared lights are clips of their own movie; a mask cuts what the sweep shows
        if (pics.MovieOf(path) != pics.Movie || pics.HasMask(path) && (name.Length == 0 || !Below(name, rules))) return Kind.Lights;
        return pics.IsShape(path) ? Kind.Still : Kind.Clip;
    }

    /// <summary>One picture all the way down: nothing in it has a name or frames.</summary>
    static bool One(NativePictures pics, string path)
    {
        if (pics.IsShape(path)) return true;
        if (pics.HasMask(path) || pics.Timeline(path).Frames > 1) return false;
        foreach (var part in Children(pics, path)) if (part.Name != null || part.Pictures == null || !One(pics, PathOf(pics, path, part))) return false;
        return true;
    }

    /// <summary>A clip whose own children are pictures, whatever their names are.</summary>
    static bool Flat(NativePictures pics, string path)
    {
        foreach (var part in Children(pics, path)) if (!One(pics, PathOf(pics, path, part))) return false;
        return true;
    }

    /// <summary>The canvas has a say about a child further down: the clip cannot be one picture.</summary>
    static bool Below(string name, Rules rules)
    {
        foreach (var some in (string[][])[rules.Holes, rules.Moved, rules.Without, rules.States])
            foreach (string s in some)
                if (name.Length == 0 || s.Length > name.Length && s[name.Length] == '/' && s.StartsWith(name, StringComparison.Ordinal)) return true;
        return false;
    }

    /// <summary>The layer of a child the canvas draws; null when the clip has none.</summary>
    public DrawLayer Hole(string name) => holes.GetValueOrDefault(name);

    static bool Out(Rules rules, string way, NativeSweep.Part part, string name) => rules.Without.Length > 0 && (Array.IndexOf(rules.Without, name) >= 0
        || part.Name == null && Array.IndexOf(rules.Without, Join(way, "@" + part.Depth)) >= 0);

    static bool Turns(Rules rules, string way, NativeSweep.Part part, string name) => Array.IndexOf(rules.Loops, name) >= 0
        || part.Name == null && Array.IndexOf(rules.Loops, Join(way, "@" + part.Depth)) >= 0;

    /// <summary>Puts the clips of a name in a state; one they do not have, or null, shows nothing.</summary>
    public void Pose(string name, string state)
    {
        foreach (var p in posed)
        {
            if (p.Name != name || p.State == state) continue;
            p.State = state;
            p.Layer.Clear();
            p.Light?.Clear();
            if (state == null || !pics.Timeline(p.Path).Labels.ContainsKey(state)) continue;
            var picture = pics.Get(p.Path, pics.State(p.Path, state).First);
            DrawWhole(p.Layer, picture, p.Adds);
            if (!p.Adds && picture.HasAdd) NativeWindowCanvas.DrawPicture(p.Light ??= canvas.NewLayer(p.Layer, true), picture, Vector2.Zero, true);
        }
    }

    /// <summary>Whether the clips of a name have a state.</summary>
    public bool Has(string name, string state)
    {
        foreach (var p in posed) if (p.Name == name) return pics.Timeline(p.Path).Labels.ContainsKey(state);
        return false;
    }

    /// <summary>A text of the clip by its name; null when it has none.</summary>
    public Words Text(string name)
    {
        foreach (var w in words) if (w.Name == name) return w;
        return null;
    }

    /// <summary>Where the space of a text's field is on the clip in the frame that shows, and how much of it shows; null when it does not.</summary>
    public (Transform2D Xf, float Alpha)? PlaceOf(Words w)
    {
        foreach (var c in children)
        {
            if (c.Track == null || !c.Track.Seen(shown)) continue;
            int index = words.IndexOf(w);
            (Transform2D Xf, float Alpha)? inside = c.Words == w || index >= c.FirstText && index < c.FirstText + c.Texts ? (Transform2D.Identity, 1) : c.Film?.PlaceOf(w);
            if (inside is not { } at) continue;
            var (xf, mul) = c.Part.Frames[shown];
            return (xf * at.Xf, mul.A * at.Alpha);
        }
        return null;
    }

    /// <summary>All texts are to be written again: the size of the letters or of the screen's pixels changed.</summary>
    public void Renew() { foreach (var w in words) w.Renew(); }

    /// <summary>Writes the texts that changed.</summary>
    public void Write(Action<Words, Color?> write) { foreach (var w in words) w.Draw(canvas.Painter, write); }

    /// <summary>Shows a frame of the clip, counted from 0.</summary>
    public void Show(int frame) => Show(frame, frame, frame, 1);

    /// <summary>The same for a clip whose frames jump or begin again: what is in it from its first frame on has played for
    /// <paramref name="ran"/> frames, the others play from the frame they come in on.</summary>
    public void ShowRan(int frame, int ran) => Show(frame, frame, ran, 1);

    /// <summary>Shows a frame the clip stands on while the clips in it go on: they are <paramref name="clock"/> frames old.</summary>
    public void Show(int frame, int clock) => Show(frame, clock, clock, 1);

    /// <summary>The same for a clip that stood and now goes: what comes in with the frame <paramref name="goes"/> or later is as old as the
    /// clip's own frames say.</summary>
    public void Show(int frame, int clock, int goes) => Show(frame, clock, clock, 1, goes);

    void Show(int frame, int clock, int ran, float size, int goes = int.MaxValue)
    {
        if (look >= 0) frame = look;
        if (frame == shown && size == shownSize && (clock == shownClock && ran == shownRan || !runs)) return;
        (shown, shownClock, shownRan, shownSize) = (frame, clock, ran, size);
        foreach (var c in covers) c.Show(frame);
        foreach (var c in children)
        {
            if (c.Grid != null) { Stretch(c, frame); continue; }
            c.Track.Show(frame);
            if (c.Lights == null && c.Film == null && c.Words == null && c.Book == null || !c.Track.Seen(frame)) continue;
            float large = size * c.Own.Frames[frame].Xf.Y.Length();
            if (c.Words != null) { c.Words.Magnify(large); continue; }
            int first = look >= 0 ? 0 : c.Part.First, at = Math.Max(0, (first == 0 ? ran : first >= goes ? frame : clock) - first + (first > 1 ? 1 : 0));
            if (c.Begins > 0 && at >= c.Begins) at -= c.Begins;
            int all = c.Book != null ? pics.Timeline(c.Book).Frames : c.Lights?.Frames ?? c.Film.frames, own = c.Loops ? at % all : Math.Min(at, all - 1);
            if (c.Lights != null) c.Lights.Show(own);
            else if (c.Film != null) c.Film.Show(own, c.Loops ? own : at, at, large);
            else if (own != c.Page)
            {
                c.Page = own;
                c.Layer.Clear();
                DrawWhole(c.Layer, pics.Get(c.Book, own), c.Adds);
            }
        }
    }

    /// <summary>A plate with a grid keeps its corners at every size: it is drawn at the size it has, and only its place and
    /// colour are the layer's.</summary>
    void Stretch(Child c, int frame)
    {
        bool seen = frame < c.Part.Frames.Length && c.Part.Frames[frame].Mul.A > 0;
        RenderingServer.CanvasItemSetVisible(c.Layer.Id, seen);
        if (!seen) return;
        var (xf, mul) = c.Part.Frames[frame];
        RenderingServer.CanvasItemSetTransform(c.Layer.Id, new Transform2D(0, xf.Origin));
        RenderingServer.CanvasItemSetModulate(c.Layer.Id, mul);
        if (c.Stretched == (xf.X, xf.Y)) return;
        c.Stretched = (xf.X, xf.Y);
        c.Layer.Clear();
        DrawWhole(c.Layer, pics.Get(c.Grid, 0, xf.Basis()), c.Adds);
    }

    /// <summary>All pieces of a picture on a layer that lights; on another one only those that do not.</summary>
    static void DrawWhole(DrawLayer l, NativePicture p, bool adds)
    {
        NativeWindowCanvas.DrawPicture(l, p, Vector2.Zero);
        if (adds) NativeWindowCanvas.DrawPicture(l, p, Vector2.Zero, true);
    }
}

static class FilmTransforms
{
    /// <summary>A placement without its place.</summary>
    public static Transform2D Basis(this Transform2D xf) => new(xf.X, xf.Y, Vector2.Zero);
}

using System;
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
        /// <summary>Children the canvas draws itself (<see cref="Hole"/>).</summary>
        public string[] Holes = [];
        /// <summary>Children the canvas moves: <see cref="Hole"/> is then a layer around them.</summary>
        public string[] Moved = [];
        /// <summary>Children that are not there.</summary>
        public string[] Without = [];
        /// <summary>Clips that stand in one of their labelled states: <see cref="Pose"/> says in which. One without a name goes by the
        /// name of the clip it is in.</summary>
        public string[] States = [];
        public static readonly Rules None = new();
    }

    enum Kind { Still, Grid, Words, Lights, Clip, Hole, State }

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
            painter.Zoom = zoom;
            try { write(this, color); }
            finally { painter.Zoom = 1; }
        }
    }

    sealed class Child
    {
        public NativeSweep.Part Part;
        public DrawLayer Layer;
        public LayerTrack Track;
        public SweepSteps Lights;
        public NoticeFilm Film;
        public Words Words;
        public int FirstText, Texts;        // the texts of its picture
        public string Grid;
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
    int shown = -1, shownClock = -1;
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
        foreach (var part in Children(pics, symbol))
        {
            string path = PathOf(symbol, part), name = NameOf(way, part);
            if (Array.IndexOf(rules.Without, name) >= 0) continue;
            bool added = add || part.Add;
            var around = under;
            if (part.Name != null && Array.IndexOf(rules.Moved, name) >= 0) holes[name] = around = canvas.NewLayer(under);
            var child = new Child { Part = part, Layer = canvas.NewLayer(around, added), Adds = added, Loops = Turns(rules, way, part, name) };
            var kind = KindOf(pics, part, path, name, rules);
            if (kind != Kind.Grid) child.Track = new LayerTrack(child.Layer, part);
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
                case Kind.Hole: holes[name] = child.Layer; break;
                case Kind.State: posed.Add(new Posed { Name = name, Path = path, Layer = child.Layer, Adds = added }); break;
            }
            children.Add(child);
        }
    }

    /// <summary>Asks for all the clip shows, before it is made.</summary>
    public static void Ask(NativePictures pics, string symbol, Rules rules = null) => Ask(pics, symbol, rules ?? Rules.None, "");

    static void Ask(NativePictures pics, string symbol, Rules rules, string way)
    {
        pics.Timeline(symbol);
        foreach (var part in Children(pics, symbol))
        {
            string path = PathOf(symbol, part), name = NameOf(way, part);
            if (Array.IndexOf(rules.Without, name) >= 0) continue;
            switch (KindOf(pics, part, path, name, rules))
            {
                case Kind.Still when part.Pictures == null: pics.Get(path); break;
                case Kind.Lights: pics.Sweep(path, stencils: true); break;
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

    static IEnumerable<NativeSweep.Part> Children(NativePictures pics, string symbol) => pics.Tracks(symbol).Parts.OrderBy(static p => p.Depth).ThenBy(static p => p.First);

    static string PathOf(string symbol, NativeSweep.Part part) => $"{symbol}/@{part.Depth},{part.First}";
    static string NameOf(string way, NativeSweep.Part part) => part.Name == null ? way : Join(way, part.Name);
    static string Join(string way, string name) => way.Length == 0 ? name : way + "/" + name;

    static Kind KindOf(NativePictures pics, NativeSweep.Part part, string path, string name, Rules rules)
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
        if (part.Pictures != null && !Below(name, rules)) return Kind.Still;
        if (pics.IsText(path)) return Kind.Words;
        // the shared lights are clips of their own movie; a mask cuts what the sweep shows
        if (pics.MovieOf(path) != pics.Movie || pics.HasMask(path)) return Kind.Lights;
        return pics.IsShape(path) ? Kind.Still : Kind.Clip;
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
    public void Show(int frame) => Show(frame, frame, 1);

    /// <summary>Shows a frame the clip stands on while the clips in it go on: they are <paramref name="clock"/> frames old.</summary>
    public void Show(int frame, int clock) => Show(frame, clock, 1);

    void Show(int frame, int clock, float size)
    {
        if (frame == shown && size == shownSize && (clock == shownClock || !runs)) return;
        (shown, shownClock, shownSize) = (frame, clock, size);
        foreach (var c in children)
        {
            if (c.Grid != null) { Stretch(c, frame); continue; }
            c.Track.Show(frame);
            if (c.Lights == null && c.Film == null && c.Words == null || !c.Track.Seen(frame)) continue;
            float large = size * c.Part.Frames[frame].Xf.Y.Length();
            if (c.Words != null) { c.Words.Magnify(large); continue; }
            int first = c.Part.First, at = Math.Max(0, clock - first + (first > 1 ? 1 : 0));
            int all = c.Lights?.Frames ?? c.Film.frames, own = c.Loops ? at % all : Math.Min(at, all - 1);
            if (c.Lights != null) c.Lights.Show(own); else c.Film.Show(own, at, large);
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

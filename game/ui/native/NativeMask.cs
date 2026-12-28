using Godot;
using Ms2.Swf;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// A masking figure that is no box (the tiles a title bar's light shines on). A canvas item can only be cut to a rectangle, so the
/// figure becomes one small picture of its pixels, and the light's canvas item draws through a material that reads it: no work per
/// frame on our side, and nothing of the light itself is made anew.
/// </summary>
public sealed class NativeMask
{
    /// <summary>The figure's place in the picture, with one empty pixel around it, so that nothing shows beside it.</summary>
    public readonly Rect2I Box;
    byte[] dots;                // until the picture is made
    ShaderMaterial material;
    ImageTexture texture;

    static readonly StringName pMask = "mask", pBox = "box";
    static Shader shader;

    // A centred window can stand on half pixels: a pixel's middle then lies between two dots of the figure. The small step takes the
    // dot the original window's outlines take there, the right one and the lower one.
    const string Code = """
        shader_type canvas_item;
        render_mode blend_add;
        uniform sampler2D mask : filter_nearest, repeat_disable;
        uniform vec4 box;
        varying vec2 at;
        void vertex() { at = (VERTEX - box.xy + vec2(0.02)) / box.zw; }
        void fragment() { COLOR.a *= texture(mask, at).r; }
        """;

    /// <summary>This class's shader, for the compile check.</summary>
    internal static IEnumerable<(string Name, string Code)> ShaderForms() { yield return ("NativeMask.add", Code); }

    /// <summary>A pixel belongs to the figure when its middle lies inside: an odd number of the outlines' edges is left of it.</summary>
    internal NativeMask(IReadOnlyList<Vector2[]> outlines)
    {
        Rect2 all = default;
        bool any = false;
        foreach (var o in outlines)
            foreach (var p in o) { all = any ? all.Expand(p) : new Rect2(p, Vector2.Zero); any = true; }
        var from = (Vector2I)all.Position.Floor() - Vector2I.One;
        Box = new Rect2I(from, (Vector2I)all.End.Ceil() + Vector2I.One - from);
        dots = new byte[Box.Size.X * Box.Size.Y];
        var edges = new List<float>();
        for (int y = 0; y < Box.Size.Y; y++)
        {
            float line = from.Y + y + 0.5f;
            edges.Clear();
            foreach (var o in outlines)
                for (int i = 0; i < o.Length; i++)
                {
                    Vector2 a = o[i], b = o[(i + 1) % o.Length];
                    if (a.Y <= line != b.Y <= line) edges.Add(a.X + (line - a.Y) * (b.X - a.X) / (b.Y - a.Y));
                }
            edges.Sort();
            for (int i = 0; i + 1 < edges.Count; i += 2)
                for (int x = Math.Max(0, (int)MathF.Ceiling(edges[i] - from.X - 0.5f)); x < Box.Size.X && from.X + x + 0.5f < edges[i + 1]; x++)
                    dots[y * Box.Size.X + x] = 255;
        }
    }

    /// <summary>The adding material of a canvas item whose pictures show through the figure only.</summary>
    public Material Light()
    {
        if (material != null) return material;
        texture = ImageTexture.CreateFromImage(Image.CreateFromData(Box.Size.X, Box.Size.Y, false, Image.Format.R8, dots));
        dots = null;
        material = new ShaderMaterial { Shader = shader ??= new Shader { Code = Code } };
        material.SetShaderParameter(pMask, texture);
        material.SetShaderParameter(pBox, new Vector4(Box.Position.X, Box.Position.Y, Box.Size.X, Box.Size.Y));
        return material;
    }

    /// <summary>Issues a picture's added pieces. Their corners are given where they stand, not through a transform: the material
    /// finds a point's place in the figure by them.</summary>
    public static void Draw(DrawLayer layer, NativePicture picture)
    {
        foreach (var q in picture.Quads) if (q.Add) Issue(layer, q, Transform2D.Identity, 1);
    }

    static void Issue(DrawLayer layer, in PictureQuad q, Transform2D place, float alpha)
    {
        var mul = q.Mul with { A = q.Mul.A * alpha };
        if (q.Tex == null || mul.A <= 0) return;
        var (d, s, size) = (q.Dst, q.Src, q.Tex.GetSize());
        var to = q.Turned ? place * q.Xf : place;
        RenderingServer.CanvasItemAddPrimitive(layer.Id,
            [to * d.Position, to * new Vector2(d.End.X, d.Position.Y), to * d.End, to * new Vector2(d.Position.X, d.End.Y)],
            [mul, mul, mul, mul],
            [s.Position / size, new Vector2(s.End.X, s.Position.Y) / size, s.End / size, new Vector2(s.Position.X, s.End.Y) / size], q.Tex.GetRid());
        layer.Pages.Add(q.Tex);
    }

    /// <summary>Lets a light run in a layer of its own: every frame in which it reaches the figure is issued now, the renderer shows the
    /// one whose time it is.</summary>
    public static void Play(DrawLayer layer, NativePictures pics, NativePictures.MaskedLight light, double fps)
    {
        RenderingServer.CanvasItemSetMaterial(layer.Id, light.Figure.Light().GetRid());
        var pic = pics.Get(light.Symbol);
        var (box, figure) = (pic.Bounds, (Rect2)light.Figure.Box);
        for (int f = 0; f < light.Frames; f++)
        {
            var (at, alpha) = light.Child.At(f);
            var place = light.Place * at;
            if (alpha <= 0 || !(place * box).Intersects(figure)) continue;
            RenderingServer.CanvasItemAddAnimationSlice(layer.Id, light.Frames / fps, f / fps, (f + 1) / fps);
            foreach (var q in pic.Quads) Issue(layer, q, place, alpha);
        }
    }
}

public sealed partial class NativePictures
{
    readonly Dictionary<(string, Vector2), NativeMask> figures = new();

    /// <summary>The figure a symbol's own mask shows its pictures through, the symbol standing at <paramref name="at"/>; null when it
    /// has none or it is a plain box, which the pictures are cut to anyway.</summary>
    public NativeMask Mask(string symbol, Vector2 at)
    {
        if (figures.TryGetValue((symbol, at), out var known)) return known;
        NativeMask made = null;
        if (Found(symbol) is { } f)
            foreach (var c in f.Scope.Read(f.Id)?.Children ?? [])
            {
                if (c.Clip < 0 || OutlinesOf(f.Scope, c, new Transform2D(0, at)) is not { } outlines) continue;
                if (outlines.Count == 0 || outlines.Count == 1 && ShapeDraw.FillRect(outlines[0]) != null) continue;
                made = new NativeMask(outlines);
                break;
            }
        return figures[(symbol, at)] = made;
    }

    static List<Vector2[]> OutlinesOf(UiScope scope, LayoutSymbol.Child mask, Transform2D at)
    {
        if (mask.Id < 0 || scope.Read(mask.Id) is not { } shape) return null;
        var to = at * NativeArt.Matrix(mask.Place);
        return shape.Paths.Select(p => Array.ConvertAll(Points(p), v => to * v)).ToList();
    }

    /// <summary>A light that a clip moves behind one of its masks.</summary>
    /// <param name="Symbol">The light's own symbol, which stands still.</param>
    /// <param name="Place">Where the clip stands.</param>
    public sealed record MaskedLight(NativeMask Figure, string Symbol, Placed Child, Transform2D Place, int Frames);

    readonly Dictionary<(string, Vector2), MaskedLight[]> lights = new();

    /// <summary>The lights in a clip that is made of masks and the lights behind them, the symbol that holds the clip standing at
    /// <paramref name="at"/>. Cutting every frame of such a light to every outline would make thousands of pieces: here a light is one
    /// picture and a figure one mask, whatever the number of frames and outlines.</summary>
    public MaskedLight[] LightsIn(string symbol, int depth, int first, Vector2 at)
    {
        string path = $"{symbol}/@{depth},{first}";
        if (lights.TryGetValue((path, at), out var known)) return known;
        var made = new List<MaskedLight>();
        if (Found(path) is { } f && f.Scope.Read(f.Id) is { } clip && Array.Find(Read(symbol).Children, k => k.Depth == depth && k.First == first) is { } holder)
        {
            var place = new Transform2D(0, at) * NativeArt.Matrix(holder.Place);
            NativeMask figure = null;
            int until = -1;
            foreach (var c in clip.Children)
                if (c.Clip >= 0) (figure, until) = (OutlinesOf(f.Scope, c, place) is { Count: > 0 } outlines ? new NativeMask(outlines) : null, c.Clip);
                else if (figure != null && c.Depth <= until)
                {
                    var light = new MaskedLight(figure, $"{path}/@{c.Depth},{c.First}", new Placed(c), place, clip.Frames);
                    Get(light.Symbol);
                    made.Add(light);
                }
        }
        if (made.Count == 0) Fail("no lights in " + path);
        return lights[(path, at)] = made.ToArray();
    }
}

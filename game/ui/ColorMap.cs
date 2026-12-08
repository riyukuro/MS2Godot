using System.Text.Json.Nodes;
using Godot;
using Ms2.Avm2;
using Ms2.Avm2.Flash;

namespace Ms2Godot.Ui;

/// <summary>
/// An affine colour map, out = M·c + O on straight (not premultiplied) colours in 0..1: what a display object's colour
/// transform with offsets and its ColorMatrix filters do to the colours under it. A canvas modulate only multiplies, so
/// an object with an offset (setTint, a timeline flash to white) or a matrix filter (gray scale, adjustColor) starts a
/// map: from it down the holders are not modulated and each content node draws through <see cref="Material"/>, the map
/// from the content's own colours to the map's root, the object's own transform applied after its own filters (the
/// renderer folds the colour transform into the filter's matrix that way: out = cx(F·c), sfr_d3d9_01e.cpp:2351-2366).
/// Multipliers above the root stay the holders' modulate; they scale the colours going in rather than the offsets coming
/// out, exact for the alpha (a straight colour's channels are not scaled by it) and for an offset-free map.
/// </summary>
public sealed class ColorMap
{
    // rows of M (each times (r, g, b, a)) and the offset
    public readonly Vector4 R, G, B, A, O;

    ColorMap(Vector4 r, Vector4 g, Vector4 b, Vector4 a, Vector4 o) { R = r; G = g; B = b; A = a; O = o; }

    static ColorMap Of(Cx cx) => new(new Vector4((float)cx.Rm, 0, 0, 0), new Vector4(0, (float)cx.Gm, 0, 0), new Vector4(0, 0, (float)cx.Bm, 0),
        new Vector4(0, 0, 0, (float)cx.Am), new Vector4((float)(cx.Ra / 255), (float)(cx.Ga / 255), (float)(cx.Ba / 255), (float)(cx.Aa / 255)));

    /// <summary>A ColorMatrixFilter's 20 values (row-major, R' = m0 R + m1 G + m2 B + m3 A + m4, the offsets in 0..255).</summary>
    static ColorMap OfMatrix(System.Func<int, double> m) => new(
        new Vector4((float)m(0), (float)m(1), (float)m(2), (float)m(3)), new Vector4((float)m(5), (float)m(6), (float)m(7), (float)m(8)),
        new Vector4((float)m(10), (float)m(11), (float)m(12), (float)m(13)), new Vector4((float)m(15), (float)m(16), (float)m(17), (float)m(18)),
        new Vector4((float)(m(4) / 255), (float)(m(9) / 255), (float)(m(14) / 255), (float)(m(19) / 255)));

    /// <summary><paramref name="outer"/> after <paramref name="inner"/>: outer.M·(inner.M·c + inner.O) + outer.O.</summary>
    static ColorMap Then(ColorMap inner, ColorMap outer)
    {
        Vector4 c0 = new(inner.R.X, inner.G.X, inner.B.X, inner.A.X), c1 = new(inner.R.Y, inner.G.Y, inner.B.Y, inner.A.Y),
                c2 = new(inner.R.Z, inner.G.Z, inner.B.Z, inner.A.Z), c3 = new(inner.R.W, inner.G.W, inner.B.W, inner.A.W);
        Vector4 Row(Vector4 r) => new(r.Dot(c0), r.Dot(c1), r.Dot(c2), r.Dot(c3));
        return new(Row(outer.R), Row(outer.G), Row(outer.B), Row(outer.A),
            new Vector4(outer.R.Dot(inner.O), outer.G.Dot(inner.O), outer.B.Dot(inner.O), outer.A.Dot(inner.O)) + outer.O);
    }

    /// <summary>
    /// The map of an object's content: <paramref name="parent"/> (the map its parent is under, null when none) after the
    /// object's colour transform after its ColorMatrix filters in list order. Null when there is no parent map and the
    /// object has neither an offset nor a matrix filter (its multipliers alone stay a modulate).
    /// </summary>
    public static ColorMap For(ColorMap parent, AsDisplayObject o)
    {
        var cx = o.Color;
        bool offset = cx.Ra != 0 || cx.Ga != 0 || cx.Ba != 0 || cx.Aa != 0;
        bool filters = HasMatrix(o);
        if (parent == null && !offset && !filters) return null;
        ColorMap m = filters ? Filters(o) : null;
        var own = Of(cx);
        m = m == null ? own : Then(m, own);
        return parent == null ? m : Then(m, parent);
    }

    /// <summary>The filters the object draws with: the ones script set (an empty list too), else its placement's.</summary>
    static bool HasMatrix(AsDisplayObject o)
    {
        if (o.Filters is AsArray a)
        {
            foreach (var x in a.Items) if (x is AsColorMatrixFilter { matrix: { Items.Count: >= 20 } }) return true;
            return false;
        }
        if (o.PlaceFilters is not JsonArray p) return false;
        foreach (var x in p) if (x is JsonObject f && (string)f["type"] == "colorMatrix" && f["matrix"] is JsonArray { Count: >= 20 }) return true;
        return false;
    }

    static ColorMap Filters(AsDisplayObject o)
    {
        ColorMap m = null;
        void Add(ColorMap f) => m = m == null ? f : Then(m, f);
        if (o.Filters is AsArray a)
        {
            foreach (var x in a.Items)
                if (x is AsColorMatrixFilter { matrix: { Items.Count: >= 20 } mx }) Add(OfMatrix(i => Rt.ToNumber(mx.Items[i])));
        }
        else
            foreach (var x in o.PlaceFilters)
                if (x is JsonObject f && (string)f["type"] == "colorMatrix" && f["matrix"] is JsonArray { Count: >= 20 } jm)
                    Add(OfMatrix(i => J.Dv(jm[i])));
        return m;
    }

    /// <summary>The map applied to one straight colour, clamped as the shader does (an alpha offset above 0 scaled by the
    /// colour's alpha, so what is transparent stays so).</summary>
    public Color Apply(Color c)
    {
        var v = new Vector4(c.R, c.G, c.B, c.A);
        float a = A.Dot(v) + (O.W < 0 ? O.W : O.W * c.A);
        return new Color(Mathf.Clamp(R.Dot(v) + O.X, 0, 1), Mathf.Clamp(G.Dot(v) + O.Y, 0, 1), Mathf.Clamp(B.Dot(v) + O.Z, 0, 1), Mathf.Clamp(a, 0, 1));
    }

    public override bool Equals(object obj) => obj is ColorMap m && m.R == R && m.G == G && m.B == B && m.A == A && m.O == O;
    public override int GetHashCode() => System.HashCode.Combine(R, G, B, A, O);

    // ---- materials ----

    const string Code = @"shader_type canvas_item;
render_mode {0};
uniform vec4 cm_r; uniform vec4 cm_g; uniform vec4 cm_b; uniform vec4 cm_a; uniform vec4 cm_o;
void fragment() {{
	vec4 c = COLOR;
	float a = dot(cm_a, c) + (cm_o.a < 0.0 ? cm_o.a : cm_o.a * c.a);
	COLOR = clamp(vec4(dot(cm_r, c) + cm_o.r, dot(cm_g, c) + cm_o.g, dot(cm_b, c) + cm_o.b, a), 0.0, 1.0);
}}";

    static readonly Shader[] shaders = new Shader[4];
    static readonly System.Collections.Generic.Dictionary<(ColorMap, int), ShaderMaterial> materials = new();
    static readonly StringName pR = "cm_r", pG = "cm_g", pB = "cm_b", pA = "cm_a", pO = "cm_o";

    /// <summary>Distinct maps kept; past it the table starts again (an animated offset makes a new map per frame, and a
    /// material no node holds any more is freed with its last node).</summary>
    const int Cap = 1024;

    /// <summary>
    /// The material drawing this map in a blend (0 normal, 1 add, 2 multiply, 3 subtract, as <see cref="CanvasItemMaterial"/>
    /// does it): one per distinct map and blend, shared, so equal maps still batch.
    /// </summary>
    public static ShaderMaterial Material(ColorMap m, int blend)
    {
        if (materials.TryGetValue((m, blend), out var mat)) return mat;
        if (materials.Count >= Cap) materials.Clear();
        var sh = shaders[blend] ??= new Shader { Code = string.Format(Code, blend switch { 1 => "blend_add", 2 => "blend_mul", 3 => "blend_sub", _ => "blend_mix" }) };
        mat = new ShaderMaterial { Shader = sh };
        mat.SetShaderParameter(pR, m.R); mat.SetShaderParameter(pG, m.G); mat.SetShaderParameter(pB, m.B);
        mat.SetShaderParameter(pA, m.A); mat.SetShaderParameter(pO, m.O);
        materials[(m, blend)] = mat;
        return mat;
    }
}

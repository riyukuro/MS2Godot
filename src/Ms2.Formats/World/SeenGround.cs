using System;
using System.Collections.Generic;
using System.Numerics;

namespace Ms2.Formats.World;

/// <summary>A camera's view as the pyramid it shows, in Godot axes (y up). <paramref name="TanX"/> and <paramref name="TanY"/> are the
/// half width and half height of the picture at distance 1, <paramref name="Far"/> the depth where it ends.</summary>
public readonly record struct ViewPyramid(Vector3 Eye, Vector3 Right, Vector3 Up, Vector3 Forward, float TanX, float TanY, float Far)
{
    /// <summary>The view of an eye that looks at a point, upright.</summary>
    public static ViewPyramid LookAt(Vector3 eye, Vector3 at, float fovDegrees, float aspect, float far)
    {
        var f = Vector3.Normalize(at - eye);
        var r = Vector3.Normalize(Vector3.Cross(f, Vector3.UnitY));
        float t = MathF.Tan(fovDegrees * (MathF.PI / 360f));
        return new(eye, r, Vector3.Cross(r, f), f, t * aspect, t, far);
    }
}

/// <summary>What a view shows of a field along two axes across the sun's light: the smallest rectangle around it, and the depth of
/// its farthest piece.</summary>
public record struct SeenArea(Vector2 Min, Vector2 Max, float Farthest)
{
    public static readonly SeenArea None = new(new(float.PositiveInfinity), new(float.NegativeInfinity), 0f);
    public readonly bool Any => Min.X <= Max.X;
    public readonly Vector2 Size => Max - Min;
    public void Add(Vector2 p) { Min = Vector2.Min(Min, p); Max = Vector2.Max(Max, p); }
}

/// <summary>
/// Where a field has something a sun shadow can fall on, as boxes in a coarse grid: what the shadow map must cover is what the view
/// shows of them (<see cref="SunShadowBox"/>). A plane at the height of the feet does not tell: from a rock the ground far below
/// is in the picture, and lies farther to the side than any distance of the eye says. Filled as a field builds
/// (<see cref="Add"/>), then read with no allocation.
/// </summary>
public sealed class SeenGround
{
    /// <summary>The edge of a cell in world units: two map blocks.</summary>
    public const float Cell = 300f;
    /// <summary>Cells along the edge of a group, which is looked at first.</summary>
    const int Group = 4;

    struct Box { public Vector3 Min, Max; }
    sealed class Cells { public Box Bounds; public readonly Dictionary<(int, int, int), Box> In = new(); public Box[] List; }

    readonly Dictionary<(int, int, int), Cells> groups = new();
    Cells[] list;

    /// <summary>Goes up when something is added: the same view may show more now.</summary>
    public int Changes { get; private set; }

    /// <summary>How many cells hold something.</summary>
    public int Count { get { int n = 0; foreach (var g in groups.Values) n += g.In.Count; return n; } }

    /// <summary>The box around everything added.</summary>
    public (Vector3 Min, Vector3 Max) Bounds
    {
        get
        {
            Vector3 min = new(float.PositiveInfinity), max = new(float.NegativeInfinity);
            foreach (var g in groups.Values) { min = Vector3.Min(min, g.Bounds.Min); max = Vector3.Max(max, g.Bounds.Max); }
            return (min, max);
        }
    }

    /// <summary>Whether a cell's box holds the point or lies within <paramref name="slack"/> of it.</summary>
    public bool Holds(Vector3 p, float slack)
    {
        for (int x = Down(p.X - slack, Cell); x <= Down(p.X + slack, Cell); x++)
            for (int y = Down(p.Y - slack, Cell); y <= Down(p.Y + slack, Cell); y++)
                for (int z = Down(p.Z - slack, Cell); z <= Down(p.Z + slack, Cell); z++)
                    if (groups.TryGetValue((Div(x), Div(y), Div(z)), out var g) && g.In.TryGetValue((x, y, z), out var b)
                        && Vector3.Distance(p, Vector3.Clamp(p, b.Min, b.Max)) <= slack) return true;
        return false;
    }

    /// <summary>What a view looks at: the point where its middle first meets something, <paramref name="without"/> units away where it
    /// meets nothing within <paramref name="far"/>. By the cells, so within half a cell.</summary>
    public Vector3 LookedAt(Vector3 eye, Vector3 forward, float far, float without)
    {
        const float Pace = 100f;
        for (float at = Pace; at <= far; at += Pace)
            if (Holds(eye + forward * at, Pace / 2f)) return eye + forward * at;
        return eye + forward * without;
    }

    /// <summary>The box of the cell a point lies in (checks).</summary>
    public (Vector3 Min, Vector3 Max)? BoxAt(Vector3 p)
    {
        int x = Down(p.X, Cell), y = Down(p.Y, Cell), z = Down(p.Z, Cell);
        return groups.TryGetValue((Div(x), Div(y), Div(z)), out var g) && g.In.TryGetValue((x, y, z), out var b) ? (b.Min, b.Max) : null;
    }

    static int Down(float v, float edge) => (int)MathF.Floor(v / edge);

    /// <summary>Adds a box of the world that is drawn and takes shadow. Its part in each cell is kept, not the whole cell.</summary>
    public void Add(Vector3 min, Vector3 max)
    {
        // a block's faces lie on the borders of its place: they do not count for the cell behind
        const float Skin = 0.5f;
        var lo = min + new Vector3(Skin); var hi = Vector3.Max(max - new Vector3(Skin), lo);
        for (int x = Down(lo.X, Cell), x1 = Down(hi.X, Cell); x <= x1; x++)
            for (int y = Down(lo.Y, Cell), y1 = Down(hi.Y, Cell); y <= y1; y++)
                for (int z = Down(lo.Z, Cell), z1 = Down(hi.Z, Cell); z <= z1; z++)
                {
                    var at = new Vector3(x, y, z) * Cell;
                    Put((x, y, z), new Box { Min = Vector3.Max(min, at - new Vector3(Skin)), Max = Vector3.Min(max, at + new Vector3(Cell + Skin)) });
                }
        list = null;
        Changes++;
    }

    static int Div(int v) => v >= 0 ? v / Group : (v + 1) / Group - 1;

    void Put((int X, int Y, int Z) cell, Box b)
    {
        var key = (Div(cell.X), Div(cell.Y), Div(cell.Z));
        if (!groups.TryGetValue(key, out var g)) groups[key] = g = new Cells { Bounds = b };
        g.Bounds = Union(g.Bounds, b);
        g.In[cell] = g.In.TryGetValue(cell, out var had) ? Union(had, b) : b;
        g.List = null;
    }

    static Box Union(in Box a, in Box b) => new() { Min = Vector3.Min(a.Min, b.Min), Max = Vector3.Max(a.Max, b.Max) };

    void Flatten()
    {
        list = new Cells[groups.Count];
        groups.Values.CopyTo(list, 0);
        foreach (var g in list)
            if (g.List == null) { g.List = new Box[g.In.Count]; g.In.Values.CopyTo(g.List, 0); }
    }

    /// <summary>
    /// What <paramref name="view"/> shows of the cells, along <paramref name="x"/> and <paramref name="y"/> (unit axes across the
    /// light). A cell at the border of the picture counts as far as it is in it. Cells hidden behind others count too, so the area is
    /// never too small.
    /// </summary>
    public SeenArea See(in ViewPyramid view, Vector3 x, Vector3 y)
    {
        if (list == null) Flatten();
        // the four side planes and the far one: a point is inside where all are >= 0
        Span<Vector3> n = stackalloc Vector3[5];
        Span<float> d = stackalloc float[5];
        n[0] = view.Forward * view.TanX - view.Right; n[1] = view.Forward * view.TanX + view.Right;
        n[2] = view.Forward * view.TanY - view.Up; n[3] = view.Forward * view.TanY + view.Up;
        n[4] = -view.Forward;
        for (int i = 0; i < 4; i++) d[i] = -Vector3.Dot(n[i], view.Eye);
        d[4] = view.Far + Vector3.Dot(view.Forward, view.Eye);
        // the pyramid's own corners: the eye and the far four
        Span<Vector3> corners = stackalloc Vector3[5];
        corners[0] = view.Eye;
        for (int i = 0; i < 4; i++)
            corners[i + 1] = view.Eye + (view.Forward + view.Right * (i is 1 or 2 ? view.TanX : -view.TanX) + view.Up * (i >= 2 ? view.TanY : -view.TanY)) * view.Far;
        var area = SeenArea.None;
        Vector3 ax = Vector3.Abs(x), ay = Vector3.Abs(y), af = Vector3.Abs(view.Forward);
        foreach (var g in list)
        {
            if (Known(g.Bounds, view, x, y, ax, ay, af, area) || Outside(g.Bounds, n, d)) continue;
            foreach (ref readonly var b in g.List.AsSpan())
                if (!Known(b, view, x, y, ax, ay, af, area) && !Outside(b, n, d)) Take(b, view, corners, x, y, n, d, ref area);
        }
        return area;
    }

    /// <summary>The box can add nothing to the area.</summary>
    static bool Known(in Box b, in ViewPyramid view, Vector3 x, Vector3 y, Vector3 ax, Vector3 ay, Vector3 af, in SeenArea area)
    {
        Vector3 c = (b.Min + b.Max) * 0.5f, e = (b.Max - b.Min) * 0.5f;
        float cx = Vector3.Dot(c, x), ex = Vector3.Dot(e, ax);
        if (cx - ex < area.Min.X || cx + ex > area.Max.X) return false;
        float cy = Vector3.Dot(c, y), ey = Vector3.Dot(e, ay);
        if (cy - ey < area.Min.Y || cy + ey > area.Max.Y) return false;
        return Math.Min(Vector3.Dot(c - view.Eye, view.Forward) + Vector3.Dot(e, af), view.Far) <= area.Farthest;
    }

    static bool Outside(in Box b, ReadOnlySpan<Vector3> n, ReadOnlySpan<float> d)
    {
        Vector3 c = (b.Min + b.Max) * 0.5f, e = (b.Max - b.Min) * 0.5f;
        for (int i = 0; i < n.Length; i++)
            if (Vector3.Dot(c, n[i]) + Vector3.Dot(e, Vector3.Abs(n[i])) + d[i] < 0f) return true;
        return false;
    }

    /// <summary>Adds the part of the box that lies in the view: that of its faces, and those of the view's own corners that are in the
    /// box, which reach farther than the faces do.</summary>
    static void Take(in Box b, in ViewPyramid view, ReadOnlySpan<Vector3> corners, Vector3 x, Vector3 y, ReadOnlySpan<Vector3> n, ReadOnlySpan<float> d, ref SeenArea area)
    {
        for (int i = 0; i < corners.Length; i++)
        {
            var c = corners[i];
            if (Vector3.Clamp(c, b.Min, b.Max) != c) continue;
            area.Add(new(Vector3.Dot(c, x), Vector3.Dot(c, y)));
            if (i > 0) area.Farthest = view.Far;
        }
        Span<Vector3> p = stackalloc Vector3[12], q = stackalloc Vector3[12];
        for (int face = 0; face < 6; face++)
        {
            int axis = face >> 1, u = (axis + 1) % 3, v = (axis + 2) % 3;
            float at = (face & 1) == 0 ? b.Min[axis] : b.Max[axis];
            for (int i = 0; i < 4; i++)
            {
                Vector3 c = default;
                c[axis] = at; c[u] = i is 1 or 2 ? b.Max[u] : b.Min[u]; c[v] = i >= 2 ? b.Max[v] : b.Min[v];
                p[i] = c;
            }
            int count = 4;
            for (int k = 0; k < n.Length && count > 0; k++)
            {
                int m = 0;
                float before = Vector3.Dot(p[count - 1], n[k]) + d[k];
                for (int i = 0; i < count; i++)
                {
                    float here = Vector3.Dot(p[i], n[k]) + d[k];
                    if (here >= 0f != before >= 0f) q[m++] = Vector3.Lerp(p[(i + count - 1) % count], p[i], before / (before - here));
                    if (here >= 0f) q[m++] = p[i];
                    before = here;
                }
                var t = p; p = q; q = t;
                count = m;
            }
            for (int i = 0; i < count; i++)
            {
                area.Add(new(Vector3.Dot(p[i], x), Vector3.Dot(p[i], y)));
                area.Farthest = Math.Max(area.Farthest, Vector3.Dot(p[i] - view.Eye, view.Forward));
            }
        }
    }
}

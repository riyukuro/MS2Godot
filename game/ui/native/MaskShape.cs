using Godot;

namespace Ms2Godot.Ui.Native;

/// <summary>A masking shape as pieces that do not lie over each other: a light cut to them shines once at every place. The shape of a movie
/// has the edge of a hole as an outline of its own, and what fills the hole as one more.</summary>
internal static class MaskShape
{
    /// <summary>What an odd number of the outlines goes around, in pieces without holes.</summary>
    public static Vector2[][] Pieces(Vector2[][] outlines)
    {
        if (outlines.Length < 2) return outlines;
        var rest = new List<Vector2[]>(outlines);
        // the hole of one colour that another fills
        for (int i = 0; i < rest.Count; i++)
        {
            int same = rest.FindIndex(i + 1, o => Same(rest[i], o));
            if (same < 0) continue;
            rest.RemoveAt(same);
            rest.RemoveAt(i--);
        }
        rest.Sort(static (a, b) => Area(b).CompareTo(Area(a)));
        var pieces = new List<Vector2[]>();
        foreach (var o in rest)
        {
            if (o.Length < 3) continue;
            var outside = new List<Vector2[]> { o };
            foreach (var p in pieces) outside = Cut(outside, p);
            pieces = Cut(pieces, o);
            pieces.AddRange(outside);
        }
        return pieces.ToArray();
    }

    static List<Vector2[]> Cut(List<Vector2[]> from, Vector2[] by)
    {
        var left = new List<Vector2[]>();
        foreach (var p in from) Cut(left, p, by, true);
        return left;
    }

    static void Cut(List<Vector2[]> into, Vector2[] from, Vector2[] by, bool splits)
    {
        var parts = Geometry2D.ClipPolygons(from, by);
        bool holed = false;
        foreach (var p in parts) holed |= Geometry2D.IsPolygonClockwise(p) != Geometry2D.IsPolygonClockwise(parts[0]);
        // a hole within goes away when the piece is halved through it
        if (holed && splits)
        {
            var (all, hole) = (Box(from), Box(by));
            float middle = hole.GetCenter().X;
            foreach (var half in new[] { new Rect2(all.Position, new Vector2(middle - all.Position.X, all.Size.Y)), new Rect2(middle, all.Position.Y, all.End.X - middle, all.Size.Y) })
                foreach (var p in Geometry2D.IntersectPolygons(from, new Vector2[] { half.Position, new(half.End.X, half.Position.Y), half.End, new(half.Position.X, half.End.Y) }))
                    Cut(into, p, by, false);
            return;
        }
        foreach (var p in parts) if (p.Length > 2) into.Add(p);
    }

    static Rect2 Box(Vector2[] o)
    {
        var box = new Rect2(o[0], Vector2.Zero);
        foreach (var p in o) box = box.Expand(p);
        return box;
    }

    static float Area(Vector2[] o)
    {
        float twice = 0;
        for (int i = 0; i < o.Length; i++) twice += o[i].Cross(o[(i + 1) % o.Length]);
        return Mathf.Abs(twice) / 2;
    }

    static bool Same(Vector2[] a, Vector2[] b)
    {
        if (a.Length != b.Length || !Box(a).IsEqualApprox(Box(b))) return false;
        foreach (var p in a) if (Array.FindIndex(b, q => q.IsEqualApprox(p)) < 0) return false;
        return true;
    }
}

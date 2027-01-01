using Godot;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// Geometry2D's cuts of one polygon by another, as plain arrays. The engine's answer is a Godot array that stays registered in
/// GodotSharp's disposables tracker until a finalizer has run, and a tooltip's pieces ask for hundreds: here it is freed at once.
/// </summary>
static class Polygons
{
    /// <summary>What <paramref name="a"/> and <paramref name="b"/> have in common.</summary>
    public static Vector2[][] Common(Vector2[] a, Vector2[] b) => Taken(Geometry2D.IntersectPolygons(a, b));

    /// <summary>What <paramref name="b"/> leaves of <paramref name="a"/>; a hole goes round the other way.</summary>
    public static Vector2[][] Without(Vector2[] a, Vector2[] b) => Taken(Geometry2D.ClipPolygons(a, b));

    static Vector2[][] Taken(Godot.Collections.Array<Vector2[]> found)
    {
        using var raw = (Godot.Collections.Array)found;
        int n = found.Count;
        if (n == 0) return System.Array.Empty<Vector2[]>();
        var taken = new Vector2[n][];
        for (int i = 0; i < n; i++) taken[i] = found[i];
        return taken;
    }
}

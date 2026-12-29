using Godot;

namespace Ms2Godot;

/// <summary>Transforms that leave something of what they place.</summary>
static class Volume
{
    /// <summary>Whether <paramref name="t"/> can be inverted: a scale of 0 on an axis (a model that is not shown yet, a part a
    /// clip hides by its bone's scale) leaves no volume a ray could meet, and Basis.Inverse throws on it.</summary>
    internal static bool Has(in Transform3D t)
    {
        float det = t.Basis.Determinant();
        return det != 0f && float.IsFinite(det) && float.IsFinite(1f / det);
    }
}

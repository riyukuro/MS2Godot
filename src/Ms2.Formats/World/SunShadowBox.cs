using System;
using System.Numerics;

namespace Ms2.Formats.World;

/// <summary>
/// The square of the world the client's sun shadow covers (MS2ShadowClickGenerator::HandleCameraFollowDirectionalLight @0x141509e60,
/// ms2shadowclickgenerator.cpp:597-674), and when ours uses it (game/scripts/Field.cs PlaceSunBox, engine patch 0111). The client's
/// shadow camera is orthographic, half size 2000, on a 2048 map (the light flat's SizeHint). What a view shows outside of the map is
/// lit: the PCFShadowMap fragment gives 1 there, with no ramp (StandardMaterialNodeLibraryFragments.xml:2049).
/// </summary>
public static class SunShadowBox
{
    /// <summary>The client's half size in world units.</summary>
    public const float ClientHalf = 2000f;
    /// <summary>How far the square lies ahead of the camera's target, along the view with its height dropped.</summary>
    public const float Ahead = 1500f;
    /// <summary>The map's side in texels.</summary>
    public const int Atlas = 2048;
    /// <summary>The client's texel, 1.953 units.</summary>
    public const float ClientTexel = 2f * ClientHalf / Atlas;
    /// <summary>Half the width of the client's filter in texels: its 4 x 4 taps weigh (1 - frac, 1, 1, frac) a side, a box of 3. The
    /// engine's box is no wider either.</summary>
    public const float FilterTexels = 1.5f;
    /// <summary>Half the width of the client's filter in world units.</summary>
    public const float FilterHalf = FilterTexels * ClientTexel;

    /// <summary>Not the client's: over the last units inside the square the shadow fades out, where the client's stops at a line. It is
    /// short because the ground on screen reaches near the border: with 200 units 1.5 % of Tria's pixels, turned 180 degrees, lose shadow
    /// that the line keeps (tests/SunBoxShotsCheck.cs).</summary>
    public const float Fade = 40f;
    /// <summary>The widest border, where the square does not hold what the view shows: long, so that no line is seen.</summary>
    public const float LongFade = 600f;
    /// <summary>How far the square's centre goes before it is placed again; the engine puts it on whole texels anyway.</summary>
    public const float Step = 32f;

    /// <summary>
    /// Whether the client's sun shadow follows the camera's target in this camera mode (CameraMgr::FUN_140af0d80, camera.cpp:1641: the
    /// mode's vfunc_2 is false): the follow (2), local (0x10), home (0x11), boss (0x12) and look-center (0x13) cameras. In a fly-by
    /// (3), lock (4), action (5) or tool camera (6) HandleDirectionalLight (@0x1415095b0) fits the map to the casters instead.
    /// </summary>
    public static bool FollowsTarget(int cameraMode) => cameraMode is 2 or >= 0x10 and <= 0x13;

    /// <summary>The square's centre in Godot axes (y up): the target pushed along the view direction with its height dropped. As in
    /// the client the rest is not made longer again, so the push is short when the camera looks down.</summary>
    public static Vector3 Center(Vector3 target, Vector3 viewDirection, float half = ClientHalf) =>
        target + new Vector3(viewDirection.X, 0f, viewDirection.Z) * (Ahead * MathF.Min(half / ClientHalf, 1f));

    /// <summary>What lies this near the border is not in full shadow: the fade, the filter's reach, and the texel the engine puts the
    /// centre on.</summary>
    public const float Margin = Fade + FilterHalf + ClientTexel;
    /// <summary>In place of a square's size: the map is fitted to the view, with a map of its own.</summary>
    public const int Fitted = int.MaxValue;

    /// <summary>A smaller map is taken when it has been enough for this long.</summary>
    public const ulong SmallerAfterMs = 2000;

    /// <summary>How deep the view is looked at with a shadow range of <paramref name="range"/> for an eye this far from its target.</summary>
    public static float Deepest(float range, float eyeDistance) => MathF.Max(range, eyeDistance + 3000f);

    /// <summary>The shadow range that holds the farthest seen piece, if it is nearer than <paramref name="deepest"/>: the engine's
    /// shadow gets weaker over the last fifth of its range. No shorter than <paramref name="range"/>.</summary>
    public static float RangeFor(float range, float deepest, float farthest) =>
        Math.Clamp(MathF.Ceiling(farthest / (0.8f * 250f)) * 250f, range, deepest);

    /// <summary>The half size of the square a map of this side covers with the client's texel.</summary>
    public static float HalfOf(int atlas) => atlas * (ClientTexel / 2f);

    /// <summary>What is always held: this far around the camera's target.</summary>
    public const float Around = 300f;

    /// <summary>What the square must hold: the seen ground, and the target (in the light's axes) with some room around it. The target
    /// stands on things the grid does not have (a moving platform, a vehicle), and may stand behind a wall in front of the eye.</summary>
    public static SeenArea Needed(SeenArea seen, Vector2 target)
    {
        seen.Add(target - new Vector2(Around));
        seen.Add(target + new Vector2(Around));
        return seen;
    }

    /// <summary>
    /// The one rule for how large the square is, by its map in texels a side at the client's texel. The client's own while it holds
    /// what the view shows, else one of twice the side; a view that needs more (a wide zoom or lens) has the map fitted to it. A
    /// <paramref name="small"/> card, one in the processor or in a phone, keeps the client's square in place of the double one and has a
    /// soft border where that leaves something out: the double one costs it about all that the square saves. There is no size
    /// between: the engine rounds a map up to a power of two, whose texel would be finer than asked for, and the filter narrower.
    /// High and medium have the same square, so that the finer one never costs less; low has one of its own (<see cref="PlaceNear"/>).
    /// </summary>
    public static int SizeFor(in SeenArea seen, bool small)
    {
        float need = seen.Any ? MathF.Max(seen.Size.X, seen.Size.Y) + 2f * (Margin + Step) : 0f;
        return need <= 2f * ClientHalf ? Atlas : need > 4f * ClientHalf ? Fitted : small ? Atlas : 2 * Atlas;
    }

    /// <summary>Around the target of a level with one square: this far the shadow is always full.</summary>
    public const float NearFull = 200f;
    /// <summary>How fast that square goes to a place it has not followed to, in units a second: another target, another camera. Its border
    /// takes a quarter of a second to pass a point, so a shadow there fades and does not switch.</summary>
    public const float NearSpeed = 2500f;

    /// <summary>The centre of the one square of a level that has one: the client's, held so near the target that its border does not
    /// reach the target's own shadow. A camera that looks level pushes the client's farther than that. It goes by the target alone,
    /// not by the seen ground: that changes by whole cells as the view turns, and what this square leaves out is in the picture.</summary>
    public static Vector2 PlaceNear(Vector2 clients, Vector2 target, float half)
    {
        var most = new Vector2(half - LongFade - NearFull);
        return Vector2.Clamp(clients, target - most, target + most);
    }

    /// <summary>The camera did not go from the one view to the other, it shows another place: what is around it need not fade.</summary>
    public static bool Cut(Vector3 eye, Vector3 forward, Vector3 newEye, Vector3 newForward) =>
        Vector3.DistanceSquared(eye, newEye) > 600f * 600f || Vector3.Dot(forward, newForward) < 0.5f;

    /// <summary>Whether a square with this centre and half size holds what the view shows, its border off.</summary>
    public static bool Holds(Vector2 center, in SeenArea seen, float half)
    {
        float inner = half - Margin + 0.1f;
        return seen.Min.X >= center.X - inner && seen.Min.Y >= center.Y - inner && seen.Max.X <= center.X + inner && seen.Max.Y <= center.Y + inner;
    }

    /// <summary>The centre of a square of this half size, along the light's axes: the client's, moved no more than it takes to hold
    /// what the view shows, with <see cref="Step"/> to spare so that it need not follow each bit of a turn. Where the seen ground is
    /// wider than the square, it stays within it.</summary>
    public static Vector2 Place(Vector2 clients, in SeenArea seen, float half)
    {
        if (!seen.Any) return clients;
        Vector2 a = seen.Max + new Vector2(Margin + Step - half), b = seen.Min - new Vector2(Margin + Step - half);
        return Vector2.Clamp(clients, Vector2.Min(a, b), Vector2.Max(a, b));
    }

    /// <summary>The border of a square with this centre: <see cref="Fade"/> while it holds what the view shows, and wider the more it
    /// leaves out, up to <see cref="LongFade"/>. It widens by as much at a time as the short border is wide, so a turning camera
    /// shows no switch.</summary>
    public static float BorderFor(Vector2 center, in SeenArea seen, float half)
    {
        if (!seen.Any || Holds(center, seen, half)) return Fade;
        Vector2 past = Vector2.Max(seen.Max - center, center - seen.Min) - new Vector2(half - Margin);
        return MathF.Min(Fade * (1f + MathF.Ceiling(2f * MathF.Max(past.X, past.Y) / Fade)), LongFade);
    }
}

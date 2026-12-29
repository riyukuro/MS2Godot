using System.Numerics;
using Ms2.Formats.Options;

namespace Ms2.Formats.World;

/// <summary>
/// What the sun's shadow map covers from view to view: the size of its square, its place and its border, and when the engine has to
/// be told (<see cref="Cover"/>). The rules are those of <see cref="SunShadowBox"/>.
/// </summary>
public sealed class SunSquare
{
    ulong smaller;   // since when less would do, 0: it would not

    /// <summary>The square's map in texels a side, <see cref="SunShadowBox.Fitted"/> for the map fitted to the view, 0 before a view.</summary>
    public int Size { get; private set; }
    /// <summary>The centre along the light's axes.</summary>
    public Vector2 Center { get; private set; }
    /// <summary>The width of the soft border inside the square.</summary>
    public float Border { get; private set; }
    /// <summary>A smaller map would do, and is taken after a while: also a view that stays has to be looked at again.</summary>
    public bool Waiting => smaller != 0;

    /// <summary>The camera has no square: the next view takes what it needs at once.</summary>
    public void Leave() { Size = 0; smaller = 0; }

    /// <summary>
    /// Takes the view that shows <paramref name="seen"/>. True when the engine has to be told: another size, a centre that is
    /// <see cref="SunShadowBox.Step"/> away or leaves out what the new one holds, or another border.
    /// </summary>
    /// <param name="clients">Where the client has the centre, along the light's axes.</param>
    /// <param name="current">Where ours is now, along the light's axes of this view (the sun may have turned).</param>
    /// <param name="small">The card keeps the client's square (<see cref="SunShadowBox.SizeFor"/>).</param>
    /// <param name="now">The time in milliseconds, not 0.</param>
    /// <param name="level">How fine the shadows are.</param>
    public bool Cover(in SeenArea seen, Vector2 clients, Vector2 current, bool small, ulong now, in SunMapLevel level = default)
    {
        int size = SunShadowBox.SizeFor(seen, small, level);
        if (size < Size)
        {   // the way back waits, so that a camera at a limit does not go to and fro
            if (smaller == 0) smaller = now;
            if (now - smaller < SunShadowBox.SmallerAfterMs) size = Size;
            else smaller = 0;
        }
        else smaller = 0;
        bool tell = size != Size;
        Size = size;
        if (size == SunShadowBox.Fitted) return tell;
        float half = SunShadowBox.HalfOf(size);
        var at = SunShadowBox.Place(clients, seen, half);
        tell |= Vector2.DistanceSquared(at, current) >= SunShadowBox.Step * SunShadowBox.Step
            || !SunShadowBox.Holds(current, seen, half) && SunShadowBox.Holds(at, seen, half);
        Center = tell ? at : current;
        float border = SunShadowBox.BorderFor(Center, seen, half);
        tell |= border != Border;
        Border = border;
        return tell;
    }
}

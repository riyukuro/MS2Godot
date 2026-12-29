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
    ulong moved;     // when the one square of a level was last where it should be, or went a step towards it
    bool behind;     // it is not there yet

    /// <summary>The square's map in texels a side, <see cref="SunShadowBox.Fitted"/> for the map fitted to the view, 0 before a view.</summary>
    public int Size { get; private set; }
    /// <summary>The centre along the light's axes.</summary>
    public Vector2 Center { get; private set; }
    /// <summary>The width of the soft border inside the square.</summary>
    public float Border { get; private set; }
    /// <summary>A smaller map would do, and is taken after a while, or the square is on its way: also a view that stays has to be looked
    /// at again.</summary>
    public bool Waiting => smaller != 0 || behind;

    /// <summary>The camera has no square: the next view takes what it needs at once.</summary>
    public void Leave() { Size = 0; smaller = 0; behind = false; }

    /// <summary>
    /// Takes the view that shows <paramref name="seen"/>. True when the engine has to be told: another size, a centre that is
    /// <see cref="SunShadowBox.Step"/> away or leaves out what the new one holds, or another border.
    /// </summary>
    /// <param name="clients">Where the client has the centre, along the light's axes.</param>
    /// <param name="current">Where ours is now, along the light's axes of this view (the sun may have turned).</param>
    /// <param name="small">The card keeps the client's square (<see cref="SunShadowBox.SizeFor"/>).</param>
    /// <param name="now">The time in milliseconds, not 0.</param>
    public bool Cover(in SeenArea seen, Vector2 clients, Vector2 current, bool small, ulong now)
    {
        int size = SunShadowBox.SizeFor(seen, small);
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

    /// <summary>
    /// The same for a level with one square for all views. Its border always is the long one and lies in the picture, so the square
    /// goes by single texels, and to a place far off at <see cref="SunShadowBox.NearSpeed"/>.
    /// </summary>
    /// <param name="wanted">Where the centre should be (<see cref="SunShadowBox.PlaceNear"/>).</param>
    /// <param name="cut">The view is another one than before (<see cref="SunShadowBox.Cut"/>): the square is there at once.</param>
    public bool CoverNear(Vector2 wanted, Vector2 current, bool cut, ulong now, in SunMapLevel level)
    {
        bool first = Size != level.Square;
        Size = level.Square;
        smaller = 0;
        Border = SunShadowBox.LongFade;
        Center = current;
        float way = Vector2.Distance(wanted, current), texel = 2f * SunShadowBox.HalfOf(level.Square) / level.SquareSide;
        if (first || cut || way < texel)
        {
            moved = now;
            behind = false;
            if (!first && way < texel) return false;
            Center = wanted;
            return true;
        }
        // a square at rest was not asked while the view stood still: that time is not one it was on its way in. After a slow frame
        // it stays behind for longer, so that it does not go far at once
        float most = SunShadowBox.NearSpeed * (behind ? System.Math.Min(now - moved, 50) : 1000f / 60) / 1000f;
        behind = most < way;
        if (most < texel) return false;
        moved = now;
        Center = behind ? current + (wanted - current) * (most / way) : wanted;
        return true;
    }
}

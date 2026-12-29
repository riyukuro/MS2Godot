using Ms2.Avm2;
using Ms2.Avm2.Flash;

namespace Ms2.Ui.Tests;

/// <summary>
/// The type of the mouse pointer over a window or a part of the screen, the movie's or ours. Most windows have
/// <see cref="CursorDelegate"/> on their stage; a movie that carries the client's class of that name sends its types past it.
/// </summary>
public sealed class MoviePointer
{
    readonly bool copy;
    uint sent;

    public MoviePointer(Player p)
    {
        copy = p.RT.GetClass(CursorDelegate.ClassName) != null;
        var on = p.External;
        p.External = (name, args) =>
        {
            if (name == "MouseCursor" && args.Length > 1 && Rt.ToString(args[0]) == "fireCursorEvent") sent = (uint)Rt.ToNumber(args[1]);
            return on(name, args);
        };
    }

    public uint Type => copy ? sent : CursorDelegate.Current;
}

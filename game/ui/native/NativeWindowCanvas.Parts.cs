using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>What the parts of the main display share that take their places from the frames of the player's movie file.</summary>
public abstract partial class NativeWindowCanvas
{
    /// <summary>One of the symbol's children without a name, counted from the bottom.</summary>
    protected static NativePicture Unnamed(NativePictures pics, string symbol, string part, int index, int frame = 0)
    {
        int n = 0;
        return pics.Part(symbol, part, (name, _) => string.IsNullOrEmpty(name) && n++ == index, frame, Transform2D.Identity);
    }

    /// <summary>Where a layer stands among those under the same one, whatever order they were made in.</summary>
    protected static void Order(DrawLayer l, int n) => RenderingServer.CanvasItemSetDrawIndex(l.Id, n);

    protected internal static void Put(DrawLayer l, Transform2D? at) => RenderingServer.CanvasItemSetTransform(l.Id, at ?? Transform2D.Identity);

    /// <summary>Puts an item where a frame has it, with what shows of it there.</summary>
    protected static void Put(DrawLayer l, (Transform2D At, float Alpha)? place)
    {
        bool shown = place is { Alpha: > 0 };
        RenderingServer.CanvasItemSetVisible(l.Id, shown);
        if (!shown) return;
        RenderingServer.CanvasItemSetTransform(l.Id, place.Value.At);
        RenderingServer.CanvasItemSetModulate(l.Id, new Color(1, 1, 1, place.Value.Alpha));
    }

    protected static void Put(DrawLayer l, in PartPlace at, bool shown = true) =>
        Put(l, shown ? (new Transform2D(new Vector2((float)at.ScaleX, 0), new Vector2(0, (float)at.ScaleY), new Vector2((float)at.X, (float)at.Y)), (float)at.Alpha) : null);

    /// <summary>The largest letters, up to the player's own size, with which every row of a list has room for all its lines and breaks no
    /// word: a list has one size. <paramref name="use"/> sets the size <see cref="StyleOf"/> gives the field.</summary>
    protected float LargestFor(PictureText t, int count, Func<int, string> row, Action<float> use)
    {
        var room = t.Rect.Size / t.Scale - new Vector2(4, 3);
        bool Fits(string line)
        {
            foreach (var word in Ms2.Avm2.Flash.WordWrapRules.Unbreakable(line))
                if (TextWidth(t, word) > room.X) return false;
            return BlockOf(t, Plain(line)).Height <= room.Y;
        }
        for (int percent = TextPercent; percent > 100; percent -= 5)
        {
            use(percent / 100f);
            bool all = true;
            for (int i = 0; all && i < count; i++) all = Fits(row(i) ?? "");
            if (all) return percent / 100f;
        }
        return 1;
    }
}

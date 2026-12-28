using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>One colour of a bar whose fill is drawn once and shows a part of itself, with the light that may stand at its edge: while
/// the fill moves only the part and the light's place are set.</summary>
sealed class CutFill
{
    readonly DrawLayer cut, colour, light;
    readonly Vector2 edge;

    /// <summary><paramref name="at"/>: where the bar's own space begins on the canvas. <paramref name="light"/>: null for a fill
    /// without one.</summary>
    public CutFill(NativeWindowCanvas canvas, Vector2 at, NativePicture light = null, Vector2 edge = default)
    {
        cut = canvas.NewLayer();
        RenderingServer.CanvasItemSetTransform(cut.Id, new Transform2D(0, at));
        RenderingServer.CanvasItemSetClip(cut.Id, true);
        colour = canvas.NewLayer(cut);
        this.edge = edge;
        if (light == null) return;
        this.light = canvas.NewLayer(cut, true);
        NativeWindowCanvas.DrawPicture(this.light, light, Vector2.Zero, light.HasAdd);
    }

    public void Paint(NativePicture picture)
    {
        colour.Clear();
        if (picture != null) NativeWindowCanvas.DrawPicture(colour, picture, Vector2.Zero);
    }

    public void Show(Rect2 part) => RenderingServer.CanvasItemSetCustomRect(cut.Id, true, part);

    /// <summary>Puts the edge's light at <paramref name="x"/>, or takes it away.</summary>
    public void Light(bool on, float x)
    {
        RenderingServer.CanvasItemSetVisible(light.Id, on);
        if (on) RenderingServer.CanvasItemSetTransform(light.Id, new Transform2D(0, new Vector2(x - edge.X, 0)));
    }
}

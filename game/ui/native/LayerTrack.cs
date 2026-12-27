using Godot;

namespace Ms2Godot.Ui.Native;

/// <summary>A layer that stands for one child of a clip whose frames the canvas steps through (<see cref="NativePictures.Tracks"/>):
/// each frame sets the child's place and colour where they differ from what is shown, and nothing is drawn again. With
/// <c>adds</c> also what a frame adds to the child's colours, a flash.</summary>
public sealed class LayerTrack
{
    public readonly DrawLayer Layer;
    readonly (Transform2D Xf, Color Mul)[] frames;
    Transform2D xf = Transform2D.Identity;
    Color mul = Colors.White;
    readonly Color[] adds;
    readonly ShaderMaterial map;
    Color plus = new(0, 0, 0, 0);
    bool shown = true;

    public LayerTrack(DrawLayer layer, NativeSweep.Part child, bool adds = false)
    {
        (Layer, frames) = (layer, child.Frames);
        if (!adds || child.Adds == null) return;
        this.adds = child.Adds;
        map = new ShaderMaterial { Shader = ColorMap.ShaderOf(child.Add ? 1 : 0) };
        RenderingServer.CanvasItemSetMaterial(layer.Id, map.GetRid());
        Flash(plus, Colors.White);
    }

    void Flash(Color to, Color by) => ColorMap.Set(map, new ColorMap(new(by.R, 0, 0, 0), new(0, by.G, 0, 0), new(0, 0, by.B, 0), new(0, 0, 0, 1), new(to.R, to.G, to.B, to.A)));

    /// <summary>The child can be seen in <paramref name="frame"/>.</summary>
    public bool Seen(int frame) => (uint)frame < (uint)frames.Length && frames[frame].Mul.A > 0;

    public void Show(int frame)
    {
        bool seen = Seen(frame);
        if (seen != shown) RenderingServer.CanvasItemSetVisible(Layer.Id, shown = seen);
        if (!seen) return;
        var to = frames[frame];
        if (to.Xf != xf) RenderingServer.CanvasItemSetTransform(Layer.Id, xf = to.Xf);
        if (map != null && (adds[frame] != plus || adds[frame] != default && to.Mul != mul))
        {
            // what is added comes after what multiplies: in a flash the map does both
            plus = adds[frame];
            Flash(plus, plus == default ? Colors.White : to.Mul);
            RenderingServer.CanvasItemSetModulate(Layer.Id, plus == default ? to.Mul : new Color(1, 1, 1, to.Mul.A));
            mul = to.Mul;
        }
        if (to.Mul != mul) RenderingServer.CanvasItemSetModulate(Layer.Id, mul = to.Mul);
    }
}

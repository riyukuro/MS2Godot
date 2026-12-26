using System.Collections.Generic;
using Godot;

namespace Ms2Godot.Ui.Native;

/// <summary>The canvas items one sign is made of, as the clips of its movie stand in one another: a part that moves or fades takes along
/// what stands in it, and nothing is drawn again for that.</summary>
internal sealed class LayerTree
{
    static CanvasItemMaterial glow;
    readonly List<DrawLayer> all = new();

    /// <summary>The whole sign.</summary>
    public readonly DrawLayer Root;

    public LayerTree(DrawLayer root) => all.Add(Root = root);

    /// <summary>The next item in <paramref name="under"/>, over those made before; <paramref name="light"/> adds its colours.</summary>
    public DrawLayer Add(DrawLayer under, bool light = false)
    {
        var layer = new DrawLayer(under.Id, all.Count, light ? glow ??= new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add } : null);
        all.Add(layer);
        return layer;
    }

    /// <summary>A picture in <paramref name="under"/>, with an item for every run of pieces and lights.</summary>
    public void Put(DrawLayer under, NativePicture picture)
    {
        for (int i = 0; i < picture.Quads.Count;) i = picture.DrawRun(Add(under, picture.Quads[i].Add).Id, i);
    }

    /// <summary>An item for a child of a clip, with its picture when it has one; it moves and fades as the child does.</summary>
    public LayerTrack Track(DrawLayer under, NativeSweep.Part part)
    {
        var layer = Add(under, part.Add);
        if (part.Pictures is { } pictures) for (int i = 0; i < pictures[0].Quads.Count;) i = pictures[0].DrawRun(layer.Id, i);
        return new LayerTrack(layer, part);
    }

    public void Free()
    {
        for (int i = all.Count - 1; i >= 0; i--) all[i].Free();
        all.Clear();
    }
}

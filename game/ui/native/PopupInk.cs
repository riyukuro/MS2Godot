using System.Collections.Generic;
using Godot;

namespace Ms2Godot.Ui.Native;

/// <summary>What a balloon or a profile picture (<see cref="PopupSign"/>) is drawn in: one canvas item as long as nothing in it adds its
/// colours or shifts them, which need items of their own with what comes after over them.</summary>
internal sealed class PopupInk(DrawLayer under, double fps, double start)
{
    enum Kind { Plain, Light, Tint, TintLight }

    static CanvasItemMaterial glow;
    readonly List<(DrawLayer Layer, Kind Kind)> layers = new();
    readonly List<ClipShapes> shapes = new();       // what is drawn with them needs them until it is gone

    /// <summary>The item to draw in now.</summary>
    public DrawLayer Layer => Of(Kind.Plain);

    DrawLayer Of(Kind kind)
    {
        if (layers.Count > 0 && layers[^1].Kind == kind) return layers[^1].Layer;
        Material material = kind switch
        {
            Kind.Light => glow ??= new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add },
            Kind.Tint => NativeTint.Normal,
            Kind.TintLight => NativeTint.Light,
            _ => null,
        };
        var layer = new DrawLayer(under.Id, layers.Count, material);
        layers.Add((layer, kind));
        return layer;
    }

    /// <summary>A picture with its playing parts over what was drawn before.</summary>
    public void Put(NativePicture picture)
    {
        bool tint = picture.HasTint;
        if (picture.LacksShapes) ClipShapes.MakeFor(picture);
        var meshes = ClipShapes.Off ? null : picture.Shapes?.Hold();
        if (meshes != null) shapes.Add(meshes);
        if (picture.HasAdd) picture.PlayInOrder(add => Of(add ? tint ? Kind.TintLight : Kind.Light : tint ? Kind.Tint : Kind.Plain).Id, Vector2.Zero, fps, start, NameSignArt.Still, meshes);
        else picture.Play(Of(tint ? Kind.Tint : Kind.Plain).Id, Vector2.Zero, fps, start, false, NameSignArt.Still, meshes);
    }

    public void Put(Texture2D picture, Rect2 rect)
    {
        var layer = Layer;
        RenderingServer.CanvasItemAddTextureRect(layer.Id, rect, picture.GetRid());
        layer.Pages.Add(picture);
    }

    public void Free()
    {
        for (int i = layers.Count - 1; i >= 0; i--) layers[i].Layer.Free();
        layers.Clear();
        foreach (var s in shapes) s.Release();
        shapes.Clear();
    }
}

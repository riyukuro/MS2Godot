using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace Ms2Godot.Ui;

/// <summary>
/// A picture of the scene kept over a change of scene, for the crossfade between two lobby fields and for a loading screen without a
/// picture of its own. The client copies its render target on the graphics card (UILoadingProgress @0x1419e07a0,
/// uiloadingprogress.cpp:304-326), and so does this: reading it back into memory held the main thread for a whole frame's drawing
/// (25-32 ms at each entry into the game). It lives in a viewport without 3D at the tree's root, so the scene it was taken of can go; whoever
/// holds the texture gives it back with <see cref="Drop"/>, or hands it to <see cref="Over"/>, which does.
/// </summary>
public static class KeptFrame
{
    static readonly StringName NodeName = "KeptFrame";
    static readonly Dictionary<ulong, SubViewport> kept = new();

    /// <summary>The pictures held now (checks).</summary>
    internal static int Count => kept.Count;

    /// <summary>The field alone, without anything drawn over it (<see cref="CharacterListScene.AddFieldView"/>); null when no frame could be drawn.</summary>
    public static Task<Texture2D> OfField(Node host)
    {
        var vp = host.GetViewport();
        return vp.GetCamera3D() == null ? Task.FromResult<Texture2D>(null)
            : Keep(host.GetTree(), ScreenMode.PictureSize(vp), into => CharacterListScene.AddFieldView(into, vp)?.GetTexture());
    }

    /// <summary>All that the window showed in its last frame; null when no frame could be drawn.</summary>
    public static Task<Texture2D> OfScreen(Node host)
    {
        var shown = host.GetViewport().GetTexture();
        return Keep(host.GetTree(), (Vector2I)shown.GetSize(), _ => shown);
    }

    static async Task<Texture2D> Keep(SceneTree tree, Vector2I size, Func<SubViewport, Texture2D> source)
    {
        if (size.X <= 0 || size.Y <= 0) return null;
        var view = new SubViewport { Name = NodeName, Size = size, Disable3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Once };
        tree.Root.AddChild(view);
        // a viewport under another one is drawn before it: one frame draws the source and then its copy
        var copy = new TextureRect
        {
            Texture = source(view), Size = size, TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale,
        };
        view.AddChild(copy);
        bool drawn = await DrawnFrame.Next(tree);
        if (!GodotObject.IsInstanceValid(view)) return null;
        if (!drawn || !view.IsInsideTree()) { view.QueueFree(); return null; }
        foreach (var child in view.GetChildren()) child.QueueFree();   // the source and its buffers go, the drawn picture stays
        var picture = view.GetTexture();
        kept[picture.GetInstanceId()] = view;
        return picture;
    }

    /// <summary>The picture is not needed any more. Any other texture, or none, is left alone.</summary>
    public static void Drop(Texture2D picture)
    {
        if (picture == null || !kept.Remove(picture.GetInstanceId(), out var view)) return;
        if (GodotObject.IsInstanceValid(view)) view.QueueFree();
    }

    /// <summary>
    /// The picture over <paramref name="scene"/>'s field on the layer <paramref name="layer"/>, under what is drawn above it: the restored
    /// client crossfades the old map or the login background into the new map with no black frame. It is given back when its layer goes.
    /// </summary>
    public static TextureRect Over(Node scene, int layer, Texture2D picture)
    {
        if (picture == null) return null;
        var top = new CanvasLayer { Name = "Crossfade", Layer = layer };
        var rect = new TextureRect
        {
            Texture = picture, Size = scene.GetViewport().GetVisibleRect().Size,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        rect.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);     // it follows the window's size
        top.AddChild(rect);
        top.TreeExiting += () => Drop(picture);
        scene.AddChild(top);
        return rect;
    }
}

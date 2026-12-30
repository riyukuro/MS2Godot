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

    /// <summary>The canvas layer bit that only the field's backdrop carries while <see cref="DrawFieldAlone"/> draws.</summary>
    const uint BackdropBit = 1u << 19;

    /// <summary>
    /// The field alone, without anything drawn over it; null when no frame could be drawn. The window's own viewport draws it once more
    /// without its UI, right before the next frame and never shown, and that frame copies the picture before it draws over it. A second
    /// viewport with the same settings (<see cref="CharacterListScene.AddFieldView"/>) held a second set of the 3D buffers beside the first: 240 MB
    /// of video memory at 3120 x 1440, on top of the field that is being left. It stays for an HDR window, whose picture is linear.
    /// </summary>
    public static async Task<Texture2D> OfField(Node host)
    {
        var vp = host.GetViewport();
        if (vp.GetCamera3D() == null || !DisplayServer.WindowCanDraw()) return null;
        if (HdrOutput.Hdr2DActive) return await Keep(host.GetTree(), ScreenMode.PictureSize(vp), into => CharacterListScene.AddFieldView(into, vp)?.GetTexture());
        // at the frame's draw, not here: what moved in this frame is only sent to the renderer at its end
        SubViewport copy = null;
        var draw = Callable.From(() =>
        {
            DrawFieldAlone(vp);
            if (GodotObject.IsInstanceValid(copy)) copy.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        });
        RenderingServer.Singleton.Connect(RenderingServer.SignalName.FramePreDraw, draw, (uint)GodotObject.ConnectFlags.OneShot);
        var picture = await Keep(host.GetTree(), ScreenMode.PictureSize(vp), into =>
        {
            copy = into;
            into.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;     // the frame drawn first would use up its one update
            return vp.GetTexture();
        });
        if (RenderingServer.Singleton.IsConnected(RenderingServer.SignalName.FramePreDraw, draw))     // no frame came
            RenderingServer.Singleton.Disconnect(RenderingServer.SignalName.FramePreDraw, draw);
        return picture;
    }

    /// <summary>One frame of <paramref name="vp"/> with nothing of its canvas but the backdrop behind the 3D scene. No node is hidden, so no
    /// window notices, and the frame does not reach the screen.</summary>
    static void DrawFieldAlone(Viewport vp)
    {
        if (!GodotObject.IsInstanceValid(vp)) return;
        uint mask = vp.CanvasCullMask;
        var backdrop = FieldBackdrop.Pictures(vp, vp.GetCamera3D()?.Environment ?? vp.World3D?.Environment);
        foreach (var item in backdrop) item.VisibilityLayer |= BackdropBit;
        vp.CanvasCullMask = BackdropBit;
        RenderingServer.ForceDraw(false, 0);
        vp.CanvasCullMask = mask;
        foreach (var item in backdrop) item.VisibilityLayer &= ~BackdropBit;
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
        // a world of its own: a viewport without 3D still gets a set of 3D buffers for a world whose background is a canvas, which a
        // field's is (FieldBackdrop), and kept it as long as the picture: about 120 MB at 3120 x 1440 through a whole load
        var view = new SubViewport { Name = NodeName, Size = size, Disable3D = true, OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Once };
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

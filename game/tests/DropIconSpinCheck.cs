using System;
using System.Collections.Generic;
using Godot;
using Ms2.Formats.Model;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Render check (res://tests/drop_icon_spin.tscn, no game data; needs a GPU, not headless): the item icon on a ground drop
/// keeps its look while the drop's box spins. CDropItem::FUN_1411925e0 turns the whole entity, and the "Item_Icon:0" mesh
/// hangs under an NiBillboardNode (ALWAYS_FACE_CAMERA) in the drop model, so the client shows the icon facing the camera
/// at every box angle. The check builds that mesh (an asymmetric procedural icon, billboard node 0 offset below the pivot
/// like the real model, blended Mix like the grade models' icon), puts the icon on it through <see cref="DropLayer.ApplyIconTexture"/>
/// (the client swaps only the mesh's base map, so the mesh keeps its own character material), turns its parent the way
/// DropLayer turns the drop root (yaw, then yaw and a tilt) and requires the same picture at every angle, the icon's own soft
/// alpha (a translucent block of the texture draws translucent, not cut away), and the icon dimmed, not cut, by the removal fade.
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class DropIconSpinCheck : Node
{
    const int Size = 96;

    static ModelMesh IconQuad()
    {
        // the real model's plane (the grade models' Item_Icon:0): 70 x 70 in the mesh's xz plane, turned a quarter about x and
        // moved 37.46 in y into the NiBillboardNode's xy plane, centred on the node (at the model origin, on the spin axis);
        // mode 0 ALWAYS_FACE_CAMERA
        var behind = new Xform(new Vec3(0, -37.46, 0), new double[] { 1, 0, 0, 0, 0, 1, 0, -1, 0 }, 1);
        return new ModelMesh
        {
            Name = "Item_Icon:0", FileName = "Item_Icon:0",
            Positions = new float[] { -35, 0, 2.46f, 35, 0, 2.46f, 35, 0, 72.46f, -35, 0, 72.46f },
            Normals = new float[] { 0, -1, 0, 0, -1, 0, 0, -1, 0, 0, -1, 0 },
            Uvs = new float[] { 0, 1, 1, 1, 1, 0, 0, 0 },
            Indices = new[] { 0, 1, 2, 0, 2, 3 },
            ParentBone = 0, Billboard = 0, BillboardMode = 0, InBillboard = behind, Local = behind,
            Diffuse = new float[] { 1, 1, 1 },   // its own NiMaterialProperty, so the fade scales its alpha (NodeFade.Inherit)
            AlphaFlags = 0xED,   // NiAlphaProperty: blending on, SRCALPHA / INVSRCALPHA (the grade models' blend=Mix)
        };
    }

    /// <summary>16 x 16: red left half, green right half, a blue block in the top right, a translucent white block (alpha 0.4) at the bottom left.</summary>
    static ImageTexture IconTexture()
    {
        var img = Image.CreateEmpty(16, 16, false, Image.Format.Rgba8);
        for (int y = 0; y < 16; y++)
            for (int x = 0; x < 16; x++)
            {
                var c = x < 8 ? new Color(1, 0, 0) : new Color(0, 1, 0);
                if (x >= 11 && y < 5) c = new Color(0, 0, 1);
                if (x < 5 && y >= 11) c = new Color(1, 1, 1, 0.4f);
                img.SetPixel(x, y, c);
            }
        return ImageTexture.CreateFromImage(img);
    }

    public override async void _Ready()
    {
        var fails = new List<string>();
        var md = new ModelData { RootLocal = Xform.Identity };
        // the "Item_Icon" billboard node of the grade models: its own turn takes the file's y to the world's up
        var node = new Xform(new Vec3(0, 0, 0), new double[] { -1, 0, 0, 0, 0, 1, 0, 1, 0 }, 1);
        md.Bones.Add(new ModelBone { Name = "Item_Icon", FileName = "Item_Icon", Rest = node, World = node });
        md.Meshes.Add(IconQuad());
        var mb = new ModelBuilder(null, null);

        var vp = new SubViewport { Size = new Vector2I(Size, Size), OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always, Msaa3D = Viewport.Msaa.Disabled };
        vp.AddChild(new WorldEnvironment { Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = Colors.Black } });
        AddChild(vp);

        var box = new Node3D { Name = "Drop" };           // DropLayer's drop root: the node the spin turns
        var visual = mb.Build(md, "DropItemNIF");
        box.AddChild(visual);
        vp.AddChild(box);
        MeshInstance3D icon = null;
        foreach (var n in visual.GetChildren()) icon ??= FindIcon(n);
        if (icon == null) { GD.PrintErr("FAIL no Item_Icon mesh in the built model"); GetTree().Quit(1); return; }
        var iconTex = IconTexture();
        DropLayer.ApplyIconTexture(icon, iconTex);
        // the mesh's own character material with the icon as its base map (CDropItem::SetIconTexture swaps nothing else)
        var shown = (icon.MaterialOverride ?? icon.Mesh.SurfaceGetMaterial(0)) as ShaderMaterial;
        if (shown == null || !ModelBuilder.IsCharacterShader(shown.Shader)) fails.Add("the icon is not drawn with the mesh's character material");
        else
        {
            if (shown.GetShaderParameter(ShaderParam.BaseTex).As<Texture2D>() != iconTex) fails.Add("the icon texture is not the material's base map");
            if (shown.GetShaderParameter(ShaderParam.BbMode).AsInt32() != 0) fails.Add("the icon lost its billboard face mode");
            if (shown.Shader != ((ShaderMaterial)icon.Mesh.SurfaceGetMaterial(0)).Shader) fails.Add("the icon's shader is not the mesh's own (blend form)");
        }

        // the camera looks at the icon's world position from the front, fixed for every box angle
        var cam = new Camera3D { Name = "Cam", Current = true, Fov = 30, Compositor = Ms2Bloom.GammaOut() };
        vp.AddChild(cam);
        cam.LookAtFromPosition(new Vector3(0, 60, 260), Vector3.Zero, Vector3.Up);

        // the box turns about the world's up as the drop's Spin turns it (DropLayer: Rotation = (s.X, s.Z, -s.Y) in degrees). A spin
        // about a tilted axis also turns the billboard's own up (NiBillboardNode keeps the node's y), so only yaws are compared
        var poses = new[] { new Vector3(0, 0, 0), new Vector3(0, 70, 0), new Vector3(0, 135, 0), new Vector3(0, 250, 0) };
        var shots = new List<Image>();
        foreach (var p in poses)
        {
            box.Rotation = new Vector3(Mathf.DegToRad(p.X), Mathf.DegToRad(p.Y), Mathf.DegToRad(p.Z));
            for (int i = 0; i < 4; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            shots.Add(vp.GetTexture().GetImage());
        }

        int ink = 0;
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++) if (shots[0].GetPixel(x, y).R + shots[0].GetPixel(x, y).G + shots[0].GetPixel(x, y).B > 0.2f) ink++;
        GD.Print($"drop_icon_spin: icon covers {ink} of {Size * Size} pixels at yaw 0");
        if (ink < 200) fails.Add($"the icon draws {ink} pixels at yaw 0 (nothing to compare)");
        for (int s = 1; s < shots.Count; s++)
        {
            int bad = 0;
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    var a = shots[0].GetPixel(x, y); var b = shots[s].GetPixel(x, y);
                    if (Mathf.Abs(a.R - b.R) > 0.06f || Mathf.Abs(a.G - b.G) > 0.06f || Mathf.Abs(a.B - b.B) > 0.06f) bad++;
                }
            GD.Print($"drop_icon_spin: box {poses[s]} differs from yaw 0 in {bad} pixels");
            if (bad > 4) fails.Add($"the icon changes with the box angle {poses[s]}: {bad} pixels differ from yaw 0");
        }
        // the texture's translucent white block (alpha 0.4) draws translucent over the black background: grey pixels, neither
        // cut away (an alpha test at 0.5 drops it) nor opaque white
        int soft = 0;
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                var c = shots[0].GetPixel(x, y);
                if (Mathf.Abs(c.R - c.G) < 0.04f && Mathf.Abs(c.G - c.B) < 0.04f && c.R > 0.12f && c.R < 0.8f) soft++;
            }
        GD.Print($"drop_icon_spin: {soft} translucent pixels of the icon's alpha 0.4 block");
        if (soft < 20) fails.Add($"the icon's translucent block draws {soft} translucent pixels (the mesh's blend is not used)");
        // the removal fade (DropLayer.Fade -> SetFade) reaches the icon: at alpha 0.4 the blended icon is dimmed, not cut
        box.Rotation = Vector3.Zero;
        var meshes = new List<GeometryInstance3D>();
        foreach (var n in box.FindChildren("*", "GeometryInstance3D", true, false)) meshes.Add((GeometryInstance3D)n);
        var fade = new List<MeshInstance3D>();
        NodeFade.Collect(box, fade);
        var copies = new Dictionary<ShaderMaterial, ShaderMaterial>();
        DropLayer.SetFade(fade, meshes, 0.4f, copies);
        for (int i = 0; i < 4; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var faded = vp.GetTexture().GetImage();
        DropLayer.SetFade(fade, meshes, 1f, copies);
        float solidSum = 0, fadedSum = 0;
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                var a = shots[0].GetPixel(x, y); var b = faded.GetPixel(x, y);
                solidSum += a.R + a.G + a.B; fadedSum += b.R + b.G + b.B;
            }
        GD.Print($"drop_icon_spin: icon at fade alpha 0.4 draws {fadedSum:0} of its solid {solidSum:0}");
        if (solidSum <= 0 || fadedSum > 0.8f * solidSum || fadedSum < 0.1f * solidSum) fails.Add($"the removal fade does not dim the icon: {fadedSum:0} of {solidSum:0} at alpha 0.4");
        foreach (var f in fails) GD.PrintErr("FAIL " + f);
        GD.Print(fails.Count == 0 ? "drop_icon_spin: ALL OK" : $"drop_icon_spin: {fails.Count} FAILED");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    static MeshInstance3D FindIcon(Node n)
    {
        if (n is MeshInstance3D m && m.Name.ToString().StartsWith("Item_Icon", StringComparison.OrdinalIgnoreCase)) return m;
        for (int i = 0, count = n.GetChildCount(); i < count; i++) if (FindIcon(n.GetChild(i)) is { } f) return f;
        return null;
    }
}

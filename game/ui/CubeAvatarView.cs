using System;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;

namespace Ms2Godot.Ui;

/// <summary>
/// UIAvatarCube (client/ms2/itempreview.cpp:562, CreateCubeAvatar @0x140d3e7d0): renders an installable cube item's
/// NIF model into a SubViewport render target driven by <see cref="AvatarControl"/> (drag rotation + wheel zoom).
/// Zero per-frame allocations in <see cref="_Process"/> (only calls <see cref="AvatarZoom.Update"/> and updates camera
/// transform when zooming).
/// </summary>
public sealed partial class CubeAvatarView : Node
{
    const float Near = 10f, Far = 10000f;
    const float DefaultEye = 320f, MinDist = 140f, MaxDist = 900f, ZoomSpeed = 1200f;
    const int ZoomSteps = 5;

    SubViewport view;
    Node3D turn;
    Camera3D camera;
    AvatarControl control;
    AvatarZoom zoom;
    Vector3 target;
    Vector3 dir;

    /// <summary>The render target texture shown by the preview movie.</summary>
    public Texture2D Image => view?.GetTexture();

    /// <summary>Builds a 3D cube preview view for <paramref name="data"/> at <paramref name="size"/>, or null if the
    /// install asset cannot be resolved or built.</summary>
    public static CubeAvatarView Create(PackSet packs, string nifXml, ItemData data, AvatarControl control, Vector2I size)
    {
        if (packs == null || string.IsNullOrEmpty(nifXml) || data == null || control == null) return null;
        if (ItemData.ModelPackEntry(data.InstallAsset) is not var (pack, file)) return null;
        string entry = packs.Exists(pack, file.ToLowerInvariant())
            ? file.ToLowerInvariant()
            : packs.FindByFileName(pack, System.IO.Path.GetFileName(file));
        if (entry == null) return null;

        var v = new CubeAvatarView { Name = "CubeAvatarView", control = control };
        try
        {
            v.view = new SubViewport
            {
                Size = size, TransparentBg = true, OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            };
            v.AddChild(v.view);

            var builder = ModelBuilder.Ui(packs, nifXml);
            if (Array.IndexOf(builder.TextureArchives, pack) < 0) builder.TextureArchives = [pack, .. builder.TextureArchives];
            var model = builder.Build(builder.LoadModel(pack, entry), "CubePreview");
            v.turn = new Node3D { Name = "Turn" };
            v.turn.AddChild(model);
            v.view.AddChild(v.turn);
            PortraitView.OwnLights(v.turn, PortraitView.ModelViewLightDir);

            // Frame the model's bounds neatly so small props and large multi-block furniture both fit the viewport.
            var bounds = ComputeBounds(model);
            v.target = bounds.Size.LengthSquared() > 1e-4f ? bounds.GetCenter() : new Vector3(0f, 75f, 0f);
            float radius = MathF.Max(60f, bounds.Size.Length() * 0.5f);
            float eyeDist = MathF.Max(DefaultEye, radius * 2.6f);
            v.dir = new Vector3(1f, 0.35f, 0.35f).Normalized();
            v.zoom = new AvatarZoom(eyeDist, MathF.Min(MinDist, eyeDist * 0.5f), MathF.Max(MaxDist, eyeDist * 2.5f), ZoomSpeed, ZoomSteps);

            float fov = 2f * MathF.Atan(0.5f * size.Y / Math.Max(size.X, size.Y));
            v.camera = new Camera3D
            {
                Fov = Mathf.RadToDeg(fov), Near = Near, Far = Far, KeepAspect = Camera3D.KeepAspectEnum.Height,
                Current = true, Compositor = Ms2Bloom.GammaOut(),
                CullMask = ~Field.ShimmerLayer & 0xFFFFF,
            };
            v.view.AddChild(v.camera);
            v.TurnModel();
            v.Place();

            control.Turned += v.TurnModel;
            control.Zoom += v.StartZoom;
            control.CameraReset += v.ResetZoom;
            return v;
        }
        catch (Exception ex)
        {
            GD.PushWarning($"cube avatar {data.Id}: {ex.Message}");
            v.QueueFree();
            return null;
        }
    }

    static Aabb ComputeBounds(Node3D root)
    {
        Aabb? acc = null;
        Walk(root, Transform3D.Identity);
        return acc ?? new Aabb(new Vector3(-75f, 0f, -75f), new Vector3(150f, 150f, 150f));

        void Walk(Node n, Transform3D parentXf)
        {
            var cur = n is Node3D n3 ? parentXf * n3.Transform : parentXf;
            if (n is MeshInstance3D mi && mi.Mesh != null)
            {
                var a = cur * mi.GetAabb();
                acc = acc is { } b ? b.Merge(a) : a;
            }
            int count = n.GetChildCount();
            for (int i = 0; i < count; i++) Walk(n.GetChild(i), cur);
        }
    }

    void TurnModel()
    {
        if (turn == null || control == null) return;
        var g = control.GodotRotation();
        turn.Basis = new Basis(
            new Vector3((float)g[0], (float)g[3], (float)g[6]),
            new Vector3((float)g[1], (float)g[4], (float)g[7]),
            new Vector3((float)g[2], (float)g[5], (float)g[8]));
    }

    void StartZoom(bool zoomIn) => zoom.Start(zoomIn);

    void ResetZoom()
    {
        zoom = new AvatarZoom(DefaultEye, MinDist, MaxDist, ZoomSpeed, ZoomSteps);
        Place();
    }

    void Place()
    {
        if (camera != null) camera.LookAtFromPosition(target + dir * zoom.Distance, target, Vector3.Up);
    }

    public override void _Process(double delta)
    {
        if (zoom.Update((float)delta)) Place();
    }

    public override void _ExitTree()
    {
        if (control == null) return;
        control.Turned -= TurnModel;
        control.Zoom -= StartZoom;
        control.CameraReset -= ResetZoom;
        control = null;
    }
}

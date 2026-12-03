using System;
using System.Linq;
using Godot;
using Ms2.Formats.Pack;

namespace Ms2Godot.Tests;

/// <summary>
/// Shot route (res://tests/bone_names_shot.tscn) for the nodes Skeleton3D.AddBone refuses: builds the model named by
/// MS2_SHOT_MODEL ("archive|entry", default the black bean parade npc), plays the first idle sequence of its folder frozen at
/// MS2_SHOT_TIME seconds, and with MS2_SHOT_DIR set and a window saves &lt;MS2_SHOT_TAG&gt;.png from a camera fitted to the model's
/// bounds (front, then 3/4 view as &lt;tag&gt;_b.png). Prints which meshes hang from or are weighted to the refused nodes, so the
/// picture can be read against them. Quits with 0.
/// </summary>
public partial class BoneNamesShot : Node3D
{
    static string Env(string k, string d = null) => System.Environment.GetEnvironmentVariable(k) ?? d;
    Camera3D cam;
    int frames;
    string dir, tag;

    public override void _Ready()
    {
        dir = Env("MS2_SHOT_DIR"); tag = Env("MS2_SHOT_TAG", "shot");
        var spec = Env("MS2_SHOT_MODEL", "Resource/Model/Npc|23/23000097/23000097_b_carparadeblackbean.nif").Split('|');
        var packs = PackSet.Shared(Settings.DataDir);
        var mb = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        mb.TextureArchives = mb.TextureArchives.Prepend(ModelBuilder.ModelArchive).ToArray();
        var md = mb.LoadModel(spec[0], spec[1]);
        var root = mb.Build(md, "m");
        AddChild(root);
        var sk = root.GetNode<Skeleton3D>($"Model/{ModelBuilder.SkeletonName}");
        GD.Print($"shot: {spec[1]}: {sk.GetBoneCount()} of {md.Bones.Count} bones");
        for (int i = 0; i < md.Bones.Count; i++)
        {
            var b = md.Bones[i];
            if (b.Name == b.SkeletonName) continue;
            int rigid = md.Meshes.Count(m => !m.Skinned && m.ParentBone == i);
            int weighted = md.Meshes.Count(m => m.Skinned && m.Joints != null && m.Weights != null && Weighted(m, i));
            GD.Print($"shot: refused node {i} '{b.Name}' -> '{b.SkeletonName}': {rigid} rigid meshes hang from it, {weighted} skinned meshes weight to it");
        }
        // the first idle sequence beside the model
        string kfDir = spec[1][..spec[1].LastIndexOf('/')];
        var kf = packs.List(spec[0]).Where(e => e.StartsWith(kfDir + "/", StringComparison.OrdinalIgnoreCase) && e.EndsWith(".kf", StringComparison.OrdinalIgnoreCase))
            .OrderBy(e => e, StringComparer.Ordinal).FirstOrDefault(e => e.Contains("idle", StringComparison.OrdinalIgnoreCase)) ??
            packs.List(spec[0]).Where(e => e.StartsWith(kfDir + "/", StringComparison.OrdinalIgnoreCase) && e.EndsWith(".kf", StringComparison.OrdinalIgnoreCase)).OrderBy(e => e, StringComparer.Ordinal).FirstOrDefault();
        var player = root.GetNode<AnimationPlayer>("Model/AnimationPlayer");
        if (kf != null)
        {
            var anim = ModelBuilder.BuildAnimation(Ms2.Formats.Model.KfAnimation.Load(Ms2.Formats.Nif.NifFile.Load(ModelBuilder.SharedSpec(Settings.NifXml), packs.Read(spec[0], kf))), md);
            var lib = player.GetAnimationLibrary("") ?? new AnimationLibrary();
            if (player.GetAnimationLibrary("") == null) player.AddAnimationLibrary("", lib);
            lib.AddAnimation("shot", anim);
            player.Play("shot");
            player.SpeedScale = 0;
            player.Seek(double.Parse(Env("MS2_SHOT_TIME", "0.3"), System.Globalization.CultureInfo.InvariantCulture), true);
            GD.Print($"shot: playing {kf} ({anim.Length:0.00} s)");
        }
        AddChild(new WorldEnvironment { Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(0.5f, 0.6f, 0.75f), AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color(0.7f, 0.7f, 0.72f), AmbientLightEnergy = 0.9f } });
        var sun = new DirectionalLight3D { LightEnergy = 1.0f };
        AddChild(sun);
        sun.LookAtFromPosition(new Vector3(100, 200, 250), Vector3.Zero, Vector3.Up);
        cam = new Camera3D { Fov = 40, Near = 1, Far = 8000, Compositor = Ms2Bloom.GammaOut() };
        AddChild(cam);
    }

    static bool Weighted(Ms2.Formats.Model.ModelMesh m, int bone)
    {
        for (int v = 0; v < m.Joints.Length / 4; v++)
            for (int k = 0; k < 4; k++)
                if (m.Joints[v * 4 + k] == bone && m.Weights[v * 4 + k] > 0.001f) return true;
        return false;
    }

    Aabb Bounds()
    {
        bool any = false; Aabb all = default;
        foreach (var n in GetChildren().SelectMany(Walk))
            if (n is MeshInstance3D mi && mi.Mesh != null && mi.IsVisibleInTree())
            {
                var a = mi.GlobalTransform * mi.GetAabb();
                all = any ? all.Merge(a) : a; any = true;
            }
        return all;
    }

    static System.Collections.Generic.IEnumerable<Node> Walk(Node n)
    {
        yield return n;
        foreach (var c in n.GetChildren()) foreach (var x in Walk(c)) yield return x;
    }

    public override void _Process(double delta)
    {
        frames++;
        if (frames == 6)
        {
            var b = Bounds();
            var c = b.GetCenter();
            float r = Math.Max(b.Size.Length() * 0.5f, 10f) / Mathf.Tan(Mathf.DegToRad(20));
            GD.Print($"shot: bounds centre {c} size {b.Size}");
            cam.LookAtFromPosition(c + new Vector3(0, 0, r), c, Vector3.Up);
        }
        if (frames == 10) Save("");
        if (frames == 11)
        {
            var b = Bounds(); var c = b.GetCenter();
            float r = Math.Max(b.Size.Length() * 0.5f, 10f) / Mathf.Tan(Mathf.DegToRad(20));
            cam.LookAtFromPosition(c + new Vector3(r * 0.7f, r * 0.3f, r * 0.7f), c, Vector3.Up);
        }
        if (frames == 15) { Save("_b"); GetTree().Quit(0); }
    }

    void Save(string suffix)
    {
        if (dir == null || DisplayServer.GetName() == "headless") return;
        DirAccess.MakeDirRecursiveAbsolute(dir);
        GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(dir, tag + suffix + ".png"));
    }
}

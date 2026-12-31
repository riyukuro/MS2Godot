using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Model;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Pictures of a map from the field camera, to lay one renderer's beside another's (res://tests/mobile_look_shot.tscn, needs a
/// display and the game data). Args after `--`: the field's own (--field XBLOCK --spawn x,y,z), --dir SHOTDIR, --steps
/// "name:key=value|key=value;name2:..." with the keys eye and look (x,y,z: the camera and its direction in the client's units), fov,
/// outline=1 (the player outlined green, or red with outline=2), fx (an effect nif of the effect archive, at the player) and
/// t (the seconds to wait, 1), and cost=ROUNDS: the views' graphics time in ms, the step's state in turn with the same frames
/// without the effects drawn after the scene, 60 frames each, with the first 10 of each left out. Quits with 0, or 2 when the
/// field does not load.
/// </summary>
public partial class MobileLookShot : Node
{
    readonly List<(string Name, Dictionary<string, string> Set)> steps = new();
    string dir = "user://mobile_look";

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        var args = OS.GetCmdlineUserArgs();
        for (int i = 0; i + 1 < args.Length; i++)
        {
            if (args[i] == "--dir") dir = args[i + 1];
            if (args[i] == "--steps")
                foreach (var s in args[i + 1].Split(';', StringSplitOptions.RemoveEmptyEntries))
                {
                    var p = s.Split(':', 2);
                    steps.Add((p[0], (p.Length > 1 ? p[1] : "").Split('|', StringSplitOptions.RemoveEmptyEntries).Select(kv => kv.Split('=', 2)).ToDictionary(kv => kv[0], kv => kv[^1])));
                }
        }
        if (steps.Count == 0) steps.Add(("field", new()));
        DirAccess.MakeDirRecursiveAbsolute(dir);
        CallDeferred(MethodName.Move);
    }

    static float Number(string s) => float.Parse(s, CultureInfo.InvariantCulture);
    static Vector3 Point(string s)
    {
        var v = s.Split(',').Select(Number).ToArray();
        return FieldBuilder.ToGodotPoint(new Ms2.Formats.Model.Vec3(v[0], v[1], v[2]));
    }
    static T First<T>(Node n) where T : Node => n is T t ? t : n.GetChildren().Select(First<T>).FirstOrDefault(c => c != null);
    static IEnumerable<MeshInstance3D> Meshes(Node n)
    {
        if (n is MeshInstance3D { Mesh: not null, Visible: true } m && (m.Layers & Field.MainCullMask) != 0) yield return m;
        foreach (var c in n.GetChildren()) foreach (var x in Meshes(c)) yield return x;
    }

    async void Move()
    {
        var tree = GetTree();
        GetParent().RemoveChild(this);
        tree.Root.AddChild(this);
        tree.ChangeSceneToFile("res://field.tscn");
        int code = 2;
        try { code = await Shots(tree); }
        catch (Exception e) { GD.PrintErr("mobile look: FAIL " + e); }
        tree.Quit(code);
    }

    /// <summary>The effects of the picture's end on and off in turn, so both see the same map, clocks and load.</summary>
    async Task Cost(SceneTree tree, Camera3D cam, string name, int rounds)
    {
        var bloom = cam.Compositor?.CompositorEffects.OfType<Ms2Bloom>().FirstOrDefault()
            ?? First<WorldEnvironment>(tree.Root)?.Compositor?.CompositorEffects.OfType<Ms2Bloom>().FirstOrDefault();
        if (bloom == null) { GD.PrintErr("mobile look: FAIL no screen effects at the camera"); return; }
        var (glow, outline, shimmer) = (bloom.Glow, bloom.Outline, bloom.Shimmer);
        var views = new[] { ("scene", tree.Root.GetViewportRid(), null), ("glow", glow?.GetViewportRid() ?? default, glow), ("watcher", glow?.Watcher.GetViewportRid() ?? default, glow?.Watcher), ("mask", outline?.GetViewportRid() ?? default, outline), ("haze", shimmer?.GetViewportRid() ?? default, (SubViewport)shimmer) }
            .Where(v => v.Item2.IsValid).ToArray();
        foreach (var (_, v, _) in views) RenderingServer.ViewportSetMeasureRenderTime(v, true);
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);   // a display without vertical sync holds every frame for a second
        Engine.MaxFps = 0;
        // off: as before the effects were drawn (nothing, but the glow target still made); none: the HDR option off
        var modes = new[] { "on", "off", "none" };
        var gpu = modes.ToDictionary(m => m, _ => views.Select(_ => new List<double>()).ToArray());
        var cpu = modes.ToDictionary(m => m, _ => new List<double>());
        for (int r = 0; r < rounds; r++)
            foreach (var m in modes)
            {
                bloom.ConvertOnly = m != "on";
                bloom.Outline = m == "on" ? outline : null;
                glow?.SetActive(m != "none");
                // read on the render thread: from the main thread each read waits for the renderer
                var drawn = new bool[views.Length];   // a view that is not drawn keeps its last time
                var read = Callable.From(() =>
                {
                    for (int v = 0; v < views.Length; v++) gpu[m][v].Add(Volatile.Read(ref drawn[v]) ? RenderingServer.ViewportGetMeasuredRenderTimeGpu(views[v].Item2) : 0);
                    cpu[m].Add(RenderingServer.ViewportGetMeasuredRenderTimeCpu(views[0].Item2));
                });
                for (int i = 0; i < 60; i++)
                {
                    await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
                    for (int v = 0; v < views.Length; v++) Volatile.Write(ref drawn[v], views[v].Item3 is not { RenderTargetUpdateMode: SubViewport.UpdateMode.Disabled });
                    if (i >= 10) RenderingServer.CallOnRenderThread(read);
                }
                RenderingServer.ForceSync();
                GD.Print($"mobile look round {name} {r} {m}: " + string.Join(", ", views.Select((v, k) => $"{v.Item1} {gpu[m][k].TakeLast(50).Order().ElementAt(25):F3}")) + $", {Time.GetTicksMsec()} ms");
            }
        bloom.ConvertOnly = false;
        bloom.Outline = outline;
        glow?.SetActive(true);
        static string Row(List<double> x)
        {
            x.Sort();
            return $"avg {x.Average():F3} median {x[x.Count / 2]:F3} worst1% {x[(int)(x.Count * 0.99)]:F3} worst0.1% {x[(int)(x.Count * 0.999)]:F3}";
        }
        foreach (var m in modes)
        {
            for (int v = 0; v < views.Length; v++) GD.Print($"mobile look cost {name} {m} {views[v].Item1}: gpu ms {Row(gpu[m][v])}");
            GD.Print($"mobile look cost {name} {m} scene: cpu ms {Row(cpu[m])}");
        }
    }

    async Task<int> Shots(SceneTree tree)
    {
        async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(tree, SceneTree.SignalName.ProcessFrame); }
        for (int i = 0; !(Field.LoadComplete && tree.CurrentScene is Field); i++)
        {
            if (i > 60 * 300) { GD.PrintErr("mobile look: FAIL the field did not load"); return 2; }
            await Frames(1);
        }
        RendererSettings.ApplyAtStartup();   // the start screen does it in the game: the option file's multisampling, the 3D resolution
        await Frames(200);
        var f = (Field)tree.CurrentScene;
        var cam = tree.Root.GetCamera3D();
        foreach (var (name, set) in steps)
        {
            var player = First<Player>(f);
            if (set.TryGetValue("fx", out var fx) && player != null)
            {
                var mb = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), f.Packs);
                var scene = EffectScene.Load(Ms2.Formats.Nif.NifFile.Load(mb.Spec, f.Packs.Read("Resource/Model/Effect", fx)));
                var e = new Ms2Godot.Net.EffectInstance(scene, mb, 1e7f, 1) { FileSpace = Transform3D.Identity };
                f.AddChild(e);
                e.GlobalPosition = player.GlobalPosition;
            }
            if (set.TryGetValue("outline", out var ink) && player != null)
            {
                var pass = First<OutlinePass>(tree.Root);
                foreach (var m in Meshes(player).ToArray())
                    m.AddChild(new MeshInstance3D { Mesh = m.Mesh, Skin = m.Skin, Layers = OutlinePass.Bit, MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = ink == "2" ? Colors.Red : Colors.Green } });
                pass?.SetActive(true);
            }
            if (set.TryGetValue("eye", out var eye))
            {
                f.ProcessMode = ProcessModeEnum.Disabled;
                foreach (var c in f.GetChildren()) if (c is SubViewport) c.ProcessMode = ProcessModeEnum.Always;   // the glow, outline and haze views follow the camera
                if (set.TryGetValue("fov", out var fov)) cam.Fov = Number(fov);
                cam.LookAtFromPosition(Point(eye), Point(eye) + Point(set["look"]).Normalized() * 100, Vector3.Up);
            }
            ulong end = Time.GetTicksMsec() + (ulong)(1000 * (set.TryGetValue("t", out var t) ? Number(t) : 1));
            while (Time.GetTicksMsec() < end) await Frames(1);
            if (set.TryGetValue("cost", out var rounds)) await Cost(tree, cam, name, (int)Number(rounds));
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var tex = tree.Root.GetTexture();
            using var img = tex.GetImage();
            img.Convert(Image.Format.Rgb8);
            img.SavePng($"{dir}/{name}.png");
            ulong Info(RenderingServer.RenderingInfo i) => RenderingServer.GetRenderingInfo(i);
            var rd = RenderingServer.GetRenderingDevice();
            GD.Print($"mobile look work {name}: draws {Info(RenderingServer.RenderingInfo.TotalDrawCallsInFrame)}, triangles {Info(RenderingServer.RenderingInfo.TotalPrimitivesInFrame)}, " +
                     $"textures {Info(RenderingServer.RenderingInfo.TextureMemUsed) / 1024} KB, buffers {Info(RenderingServer.RenderingInfo.BufferMemUsed) / 1024} KB, all device textures {rd.GetMemoryUsage(RenderingDevice.MemoryType.Textures) / 1024} KB, buffers {rd.GetMemoryUsage(RenderingDevice.MemoryType.Buffers) / 1024} KB, " +
                     $"msaa {tree.Root.Msaa3D}, scaling {tree.Root.Scaling3DMode} {tree.Root.Scaling3DScale}, " +
                     $"glow {First<GlowPass>(tree.Root)?.Size}, haze {First<ShimmerPass>(tree.Root)?.Size}, outline {First<OutlinePass>(tree.Root)?.Size}");
            GD.Print($"mobile look {name}: {RenderingServer.GetCurrentRenderingMethod()}, window {tree.Root.Size}, camera {cam.GlobalPosition} {-cam.GlobalBasis.Z} fov {cam.Fov}, player {player?.GlobalPosition}");
        }
        return 0;
    }
}

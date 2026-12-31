using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>
/// The screen effects of <see cref="Ms2Bloom"/> pixel by pixel, the same on both renderers (res://tests/screen_effects.tscn,
/// needs a display; run it once as is and once with <c>--rendering-method mobile</c>). A wall of eight-pixel columns with a white
/// block in the middle, one pixel a unit, is drawn once per case: nothing on, the bloom, the glow target, the outline without and
/// with the bloom, a heat haze that bends and brightens, a see-through map mesh brighter than the screen, and all at once. Each case's probes must have the colours below, taken
/// from the compute passes, to <see cref="Slack"/> levels; the haze must also show the wall it moved. With --dir the pictures are
/// saved, --print lists the probes. A last view has the bloom and a glow target with nothing in it (<see cref="GlowOnlyWhenNeeded"/>).
/// Quits with 0 when every case holds, else 1.
/// </summary>
public partial class ScreenEffectsCheck : Node
{
    const int W = 512, H = 128;
    const int Slack = 4;   // of 255: two cards are 3 apart on the compute passes alone, and the Mobile renderer blends in 10 bits; the weakest effect here moves a probe by 24

    /// <summary>In pictures: the bloom beside the block and far from it, the glow quad's middle, the upper edge of the green and of
    /// the red mask, inside it, the haze and its edge, inside the glow, beside it and above it.</summary>
    static readonly Vector2I[] Probes = { new(218, 64), new(256, 64), new(300, 20), new(20, 10), new(368, 47), new(368, 46), new(400, 47), new(400, 80), new(368, 64), new(130, 64), new(150, 50), new(194, 64), new(314, 64), new(340, 64), new(306, 28) };

    record Case(string Name, bool Bloom = false, bool Glow = false, bool Outline = false, bool Haze = false, bool Glass = false);
    static readonly Case[] Cases =
    {
        new("plain"),
        new("bloom", Bloom: true),
        new("glow", Bloom: true, Glow: true),
        new("outline", Outline: true),
        new("outline and bloom", Bloom: true, Outline: true),
        new("haze", Bloom: true, Haze: true),
        new("bright glass", Glass: true),
        new("everything", Bloom: true, Glow: true, Outline: true, Haze: true),
    };

    /// <summary>The probes' colours by case, from the compute passes.</summary>
    static readonly Dictionary<string, string> Want = new()
    {
        ["plain"] = "153,127,102 255,255,255 153,127,102 51,64,76 51,64,76 51,64,76 51,64,76 51,64,76 51,64,76 51,64,76 51,64,76 51,64,76 153,127,102 51,64,76 51,64,76",
        ["bloom"] = "177,147,119 255,255,255 169,140,111 63,72,80 63,72,80 63,72,80 63,72,80 63,72,80 63,72,80 63,72,80 63,72,80 63,72,80 165,135,106 63,72,80 63,72,83",
        ["glow"] = "177,147,119 255,255,255 169,140,111 63,72,80 63,72,80 63,72,80 63,72,80 63,72,80 63,72,80 63,72,80 63,72,80 63,72,80 255,240,203 93,100,104 89,97,105",
        ["outline"] = "153,127,102 255,255,255 153,127,102 51,64,76 182,241,138 51,64,76 232,191,138 145,130,108 51,64,76 51,64,76 51,64,76 51,64,76 153,127,102 51,64,76 51,64,76",
        ["outline and bloom"] = "177,147,119 255,255,255 169,140,111 63,72,80 190,247,141 63,72,80 241,197,141 156,137,112 63,72,80 63,72,80 63,72,80 63,72,80 165,135,106 63,72,80 63,72,83",
        ["haze"] = "177,147,119 255,255,255 169,140,111 63,72,80 63,72,80 63,72,80 63,72,80 63,72,80 63,72,80 76,86,96 198,162,127 63,72,80 165,135,106 63,72,80 63,72,83",
        ["bright glass"] = "153,127,102 255,255,255 153,127,102 51,64,76 51,64,76 51,64,76 51,64,76 51,64,76 51,64,76 51,64,76 153,147,76 51,64,76 153,127,102 51,64,76 51,64,76",
        ["everything"] = "177,147,119 255,255,255 169,140,111 63,72,80 190,247,141 63,72,80 241,197,141 156,137,112 63,72,80 76,86,96 198,162,127 63,72,80 255,240,203 93,100,104 89,97,105",
    };

    static ShaderMaterial Raw(string body) => new() { Shader = new Shader { Code = "shader_type spatial;\nrender_mode unshaded, cull_disabled, fog_disabled, depth_test_disabled;\nvoid fragment() {\n" + body + "\n}" } };

    static MeshInstance3D Quad(float x, float y, float w, float h, float z, Material material, uint layers) => new()
    {
        Mesh = new QuadMesh { Size = new Vector2(w, h) }, MaterialOverride = material, Position = new Vector3(x - W / 2, H / 2 - y, z), Layers = layers,
    };

    readonly List<(Case Case, SubViewport View, Ms2Bloom Bloom)> views = new();

    public override void _Ready() => Run();

    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

    (SubViewport View, Ms2Bloom Bloom, Camera3D Camera) Add(Case c)
    {
        var vp = new SubViewport { Size = new Vector2I(W, H), OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        AddChild(vp);
        var bloom = new Ms2Bloom { ConvertOnly = !c.Bloom };
        var camera = new Camera3D
        {
            Projection = Camera3D.ProjectionType.Orthogonal, Size = H, Near = 1, Far = 1000, Current = true,
            Compositor = new Compositor { CompositorEffects = new Godot.Collections.Array<CompositorEffect> { bloom } },
        };
        vp.AddChild(camera);
        vp.AddChild(Quad(W / 2, H / 2, W, H, -500, Raw("float x = floor(FRAGCOORD.x); ALBEDO = abs(x + 0.5 - 256.0) < 32.0 ? vec3(1.0) : mod(floor(x / 8.0), 2.0) < 0.5 ? vec3(0.2, 0.25, 0.3) : vec3(0.6, 0.5, 0.4);"), 1));
        if (c.Glow)
        {
            bloom.Glow = GlowPass.Attach(vp, camera);
            vp.AddChild(Quad(300, 64, 64, 64, -400, Raw("ALBEDO = vec3(1.5, 0.0, 0.0);"), GlowPass.Bit));
        }
        if (c.Outline)
        {
            bloom.Outline = OutlinePass.Attach(vp, camera);
            vp.AddChild(Quad(368, 64, 32, 32, -400, Raw("ALBEDO = vec3(0.0, 1.0, 0.0);"), OutlinePass.Bit));
            vp.AddChild(Quad(400, 64, 32, 32, -400, Raw("ALBEDO = vec3(1.0, 0.0, 0.0);"), OutlinePass.Bit));
            bloom.Outline.SetActive(true);
        }
        if (c.Glass)
        {
            // a see-through map mesh at half opacity that is nearly twice as red as the screen can show: it covers as much as full red does
            foreach (var g in new[] { "ms2_ambient", "ms2_sun_color", "ms2_sun_ambient" }) RenderingServer.GlobalShaderParameterSet(g, Vector3.Zero);
            var code = GD.Load<Shader>("res://shaders/field_lit.gdshader").Code;
            var glass = new ShaderMaterial { Shader = new Shader { Code = code.Replace("shader_type spatial;", "shader_type spatial;\n#define CULL_NONE\n#define BLEND\n") } };
            glass.SetShaderParameter("emissive", new Vector3(1.9f, 0.9f, 0.3f));
            glass.SetShaderParameter("mat_alpha", 0.5f);
            glass.SetShaderParameter("no_fog", true);
            vp.AddChild(Quad(150, 50, 16, 16, -400, glass, 1));
        }
        if (c.Haze)
        {
            bloom.Shimmer = ShimmerPass.Attach(vp, camera);
            // 0.8 x 0.01 x 512 = 4 pixels to the right, a fifth brighter
            var haze = Quad(128, 64, 128, 64, -400, Raw("ALBEDO = vec3(0.9, 0.5, 0.2);"), Field.ShimmerLayer);
            vp.AddChild(haze);
            ShimmerPass.Watch(haze, haze.Mesh.GetAabb());
            bloom.Shimmer.Enabled = true;
        }
        views.Add((c, vp, bloom));
        return (vp, bloom, camera);
    }

    /// <summary>The glow target is drawn only while something glows, and gives its buffers back after the hold; the picture is
    /// that of the bloom without it, and the glow is there again: at once for a new object, a few frames after a hidden one is shown
    /// or one beside the view comes in.</summary>
    async Task GlowOnlyWhenNeeded(List<string> fails)
    {
        var (vp, bloom, camera) = Add(new Case("glow on demand", Bloom: true));
        views.RemoveAt(views.Count - 1);   // its pictures are checked here
        var pass = bloom.Glow = GlowPass.Attach(vp, camera);
        bool Drawn() => pass.RenderTargetUpdateMode != SubViewport.UpdateMode.Disabled;
        async Task Until(bool drawn, int frames, string what)
        {
            ulong end = Time.GetTicksMsec() + 5000;
            int n = 0;
            while (Drawn() != drawn && (frames > 0 ? n < frames : Time.GetTicksMsec() < end)) { await Frames(1); n++; }
            GD.Print($"screen effects glow target: {what}: {(Drawn() ? "drawn" : "not drawn")} after {n} frames, {pass.Size}");
            if (Drawn() != drawn) fails.Add($"glow target {what}: {(drawn ? "not drawn" : "still drawn")}");
        }
        void Picture(string like, string what)
        {
            using var img = vp.GetTexture().GetImage();
            img.Convert(Image.Format.Rgb8);
            var want = Want[like].Split(' ').Select(t => t.Split(',').Select(int.Parse).ToArray()).ToArray();
            for (int i = 0; i < want.Length; i++)
            {
                var p = img.GetPixel(Probes[i].X, Probes[i].Y);
                if (new[] { p.R8, p.G8, p.B8 }.Zip(want[i], (a, b) => Math.Abs(a - b)).Max() > Slack) fails.Add($"glow target {what} at {Probes[i]}: {p.R8},{p.G8},{p.B8}, want {like} {string.Join(",", want[i])}");
            }
        }
        // the picture of the frame being made, not of a later one: at the start of the next frame reading the picture waits for
        // this one alone. Not FramePostDraw: with a render thread that of the frame before can come first
        async Task Shown(string what)
        {
            await Frames(1);
            Picture("glow", what);
        }
        for (int i = 0; i < 600 && !bloom.Ready; i++) await Frames(1);

        await Until(false, 0, "with nothing in view");
        await Frames(3);
        Picture("bloom", "with nothing in view");
        async Task Hold(Func<bool> over)
        {
            Engine.TimeScale = 20;   // the hold is counted in the frames' time
            for (ulong end = Time.GetTicksMsec() + 5000; !over() && Time.GetTicksMsec() < end;) await Frames(1);
            Engine.TimeScale = 1;
        }
        await Hold(() => pass.Size.X <= 8);
        if (pass.Size.X > 8) fails.Add($"glow target after the hold: still holds {pass.Size}");

        var quad = Quad(300, 64, 64, 64, -400, Raw("ALBEDO = vec3(1.5, 0.0, 0.0);"), GlowPass.Bit);
        var inView = quad.Position;
        vp.AddChild(quad);
        GlowPass.Stir();
        await Shown("in the frame a glowing object is made");
        if (!Drawn()) fails.Add("glow target with a glowing object: not drawn");
        await Frames(120);
        if (!Drawn()) fails.Add("glow target after two seconds of a glowing object: not drawn");
        Picture("glow", "after two seconds of a glowing object");

        quad.Visible = false;
        await Until(false, 0, "with the object hidden");
        quad.Visible = true;
        await Until(true, 4, "with the object shown again");
        await Frames(1);
        await Shown("with the object shown again");

        // beside the view: 30 past the right edge, inside what the watcher sees
        quad.Position = inView + new Vector3(W + 30 + 32 - 300, 0, 0);
        await Frames(10);
        if (!Drawn()) fails.Add("glow target with an object just beside the view: not drawn");
        quad.Position = inView + new Vector3(3 * W, 0, 0);
        await Until(false, 0, "with the object far beside the view");

        pass.SetActive(false);
        await Frames(2);
        if (Drawn()) fails.Add("glow target switched off: drawn");
        await Hold(() => !pass.IsProcessing());
        if (pass.IsProcessing() || pass.Size.X > 8) fails.Add($"glow target switched off, after the hold: still runs or holds {pass.Size}");
        quad.Position = inView;
        pass.SetActive(true);
        await Shown("switched on with an object in view");
        bloom.Release();
        vp.QueueFree();
    }

    async void Run()
    {
        var args = OS.GetCmdlineUserArgs();
        string dir = null;
        for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "--dir") dir = args[i + 1];
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);   // a display without vertical sync holds every frame for a second
        Engine.MaxFps = 60;
        foreach (var c in Cases) Add(c);
        for (int i = 0; i < 600 && views.Any(v => !v.Bloom.Ready); i++) await Frames(1);
        await Frames(30);
        var fails = new List<string>();
        foreach (var (c, vp, _) in views)
        {
            using var img = vp.GetTexture().GetImage();
            img.Convert(Image.Format.Rgb8);
            if (dir != null) img.SavePng($"{dir}/{c.Name.Replace(' ', '_')}.png");
            var got = Probes.Select(p => img.GetPixel(p.X, p.Y)).Select(p => new[] { p.R8, p.G8, p.B8 }).ToArray();
            if (args.Contains("--print")) GD.Print($"        [\"{c.Name}\"] = \"{string.Join(" ", got.Select(g => string.Join(",", g)))}\",");
            if (!Want.TryGetValue(c.Name, out var row)) { fails.Add(c.Name + ": no colours to compare with"); continue; }
            var want = row.Split(' ').Select(t => t.Split(',').Select(int.Parse).ToArray()).ToArray();
            int most = 0;
            for (int i = 0; i < want.Length; i++)
            {
                int off = got[i].Zip(want[i], (a, b) => Math.Abs(a - b)).Max();
                most = Math.Max(most, off);
                if (off > Slack) fails.Add($"{c.Name} at {Probes[i]}: {string.Join(",", got[i])}, want {string.Join(",", want[i])}");
            }
            GD.Print($"screen effects {c.Name}: at most {most} levels off");
        }
        await GlowOnlyWhenNeeded(fails);
        GD.Print($"screen effects: {RenderingServer.GetCurrentRenderingMethod()}: {(fails.Count == 0 ? "PASS" : $"FAIL ({fails.Count})\n  " + string.Join("\n  ", fails))}");
        foreach (var v in views) v.Bloom.Release();
        await Frames(2);
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}

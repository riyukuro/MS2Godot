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
/// with the bloom, a heat haze that bends and brightens, a see-through map mesh brighter than the screen, all at once, and hazes
/// before and behind a wall. Each case's probes must have the colours below, taken from the compute passes, to <see cref="Slack"/>
/// levels; the haze must also show the wall it moved. On the Mobile renderer each draw is also refused in turn, which may cost only
/// its own effect, and the first outline and the first haze may make no pipeline. A view then goes through forty sizes without an
/// engine error, and a last one has the bloom and a glow target with nothing in it (<see cref="GlowOnlyWhenNeeded"/>). With
/// --dir the pictures are saved, --print lists the probes. Quits with 0 when every case holds, else 1.
/// </summary>
public partial class ScreenEffectsCheck : Node
{
    const int W = 512, H = 128;
    const int Slack = 4;   // of 255: two cards are 3 apart on the compute passes alone, and the Mobile renderer blends in 10 bits; the weakest effect here moves a probe by 24

    /// <summary>In pictures: the bloom beside the block and far from it, the glow quad's middle, the upper edge of the green and of
    /// the red mask, inside it, the haze and its edge, inside the glow, beside it and above it.</summary>
    static readonly Vector2I[] Probes = { new(218, 64), new(256, 64), new(300, 20), new(20, 10), new(368, 47), new(368, 46), new(400, 47), new(400, 80), new(368, 64), new(130, 64), new(150, 50), new(194, 64), new(314, 64), new(340, 64), new(306, 28) };

    record Case(string Name, bool Bloom = false, bool Glow = false, bool Outline = false, bool Haze = false, bool Glass = false, Ms2Bloom.Draw[] Refused = null, string As = null, float Deep = 0, Viewport.Msaa Msaa = Viewport.Msaa.Disabled);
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
        // in perspective, with walls that hide the hazes behind them
        new("haze before the wall", Bloom: true, Haze: true, As: "haze", Deep: 450),
        new("haze behind the wall", Bloom: true, Haze: true, As: "bloom", Deep: 550),
        new("haze before the wall, four samples", Bloom: true, Haze: true, As: "haze", Deep: 450, Msaa: Viewport.Msaa.Msaa4X),
        new("haze behind the wall, four samples", Bloom: true, Haze: true, As: "bloom", Deep: 550, Msaa: Viewport.Msaa.Msaa4X),
    };

    /// <summary>On the Mobile renderer: a draw the driver refuses takes its own effect with it, and nothing else.</summary>
    static readonly Case[] RefusedCases =
    {
        new("no bright pass", Bloom: true, Glow: true, Outline: true, Haze: true, Refused: new[] { Ms2Bloom.Draw.Bright }, As: "everything but the bloom"),
        new("no blur", Bloom: true, Glow: true, Outline: true, Haze: true, Refused: new[] { Ms2Bloom.Draw.Blur }, As: "everything but the bloom"),
        new("no adding", Bloom: true, Glow: true, Outline: true, Haze: true, Refused: new[] { Ms2Bloom.Draw.Add }, As: "everything but the bloom"),
        new("no copy", Bloom: true, Outline: true, Haze: true, Refused: new[] { Ms2Bloom.Draw.Copy }, As: "outline and bloom"),
        new("no bending", Bloom: true, Outline: true, Haze: true, Refused: new[] { Ms2Bloom.Draw.Bend }, As: "outline and bloom"),
        new("no depth, nothing hides hazes", Bloom: true, Outline: true, Haze: true, Refused: new[] { Ms2Bloom.Draw.Depth, Ms2Bloom.Draw.DepthSamples }, As: "everything but the glow"),
        new("no depth", Bloom: true, Haze: true, Refused: new[] { Ms2Bloom.Draw.Depth }, As: "bloom", Deep: 450),
        new("no depth of four samples", Bloom: true, Haze: true, Refused: new[] { Ms2Bloom.Draw.DepthSamples }, As: "bloom", Deep: 450, Msaa: Viewport.Msaa.Msaa4X),
        new("no limit", Bloom: true, Glow: true, Outline: true, Haze: true, Refused: new[] { Ms2Bloom.Draw.Limit }, As: "everything"),
        new("no outline", Bloom: true, Haze: true, Outline: true, Refused: new[] { Ms2Bloom.Draw.Outline }, As: "haze"),
        new("no draw at all", Bloom: true, Glow: true, Outline: true, Haze: true, Refused: Enum.GetValues<Ms2Bloom.Draw>(), As: "plain"),
    };

    /// <summary>The engine's own errors since the last question.</summary>
    sealed partial class ErrorCount : Logger
    {
        int errors;
        public string Last = "";
        public override void _LogError(string function, string file, int line, string code, string rationale, bool editorNotify, int errorType, Godot.Collections.Array<ScriptBacktrace> scriptBacktraces)
        {
            if (code.Contains("swapchain") || rationale.Contains("swapchain") || errorType == (int)ErrorType.Warning) return;   // the test display's
            System.Threading.Interlocked.Increment(ref errors);
            Last = function + ": " + (rationale.Length > 0 ? rationale : code);
        }
        public int Take() => System.Threading.Interlocked.Exchange(ref errors, 0);
    }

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
        // these two worked out from the rows above: the haze is the wall it moved, a fifth brighter
        ["everything but the bloom"] = "153,127,102 255,255,255 153,127,102 51,64,76 182,241,138 51,64,76 232,191,138 145,130,108 51,64,76 61,77,91 184,152,122 51,64,76 153,127,102 51,64,76 51,64,76",
        ["everything but the glow"] = "177,147,119 255,255,255 169,140,111 63,72,80 190,247,141 63,72,80 241,197,141 156,137,112 63,72,80 76,86,96 198,162,127 63,72,80 165,135,106 63,72,80 63,72,83",
        ["everything"] = "177,147,119 255,255,255 169,140,111 63,72,80 190,247,141 63,72,80 241,197,141 156,137,112 63,72,80 76,86,96 198,162,127 63,72,80 255,240,203 93,100,104 89,97,105",
    };

    static ShaderMaterial Raw(string body, bool depth = false, string head = "") => new() { Shader = new Shader { Code = "shader_type spatial;\nrender_mode unshaded, cull_disabled, fog_disabled" + (depth ? "" : ", depth_test_disabled") + ";\n" + head + "void fragment() {\n" + body + "\n}" } };

    static MeshInstance3D Quad(float x, float y, float w, float h, float z, Material material, uint layers) => new()
    {
        Mesh = new QuadMesh { Size = new Vector2(w, h) }, MaterialOverride = material, Position = new Vector3(x - W / 2, H / 2 - y, z), Layers = layers,
    };

    readonly List<(Case Case, SubViewport View, Ms2Bloom Bloom)> views = new();

    public override void _Ready() => Run();

    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

    (SubViewport View, Ms2Bloom Bloom, Camera3D Camera) Add(Case c)
    {
        var vp = new SubViewport { Size = new Vector2I(W, H), OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always, Msaa3D = c.Msaa };
        AddChild(vp);
        var bloom = new Ms2Bloom { ConvertOnly = !c.Bloom, RefusedDraws = c.Refused?.Aggregate(0, (bits, d) => bits | 1 << (int)d) ?? 0 };
        var camera = new Camera3D
        {
            Projection = Camera3D.ProjectionType.Orthogonal, Size = H, Near = 1, Far = 1000, Current = true,
            Compositor = new Compositor { CompositorEffects = new Godot.Collections.Array<CompositorEffect> { bloom } },
        };
        if (c.Deep > 0) camera.SetPerspective(Mathf.RadToDeg(2 * Mathf.Atan(H / 2 / 500f)), 1, 1000);   // a pixel is a unit at the wall
        vp.AddChild(camera);
        vp.AddChild(Quad(W / 2, H / 2, W, H, -500, Raw("float x = floor(FRAGCOORD.x); ALBEDO = abs(x + 0.5 - 256.0) < 32.0 ? vec3(1.0) : mod(floor(x / 8.0), 2.0) < 0.5 ? vec3(0.2, 0.25, 0.3) : vec3(0.6, 0.5, 0.4);", c.Deep > 0), 1));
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
            var haze = Quad(128, 64, 128, 64, -400, Raw("if (ms2_shimmer_hidden(VERTEX, INV_VIEW_MATRIX)) discard; ALBEDO = vec3(0.9, 0.5, 0.2);", false, "#include \"res://shaders/ms2_shimmer.gdshaderinc\"\n"), Field.ShimmerLayer);
            if (c.Deep > 0)
            {
                // the same pixels from another distance
                float k = c.Deep / 500;
                haze.Scale = new Vector3(k, k, 1);
                haze.Position = new Vector3(haze.Position.X * k, haze.Position.Y * k, -c.Deep);
                bloom.Shimmer.Occlude = bloom.AccessResolvedDepth = true;   // as the field sets them
            }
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

        // one that starts off, as in a field with HDR off, makes neither buffer; switched on it is as any other
        pass.SetActive(false);
        pass = bloom.Glow = GlowPass.Attach(vp, camera, active: false);
        await Frames(3);
        if (Drawn() || pass.IsProcessing() || pass.Size.X > 8 || pass.Watcher.Size.X > 8) fails.Add($"glow target that starts off: drawn {Drawn()}, runs {pass.IsProcessing()}, holds {pass.Size} and {pass.Watcher.Size}");
        pass.SetActive(true);
        await Shown("that started off, switched on with an object in view");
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
        var errors = new ErrorCount();
        OS.AddLogger(errors);
        RenderingServer.GlobalShaderParameterSet("ms2_shimmer", Vector4.Zero);   // walls hide hazes
        var cases = Ms2Bloom.NoPasses ? Cases.Concat(RefusedCases) : Cases;
        foreach (var c in cases.Where(c => c.Deep == 0)) Add(c);
        for (int i = 0; i < 600 && views.Any(v => !v.Bloom.Ready); i++) await Frames(1);
        await Frames(30);
        var fails = new List<string>();
        void Compare(Case c, SubViewport vp)
        {
            using var img = vp.GetTexture().GetImage();
            img.Convert(Image.Format.Rgb8);
            if (dir != null) img.SavePng($"{dir}/{c.Name.Replace(' ', '_')}.png");
            var got = Probes.Select(p => img.GetPixel(p.X, p.Y)).Select(p => new[] { p.R8, p.G8, p.B8 }).ToArray();
            if (args.Contains("--print")) GD.Print($"        [\"{c.Name}\"] = \"{string.Join(" ", got.Select(g => string.Join(",", g)))}\",");
            if (!Want.TryGetValue(c.As ?? c.Name, out var row)) { fails.Add(c.Name + ": no colours to compare with"); return; }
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
        foreach (var (c, vp, _) in views) Compare(c, vp);
        // one field at a time has the depth that hides hazes
        foreach (var c in cases.Where(c => c.Deep > 0))
        {
            Add(c);
            var (_, vp, bloom) = views[^1];
            for (int i = 0; i < 600 && !bloom.Ready; i++) await Frames(1);
            await Frames(20);
            Compare(c, vp);
            bloom.Shimmer.Enabled = false;
            bloom.Shimmer.Occlude = false;
        }
        int shown = errors.Take();
        GD.Print($"screen effects engine errors: {shown} {(shown > 0 ? errors.Last : "")}");
        if (shown > 0) fails.Add($"{shown} engine errors while the cases were drawn, the last: {errors.Last}");

        // a window dragged to other sizes for a while: nothing of the old sizes may take the new one's with it
        var all = views.First(v => v.Case.Name == "everything");
        for (int i = 0; i < 40; i++)
        {
            all.View.Size = new Vector2I(W + 8 * (i % 7 + 1), H + 4 * (i % 5));
            await Frames(2);
        }
        int dragged = errors.Take();
        GD.Print($"screen effects 40 sizes: {dragged} engine errors {(dragged > 0 ? errors.Last : "")}");
        if (dragged > 0) fails.Add($"{dragged} engine errors over 40 sizes, the last: {errors.Last}");

        // the first outlined target with HDR off, and the first haze: their pipelines are there before
        foreach (var c in Ms2Bloom.NoPasses ? new Case[] { new("first outline", Outline: true), new("first haze", Bloom: true, Haze: true) } : Array.Empty<Case>())
        {
            Add(c);
            var bloom = views[^1].Bloom;
            bloom.Outline?.SetActive(false);
            if (bloom.Shimmer != null) bloom.Shimmer.Enabled = false;
            await Frames(20);
            int before = bloom.DrawPipelines;
            bloom.Outline?.SetActive(true);
            if (bloom.Shimmer != null) bloom.Shimmer.Enabled = true;
            await Frames(10);
            int after = bloom.DrawPipelines;
            GD.Print($"screen effects {c.Name}: {before} pipelines before, {after} after");
            if (after != before || after == 0) fails.Add($"{c.Name}: {after - before} pipelines made in play, {before} ahead");
        }
        OS.RemoveLogger(errors);
        await GlowOnlyWhenNeeded(fails);
        GD.Print($"screen effects: {RenderingServer.GetCurrentRenderingMethod()}: {(fails.Count == 0 ? "PASS" : $"FAIL ({fails.Count})\n  " + string.Join("\n  ", fails))}");
        foreach (var v in views) v.Bloom.Release();
        await Frames(2);
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}

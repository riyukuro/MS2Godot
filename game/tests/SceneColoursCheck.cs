using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Ui.Skills;
using Ms2Godot.Net;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// The 3D picture in display colours against the same frame through the float buffer (res://tests/scene_colours_check.tscn, needs a
/// display and the game data): opens field.tscn, waits for the load, stops the tree and the shader clock, and for each view takes
/// the picture old, new, old. Prints the difference per channel, also of the dark parts (every channel under 48) alone, and fails
/// when a new picture is further from the old one than --max levels on more than --share percent of the pixels.
/// Args after `--`: the field's own (--field XBLOCK --spawn x,y,z --no-npcs), --dir SHOTDIR, --max LEVELS (1), --share PERCENT (0),
/// --seconds N (after the pictures each side runs N seconds a turn for --turns turns, for the GPU times of --gpu-profile; --same 1
/// runs the old way on both sides, which shows what the method itself adds), and
/// --views "name:key=value,...;name2:..." with yaw, pitch (degrees) and view (the distance in client units) around the
/// spot the field's camera looks at (none: the field's camera), msaa (0 to 3), aa (fxaa, smaa), scale (with
/// FSR), linear (a scale without FSR), hdr (1: the field's HDR switch on), pt (1: path tracing on), size (WxH, the window's) and
/// want (new or old: which buffer the view must get) and share (this view's own --share: the anti-aliasing and FSR weigh the
/// colours of neighbouring pixels, so a rounding or a clamped colour more or less shows at some edges). --boss NAME puts a monster's model (part of a Resource/Model/Npc entry) at
/// the spot, --effects "a.xml;b.xml" plays effects around it for --age seconds (0.6) before the field is stopped, and --weather
/// N sets the field's weather. --switch ROUNDS goes through all views' options in turn, a few frames
/// each, as a player changing them, and looks at every one of the first --frames frames (8) after a change: each must be what
/// the view before or the new view showed, and the last one the new view's (a path traced one: traced, on the float buffer).
/// At the end a view in another viewport is refused (GammaGuard's way out): the world's picture must not change (the first view has to show a background picture).
/// Quits with 0 when all hold or the engine has no display colours (it says "skipped"), 1 when not, 2 when the field does not
/// load.
/// </summary>
public partial class SceneColoursCheck : Node
{
    static readonly StringName Method = "viewport_set_use_display_colors";
    readonly List<(string Name, Dictionary<string, string> Set)> views = new();
    string dir = "user://scene_colours_check";
    int max = 1, turns = 3, rounds, frames = 8, weather = -1;
    string boss;
    string[] effects = Array.Empty<string>();
    float age = 0.6f;
    float share, seconds;
    bool same;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        var args = OS.GetCmdlineUserArgs();
        for (int i = 0; i + 1 < args.Length; i++)
        {
            string v = args[i + 1];
            if (args[i] == "--dir") dir = v;
            if (args[i] == "--max") max = (int)Number(v);
            if (args[i] == "--share") share = Number(v);
            if (args[i] == "--seconds") seconds = Number(v);
            if (args[i] == "--turns") turns = (int)Number(v);
            if (args[i] == "--boss") boss = v;
            if (args[i] == "--effects") effects = v.Split(';', StringSplitOptions.RemoveEmptyEntries);
            if (args[i] == "--age") age = Number(v);
            if (args[i] == "--weather") weather = (int)Number(v);
            if (args[i] == "--same") same = Number(v) > 0;
            if (args[i] == "--switch") rounds = (int)Number(v);
            if (args[i] == "--frames") frames = (int)Number(v);
            if (args[i] == "--views")
                foreach (var s in v.Split(';', StringSplitOptions.RemoveEmptyEntries))
                {
                    var p = s.Split(':', 2);
                    views.Add((p[0], (p.Length > 1 ? p[1] : "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(kv => kv.Split('=', 2)).ToDictionary(kv => kv[0], kv => kv[^1])));
                }
        }
        if (views.Count == 0) views.Add(("field", new()));
        dir = ProjectSettings.GlobalizePath(dir);
        DirAccess.MakeDirRecursiveAbsolute(dir);
        CallDeferred(MethodName.Move);
    }

    static bool OnDisplay(Viewport vp) => (vp.GetCamera3D()?.Compositor?.CompositorEffects ?? new()).OfType<Ms2Bloom>().Any(b => b.OnDisplayColours);

    static float Number(string s) => float.Parse(s, CultureInfo.InvariantCulture);

    async void Move()
    {
        var tree = GetTree();
        GetParent().RemoveChild(this);
        tree.Root.AddChild(this);
        tree.ChangeSceneToFile("res://field.tscn");
        int code = 2;
        try { code = await Views(tree); }
        catch (Exception e) { GD.PrintErr("scene colours: FAIL " + e); }
        if (code >= 0) GD.Print($"scene colours: {(code == 0 ? "ok" : "FAIL")}");
        tree.Quit(Math.Max(code, 0));
    }

    async System.Threading.Tasks.Task<int> Views(SceneTree tree)
    {
        async System.Threading.Tasks.Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(tree, SceneTree.SignalName.ProcessFrame); }
        var clock = Stopwatch.StartNew();
        while (!(Field.LoadComplete && tree.CurrentScene is Field))
        {
            if (clock.Elapsed.TotalSeconds > 200) { GD.PrintErr("scene colours: FAIL the field did not load"); return 2; }
            await Frames(1);
        }
        await Frames(240);
        if (weather >= 0) { ((Field)tree.CurrentScene).ApplyWeatherProperty((byte)weather); await Frames(240); }
        if (!Actors()) return 2;
        for (clock.Restart(); (boss != null || effects.Length > 0) && clock.Elapsed.TotalSeconds < age;) await Frames(1);
        tree.Paused = true;
        Engine.TimeScale = 0;   // the shaders' clock stands too
        var root = tree.Root;
        var rs = RenderingServer.Singleton;
        bool has = rs.HasMethod(Method);
        GD.Print($"scene colours: {RenderProbe.Device()}, window {root.Size}, loaded in {clock.Elapsed.TotalSeconds:0.0} s, engine {(has ? "with" : "WITHOUT")} display colours, on at the load: {OnDisplay(root)}");
        if (!has && !same)
        {
            GD.Print("scene colours: skipped, this engine has no display colours (engine patch 0106)");
            return -1;
        }
        var cam = root.GetCamera3D();
        var home = cam.GlobalTransform;
        var focus = home.Origin - home.Basis.Z * 1455;
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        Engine.MaxFps = 0;
        GD.Print($"scene colours: pipelines built since the start: {Since([0, 0, 0, 0])}");
        bool bad = false;
        var (msaa, aa, scale, mode) = (root.Msaa3D, root.ScreenSpaceAA, root.Scaling3DScale, root.Scaling3DMode);
        var size = root.Size;
        bool tracing = PathTracer.Active;
        void Apply(Dictionary<string, string> set)
        {
            float Of(string k, float other) => set.TryGetValue(k, out var s) ? Number(s) : other;
            if (set.ContainsKey("yaw") || set.ContainsKey("pitch") || set.ContainsKey("view"))
            {
                float yaw = Mathf.DegToRad(Of("yaw", 45)), pitch = Mathf.DegToRad(Of("pitch", 30)), far = Of("view", 1455);
                var to = new Vector3(Mathf.Sin(yaw) * Mathf.Cos(pitch), Mathf.Sin(pitch), Mathf.Cos(yaw) * Mathf.Cos(pitch));
                cam.LookAtFromPosition(focus + to * far, focus, Vector3.Up);
            }
            else cam.GlobalTransform = home;
            root.Msaa3D = set.ContainsKey("msaa") ? (Viewport.Msaa)(int)Of("msaa", 0) : msaa;
            root.ScreenSpaceAA = set.TryGetValue("aa", out var kind) ? (kind == "fxaa" ? Viewport.ScreenSpaceAAEnum.Fxaa : Viewport.ScreenSpaceAAEnum.Smaa) : aa;
            if (tree.CurrentScene is Field f)
            {
                bool hdr = Of("hdr", 0) > 0, pt = Of("pt", 0) > 0;
                if (f.PostProcessOn != hdr) f.ApplyHdr(new Ms2.Formats.Options.GameOption.Graphic { DisplayHdr = hdr });
                if (pt != tracing) f.PtSet(tracing = pt);
                // the tracer's lights and sky switch in its driver's own frames, which the stopped tree does not give it
                if (f.GetNodeOrNull("PathTracing") is { } driver) driver.ProcessMode = ProcessModeEnum.Always;
            }
            // after the path tracing switch, which puts back the scale it found
            root.Scaling3DMode = set.ContainsKey("scale") ? Viewport.Scaling3DModeEnum.Fsr : set.ContainsKey("linear") ? Viewport.Scaling3DModeEnum.Bilinear : mode;
            root.Scaling3DScale = Of("scale", Of("linear", scale));
            var wanted = set.TryGetValue("size", out var px) ? new Vector2I(int.Parse(px.Split('x')[0]), int.Parse(px.Split('x')[1])) : size;
            if (root.Size != wanted) root.Size = wanted;
        }

        var shown = new Dictionary<string, Image>();
        foreach (var (name, set) in views)
        {
            var early = BuiltBySource();
            Apply(set);
            if (set.ContainsKey("pt"))
            {
                // the engine draws the raster picture until the traced pipelines are built
                for (clock.Restart(); PathTracer.Read(root, PathTracer.Counter.Traced) != 1 && clock.Elapsed.TotalSeconds < 120;) await Frames(1);
                bool traced = PathTracer.Read(root, PathTracer.Counter.Traced) == 1;
                GD.Print($"scene colours {name}: path traced {traced}, after {clock.Elapsed.TotalSeconds:0.0} s");
                if (!traced) { GD.PrintErr($"scene colours: FAIL {name} is not path traced (needs the engine's switch on at the start and MS2_PATH_TRACING=1)"); bad = true; }
            }
            async System.Threading.Tasks.Task<Image> Shot(bool on)
            {
                RendererSettings.SetDisplayColours(root, on && !Float(set));
                await Frames(30);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using var tex = root.GetTexture();
                var img = tex.GetImage();
                img.Convert(Image.Format.Rgb8);
                return img;
            }
            using var old = await Shot(false);
            var now = shown[name] = await Shot(true);
            bool display = OnDisplay(root);
            using var again = await Shot(false);
            old.SavePng($"{dir}/{name}-old.png");
            now.SavePng($"{dir}/{name}-new.png");
            string ahead = Since(early), still = Compare(old, again, out _);
            string diff = Compare(old, now, out double over);
            GD.Print($"scene colours {name}: buffer {(display ? "new" : "old")}; new against old {diff}; old against old {still}; pipelines built {ahead}");
            if (set.TryGetValue("want", out var want) && want != (display ? "new" : "old")) { GD.PrintErr($"scene colours: FAIL {name} is on the {(display ? "new" : "old")} buffer, not the {want} one"); bad = true; }
            if (over > Share(set) && !Float(set)) { GD.PrintErr($"scene colours: FAIL {name}: {over:0.000} % of the pixels differ by more than {max}"); bad = true; }

            if (seconds <= 0) continue;
            for (int turn = 0; turn < turns; turn++)
                foreach (bool on in turn % 2 == 0 ? new[] { false, true } : new[] { true, false })
                {
                    RendererSettings.SetDisplayColours(root, on && !same);
                    await Frames(20);
                    double built = Built();
                    GD.Print($"scene colours turn {name} {(on ? "new" : "old")} begin at {Time.GetUnixTimeFromSystem():0.0}");
                    clock.Restart();
                    int n = 0;
                    for (; clock.Elapsed.TotalSeconds < seconds; n++) await Frames(1);
                    GD.Print($"scene colours turn {name} {(on ? "new" : "old")} end at {Time.GetUnixTimeFromSystem():0.0}: {n / clock.Elapsed.TotalSeconds:0} fps, {Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame)} draws, {Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame)} primitives, {Built() - built} pipelines built, video memory {Performance.GetMonitor(Performance.Monitor.RenderVideoMemUsed) / 1048576:0} MB");
                }
        }
        if (rounds > 0) RendererSettings.SetDisplayColours(root, !Float(views[^1].Set));   // from here on the game's own rule has to keep it right
        var (before, beforeSet) = views[^1];
        for (int round = 0; round < rounds; round++)
            for (int i = 0; i < views.Count; i++)
            {
                // another order each round, so that every option follows several others
                var (name, set) = views[(i * (round % 2 == 0 ? 1 : views.Count - 1) + round) % views.Count];
                var from = root.Size;
                var built = BuiltBySource();
                Apply(set);
                // the first signal is of the frame before the change; a window of another size has nothing drawn in it by then
                if (root.Size != from) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                // the bloom settles over many frames
                bool wrong = false, last = false;
                var line = new System.Text.StringBuilder();
                for (int n = 0; n < frames; n++)
                {
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    using var tex = root.GetTexture();
                    using var img = tex.GetImage();
                    img.Convert(Image.Format.Rgb8);
                    var (was, isNow) = (Near(shown[before], img), Near(shown[name], img));
                    float allowed = Math.Max(Share(beforeSet), Share(set));
                    // the tracer starts again with noise, so its frames have no picture to be held to: they have to be on its buffer
                    bool traced = PathTracer.Read(root, PathTracer.Counter.Traced) == 1;
                    bool tracedRight = traced && !OnDisplay(root) && (set.ContainsKey("pt") || beforeSet.ContainsKey("pt"));
                    last = set.ContainsKey("pt") ? tracedRight : isNow.Over <= allowed || Settles(set) && isNow.Mean <= SettleLevels;
                    bool fits = last || tracedRight || was.Over <= allowed || Settles(beforeSet) && was.Mean <= SettleLevels;
                    bool blank = Blank(img);
                    line.Append(CultureInfo.InvariantCulture, $" {(OnDisplay(root) ? 'd' : 'f')}{(traced ? "t" : "")}{was.Mean:0.00}/{isNow.Mean:0.00}{(blank ? "BLANK" : fits ? "" : "!")}");
                    if (fits && !blank) continue;
                    wrong = true;
                    img.SavePng($"{dir}/{before}-to-{name}-{round}-frame{n}.png");
                }
                GD.Print($"scene colours switch {round} {before} to {name}: per frame buffer and mean difference from before/after:{line}; pipelines built: {Since(built)}");
                if (wrong || !last) { GD.PrintErr($"scene colours: FAIL {(wrong ? "a frame is neither picture" : "the picture does not arrive")} after the switch from {before} to {name}"); bad = true; }
                // the float buffer shows a right picture too, so a rule that never comes back from it is only seen here
                string on = OnDisplay(root) ? "new" : "old", due = Float(set) ? "old" : set.GetValueOrDefault("want", on);
                if (on != due) { GD.PrintErr($"scene colours: FAIL on the {on} buffer, not the {due} one, after the switch from {before} to {name}"); bad = true; }
                (before, beforeSet) = (name, set);
            }
        if (!Float(views[0].Set))
        {
            Apply(views[0].Set);
            RendererSettings.SetDisplayColours(root, true);
            // the value a refusal must leave alone has to matter in this view, or the step proves nothing
            RenderingServer.GlobalShaderParameterSet("ms2_display_colours", 0f);
            await Frames(10);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            bool seen;
            using (var tex0 = root.GetTexture())
            using (var img0 = tex0.GetImage())
            {
                img0.Convert(Image.Format.Rgb8);
                seen = Near(shown[views[0].Name], img0).Over > Share(views[0].Set);
            }
            RendererSettings.SetDisplayColours(root, true);
            var portrait = new SubViewport { Size = new Vector2I(64, 64) };
            root.AddChild(portrait);
            RendererSettings.RefuseDisplayColours(portrait);
            await Frames(10);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var tex = root.GetTexture();
            using var img = tex.GetImage();
            img.Convert(Image.Format.Rgb8);
            var after = Near(shown[views[0].Name], img);
            bool kept = after.Over <= Share(views[0].Set);
            GD.Print($"scene colours: another viewport's view refused: the world's mean difference {after.Mean:0.00}, over {max}: {after.Over:0.000} %{(seen ? "" : "; SKIPPED, no background picture in this view")}");
            if (!kept) { GD.PrintErr("scene colours: FAIL a refused view in another viewport changes the world"); img.SavePng($"{dir}/refused.png"); bad = true; }
            portrait.QueueFree();
        }
        foreach (var img in shown.Values) img.Dispose();
        return bad ? 1 : 0;
    }

    /// <summary>The boss next to the player and the effects in a ring round it.</summary>
    bool Actors()
    {
        if (boss == null && effects.Length == 0) return true;
        var packs = PackSet.Shared(Settings.DataDir);
        var spec = ModelBuilder.SharedSpec(Settings.NifXml);
        var builder = new ModelBuilder(spec, packs);
        var scene = GetTree().CurrentScene;
        var player = scene.FindChildren("*", "", true, false).OfType<Player>().FirstOrDefault();
        if (player == null) { GD.PrintErr("scene colours: FAIL no player"); return false; }
        var spot = player.GlobalPosition;
        if (boss != null)
        {
            const string archive = "Resource/Model/Npc";
            string entry = packs.List(archive).FirstOrDefault(e => e.EndsWith(".nif", StringComparison.OrdinalIgnoreCase) && e.Contains(boss, StringComparison.OrdinalIgnoreCase));
            if (entry == null) { GD.PrintErr($"scene colours: FAIL no {boss} in {archive}"); return false; }
            var model = builder.Build(ModelData.Load(NifFile.Load(spec, packs.Read(archive, entry))), "Boss");
            scene.AddChild(model);
            model.GlobalPosition = spot;
        }
        if (effects.Length == 0) return true;
        var skills = new RegionSkills(packs, builder);
        scene.AddChild(skills);
        for (int i = 0; i < effects.Length; i++)
        {
            float turn = Mathf.Tau * i / effects.Length;
            var node = new Node3D();
            skills.AddChild(node);
            node.GlobalPosition = spot + (effects.Length > 1 ? new Vector3(Mathf.Cos(turn), 0, Mathf.Sin(turn)) * 250 : Vector3.Zero);
            if (skills.SpawnOn(effects[i], node, 0) == 0) { GD.PrintErr($"scene colours: FAIL effect {effects[i]} did not start"); return false; }
        }
        return true;
    }

    /// <summary>The pipelines built so far: ahead for a mesh and a surface, late for a draw that waits for it, and in the background.</summary>
    static double[] BuiltBySource() => [Performance.GetMonitor(Performance.Monitor.PipelineCompilationsMesh), Performance.GetMonitor(Performance.Monitor.PipelineCompilationsSurface),
        Performance.GetMonitor(Performance.Monitor.PipelineCompilationsDraw), Performance.GetMonitor(Performance.Monitor.PipelineCompilationsSpecialization)];

    static string Since(double[] before)
    {
        var now = BuiltBySource();
        return $"mesh {now[0] - before[0]}, surface {now[1] - before[1]}, draw {now[2] - before[2]}, specialization {now[3] - before[3]}";
    }

    static double Built() => BuiltBySource().Sum();

    /// <summary>The path tracer needs the float buffer whatever is asked.</summary>
    static bool Float(Dictionary<string, string> set) => set.ContainsKey("pt");

    /// <summary>The bloom and the path tracer settle over some frames.</summary>
    static bool Settles(Dictionary<string, string> set) => set.ContainsKey("hdr") || set.ContainsKey("pt");

    /// <summary>How far, in levels on average, a frame may be from both pictures while the bloom settles.</summary>
    const double SettleLevels = 3;

    float Share(Dictionary<string, string> set) => set.TryGetValue("share", out var most) ? Number(most) : share;

    /// <summary>The mean difference of two pictures in levels, and the percent of the pixels further apart than --max; another size is far.</summary>
    (double Mean, double Over) Near(Image a, Image b)
    {
        byte[] x = a.GetData(), y = b.GetData();
        if (x.Length != y.Length) return (255, 100);
        long sum = 0;
        int more = 0;
        for (int i = 0; i < x.Length; i += 3)
        {
            int r = Math.Abs(x[i] - y[i]), g = Math.Abs(x[i + 1] - y[i + 1]), l = Math.Abs(x[i + 2] - y[i + 2]);
            sum += r + g + l;
            if (Math.Max(r, Math.Max(g, l)) > max) more++;
        }
        return ((double)sum / x.Length, more * 300.0 / x.Length);
    }

    /// <summary>A picture of one colour.</summary>
    static bool Blank(Image img)
    {
        byte[] x = img.GetData();
        for (int i = 3; i < x.Length; i++)
            if (Math.Abs(x[i] - x[i - 3]) > 2) return false;
        return true;
    }

    /// <summary>The difference of two pictures; over: the percent of the pixels with a channel further apart than max.</summary>
    string Compare(Image a, Image b, out double over)
    {
        byte[] x = a.GetData(), y = b.GetData();
        over = 100;
        if (x.Length != y.Length) return "another size";
        int n = x.Length / 3, one = 0, more = 0, dark = 0, darkOne = 0, darkMost = 0, white = 0;
        var most = new int[3];
        var sum = new long[3];
        for (int i = 0; i < x.Length; i += 3)
        {
            int d = 0;
            for (int c = 0; c < 3; c++)
            {
                int e = y[i + c] - x[i + c], m = Math.Abs(e);
                d = Math.Max(d, m);
                most[c] = Math.Max(most[c], m);
                sum[c] += e;
            }
            if (d > 0) one++;
            if (d > max) more++;
            if (x[i] == 255 || x[i + 1] == 255 || x[i + 2] == 255) white++;
            if (x[i] < 48 && x[i + 1] < 48 && x[i + 2] < 48) { dark++; if (d > 0) darkOne++; darkMost = Math.Max(darkMost, d); }
        }
        over = more * 100.0 / n;
        return $"most {most[0]}/{most[1]}/{most[2]}, mean {(double)sum[0] / n:0.000}/{(double)sum[1] / n:0.000}/{(double)sum[2] / n:0.000}, " +
               $"any {one * 100.0 / n:0.00} %, over {max}: {over:0.000} %, dark {dark * 100.0 / n:0.0} % of the picture: any {(dark > 0 ? darkOne * 100.0 / dark : 0):0.00} %, most {darkMost}; at 255: {white * 100.0 / n:0.0} %";
    }
}

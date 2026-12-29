// Start, login, map change, memory and crowd times of one build, measured from outside the game code, so that the same file
// compiled into two exports compares them (tools/perf/before-after.sh). Off unless MS2_BA is set:
//   MS2_BA=start    to the start page (server list), then quits
//   MS2_BA=play     start page, offline login, the first map, the same again, three map changes, memory, then the scenes
//   MS2_BA=windows  start page, offline login, then HudScene.FirstUse opens the windows (MS2_FIRSTUSE_STEPS=windows)
//   MS2_BA_ORDER=30 or 60   which crowd comes first (only the first one of a run is a first sight)
//   MS2_BA_WALK=s    seconds of walking and camera turning on each map of the three map changes (default 3)
//   MS2_BA_SCENES=tria,plain,field,crowd,npcs,fight,bean,rook   the scenes to run (default all)
//                    and, only when named: fieldcrowd (10 and 25 players in the field), gpu (the graphics card's time by pass,
//                    alone in the first town, HUD shown and hidden in turn), options (the same with each graphics option),
//                    shadows (the forms of the sun's shadow in turn: Queenstown, Tria and a fight; BeforeAfterShadows.cs)
//   MS2_BA_LOGIN=0  no second login and no map changes
// plain is play as it is most of the time: standing, then walking with the camera turning, alone and with 10 and 25 players.
// At the end "ba total" counts the long frames of the whole run after the first login, the loading screens apart.
// The "ba pass" lines (gpu, options) read the engine's time stamps, which its --gpu-profile argument turns on.
// One line per measure: "ba <name> key value ...". Times are wall clock; the crowd walks by the clock, not by the frame, so
// two builds get the same work per second whatever their frame rate.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2Godot.Net;
using Ms2Godot.Flow;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Contracts;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

public sealed partial class BeforeAfter : Node
{
    /// <summary>The scene of the graphics options; its file (BeforeAfterOptions.cs) is not in every build.</summary>
    partial void OptionScene(ref IEnumerable<Func<bool>> scene);
    partial void HudScenes(ref IEnumerable<Func<bool>> scene);
    partial void ShadowScenes(ref IEnumerable<Func<bool>> scene);

    static string Env(string k, string d = "") => System.Environment.GetEnvironmentVariable(k) is { Length: > 0 } v ? v : d;
    static readonly string Mode = Env("MS2_BA");
    static System.Threading.Timer timer;
    static bool attached;

#pragma warning disable CA2255
    [System.Runtime.CompilerServices.ModuleInitializer]
    internal static void Hook()
    {
        if (string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("MS2_BA"))) return;
        // the main thread's own queue: the timer's thread asks nothing of the engine, which may not be up yet or already gone
        timer = new System.Threading.Timer(_ => { try { Dispatcher.SynchronizationContext.Post(_ => Attach(), null); } catch (NullReferenceException) { /* no queue yet: the next tick */ } }, null, 200, 50);
    }
#pragma warning restore CA2255

    static void Attach()
    {
        if (attached || Engine.GetMainLoop() is not SceneTree { Root: { } root } tree || tree.CurrentScene == null) return;
        attached = true;
        timer.Dispose();
        // a check scene's node in an exported build, whose pack has no test scenes: MS2_BA=1 MS2_BA_CHECK=SunBoxShotsCheck
        if (Env("MS2_BA_CHECK") is { Length: > 0 } check)
        {
            root.AddChild((Node)Activator.CreateInstance(Type.GetType("Ms2Godot.Tests." + check, true)));
            return;
        }
        root.AddChild(new BeforeAfter { Name = "BeforeAfter", ProcessMode = ProcessModeEnum.Always, ProcessPriority = int.MinValue });
    }

    /// <summary>The last node of the frame: the end of the script work.</summary>
    sealed partial class Last : Node
    {
        public BeforeAfter Of;
        public override void _Process(double delta) => Of.spanEnd = Stopwatch.GetTimestamp();
    }

    static readonly DateTime Began = Process.GetCurrentProcess().StartTime;
    static double SinceStart => (DateTime.Now - Began).TotalSeconds;
    static string F(double v, string f = "F2") => v.ToString(f, CultureInfo.InvariantCulture);
    static void Say(string s) => GD.Print("ba " + s);

    IEnumerator<Func<bool>> flow;
    Func<bool> wait;
    long lastT, spanStart, spanEnd;
    RenderProbe probe;

    // the running window
    bool recording;
    readonly List<double> frameMs = new(20000), spanMs = new(20000), gpuMs = new(20000), rcpuMs = new(20000);
    double draws;
    long winStart, cpu0;
    double all0;
    ulong pipes0, pipesT;
    int gc2At;

    public override void _Ready()
    {
        AddChild(new Last { Of = this, Name = "Last", ProcessPriority = int.MaxValue, ProcessMode = ProcessModeEnum.Always });
        Say($"attached at_s {F(SinceStart)}");
        Say($"xwindow {DisplayServer.WindowGetNativeHandle(DisplayServer.HandleType.WindowHandle)}");
        flow = Flow();
    }

    // somebody at the machine while a part is measured: the game's window lost the focus, or got the mouse or a key
    int focusLost, inputs;
    bool focusedAtStart;
    public override void _Notification(int what)
    {
        if (recording && what == NotificationWMWindowFocusOut) focusLost++;
    }
    public override void _Input(InputEvent e)
    {
        if (recording && (e is InputEventMouse || e is InputEventKey)) inputs++;
    }

    /// <summary>The main thread's time on a core, ns.</summary>
    static long MainCpu()
    {
        try { return long.Parse(System.IO.File.ReadAllText("/proc/thread-self/schedstat").Split(' ')[0]); }
        catch (System.IO.IOException) { return 0; }
    }

    /// <summary>All threads of the process, ms.</summary>
    static double AllCpu() { using var p = Process.GetCurrentProcess(); return p.TotalProcessorTime.TotalMilliseconds; }

    static readonly RenderingServer.RenderingInfo[] PipeKinds = {
        RenderingServer.RenderingInfo.PipelineCompilationsCanvas, RenderingServer.RenderingInfo.PipelineCompilationsMesh,
        RenderingServer.RenderingInfo.PipelineCompilationsSurface, RenderingServer.RenderingInfo.PipelineCompilationsDraw,
        RenderingServer.RenderingInfo.PipelineCompilationsSpecialization };
    /// <summary>Draw programs the engine has prepared so far.</summary>
    static ulong Pipelines() { ulong n = 0; foreach (var k in PipeKinds) n += RenderingServer.GetRenderingInfo(k); return n; }

    public override void _Process(double delta)
    {
        long now = Stopwatch.GetTimestamp();
        double ms = lastT == 0 ? 0 : (now - lastT) * 1000.0 / Stopwatch.Frequency;
        double span = spanStart == 0 ? 0 : (spanEnd - spanStart) * 1000.0 / Stopwatch.Frequency;
        lastT = now;
        Count(ms);
        if (recording)
        {
            probe.Sample();
            frameMs.Add(ms); spanMs.Add(span); gpuMs.Add(probe.GpuAvg); rcpuMs.Add(probe.CpuAvg); draws += probe.DrawsAvg;
            probe.Reset();
            if (passes != null) RenderingServer.CallOnRenderThread(readPasses ??= Callable.From(ReadPasses));
        }
        spanStart = Stopwatch.GetTimestamp();
        TickWalk(ms / 1000);
        TickCrowd();
        TickNpcs((float)delta);
        TickEffects();
        try
        {
            for (int guard = 0; guard < 50 && flow != null && (wait == null || wait()); guard++)
            {
                if (flow.MoveNext()) { wait = flow.Current; continue; }
                flow = null;
                if (counting) Total("all");
                Say($"done at_s {F(SinceStart)}");
                GetTree().Quit();
            }
        }
        catch (Exception e)
        {
            Say("FAIL " + e);
            flow = null;
            GetTree().Quit(3);
        }
    }

    // every long frame after the first map stood: in the game, and behind a loading screen
    bool counting;
    int own;   // frames of the driver's own preparation left out
    long playFrames, countT;
    readonly List<double> stutter = new(), loadStutter = new();
    void Count(double ms)
    {
        if (!counting) return;
        if (own > 0) { own--; return; }
        playFrames++;
        if (ms > 25) (Hud != null && Loaded() ? stutter : loadStutter).Add(ms);
    }
    void Total(string at)
    {
        string S(List<double> l) => $"over25 {l.Count} over50 {l.Count(x => x > 50)} over100 {l.Count(x => x > 100)} sum_ms {F(l.Sum(), "F0")} longest {F(l.Count == 0 ? 0 : l.Max(), "F0")}";
        Say($"total {at} s {F(Stopwatch.GetElapsedTime(countT).TotalSeconds, "F0")} frames {playFrames} pipelines {Pipelines() - pipesT} {S(stutter)} | loading {S(loadStutter)}");
    }

    // walking in a square seen from the camera while the camera turns, by the clock
    bool walking;
    double walkS;
    static readonly System.Reflection.FieldInfo CamYaw = typeof(Field).GetField("camYaw", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
    Field walkField;
    float yaw0;
    Vector3 pos0;
    void Walk(bool on)
    {
        if (on) { walkField = CurrentField(); yaw0 = (float)CamYaw.GetValue(walkField); pos0 = player.GlobalPosition; }
        else if (IsInstanceValid(walkField)) { CamYaw.SetValue(walkField, yaw0); player.GlobalPosition = pos0; }   // the later scenes look the same way in every build
        walking = on; walkS = 0;
        Hold();
    }
    void TickWalk(double s)
    {
        if (!walking || player == null || !IsInstanceValid(player) || !IsInstanceValid(walkField)) return;
        walkS += s;
        player.Input2 = ((int)walkS % 4) switch { 0 => new Vector2(0, 1), 1 => new Vector2(1, 0), 2 => new Vector2(0, -1), _ => new Vector2(-1, 0) };
        CamYaw.SetValue(walkField, (float)CamYaw.GetValue(walkField) + (float)(s * 0.8));
    }

    void Begin()
    {
        probe ??= new RenderProbe(GetViewport(), true);
        probe.Reset();
        frameMs.Clear(); spanMs.Clear(); gpuMs.Clear(); rcpuMs.Clear(); draws = 0;
        Engine.MaxFps = 0;
        focusLost = inputs = 0; focusedAtStart = DisplayServer.WindowIsFocused();
        cpu0 = MainCpu(); all0 = AllCpu(); pipes0 = Pipelines();
        gc2At = GC.CollectionCount(2);
        winStart = Stopwatch.GetTimestamp();
        recording = true;
    }

    static double Pct(List<double> l, double q) { if (l.Count == 0) return 0; var c = l.OrderBy(x => x).ToList(); return c[Math.Min(c.Count - 1, (int)(q * c.Count))]; }

    /// <summary>The 1 % low: the frame rate of the slowest hundredth of the frames.</summary>
    double Low1()
    {
        int k = Math.Max(1, frameMs.Count / 100);
        return frameMs.Count == 0 ? 0 : 1000 / frameMs.OrderByDescending(x => x).Take(k).Average();
    }

    void End(string name, string more = "")
    {
        recording = false;
        double cpu = (MainCpu() - cpu0) / 1e6, all = AllCpu() - all0, wall = Stopwatch.GetElapsedTime(winStart).TotalSeconds;
        int n = Math.Max(1, frameMs.Count);
        Say($"window {name} frames {n} fps {F(n / wall, "F1")} frame_p50 {F(Pct(frameMs, .5))} frame_p99 {F(Pct(frameMs, .99))} frame_max {F(Pct(frameMs, 1), "F1")} low1_fps {F(Low1(), "F1")} over25 {frameMs.Count(x => x > 25)} over50 {frameMs.Count(x => x > 50)} " +
            $"main_cpu {F(cpu / n)} other_cpu {F((all - cpu) / n)} cores {F(all / wall / 1000)} pipelines {Pipelines() - pipes0} script_p50 {F(Pct(spanMs, .5))} render_p50 {F(Pct(rcpuMs, .5))} gpu_p50 {F(Pct(gpuMs, .5))} gpu_max {F(Pct(gpuMs, 1))} draws {F(draws / n, "F0")} " +
            $"gc2 {GC.CollectionCount(2) - gc2At} maxfps {Engine.MaxFps} focus {(focusedAtStart && DisplayServer.WindowIsFocused() ? 1 : 0)} focus_lost {focusLost} input {inputs}{more}");
    }

    Func<bool> For(double s) { long t = Stopwatch.GetTimestamp(); return () => Stopwatch.GetElapsedTime(t).TotalSeconds >= s; }

    Func<bool> Until(string what, Func<bool> ok, double limit = 120)
    {
        long t = Stopwatch.GetTimestamp();
        return () => ok() || (Stopwatch.GetElapsedTime(t).TotalSeconds > limit ? throw new TimeoutException(what) : false);
    }

    string Scene => GetTree().CurrentScene?.SceneFilePath ?? "";
    HudScene Hud => GetTree().CurrentScene as HudScene;
    bool Loaded() => Field.LoadComplete && GetTree().GetFirstNodeInGroup(FieldContents.Group) is FieldContents { Portals: not null, SettleDone: true };

    static void Key(Key k)
    {
        foreach (bool down in new[] { true, false })
            Input.ParseInputEvent(new InputEventKey { Keycode = k, PhysicalKeycode = k, Pressed = down });
    }

    IEnumerator<Func<bool>> Flow()
    {
        yield return Until("the start page", () => Scene == GameFlow.LauncherScene, 1200);
        int f = 0;
        yield return () => ++f > 3;   // drawn
        Say($"startpage at_s {F(SinceStart)}");
        if (Mode == "start") yield break;
        yield return For(3);
        bool more = Env("MS2_BA_LOGIN", "1") == "1";
        if (Mode == "windows") more = false;
        for (int pass = 0; pass < (more ? 2 : 1); pass++)
        {
            GameFlow.ReturnToLogin();
            yield return Until("the login page", () => Scene == GameFlow.LoginScene);
            yield return For(1.5);
            long t = Stopwatch.GetTimestamp();
            UiBridge.Raise(UILoginDialogContract.Movie, UILoginDialogContract.ToHost.OnConnect);
            yield return Until("the character list", () => GetTree().CurrentScene is CharacterListScene { ListReady: true });
            double lobby = Stopwatch.GetElapsedTime(t).TotalSeconds;
            yield return For(1);
            if (GetTree().CurrentScene is CharacterListScene s) s.SelectRow(0);
            yield return For(1);
            yield return Until("the selected character", () => GetTree().CurrentScene is CharacterListScene { ListReady: true });
            t = Stopwatch.GetTimestamp();
            (GetTree().CurrentScene as CharacterListScene)?.ClickStart();
            yield return For(0.25);
            if (GetTree().CurrentScene is CharacterListScene) Key(Godot.Key.Enter);
            yield return Until("the first map", () => Hud != null && Loaded());
            Say($"login pass {pass + 1} list_s {F(lobby)} map_s {F(Stopwatch.GetElapsedTime(t).TotalSeconds)}");
            if (!counting) { counting = true; countT = Stopwatch.GetTimestamp(); pipesT = Pipelines(); }
            Begin();
            yield return For(4);
            End("arrive" + (pass + 1));
            player = Under<Player>(CurrentField()).FirstOrDefault();
        }
        int moves = 0;
        if (Mode == "windows") yield return () => false;   // HudScene's own list of windows runs now and quits
        if (more)
            foreach (int map in new[] { 2000023, 2000100, 2000062 })
                foreach (var w in Go(map, $"move{++moves}")) yield return w;
        Total("moves");
        Memory();
        own = 5;
        yield return For(1);
        var scenes = Env("MS2_BA_SCENES", "tria,plain,field,crowd,npcs,fight,bean,rook").Split(',');
        if (more) foreach (var w in Go(2000001, "back")) yield return w;
        player = Under<Player>(CurrentField()).FirstOrDefault();
        Hold();
        if (scenes.Contains("tria"))
        {
            yield return For(3);
            Begin(); yield return For(6); End("tria");
        }
        if (scenes.Contains("plain"))
        {
            yield return For(2);
            Begin(); yield return For(8); End("plain1_stand");
            Walk(true); Begin(); yield return For(10); End("plain1_walk"); Walk(false);
            MakeCrowd(); own = 5;
            yield return For(1.5);
            foreach (int n in new[] { 10, 25 })
            {
                Begin(); Appear(n); yield return For(3); End($"plain{n}_appear");
                Begin(); yield return For(7); End($"plain{n}_stand");
                Walk(true); Begin(); yield return For(8); End($"plain{n}_walk"); Walk(false);
                Vanish();
                yield return For(1);
            }
            remotes.QueueFree(); remotes = null;
        }
        if (scenes.Contains("field"))
        {
            foreach (var w in Go(2000023, "tofield")) yield return w;
            yield return For(2);
            Begin(); yield return For(8); End("field_stand");
            Walk(true); Begin(); yield return For(10); End("field_walk"); Walk(false);
            if (scenes.Contains("crowd")) foreach (var w in Go(2000001, "fromfield")) yield return w;
            Hold();
        }
        if (scenes.Contains("fieldcrowd"))
        {
            foreach (var w in Go(2000023, "tofieldcrowd")) yield return w;
            Hold(); MakeCrowd(); own = 5;
            yield return For(1.5);
            foreach (int n in new[] { 10, 25 })
            {
                Appear(n); yield return For(3);
                Begin(); yield return For(7); End($"field{n}_stand");
                Walk(true); Begin(); yield return For(8); End($"field{n}_walk"); Walk(false);
                Vanish();
                yield return For(1);
            }
            remotes.QueueFree(); remotes = null;
        }
        if (scenes.Contains("gpu")) foreach (var w in GpuScene()) yield return w;
        if (scenes.Contains("options"))
        {
            IEnumerable<Func<bool>> list = null;
            OptionScene(ref list);
            if (list == null) Say("options not in this build");
            else foreach (var w in list) yield return w;
        }
        if (scenes.Contains("shadows"))
        {
            IEnumerable<Func<bool>> list = null;
            ShadowScenes(ref list);
            foreach (var w in list ?? Array.Empty<Func<bool>>()) yield return w;
        }
        if (scenes.Contains("hud"))
        {
            IEnumerable<Func<bool>> list = null;
            HudScenes(ref list);
            foreach (var w in list ?? Array.Empty<Func<bool>>()) yield return w;
        }
        if (scenes.Contains("crowd"))
        {
            MakeCrowd(); own = 5;
            yield return For(1.5);
            var order = Env("MS2_BA_ORDER", "30") == "60" ? new[] { 60, 30, 60 } : new[] { 30, 60, 30 };
            var seen = new HashSet<int>();
            for (int i = 0; i < order.Length; i++)
            {
                int n = order[i];
                string tag = $"players{n}_{(i == 0 ? "first" : seen.Contains(n) ? "again" : "later")}";
                seen.Add(n);
                Begin();
                Appear(n);
                long t = Stopwatch.GetTimestamp();
                double shown = -1;
                yield return () =>
                {
                    double s = Stopwatch.GetElapsedTime(t).TotalSeconds;
                    if (shown < 0 && Enumerable.Range(0, n).All(k => remotes.VisualOf(RemoteBase + k) is { } v && v.IsVisibleInTree())) shown = s;
                    return s >= 3;
                };
                End(tag + "_appear", $" shown_s {F(shown)}");
                if (seen.Count > 1 || i == 0) { Begin(); yield return For(6); End(tag + "_steady"); }
                Vanish();
                yield return For(1.5);
            }
            remotes.QueueFree(); remotes = null;
        }
        if (scenes.Contains("npcs"))
        {
            MakeNpcs();
            var pick = Townsfolk(25); own = 5;
            yield return For(1);
            var list = Enumerable.Range(0, 100).Select(k => pick[k % pick.Count]).ToList();
            foreach (var w in NpcScene("npcs100", list, 130, 250, 3, 6)) yield return w;
        }
        if (scenes.Contains("fight"))
        {
            foreach (var w in Go(2000290, "tofight")) yield return w;
            Hold(); MakeNpcs();
            yield return For(1);
            var mobs = new[] { (24000401, 12), (24000402, 10), (24000403, 10), (24000404, 10) }.SelectMany(m => Enumerable.Repeat(m.Item1, m.Item2)).ToList();
            Effects(8);
            foreach (var w in NpcScene("fight", mobs, 200, 300, 4, 8)) yield return w;
            pendingFx = null;
        }
        if (scenes.Contains("bean") || scenes.Contains("rook"))
        {
            foreach (var w in Go(2200001, "toboss")) yield return w;
            Hold(); MakeNpcs();
            yield return For(1);
            if (scenes.Contains("bean")) foreach (var w in NpcScene("blackbean", Enumerable.Repeat(23000101, 10).ToList(), 520, 500, 4, 8)) yield return w;
            if (scenes.Contains("rook")) foreach (var w in NpcScene("bluerook", Enumerable.Repeat(23000400, 10).ToList(), 520, 500, 4, 8)) yield return w;
        }
    }

    // ---- the graphics card's time by pass

    /// <summary>One list per pass: its time in every read frame, ms. A pass is the engine's name with its groups before it.</summary>
    Dictionary<string, List<double>> passes;
    int passFrames;
    ulong passAt;
    Callable? readPasses;
    readonly Dictionary<string, double> frameOf = new();
    void ReadPasses()
    {
        var into = passes;
        var rd = RenderingServer.GetRenderingDevice();
        if (rd == null || into == null) return;
        ulong at = rd.GetCapturedTimestampsFrame();
        uint n = rd.GetCapturedTimestampsCount();
        if (at == passAt || n < 2) return;
        passAt = at;
        frameOf.Clear();
        var groups = new List<string>();
        string name = null;
        ulong first = 0, last = 0;
        for (uint i = 0; i < n; i++)
        {
            string raw = rd.GetCapturedTimestampName(i);
            ulong t = rd.GetCapturedTimestampGpuTime(i);
            if (i == 0) first = t;
            else if (name != null && t > last) frameOf[name] = frameOf.GetValueOrDefault(name) + (t - last) / 1e6;
            last = t;
            string own = raw;
            if (raw.StartsWith("> ")) { groups.Add(raw[2..]); own = "(start)"; }
            else if (raw.StartsWith("< ")) { if (groups.Count > 0) groups.RemoveAt(groups.Count - 1); own = "(after " + raw[2..] + ")"; }
            name = string.Join(" / ", groups.Append(own));
        }
        frameOf["TOTAL"] = last > first ? (last - first) / 1e6 : 0;
        lock (into)   // the main thread reads the lists at the end of a window
        {
            if (into != passes) return;
            foreach (var (k, v) in frameOf)
            {
                if (!into.TryGetValue(k, out var l)) into[k] = l = new List<double>();
                while (l.Count < passFrames) l.Add(0);   // a pass that was not in the frames before
                l.Add(v);
            }
            passFrames++;
        }
    }

    void SayPasses(string name)
    {
        var all = passes;
        lock (all)
        {
            passes = null;
            foreach (var l in all.Values) while (l.Count < passFrames) l.Add(0);
        }
        foreach (var (k, l) in all.OrderByDescending(p => Pct(p.Value, .5)))
            if (Pct(l, .5) >= 0.004 || k == "TOTAL") Say($"pass {name} frames {passFrames} p50 {F(Pct(l, .5), "F3")} p25 {F(Pct(l, .25), "F3")} name {k}");
        if (passFrames == 0) Say($"pass {name} none (start with --gpu-profile)");
    }

    void Shot(string name)
    {
        if (Env("MS2_BA_SHOTS") is { Length: > 0 } dir) GetViewport().GetTexture().GetImage().SavePng($"{dir}/{name}.png");
    }

    void BeginPasses() { passes = new(); passFrames = 0; Begin(); }

    IEnumerable<Func<bool>> GpuScene()
    {
        var layers = MovieLayerHost.Layers;
        Say($"gpu at {player.GlobalPosition} map {Hud?.SceneFilePath} view {GetViewport().GetVisibleRect().Size}");
        yield return For(5);
        for (int round = 1; round <= 5; round++)
            foreach (bool hidden in new[] { false, true })
            {
                layers.SetHudHidden(hidden);
                yield return For(2);
                string name = (hidden ? "hud_hidden_" : "hud_shown_") + round;
                if (round == 1) { Shot(name); yield return For(0.5); }
                BeginPasses(); yield return For(8); End(name); SayPasses(name);
            }
        layers.SetHudHidden(false);
    }

    IEnumerable<Func<bool>> Go(int map, string name)
    {
        npcs = null; npcIds.Clear();
        var hud = Hud;
        int want = hud.FieldMoves + 1;
        long t = Stopwatch.GetTimestamp();
        FieldContents.ServerMove(GetTree(), map);
        yield return Until($"map {map}", () => Hud != null && Hud.FieldMoves == want && Loaded());
        Say($"{name} map {map} map_s {F(Stopwatch.GetElapsedTime(t).TotalSeconds)}");
        player = Under<Player>(CurrentField()).FirstOrDefault();
        Walk(true);
        Begin(); yield return For(double.Parse(Env("MS2_BA_WALK", "3"), CultureInfo.InvariantCulture)); End(name);
        Walk(false);
    }

    void Memory()
    {
        var st = System.IO.File.ReadLines("/proc/self/status").Select(l => l.Split(':')).Where(l => l.Length == 2).ToDictionary(l => l[0], l => l[1].Trim().Split(' ')[0]);
        string Mb(string k) => st.TryGetValue(k, out var v) ? F(long.Parse(v) / 1024.0, "F0") : "-";
        long committed = GC.GetGCMemoryInfo().TotalCommittedBytes;
        string before = $"rss {Mb("VmRSS")} anon {Mb("RssAnon")} file {Mb("RssFile")} shmem {Mb("RssShmem")} peak {Mb("VmHWM")} gc_committed {F(committed / 1048576.0, "F0")} managed {F(GC.GetTotalMemory(false) / 1048576.0, "F0")}";
        string live = F(GC.GetTotalMemory(true) / 1048576.0, "F0");
        Say($"memory {before} managed_live {live} video {F(RenderProbe.VideoMem / 1048576.0, "F0")} textures {F(RenderProbe.TextureMem / 1048576.0, "F0")} buffers {F(RenderProbe.BufferMem / 1048576.0, "F0")}");
        var o = new Godot.Collections.Array();
        OS.Execute("nvidia-smi", new[] { "pmon", "-c", "1", "-s", "m" }, o);
        foreach (var l in o.Select(x => x.AsString()).SelectMany(x => x.Split('\n')))
            if (l.Split(' ', StringSplitOptions.RemoveEmptyEntries) is { Length: > 3 } c && c[1] == System.Environment.ProcessId.ToString()) Say($"gpumemory process_mb {c[3]}");
    }

    static IEnumerable<T> Under<T>(Node n) where T : Node
    {
        if (n is T t) yield return t;
        foreach (var c in n.GetChildren(true)) foreach (var x in Under<T>(c)) yield return x;
    }

    Field CurrentField() => Under<Field>(GetTree().Root).First(f => !f.IsQueuedForDeletion());

    // ---- the crowd

    const int RemoteBase = 0x10000, Steps = 200;
    Player player;
    RemoteLayer remotes;
    int remoteSkill, crowd;
    long cast;
    System.Numerics.Vector3 home;
    readonly Dictionary<int, float[]> grounds = new();
    long crowdT;
    readonly int[] walked = new int[64], casts = new int[64];
    List<(byte gender, int job, List<EquipItem> look)> looks;

    void Hold()
    {
        if (player == null) return;
        player.ScriptDriven = true;
        player.Input2 = Vector2.Zero;
    }

    System.Numerics.Vector3 At(int i, int count, int step)
    {
        float r = 250 + i % 5 * 100, a = i * MathF.Tau / count + step * 60f / r;
        var p = home + new System.Numerics.Vector3(r * MathF.Cos(a), r * MathF.Sin(a), 0);
        float z = step < Steps ? grounds[count][i * Steps + step] : float.NaN;
        return float.IsNaN(z) ? p : new System.Numerics.Vector3(p.X, p.Y, z);
    }

    void MakeCrowd()
    {
        var field = CurrentField();
        var at = player.GlobalPosition;
        var p = player;
        remotes = new RemoteLayer(field, new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), field.Packs), -1) { Viewer = () => IsInstanceValid(p) ? p.GlobalPosition : at };
        remoteSkill = Ms2.Ui.Skills.SkillCast.NormalAttackSkillId(null, Ms2.Ui.Skills.WeaponActionTable.Load(field.Packs), 0);
        home = new System.Numerics.Vector3(at.X, -at.Z, at.Y);
        int[] jobs = { 10, 20, 30, 40, 50, 60, 70, 80, 90, 100, 110 };
        looks = Enumerable.Range(0, 22).Select(i => ((byte)(i % 2), jobs[i / 2], Look.StarterLook.Build(field.Packs, i % 2, jobs[i / 2]).items.ToList())).ToList();
        var space = field.GetWorld3D().DirectSpaceState;
        var ray = RayQuery.CastRay();
        foreach (int count in new[] { 10, 25, 30, 60 })
        {
            var g = grounds[count] = new float[count * Steps];
            Array.Fill(g, float.NaN);
            for (int i = 0; i < count; i++)
                for (int s = 0; s < Steps; s++)
                {
                    var q = At(i, count, s);
                    if (ray.Nearest(space, new Vector3(q.X, at.Y + 200, -q.Y), new Vector3(q.X, at.Y - 2000, -q.Y), default, uint.MaxValue) is { } h) g[i * Steps + s] = h.Position.Y;
                }
        }
        Say($"crowd at {at} skill {remoteSkill} looks {looks.Count}");
    }

    void Appear(int count)
    {
        for (int i = 0; i < count; i++)
        {
            var (gender, job, look) = looks[i % looks.Count];
            var u = new FieldAddUser
            {
                ObjectId = RemoteBase + i,
                User = new UserBlock { CharacterId = 0x70000000L + i, Name = "Remote" + i, Gender = gender, Level = 50, JobCode = job, Job = job, GuildName = "", Motto = "", Picture = "" },
                Position = At(i, count, 0), InBattle = i % 4 == 0, Picture = "",
            };
            for (int k = 0; k < 3; k++) u.Stats[k] = (1000, 100, 100, 100, 100);
            u.Equips.AddRange(look);
            remotes.Tracker.Events.Enqueue(new UserAddedEvent(0, u, false));
        }
        Array.Clear(walked); Array.Clear(casts);
        crowdT = Stopwatch.GetTimestamp();
        crowd = count;
    }

    void Vanish()
    {
        for (int i = 0; i < crowd; i++) remotes.Tracker.Events.Enqueue(new UserRemovedEvent(0, RemoteBase + i));
        crowd = 0;
    }

    /// <summary>One third of the crowd stands; the others walk their circle (a record every 0.1 s) and attack every 2 s.</summary>
    void TickCrowd()
    {
        if (crowd == 0 || remotes == null) return;
        double t = Stopwatch.GetElapsedTime(crowdT).TotalSeconds;
        var events = remotes.Tracker.Events;
        for (int i = 0; i < crowd; i++)
        {
            if (i % 3 == 0) continue;
            int id = RemoteBase + i, step = (int)((t + i * .013) / .1);
            if (step > walked[i] && step + 1 < Steps)
            {
                walked[i] = step;
                var p = At(i, crowd, step);
                var d = p - At(i, crowd, step - 1);
                var n = System.Numerics.Vector2.Normalize(new(d.X, d.Y));
                float yaw = MathF.Atan2(n.Y, n.X) * 180 / MathF.PI;
                int ax = MathF.Abs(n.X) < 0.5f ? 1 : n.X > 0 ? 2 : 0, ay = MathF.Abs(n.Y) < 0.5f ? 2 : n.Y > 0 ? 3 : 1;
                events.Enqueue(new UserMovedEvent(0, id, false, p, yaw, new StateSync
                {
                    State = 2, SubState = 0x18, Position = new Vector3S((short)p.X, (short)p.Y, (short)p.Z), Rotation = (short)(yaw * 10), Rotation2 = (short)(yaw * 10),
                    Speed = new Vector3S(57, 90, 0), Unknown1 = 2, SyncNumber = 0x7fffffff, Animation = (byte)(ax + 4 * ay),
                }));
            }
            int c = (int)((t + i * .11) / 2);
            if (c > casts[i] && remoteSkill != 0)
            {
                casts[i] = c;
                var p = At(i, crowd, walked[i]);
                events.Enqueue(new SkillUsedEvent(0, new SkillUse(++cast, 0, id, remoteSkill, 1, 0,
                    new Vector3S((short)p.X, (short)p.Y, (short)p.Z), new System.Numerics.Vector3(1, 0, 0), default, 1f, false, false, 0, null)));
            }
        }
    }

    // ---- npcs

    NpcLayer npcs;
    readonly List<int> npcIds = new();
    readonly Dictionary<int, (Vector3S pos, short rot, int[] seqs)> npcAt = new();
    double npcClock;
    int npcTurn, nextOid = 1000;

    void MakeNpcs()
    {
        var field = CurrentField();
        npcs = new NpcLayer(field.Packs, new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), field.Packs), FieldContents.Npcs(field.Packs), field);
    }

    /// <summary>The first <paramref name="n"/> town people of the npc table, each with a model of its own.</summary>
    List<int> Townsfolk(int n)
    {
        var table = FieldContents.Npcs(CurrentField().Packs);
        var kfms = new HashSet<string>();
        var got = Enumerable.Range(11000001, 999).Where(i => table.Find(i) != null)
            .Where(i => npcs.ModelOf(i) is { Placeholder: false } m && kfms.Add(m.Kfm)).Take(n).ToList();
        Say($"townsfolk {got.Count}: {string.Join(",", got)}");
        return got;
    }

    /// <summary>The npcs in a grid in front of the player, away from the camera; they stay until taken out again.</summary>
    void PutNpcs(List<int> list, float step, float near)
    {
        var cam = GetViewport().GetCamera3D();
        var at = player.GlobalPosition;
        var fwd = -cam.GlobalBasis.Z; fwd.Y = 0; fwd = fwd.Normalized();
        var right = fwd.Cross(Vector3.Up).Normalized();
        float yaw = Mathf.RadToDeg(Mathf.Atan2(-fwd.X, -fwd.Z));
        int cols = (int)Math.Ceiling(Math.Sqrt(list.Count));
        for (int k = 0; k < list.Count; k++)
        {
            int oid = nextOid++;
            var g = at + right * ((k % cols - (cols - 1) * 0.5f) * step) + fwd * (near + k / cols * step);
            npcs.Add(new NpcAddedEvent(0, new FieldAddNpc { ObjectId = oid, NpcId = list[k] }));
            var pos = new Vector3S((short)g.X, (short)(-g.Z), (short)at.Y); short rot = (short)(yaw + 180);
            npcs.Move(new NpcMovedEvent(0, new NpcSync { ObjectId = oid, Flags = 1, Position = pos, RotationZ = rot, Sequence = -1, AnimSpeed = 1 }));
            var names = new List<string>();
            npcs.SequenceId(oid, q => { names.Add(q); return false; });
            var sk = names.Where(q => q.StartsWith("Attack", StringComparison.OrdinalIgnoreCase) || q.StartsWith("Skill", StringComparison.OrdinalIgnoreCase))
                .Select(q => npcs.SequenceId(oid, q)).Where(x => x >= 0).Distinct().ToArray();
            if (sk.Length == 0) sk = names.Where(q => q.StartsWith("Idle", StringComparison.OrdinalIgnoreCase)).Select(q => npcs.SequenceId(oid, q)).Take(1).ToArray();
            npcAt[oid] = (pos, rot, sk);
            npcIds.Add(oid);
        }
        npcClock = 1.5; npcTurn = 0;
    }

    void TakeNpcs()
    {
        foreach (int id in npcIds) npcs.Remove(id, false);
        npcIds.Clear(); npcAt.Clear();
    }

    IEnumerable<Func<bool>> NpcScene(string name, List<int> list, float step, float near, double arrive, double steady)
    {
        Begin();
        PutNpcs(list, step, near);
        yield return For(arrive);
        End(name + "_appear");
        Begin();
        yield return For(steady);
        End(name + "_steady", $" npcs {npcIds.Count}");
        Shot(name);
        TakeNpcs();
        yield return For(1);
    }

    void TickNpcs(float dt)
    {
        if (npcs == null) return;
        npcs.Process(dt);
        npcClock += dt;
        if (npcClock < 1.5 || npcIds.Count == 0) return;
        npcClock = 0; npcTurn++;
        for (int k = 0; k < npcIds.Count; k++)
        {
            var (pos, rot, seqs) = npcAt[npcIds[k]];
            if (seqs.Length == 0) continue;
            npcs.Move(new NpcMovedEvent(0, new NpcSync { ObjectId = npcIds[k], Position = pos, RotationZ = rot, Sequence = (short)seqs[(npcTurn + k) % seqs.Length], AnimSpeed = 1 }));
        }
    }

    // ---- skill effects on a loop

    List<EffectInstance> pendingFx;

    void Effects(int n)
    {
        const string Archive = "Resource/Model/Effect";
        var field = CurrentField();
        var spec = ModelBuilder.SharedSpec(Settings.NifXml);
        var fxb = new ModelBuilder(spec, field.Packs) { TextureArchives = new[] { ModelBuilder.TextureArchive, Archive } };
        string[] nifs = { "ch/skill/berserker/eff_berserker_bloodslash_cast_01.nif", "ch/skill/ranger/eff_ranger_eaglestrike_cast_01_a.nif" };
        var cam = GetViewport().GetCamera3D();
        var fwd = -cam.GlobalBasis.Z; fwd.Y = 0; fwd = fwd.Normalized();
        var right = fwd.Cross(Vector3.Up).Normalized();
        pendingFx = new();
        for (int k = 0; k < n; k++)
        {
            var sc = EffectScene.Load(NifFile.Load(spec, field.Packs.Read(Archive, nifs[k % nifs.Length])));
            var f = new EffectInstance(sc, fxb, (float)sc.Duration, k + 1)
            {
                Position = player.GlobalPosition + fwd * (150 + k % 3 * 120) + right * ((k % 4 - 1.5f) * 150), Delay = k * 0.1f, Release = x => pendingFx?.Add(x), GlowLights = true,
            };
            f.FileSpace = Transform3D.Identity;
            field.AddChild(f);
        }
    }

    void TickEffects()
    {
        if (pendingFx == null || pendingFx.Count == 0) return;
        foreach (var f in pendingFx.ToArray())
        {
            if (!IsInstanceValid(f)) continue;
            f.Restart(0);
            EffectInstance.Glowing.Enter(f);
        }
        pendingFx.Clear();
    }
}

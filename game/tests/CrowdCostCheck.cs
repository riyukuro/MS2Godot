using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Xml.Linq;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2Godot.Net;
using V3 = System.Numerics.Vector3;

namespace Ms2Godot.Tests;

/// <summary>
/// Where a crowd's frame time goes (res://tests/crowd_cost.tscn, in a window: a headless run draws nothing). For each case of
/// MS2_CROWD_CASES (default p15,p30,p60: players in mixed gear of both genders; nN: N npcs of one kind; bN: N of the Black
/// Bean boss) and each state of MS2_CROWD_STATES (stand,move,fight), in a 1920x1080 viewport:
/// - a census per body: nodes, geometry instances, surfaces, materials, shaders, instances with instance uniforms;
/// - the draws, objects and primitives of the visible and the shadow pass, from the engine's own counters;
/// - the CPU time of the main and the render thread (the scheduler's counters) and the GPU time with parts switched off one at
///   a time: the bodies hidden, the layer's step off, both. The parts are measured in turn, MS2_CROWD_ROUNDS times
///   (default 3) for MS2_CROWD_SECONDS each (default 1); the medians are printed.
/// MS2_CROWD_HOLD=seconds: then the case runs on unchanged that long between two marker lines, for a profiler outside.
/// MS2_CROWD_ROUNDS=0 with it: nothing else is measured. MS2_CROWD_FPS: the frame cap (60; 0 none).
/// MS2_CROWD_SHADOW=level: the shadow option (default 3: the sun casts the players' real shadows, 2: the simple ones).
/// MS2_CROWD_SAME=1: with the draw tables on, the frame at the end of each case and state is held still and drawn from the
///   tables, again from them, and with the tables taken out of the shaders: the pictures must be equal (Pictures.cs).
///   MS2_CROWD_SAME=2: on any engine, tables or not, the held frames are saved and their draws printed, to compare two engines.
/// MS2_CROWD_GPU=rounds: with it, instead of the pictures the GPU time of the held frame from the tables and without them, in turn.
///   MS2_CROWD_TURN=frames of a turn (150): long ones are named in the log, for the engine's --gpu-profile, pass by pass.
/// MS2_CROWD_PT=1: path traced (the engine's switch on in an override.cfg, a card that can); with MS2_CROWD_SAME the means of
///   many frames are compared.
/// MS2_CROWD_SIGHT=n: first, n more players come in one after the other in gear nobody wears yet; the dearest frame of each
///   coming. MS2_CROWD_CHANGES=n: at the end the crowd comes and leaves n times more; the memory after each (Turnover.cs).
/// MS2_CROWD_FRAMES=seconds: whole frames uncapped, median and slowest percent; MS2_CROWD_TURNS=n: with the tables and without
///   in turn in one process; MS2_CROWD_SIZE=WxH[,WxH]: the picture (1920x1080) (Frames.cs).
/// MS2_CROWD_SHOT=prefix: a picture of every case. Quits with 0 when every body of every case was in view.
/// </summary>
public partial class CrowdCostCheck : Node
{
    const int Self = 1, BlackBean = 23000101;
    readonly List<string> fails = new();
    SubViewport screen;
    Rid view;
    PackSet packs;
    ModelBuilder builder;
    int shadowLevel;

    static string Env(string name, string or) => System.Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : or;
    static double Num(string name, double or) => double.Parse(Env(name, or.ToString(CultureInfo.InvariantCulture)), CultureInfo.InvariantCulture);
    static string F(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);
    async Task Frame() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

    public override void _Ready() => _ = Guarded();

    async Task Guarded()
    {
        try { await Run(); }
        catch (Exception e) { fails.Add(e.ToString()); }
        foreach (var f in fails) GD.PrintErr("FAIL " + f);
        GD.Print(fails.Count == 0 ? "crowd cost: ALL OK" : $"crowd cost: {fails.Count} failed");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    async Task Run()
    {
        AddChild(screen = new SubViewport { Size = PictureSizes[0], OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always });
        view = screen.GetViewportRid();
        RenderingServer.ViewportSetMeasureRenderTime(view, true);
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        Clock.FindRenderThread();
        RenderingServer.RenderLoopEnabled = present;
        packs = PackSet.Shared(Settings.DataDir);
        builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        shadowLevel = (int)Num("MS2_CROWD_SHADOW", 3);
        // capped: past the GPU's rate the driver spins on the render thread until a frame is done, which would count as its work
        Engine.MaxFps = (int)Num("MS2_CROWD_FPS", 60);
        GameOptions.Current.GraphicOption.ShadowLevel = shadowLevel;
        FieldShadows.Begin(packs, shadowLevel);
        var ground = new StaticBody3D { CollisionLayer = 1 };
        var shape = new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(20000, 100, 20000) }, Position = new Vector3(0, -50, 0) };
        FieldBuilder.TagGround(shape, "stone");
        ground.AddChild(shape);
        screen.AddChild(ground);
        screen.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-50, 30, 0), ShadowEnabled = FieldShadows.RealShadow(GraphicOptionPc), DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal, DirectionalShadowMaxDistance = 4000 });
        if (traced) Trace();
        // a day field's light, so that the pictures show the bodies
        foreach (var (name, v) in new[] { ("ms2_ambient", new Vector3(0.45f, 0.45f, 0.5f)), ("ms2_sun_color", new Vector3(0.8f, 0.8f, 0.75f)), ("ms2_sun_ambient", new Vector3(0.2f, 0.2f, 0.25f)), ("ms2_sun_dir", new Vector3(-0.3f, -0.8f, -0.5f)) })
            RenderingServer.GlobalShaderParameterSet(name, v);
        foreach (var what in Env("MS2_CROWD_CASES", "p15,p30,p60").Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            Crowd c = what[0] == 'p' ? new Players(this, int.Parse(what[1..], CultureInfo.InvariantCulture)) : new Npcs(this, what[0] == 'b', int.Parse(what[1..], CultureInfo.InvariantCulture));
            CrowdTables.Counts = Env("MS2_CROWD_SWITCH", "0") == "0";
            await c.Enter();
            if (Num("MS2_CROWD_SIGHT", 0) > 0 && c is Players sight) await FirstSight(what, sight, (int)Num("MS2_CROWD_SIGHT", 0));
            foreach (var state in Env("MS2_CROWD_STATES", "stand,move,fight").Split(',', StringSplitOptions.RemoveEmptyEntries)) await Measure(what, state, c);
            await c.Leave();
            if (Num("MS2_CROWD_CHANGES", 0) > 0) await Changes(what, (int)Num("MS2_CROWD_CHANGES", 0));
        }
    }

    static readonly string GraphicOptionPc = Ms2.Formats.Options.GraphicOptionTable.PC;

    // ---- a case ----

    abstract class Crowd
    {
        protected readonly CrowdCostCheck t;
        public string State = "stand";
        public int Tick;
        public bool Still;   // no records and casts are sent (the layer's step is off)
        protected Crowd(CrowdCostCheck t) { this.t = t; }
        public abstract Node Layer { get; }
        public abstract IReadOnlyList<Node3D> Bodies { get; }
        public abstract Task Enter();
        public abstract Task Leave();
        public abstract void Step();
        public virtual string Note() => "";
    }

    async Task Step(Crowd c)
    {
        c.Tick++;
        if (!c.Still) c.Step();
        await Frame();
        if (!present) RenderingServer.ForceDraw(false, GetProcessDeltaTime());
    }

    // MS2_CROWD_PRESENT=1 shows the window too. Off by default: on a virtual display the driver copies a presented frame to the
    // X server and spins on the render thread until the GPU is done, which would count as that thread's work
    readonly bool present = Env("MS2_CROWD_PRESENT", "0") == "1";

    static readonly string[] Parts = { "all", "bodies hidden", "step off", "step off, hidden" };

    async Task Measure(string name, string state, Crowd c)
    {
        c.State = state;
        for (int i = 0; i < 90; i++) await Step(c);
        var bodies = c.Bodies;
        Census(name, state, bodies, c.Note());
        double seconds = Num("MS2_CROWD_SECONDS", 1);
        int rounds = (int)Num("MS2_CROWD_ROUNDS", 3);
        var runs = Parts.Select(_ => new List<Clock>()).ToArray();
        var draw = new double[6];
        int drawFrames = 0;
        // the counters are read outside the timed windows: reading one waits for the render thread
        for (; drawFrames < 20; drawFrames++)
        {
            await Step(c);
            for (int i = 0; i < 6; i++)
                draw[i] += RenderingServer.ViewportGetRenderInfo(view, i < 3 ? RenderingServer.ViewportRenderInfoType.Visible : RenderingServer.ViewportRenderInfoType.Shadow,
                    (i % 3) switch { 0 => RenderingServer.ViewportRenderInfo.ObjectsInFrame, 1 => RenderingServer.ViewportRenderInfo.DrawCallsInFrame, _ => RenderingServer.ViewportRenderInfo.PrimitivesInFrame });
        }
        for (int r = 0; r < rounds; r++)
            for (int p = 0; p < Parts.Length; p++)
            {
                bool hide = p is 1 or 3, off = p >= 2;
                foreach (var b in bodies) b.Visible = !hide;
                c.Still = off;
                c.Layer.ProcessMode = off ? ProcessModeEnum.Disabled : ProcessModeEnum.Inherit;
                for (int i = 0; i < 6; i++) await Step(c);
                var k = new Clock();
                k.Begin();
                while (k.Elapsed < seconds)
                {
                    await Step(c);
                    k.Frames++;
                }
                runs[p].Add(k.End());
                // outside the window: reading it waits for the render thread
                for (int i = 0; i < 8; i++) { await Step(c); k.GpuMs += RenderingServer.ViewportGetMeasuredRenderTimeGpu(view) / 8; }
            }
        foreach (var b in bodies) b.Visible = true;
        c.Still = false;
        c.Layer.ProcessMode = ProcessModeEnum.Inherit;
        for (int i = 0; i < 6; i++) draw[i] /= Math.Max(1, drawFrames);
        GD.Print(F($"crowd [{name} {state}] draws: visible {draw[0]:F0} surfaces in {draw[1]:F0} calls, {draw[2] / 1000:F0}k primitives; shadow {draw[3]:F0} in {draw[4]:F0}, {draw[5] / 1000:F0}k"));
        for (int p = 0; p < Parts.Length && rounds > 0; p++)
            GD.Print(F($"crowd [{name} {state}] {Parts[p]}: main {Middle(runs[p], k => k.MainMs):F3} render {Middle(runs[p], k => k.RenderMs):F3} other {Middle(runs[p], k => k.OtherMs):F3} gpu {Middle(runs[p], k => k.GpuMs):F3} ms, {Middle(runs[p], k => k.Bytes):F0} B, {Middle(runs[p], k => k.Frames):F0} frames, load {Load()}"));
        if (Env("MS2_CROWD_SHOT", "") is { Length: > 0 } shot)
        {
            for (int i = 0; i < 4; i++) await Step(c);
            using var img = screen.GetTexture().GetImage();
            img.SavePng($"{shot}-{name}-{state}.png");
        }
        if (Num("MS2_CROWD_FRAMES", 0) is > 0 and var windowed) await FrameTimes(name, state, c, windowed);
        if (Env("MS2_CROWD_SAME", "0") != "0") await SamePictures(name, state, c);
        if (Env("MS2_CROWD_SWITCH", "0") != "0") await Switch(name, state, c);
        double hold = Num("MS2_CROWD_HOLD", 0);
        if (hold <= 0) return;
        GD.Print(F($"crowd HOLD {name}-{state} {System.Environment.ProcessId} {Clock.RenderTid} {hold}"));
        int frames = 0;
        for (long t0 = Stopwatch.GetTimestamp(); Stopwatch.GetElapsedTime(t0).TotalSeconds < hold; frames++) await Step(c);
        GD.Print(F($"crowd HELD {name}-{state} {frames} frames in {hold} s"));
    }

    static string Load() => File.ReadAllText("/proc/loadavg").Split(' ')[0];
    static double Middle(List<Clock> l, Func<Clock, double> of) { var v = l.Select(of).OrderBy(x => x).ToList(); return v[v.Count / 2]; }

    /// <summary>What the bodies are made of: the mean of each count per body, the most of one body in brackets.</summary>
    void Census(string name, string state, IReadOnlyList<Node3D> bodies, string note)
    {
        var rows = new Dictionary<string, List<double>>();
        void Row(string k, double v) { if (!rows.TryGetValue(k, out var l)) rows[k] = l = new(); l.Add(v); }
        var allMats = new HashSet<ulong>(); var allShaders = new HashSet<ulong>(); var allMeshes = new HashSet<ulong>();
        var kinds = new Dictionary<string, int>();
        int seen = 0;
        foreach (var b in bodies)
        {
            int nodes = 0, meshes = 0, shown = 0, surfaces = 0, skinned = 0, rigid = 0, other = 0, uniforms = 0, twins = 0;
            var mats = new HashSet<ulong>(); var shaders = new HashSet<ulong>();
            var stack = new Stack<Node>();
            stack.Push(b);
            while (stack.Count > 0)
            {
                var n = stack.Pop();
                nodes++;
                string kind = n.GetType().Name;
                kinds[kind] = kinds.GetValueOrDefault(kind) + 1;
                foreach (var k in n.GetChildren()) stack.Push(k);
                if (n is not GeometryInstance3D g) continue;
                if (n is not MeshInstance3D mi) { if (g.IsVisibleInTree()) other++; continue; }
                meshes++;
                if (!g.IsVisibleInTree() || mi.Mesh == null) continue;
                if (g.CastShadow == GeometryInstance3D.ShadowCastingSetting.ShadowsOnly) { twins++; continue; }
                shown++;
                allMeshes.Add(mi.Mesh.GetInstanceId());
                if (mi.Skin != null || BakedPlayer.Owners.TryGetValue(mi, out _)) skinned++; else rigid++;
                for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
                {
                    surfaces++;
                    if (mi.GetActiveMaterial(s) is not { } m) continue;
                    mats.Add(m.GetInstanceId()); allMats.Add(m.GetInstanceId());
                    if (m is ShaderMaterial { Shader: { } sh }) { shaders.Add(sh.GetInstanceId()); allShaders.Add(sh.GetInstanceId()); }
                }
                if (RenderingServer.InstanceGeometryGetShaderParameterList(mi.GetInstance()).Count > 0) uniforms++;
            }
            if (shown > 0) seen++;
            Row("nodes", nodes); Row("mesh instances", meshes); Row("drawn", shown); Row("skinned", skinned); Row("rigid", rigid); Row("surfaces", surfaces);
            Row("shadow twins", twins); Row("other geometry", other); Row("with instance uniforms", uniforms); Row("materials", mats.Count); Row("shaders", shaders.Count);
        }
        if (seen < bodies.Count) fails.Add($"{name} {state}: {bodies.Count - seen} of {bodies.Count} bodies draw nothing");
        GD.Print(F($"crowd [{name} {state}] {bodies.Count} bodies, each: ") + string.Join(", ", rows.Select(r => F($"{r.Key} {r.Value.DefaultIfEmpty().Average():F1} ({r.Value.DefaultIfEmpty().Max():F0})")))
            + F($"; together {allMeshes.Count} meshes, {allMats.Count} materials, {allShaders.Count} shaders; {note}"));
        if (state == Env("MS2_CROWD_STATES", "stand").Split(',')[0])
            GD.Print($"crowd [{name}] node kinds: " + string.Join(", ", kinds.OrderByDescending(k => k.Value).Take(14).Select(k => $"{k.Key} {k.Value}")));
    }

    void Camera(float across, float deep)
    {
        screen.GetNodeOrNull("Cam")?.Free();
        var cam = new Camera3D { Name = "Cam", Far = 20000, Fov = 40, Compositor = Ms2Bloom.GammaOut() };
        screen.AddChild(cam);
        float back = Math.Max(across * 0.95f, 700);
        cam.Position = new Vector3(across / 2, back * 0.6f + 100, back + deep * 0.1f);
        cam.LookAt(new Vector3(across / 2, 60, -deep / 2));
        cam.Current = true;
    }

    // ---- players ----

    sealed class Players : Crowd
    {
        static readonly (EquipSlot Slot, int[] Prefixes)[] Slots =
        {
            (EquipSlot.HR, new[] { 102 }), (EquipSlot.FA, new[] { 103 }), (EquipSlot.CP, new[] { 113 }), (EquipSlot.CL, new[] { 114 }),
            (EquipSlot.PA, new[] { 115 }), (EquipSlot.GL, new[] { 116 }), (EquipSlot.SH, new[] { 117 }), (EquipSlot.MT, new[] { 118 }),
            (EquipSlot.RH, new[] { 130, 150, 151, 152, 153 }),
        };
        readonly int n;
        readonly Dictionary<int, List<int>> pools = new();
        readonly Dictionary<int, int> used = new();
        readonly List<int> ids = new();
        RemoteLayer layer;
        FieldStub field;
        int skill;
        long cast;

        public Players(CrowdCostCheck t, int n) : base(t) { this.n = n; }
        public override Node Layer => layer;
        public override IReadOnlyList<Node3D> Bodies => ids.Select(id => layer.NodeOf(id)).Where(b => b != null).ToList();
        public int Count => n;
        public override string Note() => $"{layer.Poses?.PosedNow ?? 0} of {n} posed by the engine, {layer.Poses?.Line().Split("refusals ")[^1].Split(' ')[0]}";

        static int Across(int n) => Math.Max(5, (int)Math.Ceiling(Math.Sqrt(n * 1.8)));
        V3 Place(int i) => new(i % Across(n) * 130, i / Across(n) * 170, 0);

        public override async Task Enter()
        {
            var packs = t.packs;
            t.screen.AddChild(field = new FieldStub(packs));
            layer = new RemoteLayer(field, t.builder, Self) { ItemExists = _ => true };
            layer.Tracker.Entered(Self);
            layer.Numbered = (_, _, _) => { };
            layer.OwnPosition = () => V3.Zero;
            layer.PetAdded = _ => { };
            var actions = packs.Exists("Xml", "table/weaponaction.xml") ? Ms2.Ui.Skills.WeaponActionTable.Load(PackXml.Parse(packs.Read("Xml", "table/weaponaction.xml"))) : Ms2.Ui.Skills.WeaponActionTable.Empty;
            skill = Ms2.Ui.Skills.SkillCast.NormalAttackSkillId(null, actions, 0);
            t.Camera(Across(n) * 130, (n / Across(n) + 1) * 170);
            for (int i = 0; i < 30; i++) await t.Frame();
            for (int i = 0; i < n; i++)
            {
                Come(i);
                // two runs whose pictures are compared need the pieces in the same order in the draw lists: one body after the other
                for (int k = 0; t.oneWay && k < 600 && (layer.UserCount <= i || layer.HeldUsers > 0); k++) await t.Frame();
            }
            for (int i = 0; i < 1500 && (layer.UserCount < n || layer.HeldUsers > 0); i++) await t.Frame();
            for (int i = 0; i < 900 && layer.Poses is { Settled: false }; i++) await t.Frame();
            if (layer.UserCount < n) t.fails.Add($"{layer.UserCount} of {n} players came in");
        }

        /// <summary>Player <paramref name="i"/> enters the field, in gear of its own.</summary>
        public void Come(int i)
        {
            int id = 100 + i, gender = i % 2;
            ids.Add(id);
            var u = new FieldAddUser
            {
                ObjectId = id, Position = Place(i), Title = 0, Skin = new SkinColor(new Rgba(190, 215, 250, 255), new Rgba(150, 180, 230, 255)),
                User = new UserBlock { Name = "Player" + id, CharacterId = 100000 + id, Gender = (byte)gender, Job = 10, JobCode = 10, Level = 50, GuildName = "", Motto = "", Picture = "" },
            };
            for (int k = 0; k < 3; k++) u.Stats[k] = (1000, 100, 100, 100, 100);
            u.Equips.AddRange(Gear(id, gender));
            layer.Tracker.AddUser(new UserAddedEvent(0, u, false));
        }

        List<int> Pool(int prefix, int gender)
        {
            int key = prefix * 2 + gender;
            if (pools.TryGetValue(key, out var l)) return l;
            string entry = $"itemmodel/{prefix}.xml";
            var doc = t.packs.Exists("Xml", entry) ? PackXml.Parse(t.packs.Read("Xml", entry)) : PerFileTable.ItemModels(t.packs, prefix);
            l = new List<int>();
            foreach (var e in doc?.Descendants("ItemModel") ?? Enumerable.Empty<XElement>())
                if (int.TryParse((string)e.Attribute("id"), out int id)
                    && e.Descendants("asset").Any(a => AssetGender.Matches((string)a.Attribute("gender"), gender) && ((string)a.Attribute("name") ?? "").EndsWith(".nif", StringComparison.Ordinal)))
                    l.Add(id);
            l.Sort();
            return pools[key] = l;
        }

        List<EquipItem> Gear(int id, int gender)
        {
            var worn = new List<EquipItem>();
            foreach (var (slot, prefixes) in Slots)
            {
                int prefix = prefixes[id % prefixes.Length];
                var pool = Pool(prefix, gender);
                if (pool.Count == 0) continue;
                int key = prefix * 2 + gender, k = used.GetValueOrDefault(key);
                used[key] = k + 1;
                byte c = (byte)(id * 37);
                var dye = new EquipColor(new Rgba(c, 120, 200, 255), new Rgba(200, c, 90, 255), new Rgba(90, 90, c, 255), 1, 0);
                int item = pool[(int)((long)k * 7919 % pool.Count)];
                worn.Add(new EquipItem { Id = item, Slot = slot, Uid = t.oneWay && slot is (EquipSlot.HR or EquipSlot.CP) ? FirstPicks(item) : id * 100L + worn.Count, Rarity = 1, Color = dye });
            }
            return worn;
        }

        // a hair takes its length and places from a list by its number, another one in each run: a number that takes the first of each
        static long FirstPicks(int item)
        {
            for (long uid = 1; ; uid++)
                if (Ms2.Formats.Model.HairPlacement.Pick.ForItem(uid, item) is var p && p.Custom % 60 == 0 && p.Scale % 60 == 0 && p.Scale1 % 60 == 0) return uid;
        }

        public override void Step()
        {
            if (State == "stand") return;
            for (int i = 0; i < n; i++)
            {
                if (State == "fight")
                {
                    if ((Tick + i * 7) % 60 != 0) continue;
                    var at = Place(i);
                    layer.Tracker.Events.Enqueue(new SkillUsedEvent(0, new SkillUse(++cast, 0, ids[i], skill, 1, 0, new Vector3S((short)at.X, (short)at.Y, (short)at.Z), new V3(1, 0, 0), default, 1f, false, false, 0, null)));
                    continue;
                }
                if ((Tick + i) % 6 != 0) continue;
                float a = (Tick + i * 7) * 0.03f;
                var p = Place(i) + new V3(30 * MathF.Cos(a), 30 * MathF.Sin(a), 0);
                float yaw = (a + MathF.PI / 2) * 180 / MathF.PI % 360 - 180;
                var rec = new StateSync
                {
                    State = 2, SubState = 0x18, Position = new Vector3S((short)p.X, (short)p.Y, (short)p.Z), Rotation = (short)(yaw * 10), Rotation2 = (short)(yaw * 10),
                    Speed = new Vector3S(57, 90, 0), Unknown1 = 2, SyncNumber = 0x7fffffff, Animation = 0,
                };
                layer.Tracker.Events.Enqueue(new UserMovedEvent(0, ids[i], false, p, yaw, rec));
            }
        }

        public override async Task Leave()
        {
            foreach (int id in ids) layer.Tracker.Events.Enqueue(new UserRemovedEvent(0, id));
            for (int i = 0; i < 30; i++) await t.Frame();
            if (layer.UserCount != 0) t.fails.Add($"{layer.UserCount} players left");
            field.QueueFree();
            for (int i = 0; i < 10; i++) await t.Frame();
        }
    }

    // ---- npcs ----

    sealed partial class Npcs : Crowd
    {
        readonly bool boss;
        readonly int n;
        NpcLayer layer;
        Holder stage;
        readonly List<int> ids = new();
        string attack;

        public Npcs(CrowdCostCheck t, bool boss, int n) : base(t) { this.boss = boss; this.n = n; }
        public override Node Layer => stage;
        public override IReadOnlyList<Node3D> Bodies => ids.Select(id => layer.RootOf(id)).Where(b => b != null).ToList();

        /// <summary>Steps the layer from its own process, so that switching the node off stops the step.</summary>
        internal sealed partial class Holder : Node3D
        {
            public NpcLayer L;
            public override void _Process(double delta) => L?.Process((float)delta);
        }

        public override async Task Enter()
        {
            Settings.NativeNpcPoses = true;
            var table = new NpcTable(t.packs);
            int kind = BlackBean;
            if (!boss) for (kind = 21000001; kind < 21000900 && table.Find(kind) is not { Kfm.Length: > 0 }; kind++) { }
            t.screen.AddChild(stage = new Holder { Name = "Stage" });
            var gate = new World.OffscreenAnimation();
            layer = new NpcLayer(t.packs, t.builder, table, stage) { GateOf = () => gate };
            stage.AddChild(gate);
            stage.L = layer;
            int across = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(n * 1.8)));
            float step = boss ? 900 : 200;
            t.Camera(across * step, (n / across + 1) * step);
            for (int i = 0; i < n; i++)
            {
                ids.Add(100 + i);
                layer.Add(new NpcAddedEvent(0, new FieldAddNpc { ObjectId = 100 + i, NpcId = kind, Position = new V3((i % across + 0.5f) * step, i / across * step, 0) }));
            }
            layer.SequenceId(100, s => { if (attack == null && s.StartsWith("Attack_", StringComparison.OrdinalIgnoreCase)) attack = s; return attack != null; });
            for (int i = 0; i < 150; i++) await t.Frame();
        }

        public override void Step()
        {
            if (State != "fight" || attack == null) return;
            for (int i = 0; i < n; i++) if ((Tick + i * 7) % 90 == 0) layer.PlaySequence(ids[i], attack);
        }

        public override async Task Leave()
        {
            stage.L = null;
            layer.DropPoses();
            stage.QueueFree();
            for (int i = 0; i < 10; i++) await t.Frame();
        }
    }

    // ---- the clock ----

    /// <summary>The CPU time of the main thread, the render thread and all others over a run of frames, from the scheduler's
    /// counters (Linux: /proc/self/task/N/schedstat, nanoseconds on a core): a wait or a frame cap is not in it.</summary>
    internal sealed class Clock
    {
        public static int RenderTid;
        [DllImport("libc")] static extern int gettid();
        public static void FindRenderThread() => RenderingServer.CallOnRenderThread(Callable.From(() => RenderTid = gettid()));

        readonly Dictionary<int, long> at = Read();
        long bytes, started;
        public int Frames;
        public double MainMs, RenderMs, OtherMs, GpuMs, Bytes;
        public double Elapsed => Stopwatch.GetElapsedTime(started).TotalSeconds;

        static Dictionary<int, long> Read()
        {
            var to = new Dictionary<int, long>();
            foreach (var d in Directory.EnumerateDirectories("/proc/self/task"))
                try
                {
                    string s = File.ReadAllText(d + "/schedstat");
                    to[int.Parse(Path.GetFileName(d), CultureInfo.InvariantCulture)] = long.Parse(s.AsSpan(0, s.IndexOf(' ')), CultureInfo.InvariantCulture);
                }
                catch (IOException) { }   // a thread that ended meanwhile
            return to;
        }

        public void Begin() { bytes = GC.GetAllocatedBytesForCurrentThread(); started = Stopwatch.GetTimestamp(); }

        public Clock End()
        {
            long b = GC.GetAllocatedBytesForCurrentThread() - bytes;
            int k = Math.Max(1, Frames);
            foreach (var (tid, ns) in Read())
            {
                double ms = (ns - at.GetValueOrDefault(tid)) / 1e6 / k;
                if (tid == System.Environment.ProcessId) MainMs += ms;
                else if (tid == RenderTid) RenderMs += ms;
                else OtherMs += ms;
            }
            Bytes = (double)b / k;
            return this;
        }
    }
}

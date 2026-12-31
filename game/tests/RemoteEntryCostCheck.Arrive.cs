using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Reflection;
using Godot;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2Godot.Net;
using V3 = System.Numerics.Vector3;

namespace Ms2Godot.Tests;

/// <summary>
/// The longest single frame of everything that brings a new model into view (res://tests/models_ready.tscn): the first player
/// of a session, the first of the other gender, 1, 10 and 30 players and the same again, changed gear on others and on the
/// own body, mounts called in view, npcs and bosses. A line per step: the longest frames of the main thread and of the render
/// thread by their own processor time (a wait for a core or for the screen is not in it), what the main thread's was made of,
/// the longest wall time, and how long until all was shown. At the end the spread of all frames per kind of step. Fails when the
/// main thread reads a model, an item's rows, a sequence or a face's emotions or decodes a texture itself. MS2_READY_ROUNDS=n
/// repeats the crowds with new gear (3).
/// </summary>
public partial class RemoteEntryCostCheck
{
    /// <summary>The longest pieces of all that comes into view instead (res://tests/models_ready.tscn, <see cref="Arrive"/>).</summary>
    [Export] public bool Ready;

    [System.Runtime.InteropServices.DllImport("libc", EntryPoint = "clock_gettime")]
    static extern unsafe int ClockOf(int clock, long* at);

    /// <summary>A thread's processor time in ms, from the kernel's clock of that thread; 0 for no thread.</summary>
    static unsafe double CpuOf(int tid)
    {
        if (tid == 0 || !OperatingSystem.IsLinux()) return 0;
        long* t = stackalloc long[2];
        return ClockOf(~tid << 3 | 6, t) == 0 ? t[0] * 1000.0 + t[1] / 1e6 : 0;
    }

    readonly record struct Row(double Main, double Render, double Wall, double Pause, double Jit, string Parts);

    /// <summary>What the main thread read itself so far: models, item tables, item data, textures, sequences, faces' emotion groups.</summary>
    int[] MainReads() =>
    [
        EquipApplier.GearMainReads + NpcLayer.MainThreadModelReads, EquipApplier.TableMainReads, EquipApplier.ItemDataMainReads, mb.Decodes, RemotePoses.ClipsReadOnMain + WornClips.MainReads, Look.FaceTexture.GroupMainReads,
    ];

    /// <summary>Sends, then takes every frame until <paramref name="done"/> and <paramref name="after"/> frames more.</summary>
    async System.Threading.Tasks.Task Step(string name, Action send, Func<bool> done, Action each = null, int after = 60)
    {
        var ci = CultureInfo.InvariantCulture;
        int me = System.Environment.ProcessId, render = ThreadCost.RenderTid;
        var idle = new List<double>(); var idleRender = new List<double>();
        for (int i = 0; i < 30; i++)
        {
            double a = CpuOf(me), b = CpuOf(render);
            await Frame();
            idle.Add(CpuOf(me) - a); idleRender.Add(CpuOf(render) - b);
        }
        idle.Sort(); idleRender.Sort();
        var reads = MainReads();
        mb.DecodedKeys = new();
        var rows = new List<Row>(2000);
        var clock = Stopwatch.StartNew();
        int doneAt = -1; double doneMs = 0;
        for (int tail = 0; tail < after && clock.Elapsed.TotalSeconds < 25;)
        {
            SpawnCost.Reset(); SpawnCost.On = true;
            double a = CpuOf(me), b = CpuOf(render);
            long from = Stopwatch.GetTimestamp();
            var pause = GC.GetTotalPauseDuration(); var jit = System.Runtime.JitInfo.GetCompilationTime(true);
            if (rows.Count == 0) send();
            each?.Invoke();
            await Frame();
            double main = CpuOf(me) - a;
            SpawnCost.On = false;
            rows.Add(new Row(main, CpuOf(render) - b, Stopwatch.GetElapsedTime(from).TotalMilliseconds, (GC.GetTotalPauseDuration() - pause).TotalMilliseconds,
                (System.Runtime.JitInfo.GetCompilationTime(true) - jit).TotalMilliseconds, main > 4 ? SpawnCost.Longest(0.3) : ""));
            if (done()) { if (doneAt < 0) { doneAt = rows.Count; doneMs = clock.Elapsed.TotalMilliseconds; } tail++; }
        }
        Check(doneAt >= 0, $"{name}: not done after {clock.Elapsed.TotalSeconds:0} s");
        var now = MainReads();
        Check(now[0] == reads[0] && now[1] == reads[1] && now[2] == reads[2], $"{name}: the main thread read {now[0] - reads[0]} models, {now[1] - reads[1]} item tables and the data of {now[2] - reads[2]} items (0 expected)");
        Check(now[4] == reads[4] && now[5] == reads[5], $"{name}: the main thread read {now[4] - reads[4]} sequences and {now[5] - reads[5]} face emotion groups (0 expected)");
        Check(mb.DecodedKeys.Count == 0, $"{name}: the main thread decoded {string.Join(", ", mb.DecodedKeys)}");
        mb.DecodedKeys = null;
        string phase = PhaseOf(name);
        if (!phases.TryGetValue(phase, out var all)) phases[phase] = all = new();
        all.AddRange(rows.Take(Math.Max(1, doneAt) + 10));
        var most = rows.OrderByDescending(r => r.Main).Take(3).ToList();
        var mostRender = rows.OrderByDescending(r => r.Render).Take(3);
        double Over(Func<Row, double> of, List<double> still) => rows.Take(Math.Max(1, doneAt)).Sum(r => Math.Max(0, of(r) - still[still.Count / 2]));
        GD.Print(string.Create(ci, $"ready [{name}] main {string.Join('/', most.Select(r => r.Main.ToString("0.0", ci)))} render {string.Join('/', mostRender.Select(r => r.Render.ToString("0.0", ci)))} wall {rows.Max(r => r.Wall):0.0} ms, standing {idle[idle.Count / 2]:0.0} and {idleRender[idleRender.Count / 2]:0.0}, in all {Over(r => r.Main, idle):0} and {Over(r => r.Render, idleRender):0} over it, collector {rows.Sum(r => r.Pause):0} jit {rows.Sum(r => r.Jit):0}, {rows.Count(r => r.Main > 8)} over 8 {rows.Count(r => r.Wall > 25)} wall over 25, read here {string.Join('/', MainReads().Zip(reads, (now, was) => now - was))}, done after {doneMs:0} ms"));
        foreach (var r in most.Where(r => r.Main > 4)) GD.Print(string.Create(ci, $"ready [{name}]   {r.Main:0.0} (wall {r.Wall:0.0} render {r.Render:0.0} collector {r.Pause:0.0} jit {r.Jit:0.0}): {r.Parts}"));
    }

    readonly Dictionary<string, List<Row>> phases = new();

    static string PhaseOf(string step) =>
        step.EndsWith("gone", StringComparison.Ordinal) ? "leaving" : step.StartsWith("own ", StringComparison.Ordinal) ? "own gear"
        : step.StartsWith("other's", StringComparison.Ordinal) || step == "10 whole looks" ? "others' gear" : step.Contains("mount") ? "mounts"
        : step.Contains("npc") || step.Contains("monster") || step.Contains("boss") ? "npcs" : "players";

    /// <summary>A line per kind of step over all its frames, from the send to 10 frames after all was shown: average, median, the mean of
    /// the worst 1 % and of the worst 0.1 % (one frame at least), in ms.</summary>
    void PrintPhases()
    {
        foreach (var (phase, all) in phases)
            foreach (var (what, of) in new (string, Func<Row, double>)[] { ("wall", r => r.Wall), ("main", r => r.Main), ("render", r => r.Render) })
            {
                var v = all.Select(of).OrderDescending().ToList();
                double Worst(int part) => v.Take(Math.Max(1, v.Count / part)).Average();
                GD.Print(string.Create(CultureInfo.InvariantCulture,
                    $"ready all [{phase}] {what}: frames {v.Count} average {v.Average():0.00} median {v[v.Count / 2]:0.00} worst 1% {Worst(100):0.00} worst 0.1% {Worst(1000):0.00} ms"));
            }
    }

    Func<bool> AllShown(List<Pc> g) => () => layer.Tracker.Events.IsEmpty && layer.HeldUsers == 0 && g.TrueForAll(p => layer.HasUser(p.User.ObjectId));

    async System.Threading.Tasks.Task Crowd30(List<Pc> g, string name)
    {
        await Step(name, () => g.ForEach(Send), AllShown(g));
        await Away(g, name + " gone");
    }

    async System.Threading.Tasks.Task Away(List<Pc> g, string name) => await Step(name, () =>
    {
        foreach (var p in g)
        {
            layer.Tracker.Events.Enqueue(new UserRemovedEvent(0, p.User.ObjectId));
            if (p.Pet != null) layer.Tracker.Events.Enqueue(new NpcRemovedEvent(0, p.Pet.ObjectId, false) { Pet = true });
        }
    }, () => layer.Tracker.Events.IsEmpty && layer.UserCount == 0);

    async System.Threading.Tasks.Task Arrive()
    {
        layer.PetAdded = _ => { };
        ThreadCost.FindRenderThread();
        for (int i = 0; i < 120; i++) await Frame();
        int rounds = int.TryParse(System.Environment.GetEnvironmentVariable("MS2_READY_ROUNDS"), out int n) ? n : 3;
        GD.Print($"ready: {RenderingServer.GetVideoAdapterName()}, render thread {(ThreadCost.RenderTid != 0 ? "own" : "none")}");
        // 1. a session has its own player before any other: its tables, its name sign and its gear are not the first other player's work
        var tables = Ms2.Ui.GameTables.Shared(packs, GameOptions.StringLanguage);
        LiveSession.SetItemTable();
        var own = new CanvasLayer(); AddChild(own);
        var sign = new Ui.NameSigns(own, World.FieldContents.Ui(packs)).Add("own", "", Colors.White);
        sign?.SetSymbol(tables.NametagSymbols, 0, false, 50, 0, false);
        await OwnGear();
        own.QueueFree();
        // 2. the first other player of the session, then the first of the other gender: on foot, no pet
        for (int gender = 1; gender >= 0; gender--)
        {
            var p = Group(1); p[0].User.User.Gender = (byte)gender; p[0].User.Equips.Clear(); p[0].User.Equips.AddRange(Gear(p[0].User.ObjectId, gender, null));
            await Crowd30(p, gender == 1 ? "first player" : "first of the other gender");
        }
        // 3. the crowds, each round in gear nobody wore
        for (int r = 0; r < rounds; r++)
            foreach (int count in new[] { 1, 10, 30 })
            {
                var g = Group(count);
                await Crowd30(g, $"{count} new");
                await Crowd30(g, $"{count} back");
            }
        // 4. ten standing players change gear: one piece each time, then all at once a whole look
        var stand = Group(10).Select(p => { p.User.Ride = null; return new Pc(p.User, null); }).ToList();
        await Step("10 on foot", () => stand.ForEach(Send), AllShown(stand));
        bool Worn() => layer.HeldGearChanges == 0;
        for (int i = 0; i < 10; i++)
        {
            var p = stand[i]; int id = p.User.ObjectId;
            var item = Gear(id, p.User.User.Gender, null)[i % Slots.Length];
            await Step($"other's {item.Slot}", () => layer.PutOn(new ItemPutOn(id, 0, item), _ => 0), Worn, after: 30);
        }
        await Step("10 whole looks", () =>
        {
            foreach (var p in stand)
                foreach (var item in Gear(p.User.ObjectId, p.User.User.Gender, null)) layer.PutOn(new ItemPutOn(p.User.ObjectId, 0, item), _ => 0);
        }, Worn);
        // 5. mounts called in view, one by one and then five at once
        var rows = RideRows(16);
        for (int i = 0; i < 10; i++) { int k = i; await Step($"mount {rows[k]}", () => layer.OnRide(On(stand[k].User.ObjectId, rows[k])), () => layer.HeldRides == 0, after: 30); }
        for (int i = 0; i < 10; i++) layer.OnRide(Off(stand[i].User.ObjectId));
        for (int i = 0; i < 60; i++) await Frame();
        await Step("5 mounts", () => { for (int i = 0; i < 5; i++) layer.OnRide(On(stand[i].User.ObjectId, rows[10 + i])); }, () => layer.HeldRides == 0);
        await Away(stand, "10 standing gone");
        // 6. npcs and bosses of models nobody saw (the first boss is a step of its own)
        var npcs = (NpcLayer)typeof(RemoteLayer).GetField("npcs", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(layer);
        var table = new NpcTable(packs);
        var kfms = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<int> Rows(int from, int count, bool boss)
        {
            var l = new List<int>();
            for (int id = from; id < from + 90000 && l.Count < count; id++)
                if (table.Find(id) is { Kfm: { Length: > 0 } kfm } row && row.IsBoss == boss && kfms.Add(kfm)) l.Add(id);
            return l;
        }
        int next = 900000;
        async System.Threading.Tasks.Task Npcs(string name, List<int> ids)
        {
            int first = next; next += ids.Count;
            await Step(name, () =>
            {
                for (int i = 0; i < ids.Count; i++)
                {
                    var a = new FieldAddNpc { ObjectId = first + i, NpcId = ids[i], Position = new V3(i % 10 * 150, i / 10 * 250, 0) };
                    for (int k = 0; k < 3; k++) a.Stats[k] = (1000, 0);
                    layer.Tracker.Events.Enqueue(new NpcAddedEvent(0, a));
                }
            }, () => layer.Tracker.Events.IsEmpty && !Enumerable.Range(first, ids.Count).Any(npcs.BodyPending));
            for (int i = 0; i < ids.Count; i++) layer.Tracker.Events.Enqueue(new NpcRemovedEvent(0, first + i, false));
            for (int i = 0; i < 60; i++) await Frame();
        }
        var people = Rows(11000001, 26, false); var mobs = Rows(21000001, 26, false); var bosses = Rows(23000001, 7, true);
        GD.Print($"ready: {people.Count} npcs, {mobs.Count} monsters, {bosses.Count} bosses, {rows.Count} mounts");
        for (int i = 0; i < 5 && i < people.Count; i++) await Npcs($"npc {people[i]}", people.GetRange(i, 1));
        for (int i = 0; i < 5 && i < mobs.Count; i++) await Npcs($"monster {mobs[i]}", mobs.GetRange(i, 1));
        if (people.Count == 26) await Npcs("20 npcs", people.GetRange(5, 20));
        if (mobs.Count == 26) await Npcs("20 monsters", mobs.GetRange(5, 20));
        for (int i = 0; i < bosses.Count; i++) await Npcs(i == 0 ? $"first boss {bosses[i]}" : $"boss {bosses[i]}", bosses.GetRange(i, 1));
        PrintPhases();
    }

    /// <summary>The own body's gear as the session changes it, without a session: a piece at a time, then a whole look.</summary>
    async System.Threading.Tasks.Task OwnGear()
    {
        const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
        var (visual, anim, _, bodyDir) = Look.PlayerLook.Build(mb, packs);
        var pc = Player.Create(visual, anim, new Movement.NxController.FaceGrids());
        pc.Gender = bodyDir == "male" ? 0 : 1;
        AddChild(pc);
        pc.SetFace(Look.FaceTexture.For(visual, mb, packs, pc.Gender));   // as Field makes the own player: the common emotions are read with the field
        pc.SetProcess(false); pc.SetPhysicsProcess(false);
        var live = new LiveSession();
        try
        {
            typeof(LiveSession).GetField("player", Any)!.SetValue(live, pc);
            live.Me.User = new UserBlock { Name = "own", CharacterId = 1, Gender = (byte)pc.Gender, Job = 10 };
            var worn = Look.PlayerLook.OfflineWorn.ToList();
            live.Me.Equips = worn;
            var redress = (Action<object>)(_ => typeof(LiveSession).GetMethod("RedressOwn", Any)!.Invoke(live, new object[] { null }));
            var take = typeof(LiveSession).GetMethod("TakeOwnGear", Any)!.CreateDelegate<Action>(live);
            var prep = typeof(LiveSession).GetField("ownGearPrep", Any)!;
            for (int i = 0; i < 60; i++) await Frame();
            for (int i = 0; i < Slots.Length + 1; i++)
            {
                var look = Gear(9000 + i, pc.Gender, null);
                var add = i < Slots.Length ? look.GetRange(i, 1) : look;
                worn = worn.Where(w => !add.Exists(a => a.Slot == w.Slot)).Concat(add).ToList();
                await Step(i < Slots.Length ? $"own {add[0].Slot}" : "own whole look", () => { live.Me.Equips = worn; redress(null); }, () => prep.GetValue(live) == null,
                    () => { if (prep.GetValue(live) != null) take(); }, 30);
            }
        }
        finally { live.Free(); pc.QueueFree(); }
    }
}

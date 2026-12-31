using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2.Net.Wire;

namespace Ms2Godot.Tests;

/// <summary>
/// What the frames cost in which many monsters die at once, drop, and the drops are picked up (res://tests/kill_burst.tscn; headless
/// it measures the main thread alone). Opens --scene (default the field with its HUD, which takes the same --field), and once the
/// field stands gives a remote layer and a drop layer, as a live session's, what a server sends: for every number of --mobs
/// (default 10,30,60) and every one of --rounds (default 4): the monsters (--npc) come round the player (--at x,y,z: the place, else
/// where the field put it); an area skill (--skill, default a greatsword's) hits all of them; in the same frame all are dead, and
/// each drops mesos and an item; the drops are picked up, --pick of them a frame; the bodies go as the server removes them. The
/// skill's effects are read ahead as a session does for the player's own skills, and the rounds wait for that.
/// Not played: what the live session's windows do with a kill (experience, quests, chat).
/// Prints for each part the frames' length and the main and the render thread's time on a core (ms: average, median, mean of the
/// worst 1 %, worst), the bytes the main thread allocated, and the longest frame's place in its part. --out FILE keeps a line a frame (from: the frame's start on the machine's steady clock).
/// --blocks 1 also counts, every sixth frame, the instances of the tree that hold a block of the renderer's table (InstanceUniformCensus) and
/// prints the most of each part in the first and the last round: what an effect took must be given back. The count is long, so
/// the times of such a run say nothing.
/// Not a check of a limit: quits with 0 once everything was measured, 2 when it could not be.
/// </summary>
public partial class KillBurstCheck : Node
{
    enum Part { Come, Alive, Kill, Lie, Pick, Gone }
    static readonly double[] Lasts = { 1.5, 1.5, 2, 4, 3, 3 };    // seconds of each part
    const int FirstMob = 0x4000, FirstDrop = 0x100000, Self = 11, Owner = 1, Health = 1000;
    const float Around = 220;

    readonly record struct Row(int Round, int Mobs, Part Part, int Frame, double Wall, double Main, double Render, long Bytes, int Collections, long From);

    /// <summary>The first callback of a frame: the frame before it ends here, and the packets of this one arrive.</summary>
    sealed partial class First : Node
    {
        public KillBurstCheck Owner2;
        public override void _Process(double delta) => Owner2.Step();
    }

    readonly List<Row> rows = new(1 << 17);
    string scene = "res://ui/hud.tscn", outFile;
    int npc = 21000001, rounds = 4, pickAFrame = 2, hits = 1, skill = 10200001;
    int[] mobs = { 10, 30, 60 };
    float[] place;
    double wait = 15;
    int unread;   // frames waited for the effects' reading ahead
    bool items = true, mesos = true, count;
    readonly Dictionary<(int Round, int Size, Part Part), int> blocks = new();
    Field field;
    Net.RemoteLayer layer;
    Net.DropLayer drops;
    Player player;
    string[] icons = [];
    int round, size, frames, at, nextDrop = FirstDrop, picked, carried, nextMob = FirstMob;
    readonly List<int> alive = new(), dead = new();
    readonly List<int> lying = new();
    Part part = Part.Gone;
    long partFrom, frameAt, cpu, render, bytes;
    int collections;
    FileStream sched, renderSched;
    readonly byte[] text = new byte[96];

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        var args = OS.GetCmdlineUserArgs();
        for (int i = 0; i + 1 < args.Length; i++)
        {
            string v = args[i + 1];
            int Int() => int.Parse(v, CultureInfo.InvariantCulture);
            switch (args[i])
            {
                case "--scene": scene = v; break;
                case "--out": outFile = v; break;
                case "--npc": npc = Int(); break;
                case "--rounds": rounds = Int(); break;
                case "--pick": pickAFrame = Int(); break;
                case "--hits": hits = Int(); break;
                case "--skill": skill = Int(); break;
                case "--items": items = v == "1"; break;
                case "--mesos": mesos = v == "1"; break;
                case "--blocks": count = v == "1"; break;
                case "--at": place = v.Split(',').Select(static n => float.Parse(n, CultureInfo.InvariantCulture)).ToArray(); break;
                case "--wait": wait = double.Parse(v, CultureInfo.InvariantCulture); break;
                case "--mobs": mobs = v.Split(',').Select(static n => int.Parse(n, CultureInfo.InvariantCulture)).ToArray(); break;
            }
        }
        ThreadCost.FindRenderThread();
        CallDeferred(MethodName.Move);
    }

    void Move()
    {
        var root = GetTree().Root;
        GetParent().RemoveChild(this);
        root.AddChild(this);
        root.MoveChild(this, 0);
        AddChild(new First { Owner2 = this, ProcessPriority = int.MinValue }, false, InternalMode.Front);
        GetTree().ChangeSceneToFile(scene);
    }

    void Step()
    {
        frames++;
        if (field == null)
        {
            if (Field.LoadComplete && Under<Field>(GetTree().Root) is { } f) Begin(f);
            else if (frames > 60 * 600) { GD.Print("kill burst: FAIL the field did not load"); GetTree().Quit(2); }
            return;
        }
        long now = Stopwatch.GetTimestamp(), wasCpu = cpu, wasRender = render, wasBytes = bytes;
        int wasCollections = collections;
        cpu = OnCore(sched); render = OnCore(renderSched);
        bytes = GC.GetAllocatedBytesForCurrentThread(); collections = GC.CollectionCount(0);
        if (wait > 0)
        {
            if (Net.EffectPreload.Queued == 0) wait -= Stopwatch.GetElapsedTime(frameAt, now).TotalSeconds;   // read ahead first
            else if (++unread > 60 * 600) { GD.Print($"kill burst: FAIL {Net.EffectPreload.Queued} effects are still not read ahead"); GetTree().Quit(2); return; }
            frameAt = now;
            if (wait <= 0) { partFrom = now; round = 0; size = -1; }
            return;
        }
        if (size >= 0) rows.Add(new Row(round, mobs[size], part, at, Stopwatch.GetElapsedTime(frameAt, now).TotalMilliseconds, (cpu - wasCpu) / 1e6, (render - wasRender) / 1e6, bytes - wasBytes, collections - wasCollections, frameAt));
        frameAt = now; at++;
        if (size < 0 || Stopwatch.GetElapsedTime(partFrom, now).TotalSeconds >= Lasts[(int)part])
        {
            if (part == Part.Gone)
            {
                part = Part.Come;
                if (++size == mobs.Length) { size = 0; round++; }
                if (round == rounds) { size = -1; Say(); return; }
            }
            else part++;
            partFrom = now; at = 0;
            StallRecorder.Step = $"{part} {mobs[size]}";
            Enter();
        }
        if (part == Part.Pick) PickSome();
        if (count && at % 6 == 3)
        {
            var key = (round, size, part);
            blocks[key] = Math.Max(blocks.GetValueOrDefault(key), InstanceUniformCensus.Count(GetTree().Root).Blocks);
        }
    }

    void Begin(Field f)
    {
        field = f;
        player = Under<Player>(f);
        if (place != null) player.GlobalPosition = new Vector3(place[0], place[2] + 25, -place[1]);
        static FileStream Of(int tid) => new($"/proc/self/task/{tid}/schedstat", FileMode.Open, System.IO.FileAccess.Read, FileShare.ReadWrite, 1);
        if (OperatingSystem.IsLinux())
        {
            sched = Of(OS.GetProcessId());
            if (ThreadCost.RenderTid != 0) renderSched = Of(ThreadCost.RenderTid);
        }
        var packs = f.Packs;
        if (World.FieldContents.Npcs(packs).Find(npc) == null) { GD.Print($"kill burst: SKIP npc {npc} is not in this data"); GetTree().Quit(0); return; }
        var effects = Under<World.RegionSkills>(f);
        var spec = ModelBuilder.SharedSpec(Settings.NifXml);
        layer = new Net.RemoteLayer(f, new ModelBuilder(spec, packs), -1)
        {
            ItemExists = static _ => true, InPlay = true, Viewer = () => player.GlobalPosition, OwnPlayer = () => player,
        };
        layer.Tracker.Profile = ProtocolProfile.Kms2525;
        layer.Tracker.Entered(Self);
        icons = packs.List("Resource/Image").Where(static n => n.StartsWith("item/", StringComparison.OrdinalIgnoreCase) && n.EndsWith(".png", StringComparison.OrdinalIgnoreCase)).Order().ToArray();
        drops = new Net.DropLayer(f, new ModelBuilder(spec, packs), Owner, static _ => true, static _ => false, d => icons.Length == 0 ? null : icons[d.ItemId * 37 % icons.Length])
        {
            PlayerPosition = () => At(0, 0),
            ActorPosition = id => id == Self ? At(0, 0) : layer.NpcPositionOf(id),
            SelfObjectId = static () => Self,
            Effects = () => effects,
            OwnerNpc = id => layer.NpcRowOf(id),
            NpcBoxCentre = id => layer.NpcBoxCentre(id),
            ObjectKind = id => layer.ObjectKind(id, Self),
            Sound = (path, kind, to) => FieldAudio.Instance?.PlaySoundEvent(path, kind, new Vector3(to.X, to.Z, -to.Y), player.GlobalPosition),
            Reached = (_, _, _) => carried++,
        };
        drops.ReadyEffects();
        if (Ms2.Formats.World.SkillTable.For(packs).MotionCount(skill, 1) == 0) { GD.Print($"kill burst: SKIP skill {skill} is not in this data"); GetTree().Quit(0); return; }
        f.EffectPreloader?.AddSkill(skill, 1, Ms2.Audio.SoundMusicEffectState.CasterMyPc);
        frameAt = Stopwatch.GetTimestamp();
        GD.Print($"kill burst: the field stands after {frames} frames, effects {(effects != null ? "yes" : "no")}, {icons.Length} icons");
    }

    System.Numerics.Vector3 At(float x, float y) => player.GlobalPosition is var g ? new(g.X + x, -g.Z + y, g.Y) : default;

    void Enter()
    {
        var events = layer.Tracker.Events;
        switch (part)
        {
            case Part.Come:
                for (int k = 0; k < mobs[size]; k++)
                {
                    float a = k * 2.399963f, r = Around * MathF.Sqrt((k + 0.5f) / mobs[size]);
                    var add = new FieldAddNpc { ObjectId = nextMob++, NpcId = npc, Position = At(r * MathF.Cos(a), r * MathF.Sin(a)), Level = 10 };
                    add.Stats[0].Health = add.Stats[1].Health = add.Stats[2].Health = Health;
                    events.Enqueue(new NpcAddedEvent(0, add));
                    alive.Add(add.ObjectId);
                }
                break;
            case Part.Kill:
                if (hits > 0)
                {
                    var d = new SkillDamage { Mode = 1, OwnerId = Self, SkillId = skill, Level = 1 };
                    foreach (int id in alive) d.Targets.Add(new HitTarget(id, Enumerable.Range(0, hits).Select(static _ => new Hit(0, Health)).ToArray(), default, default));
                    events.Enqueue(new SkillDamageEvent(0, d));
                }
                foreach (int id in alive)
                {
                    var from = layer.NpcPositionOf(id) ?? At(0, 0);
                    events.Enqueue(new NpcHpEvent(0, id, 0, Health));
                    events.Enqueue(new NpcRemovedEvent(0, id, true));
                    if (mesos) Drop(90000001 + id % 3, 10 + id % 50, 1, id, from);
                    if (items) Drop(20000001 + id % 24, 1, 1 + id % 6, id, from);
                }
                dead.AddRange(alive); alive.Clear();
                break;
            case Part.Gone:
                foreach (int id in dead) events.Enqueue(new NpcRemovedEvent(0, id, false));
                dead.Clear();
                foreach (int id in lying) drops.OnRemovePacket(id);      // none, unless the pick-up had no time
                lying.Clear();
                break;
        }
    }

    void Drop(int item, int amount, int rarity, int from, System.Numerics.Vector3 pos)
    {
        drops.Add(new FieldAddItem { ObjectId = nextDrop, ItemId = item, Amount = amount, Rarity = rarity, OwnerType = 2, SourceObjectId = from, Position = pos });
        lying.Add(nextDrop++);
    }

    void PickSome()
    {
        for (int n = 0; n < pickAFrame && lying.Count > 0; n++)
        {
            drops.OnPickupPacket(new FieldPickupItem { Picked = true, DropKnown = true, ObjectId = lying[^1], PickerId = Self, Meso = 10 });
            lying.RemoveAt(lying.Count - 1);
            picked++;
        }
    }

    long OnCore(FileStream of)
    {
        if (of == null) return 0;
        of.Position = 0;
        int n = of.Read(text, 0, text.Length);
        long v = 0;
        for (int i = 0; i < n && text[i] is >= (byte)'0' and <= (byte)'9'; i++) v = v * 10 + (text[i] - '0');
        return v;
    }

    static string Of(IEnumerable<double> values)
    {
        var v = values.Order().ToArray();
        int worst = Math.Max(1, v.Length / 100);
        return $"{v.Average(),6:0.00} {v[v.Length / 2],6:0.00} {v[^worst..].Average(),6:0.00} {v[^1],6:0.00}";
    }

    void Say()
    {
        GD.Print("kill burst: ms: average, median, worst 1 %, worst");
        foreach (bool first in new[] { true, false })
            foreach (var g in rows.Where(r => r.Round == 0 == first).GroupBy(static r => (r.Mobs, r.Part)))
            {
                var worst = g.MaxBy(static r => r.Main);
                GD.Print($"kill burst: {(first ? "first" : "later")} {g.Key.Mobs,3} {g.Key.Part,-5} {g.Count(),6} frames | wall {Of(g.Select(static r => r.Wall))} | main {Of(g.Select(static r => r.Main))} | render {Of(g.Select(static r => r.Render))}"
                    + $" | {g.Sum(static r => r.Bytes) / 1024.0 / g.Select(static r => r.Round).Distinct().Count(),8:0} KB a round, {g.Sum(static r => r.Collections)} gcs | worst main in frame {worst.Frame}, {worst.Bytes / 1024} KB");
            }
        foreach (var g in blocks.Where(b => b.Key.Round == 0 || b.Key.Round == rounds - 1).GroupBy(static b => (b.Key.Round, b.Key.Size)))
            GD.Print($"kill burst: blocks in round {g.Key.Round + 1} of {mobs[g.Key.Size],3}: {string.Join(", ", g.Select(static b => $"{b.Key.Part} {b.Value}"))}");
        GD.Print($"kill burst: {picked} drops picked up, {carried} reached the player, {drops.Count} lie, {drops.Skipped} skipped, {drops.NoModel} without a model");
        if (outFile != null)
            File.WriteAllLines(outFile, rows.Select(static r => string.Create(CultureInfo.InvariantCulture, $"{r.Round}\t{r.Mobs}\t{r.Part}\t{r.Frame}\t{r.Wall:0.000}\t{r.Main:0.000}\t{r.Render:0.000}\t{r.Bytes}\t{r.Collections}\t{r.From}"))
                .Prepend("round\tmobs\tpart\tframe\twall\tmain\trender\tbytes\tgcs\tfrom"));
        bool none = picked == 0 && pickAFrame > 0 && (mesos || items);
        if (none) GD.Print("kill burst: FAIL no monster dropped anything: the field or the monsters are not there");
        GetTree().Quit(none ? 2 : 0);
    }

    static T Under<T>(Node n) where T : Node
    {
        foreach (var c in n.GetChildren()) if ((c as T ?? Under<T>(c)) is { } found) return found;
        return null;
    }
}

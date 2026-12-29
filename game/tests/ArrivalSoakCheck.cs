using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2Godot.Net;
using V3 = System.Numerics.Vector3;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/arrival_soak.tscn, game data) of players who come and go for a long time (RemoteLayer.BodyWork, Leavers):
/// - three hundred who come and go within seconds, in short frames, at 30 frames a second and in the long frames of a slow machine: who
///   stays is shown soon, what waits does not grow, and nothing is left when they are gone;
/// - forty fields entered and left in the middle of an arrival: objects, nodes and memory stay where they were after the first twenty.
/// Quits with 0 when all hold, else 1. The user argument --part stream or fields runs one of them,
/// --quit MS quits the game that long into an arrival, --rate how many come each second, --whole 1 the bodies in one go (to compare).
/// </summary>
public partial class ArrivalSoakCheck : Node3D
{
    readonly List<string> fails = new();
    void Check(bool ok, string what) { if (!ok) fails.Add(what); }
    PackSet packs;
    int rate;
    readonly Dictionary<(int, int), List<EquipItem>> looks = new();

    public override async void _Ready()
    {
        bool poses = Settings.NativePlayerPoses;
        int fps = Engine.MaxFps;
        try
        {
            Settings.NativePlayerPoses = true;
            packs = PackSet.Shared(Settings.DataDir);
            var args = OS.GetCmdlineUserArgs();
            string part = Array.IndexOf(args, "--part") is >= 0 and var at && at + 1 < args.Length ? args[at + 1] : "";
            string Of(string name, string or) => Array.IndexOf(args, name) is >= 0 and var i && i + 1 < args.Length ? args[i + 1] : or;
            RemoteLayer.BodiesWhole = Of("--whole", "0") == "1";
            rate = int.Parse(Of("--rate", "30"), System.Globalization.CultureInfo.InvariantCulture);
            if (Of("--quit", "") is { Length: > 0 } after) { await QuitAt(int.Parse(after, System.Globalization.CultureInfo.InvariantCulture)); return; }
            if (part != "fields") { await Stream(0, 0); await Stream(30, 0); await Stream(0, 28); }
            if (part != "stream") await Fields();
        }
        catch (Exception e) { fails.Add(e.ToString()); }
        (Settings.NativePlayerPoses, Engine.MaxFps, RemoteLayer.BodiesWhole) = (poses, fps, false);
        foreach (var f in fails) GD.PrintErr("FAIL " + f);
        GD.Print(fails.Count == 0 ? "arrival soak: ALL OK" : $"arrival soak: {fails.Count} failed");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    async Task Frame() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

    RemoteLayer Layer(out FieldStub f, out ModelBuilder b)
    {
        b = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        f = new FieldStub(packs);
        AddChild(f);
        var preload = new EffectPreload(packs, b, f.ModelLease);
        typeof(Field).GetProperty("EffectPreloader", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(f, preload);
        f.AddChild(preload);
        var l = new RemoteLayer(f, b, 1) { ItemExists = _ => true };
        l.Tracker.Entered(1);
        l.Numbered = (_, _, _) => { };
        l.OwnPosition = () => V3.Zero;
        return l;
    }

    FieldAddUser User(int id)
    {
        int gender = id % 2, job = 10 * (1 + id % 11);
        if (!looks.TryGetValue((gender, job), out var look)) looks[(gender, job)] = look = Look.StarterLook.Build(packs, gender, job, new Dictionary<string, int>(), 0).Item1.ToList();
        var u = new FieldAddUser { ObjectId = id, Position = new V3(id % 40 * 150, id / 40 % 10 * 150, 0), User = new UserBlock { Name = "r" + id, CharacterId = 1000 + id, Gender = (byte)gender, Job = job, JobCode = job, Level = 50 } };
        u.Stats[0].Health = 100; u.Stats[2].Health = 100;
        foreach (var i in look) u.Equips.Add(new EquipItem { Id = i.Id, Slot = i.Slot, Uid = id * 100L + (int)i.Slot, Color = i.Color });
        return u;
    }

    static long Orphans() => (long)Performance.GetMonitor(Performance.Monitor.ObjectOrphanNodeCount);

    /// <summary><see cref="rate"/> players come each second, each stays one to three seconds; a frame has <paramref name="work"/> ms of other work.</summary>
    async Task Stream(int fps, int work)
    {
        Engine.MaxFps = fps;
        var l = Layer(out var stub, out var mb);
        await Frame();
        long orphans = Orphans();
        var leave = new Queue<(double At, int Id)>[3];
        for (int i = 0; i < 3; i++) leave[i] = new();
        var came = new Dictionary<int, double>();
        var waits = new List<double>();
        int next = 100, unseen = 0, most = 0, leavers = 0, frames = 0;
        double longest = 0, last = 0;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (next < 400 || leave.Any(static q => q.Count > 0))
        {
            double now = clock.Elapsed.TotalMilliseconds;
            for (; next - 100 < 300 && next - 100 < now * rate / 1000; next++)
            {
                l.Tracker.AddUser(new UserAddedEvent(0, User(next), false));
                came[next] = now;
                leave[next % 3].Enqueue((now + 1000 * (1 + next % 3), next));
            }
            foreach (var q in leave)
                while (q.TryPeek(out var g) && g.At <= now) { q.Dequeue(); if (came.Remove(g.Id)) unseen++; l.Tracker.Events.Enqueue(new UserRemovedEvent(0, g.Id)); }
            for (ulong until = Time.GetTicksUsec() + (ulong)work * 1000; Time.GetTicksUsec() < until;) System.Threading.Thread.SpinWait(200);
            await Frame();
            frames++;
            now = clock.Elapsed.TotalMilliseconds;
            longest = Math.Max(longest, now - last); last = now;
            foreach (int id in came.Keys.ToList()) if (l.HasUser(id)) { waits.Add(now - came[id]); came.Remove(id); }
            most = Math.Max(most, l.HeldUsers); leavers = Math.Max(leavers, l.Leavers);
        }
        for (int i = 0; i < 120; i++) await Frame();
        waits.Sort();
        string how = $"{(fps == 0 ? "no limit" : fps + " FPS")}, {work} ms of other work";
        GD.Print($"arrival soak: {how}, {rate} a second{(RemoteLayer.BodiesWhole ? ", whole" : "")}: {frames} frames, longest {longest:0} ms; {waits.Count} of {next - 100} shown, median {waits[waits.Count / 2]:0} ms, 95 % {waits[waits.Count * 95 / 100]:0} ms, longest {waits[^1]:0} ms; {unseen} left before; at most {most} waiting, {leavers} bodies to delete");
        Check(next == 400 && waits.Count > 240, $"{how}: {waits.Count} of {next - 100} players were shown before they left");
        Check(waits[waits.Count * 95 / 100] < 1600, $"{how}: one of twenty waits {waits[waits.Count * 95 / 100]:0} ms for its body");
        Check(l.HeldUsers == 0 && l.Leavers == 0 && mb.StagedCount == 0 && Orphans() <= orphans, $"{how}: left behind {l.HeldUsers} players, {l.Leavers} bodies, {mb.StagedCount} pixels, {Orphans() - orphans} nodes");
        stub.QueueFree();
        Engine.MaxFps = 0;
        for (int i = 0; i < 10; i++) await Frame();
    }

    /// <summary>The game is quit in the middle of an arrival, nothing cleaned up before: the run that asked looks at the exit code and at
    /// how long it took.</summary>
    async Task QuitAt(int ms)
    {
        var l = Layer(out _, out _);
        await Frame();
        ulong from = Time.GetTicksMsec();
        for (int i = 0; Time.GetTicksMsec() - from < (ulong)ms; i++)
        {
            if (i < 60) l.Tracker.AddUser(new UserAddedEvent(0, User(2000 + i), false));
            if (i >= 20 && i < 60) l.Tracker.Events.Enqueue(new UserRemovedEvent(0, 1980 + i));
            await Frame();
        }
        GD.Print($"arrival soak: quit {ms} ms into an arrival, {l.HeldUsers} players waiting, {l.Leavers} bodies to delete");
        GetTree().Quit();
    }

    async Task Fields()
    {
        (double Objects, double Nodes, double Static, double Managed) Now()
        {
            for (int i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
            return (Performance.GetMonitor(Performance.Monitor.ObjectCount), Performance.GetMonitor(Performance.Monitor.ObjectNodeCount) + Orphans(),
                Performance.GetMonitor(Performance.Monitor.MemoryStatic) / 1048576, GC.GetTotalMemory(true) / 1048576.0);
        }
        (double Objects, double Nodes, double Static, double Managed) early = default, now = default;
        for (int n = 1; n <= 40; n++)
        {
            var l = Layer(out var stub, out _);
            for (int i = 0; i < 33; i++) l.Tracker.AddUser(new UserAddedEvent(0, User(1000 + i), false));
            // the later the field, the further the arrival has come when it is left
            for (ulong until = Time.GetTicksMsec() + (ulong)(100 + n % 10 * 60); Time.GetTicksMsec() < until;) await Frame();
            l.Tracker.Events.Enqueue(new UserRemovedEvent(0, 1000)); l.Tracker.Events.Enqueue(new UserRemovedEvent(0, 1001));
            await Frame();
            stub.QueueFree();
            for (ulong until = Time.GetTicksMsec() + 300; Time.GetTicksMsec() < until;) await Frame();
            if (n % 10 != 0) continue;
            await Frame();
            now = Now();
            await Frame();
            now = Now();
            GD.Print($"arrival soak: after {n} fields {now.Objects} objects, {now.Nodes} nodes, {now.Static:0.0} MB of the engine's, {now.Managed:0.0} MB managed");
            if (n == 20) early = now;   // the shared caches are full by then
        }
        Check(now.Nodes <= early.Nodes, $"twenty more fields left {now.Nodes - early.Nodes} nodes");
        Check(now.Objects <= early.Objects * 1.03 + 50, $"twenty more fields left {now.Objects - early.Objects} objects");
        Check(now.Static <= early.Static * 1.05 + 4 && now.Managed <= early.Managed * 1.1 + 4, $"twenty more fields left {now.Static - early.Static:0.0} MB of the engine's and {now.Managed - early.Managed:0.0} MB managed");
    }
}

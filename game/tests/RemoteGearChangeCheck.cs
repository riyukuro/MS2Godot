using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2Godot.Net;
using V3 = System.Numerics.Vector3;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/remote_gear_change.tscn) of a gear change in view (RemoteLayer.GearChange, LiveSession.OwnGear):
/// - a shown player puts on a weapon whose model is not here: its lists change with the packet, it is drawn in the old look until the
///   workers are done, and the change reads no item row, no model and decodes no texture on the main thread (the shape before reads them there);
/// - it draws what the change without the wait draws; a put-off is there with its packet;
/// - its moves run meanwhile, a cast and what follows it wait and run after the change;
/// - a second change before the first is drawn ends in the second's look, and change upon change holds no body longer than one may;
///   a player who leaves first is gone;
/// - the own body follows the same way, its portrait's event with it, and wears a change still being read when it casts;
/// - the own change does not queue behind other work in the thread pool.
/// MS2_GEAR_CHANGE_NOW=1 runs it without the wait (the shape before): it fails. Quits with 0 when all hold, else 1.
/// </summary>
public partial class RemoteGearChangeCheck : Node3D
{
    readonly List<string> fails = new();
    void Check(bool ok, string what) { if (!ok) fails.Add(what); }
    PackSet packs;
    ModelBuilder mb, plainMb;
    RemoteLayer layer, plain;
    bool now;

    public override async void _Ready()
    {
        now = System.Environment.GetEnvironmentVariable("MS2_GEAR_CHANGE_NOW") == "1";
        bool poses = Settings.NativePlayerPoses, off = RemoteLayer.GearPrepOff;
        try { await Run(); if (!now) await Endless(); await Own(); }
        catch (Exception e) { fails.Add(e.ToString()); }
        (Settings.NativePlayerPoses, RemoteLayer.GearPrepOff, RemoteLayer.GearPrepPaused) = (poses, off, false);
        foreach (var f in fails) GD.PrintErr("FAIL " + f);
        GD.Print(fails.Count == 0 ? "remote gear change: ALL OK" : $"remote gear change: {fails.Count} failed");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    RemoteLayer Layer(out ModelBuilder b)
    {
        b = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var f = new FieldStub(packs);
        AddChild(f);
        var l = new RemoteLayer(f, b, 1) { ItemExists = _ => true };
        l.Tracker.Entered(1);
        l.Numbered = (_, _, _) => { };
        l.OwnPosition = () => V3.Zero;
        return l;
    }

    async System.Threading.Tasks.Task Frame() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

    async System.Threading.Tasks.Task Settle(RemoteLayer l)
    {
        ulong until = Time.GetTicksMsec() + 20000;
        while ((!l.Tracker.Events.IsEmpty || l.HeldUsers > 0 || l.HeldGearChanges > 0) && Time.GetTicksMsec() < until) await Frame();
        Check(l.HeldUsers == 0 && l.HeldGearChanges == 0, $"after 20 s {l.HeldUsers} players and {l.HeldGearChanges} changes are still held");
        await Frame();
    }

    List<EquipItem> Starter(int job, long uid)
    {
        var (items, _) = Look.StarterLook.Build(packs, 1, job, new Dictionary<string, int>(), 0);
        for (int i = 0; i < items.Count; i++) items[i].Uid = uid + i;
        return items;
    }

    FieldAddUser User(int id)
    {
        var u = new FieldAddUser { ObjectId = id, Position = new V3(id * 300, 0, 0), User = new UserBlock { Name = "r" + id, CharacterId = 1000 + id, Gender = 1, Job = 10 } };
        u.Stats[0].Health = 100; u.Stats[2].Health = 100;
        u.Equips.AddRange(Starter(10, id * 100));
        return u;
    }

    EquipItem Weapon(int job, long uid)
    {
        var w = Starter(job, uid).First(i => i.Slot == EquipSlot.RH);
        w.Uid = uid;
        return w;
    }

    /// <summary>A face item of the data whose emotion group nobody read yet.</summary>
    EquipItem NewFace()
    {
        for (int id = 10300001; id < 10301000; id++)
        {
            if (Look.FaceTexture.HasItemGroup(packs, id) || !packs.Exists("Xml", $"emotion/item/{id:D8}.xml")) continue;
            return new EquipItem { Id = id, Slot = EquipSlot.FA, Uid = 7100, Rarity = 1 };
        }
        return null;
    }

    static int Built(RemoteLayer l, int id, EquipSlot slot)
    {
        var equip = (EquipApplier)typeof(RemoteLayer).GetField("equip", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(l);
        return l.NodeOf(id) is { } root && root.FindChildren("*", "Node3D", true, false).Prepend(root).OfType<Node3D>()
            .Select(n => equip.BuiltItem(n, slot)).FirstOrDefault(i => i != 0) is var got ? got : 0;
    }

    static bool PutOn(RemoteLayer l, int id, EquipItem item) => l.PutOn(new ItemPutOn(id, 0, item), _ => 0);

    static int Decodes(ModelBuilder b)
    {
        int n = b.DecodedKeys.Count(k => k.Contains("/item", StringComparison.OrdinalIgnoreCase));
        b.DecodedKeys = null;
        return n;
    }

    async System.Threading.Tasks.Task Run()
    {
        Settings.NativePlayerPoses = false;
        packs = PackSet.Shared(Settings.DataDir);
        layer = Layer(out mb);
        plain = Layer(out plainMb);
        await Frame();
        RemoteLayer.GearPrepOff = false;
        layer.Tracker.AddUser(new UserAddedEvent(0, User(20), false));
        await Settle(layer);
        RemoteLayer.GearPrepOff = true;
        plain.Tracker.AddUser(new UserAddedEvent(0, User(20), false));
        await Settle(plain);
        RemoteLayer.GearPrepOff = now;
        int first = Built(layer, 20, EquipSlot.RH);
        Check(first != 0, "player 20 came without its weapon");

        // a weapon nobody wore yet, with a move, a cast and a move behind the cast
        var w = Weapon(20, 7001);
        int reads = EquipApplier.GearMainReads, tables = EquipApplier.TableMainReads, off = EquipApplier.GearReadOff, held = RemoteLayer.GearChangesHeld;
        mb.DecodedKeys = new();
        RemoteLayer.GearPrepPaused = true;
        Check(PutOn(layer, 20, w), $"the put-on of {w.Id} was not taken");
        Check(layer.EquipOf(20, 7001).Equip != null, "the put-on item is not in the player's list at once");
        Check(Built(layer, 20, EquipSlot.RH) == first, "the old look is not kept until the new model is read");
        int casts = layer.CastsPlayed + layer.CastsCancelled;
        void Move(int x) => layer.Tracker.Events.Enqueue(new UserMovedEvent(0, 20, false, new V3(x, 0, 0), 0, new StateSync { State = 1, Position = new Vector3S((short)x, 0, 0), SyncNumber = x }));
        Move(6030);
        await Frame(); await Frame();
        int moved = Pending(20);
        layer.Tracker.Events.Enqueue(new SkillCancelledEvent(0, 20, 1));
        Move(6060);
        await Frame(); await Frame();
        int waiting = Pending(20);
        Check(moved == 0, $"a move waited for the gear ({moved})");
        Check(waiting == 2, $"{waiting} events wait behind the cast's, 2 expected");
        RemoteLayer.GearPrepPaused = false;
        await Settle(layer);
        reads = EquipApplier.GearMainReads - reads; tables = EquipApplier.TableMainReads - tables; off = EquipApplier.GearReadOff - off;
        int decodes = Decodes(mb);
        GD.Print($"remote gear change: {first} -> {w.Id}: held {RemoteLayer.GearChangesHeld - held}, workers read {off} models; main thread {tables} item tables, {reads} models, {decodes} textures");
        Check(Built(layer, 20, EquipSlot.RH) == w.Id, $"player 20 wears {Built(layer, 20, EquipSlot.RH)}, {w.Id} expected");
        Check(reads == 0 && decodes == 0, $"the change read {reads} models and decoded {decodes} textures on the main thread (0 expected)");
        Check(tables == 0, $"the change read {tables} files of the item tables on the main thread (0 expected)");
        Check(off > 0, "the workers read no model of the change");
        Check(mb.StagedCount == 0, $"{mb.StagedCount} worker pixels left staged");
        RemoteLayer.GearPrepOff = true;
        PutOn(plain, 20, Weapon(20, 7001));
        await Frame(); await Frame();
        RemoteLayer.GearPrepOff = now;
        // the face is not compared: it blinks, each player at its own time
        List<string> Meshes(RemoteLayer l) => RemoteGearPrepCheck.Drawn(l.NodeOf(20)).Where(m => !m.Contains("_FA ")).ToList();
        var x = Meshes(layer); var y = Meshes(plain);
        Check(x.Count > 0 && x.SequenceEqual(y), $"the change draws other meshes than without the wait: {x.Count} and {y.Count}\n  {string.Join("\n  ", x.Except(y).Take(4))}\n  {string.Join("\n  ", y.Except(x).Take(4))}");

        // taken off: at once
        Check(layer.PutOff(new ItemPutOff(20, 7001), _ => 0) && layer.HeldGearChanges == 0 && Built(layer, 20, EquipSlot.RH) == 0, "a put-off waited");

        // with no time in a frame but for one piece: the new weapon's meshes come one a frame, and it is put on once all are here
        if (!now)
        {
            double was = RemoteLayer.DressMs;
            RemoteLayer.DressMs = 0;
            PutOn(layer, 20, Weapon(50, 7004));
            int most = 0, before = RemoteLayer.BodySteps, from = before, half = 0;
            for (int i = 0; i < 2000 && layer.HeldGearChanges > 0; i++)
            {
                await Frame();
                most = Math.Max(most, RemoteLayer.BodySteps - before); before = RemoteLayer.BodySteps;
                if (layer.HeldGearChanges > 0 && Built(layer, 20, EquipSlot.RH) != 0) half++;
            }
            RemoteLayer.DressMs = was;
            GD.Print($"remote gear change: a new weapon in {before - from} pieces, at most {most} a frame");
            Check(most == 1 && half == 0 && layer.HeldGearChanges == 0, $"a new weapon made {most} pieces in a frame (1 expected), was seen {half} frames before it was whole");
            Check(mb.StagedCount == 0, $"{mb.StagedCount} worker pixels left staged after the pieces");
            layer.PutOff(new ItemPutOff(20, 7004), _ => 0);
        }

        // two changes, the second before the first is drawn
        RemoteLayer.GearPrepPaused = true;
        var a = Weapon(30, 7002); var b = Weapon(40, 7003);
        PutOn(layer, 20, a); await Frame(); PutOn(layer, 20, b);
        Check(now || layer.HeldGearChanges == 1, $"{layer.HeldGearChanges} changes held for one player");
        RemoteLayer.GearPrepPaused = false;
        await Settle(layer);
        Check(Built(layer, 20, EquipSlot.RH) == b.Id, $"after two changes the player wears {Built(layer, 20, EquipSlot.RH)}, {b.Id} expected");

        // change upon change while nothing is read: each looks for more, but the wait is counted from the first
        if (!now)
        {
            RemoteLayer.GearPrepPaused = true;
            ulong from = Time.GetTicksMsec();
            int k = 0, before = Built(layer, 20, EquipSlot.RH);
            while (Built(layer, 20, EquipSlot.RH) == before && Time.GetTicksMsec() - from < 2 * RemoteLayer.GearHoldMs)
            {
                PutOn(layer, 20, Weapon(k % 2 == 0 ? 30 : 60, 7100 + k)); k++;
                for (ulong next = Time.GetTicksMsec() + 1000; Time.GetTicksMsec() < next;) await Frame();
            }
            ulong took = Time.GetTicksMsec() - from;
            GD.Print($"remote gear change: {k} changes in a row, the first one drawn after {took} ms");
            Check(took < RemoteLayer.GearHoldMs + 2000, $"{k} changes in a row held the old look for {took} ms");
            RemoteLayer.GearPrepPaused = false;
            await Settle(layer);
        }

        // gone before it is drawn
        RemoteLayer.GearPrepPaused = true;
        PutOn(layer, 20, Weapon(50, 7004));
        layer.Tracker.Events.Enqueue(new UserRemovedEvent(0, 20));
        await Frame(); await Frame();
        RemoteLayer.GearPrepPaused = false;
        await Settle(layer);
        Check(!layer.HasUser(20), "the player who left is still here");

        int Pending(int id)
        {
            var held = (System.Collections.IDictionary)typeof(RemoteLayer).GetField("heldGear", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(layer);
            var h = held![id];
            return h == null ? -1 : (h.GetType().GetField("Pending")!.GetValue(h) as System.Collections.ICollection)?.Count ?? 0;
        }
    }

    /// <summary>Players come without an end and take every frame's time: a new weapon and a mount of one who is here still come.</summary>
    async System.Threading.Tasks.Task Endless()
    {
        double was = RemoteLayer.DressMs;
        layer.Tracker.AddUser(new UserAddedEvent(0, User(30), false));
        await Settle(layer);
        RemoteLayer.DressMs = 0;
        int next = 100, gone = 100;
        async System.Threading.Tasks.Task<double> Wait(Func<bool> until)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!until() && clock.ElapsedMilliseconds < 6000)
            {
                // eight on their way: sent and not shown
                while (next - gone < 8) layer.Tracker.AddUser(new UserAddedEvent(0, User(next++), false));
                while (gone < next && layer.HasUser(gone)) layer.Tracker.Events.Enqueue(new UserRemovedEvent(0, gone++));
                await Frame();
            }
            return clock.Elapsed.TotalMilliseconds;
        }
        await Wait(() => gone > 104);
        var w = Weapon(90, 7200);
        PutOn(layer, 30, w);
        Check(layer.HeldGearChanges == 1, "the new weapon behind the crowd is not held");
        double gear = await Wait(() => layer.HeldGearChanges == 0);
        Check(gear < 4000 && Built(layer, 30, EquipSlot.RH) == w.Id, $"behind players who come without an end a new weapon came after {gear:0} ms");
        int rideId = packs.List("Xml").Where(static e => e.StartsWith("riding/", StringComparison.Ordinal) && e.EndsWith(".xml", StringComparison.Ordinal))
            .Select(static e => int.TryParse(System.IO.Path.GetFileNameWithoutExtension(e), out int id) ? id : 0).Where(static id => id > 0).Order().FirstOrDefault();
        layer.Tracker.Events.Enqueue(new UserBattleEvent(0, 30, 0));
        layer.OnRide(new ResponseRide(0, 30, new RideOnAction(0, rideId, 5030, false, 0, 0, 0, 0), null, 0, 0, 0, 0, false));
        Check(layer.HeldRides == 1, $"mount {rideId} behind the crowd is not held");
        double ride = await Wait(() => layer.HeldRides == 0);
        Check(ride < 4000, $"behind players who come without an end a mount came after {ride:0} ms");
        GD.Print($"remote gear change: behind {next - 100} players who came without an end a weapon came after {gear:0} ms, mount {rideId} after {ride:0} ms");
        RemoteLayer.DressMs = was;
        await Settle(layer);
        while (gone < next) layer.Tracker.Events.Enqueue(new UserRemovedEvent(0, gone++));
        await Settle(layer);
    }

    async System.Threading.Tasks.Task Own()
    {
        const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var (visual, anim, _, bodyDir) = Look.PlayerLook.Build(builder, packs);
        var pc = Player.Create(visual, anim, new Movement.NxController.FaceGrids());
        pc.Gender = bodyDir == "male" ? 0 : 1;
        AddChild(pc);
        pc.SetProcess(false); pc.SetPhysicsProcess(false);
        var live = new LiveSession();
        try
        {
            typeof(LiveSession).GetField("player", Any)!.SetValue(live, pc);
            live.Me.User = new UserBlock { Name = "own", CharacterId = 1, Gender = (byte)pc.Gender, Job = 10 };
            var worn = Look.PlayerLook.OfflineWorn.ToList();
            live.Me.Equips = worn;
            int changed = 0;
            live.OwnLookChanged += () => changed++;
            var redress = typeof(LiveSession).GetMethod("RedressOwn", Any)!;
            var take = typeof(LiveSession).GetMethod("TakeOwnGear", Any)!;
            var prep = typeof(LiveSession).GetField("ownGearPrep", Any)!;
            var w = Weapon(60, 7005);
            int first = Look.PlayerLook.BuiltItem(pc, EquipSlot.RH);
            live.Me.Equips = worn.Where(i => i.Slot != EquipSlot.RH).Append(w).ToList();
            int reads = EquipApplier.GearMainReads;
            RemoteLayer.GearPrepPaused = !now;   // or a quick worker is done before the look at the held change
            redress.Invoke(live, new object[] { null });
            Check(Look.PlayerLook.BuiltItem(pc, EquipSlot.RH) == first && changed == 0, "the own body changed before its model was read");
            RemoteLayer.GearPrepPaused = false;
            ulong until = Time.GetTicksMsec() + 20000;
            while (prep.GetValue(live) != null && Time.GetTicksMsec() < until) { await Frame(); if (prep.GetValue(live) != null) take.Invoke(live, null); }
            reads = EquipApplier.GearMainReads - reads;
            GD.Print($"remote gear change: own {first} -> {w.Id}: main thread {reads} models, look event {changed}");
            Check(Look.PlayerLook.BuiltItem(pc, EquipSlot.RH) == w.Id && changed == 1, $"the own body wears {Look.PlayerLook.BuiltItem(pc, EquipSlot.RH)}, {w.Id} expected; {changed} look events, 1 expected");
            Check(reads == 0, $"the own change read {reads} models on the main thread (0 expected)");
            // a new face: its emotion group is read by the workers too
            var face = NewFace();
            pc.SetFace(Look.FaceTexture.For(visual, builder, packs, pc.Gender));
            worn = worn.Where(i => i.Slot != EquipSlot.FA).Append(face).ToList();
            live.Me.Equips = worn.Where(i => i.Slot != EquipSlot.RH).Append(w).ToList();
            Check(!Look.FaceTexture.HasItemGroup(packs, face.Id), $"the emotions of {face.Id} were read before anyone wore it");
            int groups = Look.FaceTexture.GroupMainReads, tables = EquipApplier.TableMainReads;
            redress.Invoke(live, new object[] { null });
            until = Time.GetTicksMsec() + 20000;
            while (prep.GetValue(live) != null && Time.GetTicksMsec() < until) { await Frame(); if (prep.GetValue(live) != null) take.Invoke(live, null); }
            groups = Look.FaceTexture.GroupMainReads - groups; tables = EquipApplier.TableMainReads - tables;
            GD.Print($"remote gear change: own face {face.Id}: main thread {groups} emotion groups, {tables} item tables, look event {changed}");
            Check(Look.PlayerLook.BuiltItem(pc, EquipSlot.FA) == face.Id && Look.FaceTexture.HasItemGroup(packs, face.Id), $"the own body wears the face {Look.PlayerLook.BuiltItem(pc, EquipSlot.FA)}, {face.Id} expected");
            Check(groups == 0 && tables == 0, $"the own face change read {groups} emotion groups and {tables} item tables on the main thread (0 expected)");
            changed = 1;
            // every thread of the pool is taken and more work is queued (a crowd comes into view): the own change still comes
            if (!now)
            {
                w = Weapon(80, 7007);
                using var free = new System.Threading.ManualResetEventSlim();
                var busy = Enumerable.Range(0, 1000).Select(_ => System.Threading.Tasks.Task.Run(() => free.Wait())).ToArray();
                try
                {
                    live.Me.Equips = worn.Where(i => i.Slot != EquipSlot.RH).Append(w).ToList();
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    int frames = 0;
                    RemoteLayer.GearPrepPaused = true;
                    redress.Invoke(live, new object[] { null });
                    Check(prep.GetValue(live) != null, $"the weapon {w.Id} was here already: the busy pool is not tried");
                    RemoteLayer.GearPrepPaused = false;
                    for (; prep.GetValue(live) != null && clock.ElapsedMilliseconds < 5000; frames++) { await Frame(); if (prep.GetValue(live) != null) take.Invoke(live, null); }
                    GD.Print($"remote gear change: own {w.Id} with the pool busy: after {frames} frames, {clock.ElapsedMilliseconds} ms");
                    Check(prep.GetValue(live) == null && Look.PlayerLook.BuiltItem(pc, EquipSlot.RH) == w.Id, $"with the pool busy the own change is not there after {clock.ElapsedMilliseconds} ms");
                }
                finally { free.Set(); }
                await System.Threading.Tasks.Task.WhenAll(busy);
                until = Time.GetTicksMsec() + 20000;
                while (prep.GetValue(live) != null && Time.GetTicksMsec() < until) { await Frame(); if (prep.GetValue(live) != null) take.Invoke(live, null); }
                changed = 1;
            }
            // a cast while a change is read: worn before the cast's weapon effects are made
            if (!now)
            {
                RemoteLayer.GearPrepPaused = true;
                var c = Weapon(40, 7006);
                live.Me.Equips = worn.Where(i => i.Slot != EquipSlot.RH).Append(c).ToList();
                redress.Invoke(live, new object[] { null });
                Check(prep.GetValue(live) != null && Look.PlayerLook.BuiltItem(pc, EquipSlot.RH) == w.Id, "the second own change is not held");
                live.WearForCast();
                Check(prep.GetValue(live) == null && Look.PlayerLook.BuiltItem(pc, EquipSlot.RH) == c.Id && changed == 2, $"an own cast is made with {Look.PlayerLook.BuiltItem(pc, EquipSlot.RH)} in the hand, {c.Id} expected");
                RemoteLayer.GearPrepPaused = false;
                changed = 1;
            }
            // taken off: at once
            live.Me.Equips = worn.Where(i => i.Slot != EquipSlot.RH).ToList();
            redress.Invoke(live, new object[] { null });
            Check(prep.GetValue(live) == null && Look.PlayerLook.BuiltItem(pc, EquipSlot.RH) == 0 && changed == 2, "the own put-off waited");
        }
        finally { live.Free(); pc.QueueFree(); }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2Godot.Net;
using V3 = System.Numerics.Vector3;

namespace Ms2Godot.Tests;

/// <summary>
/// The bodies of players who arrive are made in pieces off screen (RemoteLayer.BodyWork). With no time in a frame but for one piece:
/// - ten who arrive together get one piece a frame, each is shown whole (the same meshes as a dress in one go), who fights first,
///   then the nearest; the name, the place and the packets of one who waits are there from its packet on;
/// - one who leaves with half a body leaves no node, no pixels and no work behind; so does the layer when it goes;
/// - one sent again in other gear, or changed, with half a body is shown once, in the newest gear;
/// - one named by a packet is shown at once, whole; behind a loading cover all are;
/// - with little room for pixels a crowd's decodes wait for the dresses before, and all come;
/// - with time enough one who comes alone is shown in the frame its files are there.
/// </summary>
public partial class RemoteGearPrepCheck
{
    static long Orphans() => (long)Performance.GetMonitor(Performance.Monitor.ObjectOrphanNodeCount);

    /// <summary>Frames until <paramref name="until"/>, at most <paramref name="max"/>; whether it came.</summary>
    async System.Threading.Tasks.Task<bool> Until(Func<bool> until, int max = 3000)
    {
        for (int i = 0; i < max && !until(); i++) await Frame();
        return until();
    }

    /// <summary>The most pixels that wait for a dress while ten arrive, with room for <paramref name="most"/> bytes.</summary>
    async System.Threading.Tasks.Task<long> Pixels(int first, long most)
    {
        NifCache.Clear();
        long was = EquipApplier.PixelsMost;
        var l = Layer(out var stub, out var b);
        try
        {
            (EquipApplier.PixelsMost, EquipApplier.PixelsPeak) = (most, 0);
            for (int i = 0; i < 10; i++) l.Tracker.AddUser(new UserAddedEvent(0, User(first + i, i % 2, 10 * (1 + i % 8)), false));
            Check(await Until(() => l.HeldUsers == 0 && l.HasUser(first + 9)), $"room for {most} bytes of pixels: {l.HeldUsers} players never came");
            Check(b.StagedCount == 0, $"room for {most} bytes of pixels: {b.StagedCount} left staged");
            return EquipApplier.PixelsPeak;
        }
        finally { EquipApplier.PixelsMost = was; stub.QueueFree(); await Frame(); }
    }

    /// <summary>A crowd's pixels are bounded: with room for none, one player's at a time.</summary>
    async System.Threading.Tasks.Task PixelRoom()
    {
        long all = await Pixels(500, long.MaxValue), one = await Pixels(520, 1);
        GD.Print($"remote gear prep: {all >> 10} KB of pixels wait for ten players, {one >> 10} KB with room for one player's");
        Check(one > 0 && one * 2 < all, $"{one} bytes of pixels waited with room for one player's, {all} without a limit");
    }

    /// <summary>In a frame whose time for preps is spent one more is begun, the others in the frames after; all come.</summary>
    async System.Threading.Tasks.Task PrepShare()
    {
        NifCache.Clear();
        double was = RemoteLayer.PrepMs;
        var l = Layer(out var stub, out _);
        try
        {
            RemoteLayer.PrepMs = 0;
            await Frame();
            int off = RemoteLayer.PrepsPutOff;
            for (int i = 0; i < 10; i++) l.Tracker.AddUser(new UserAddedEvent(0, User(540 + i, i % 2, 10 * (1 + i % 8)), false));
            off = RemoteLayer.PrepsPutOff - off;
            Check(off == 9, $"a frame without time for preps left {off} of ten to the next (9 expected)");
            Check(await Until(() => l.HeldUsers == 0 && l.HasUser(549)), $"no time for preps: {l.HeldUsers} players never came");
        }
        finally { RemoteLayer.PrepMs = was; stub.QueueFree(); await Frame(); }
    }

    /// <summary>Ten players leave in one frame: gone and unseen at once, their bodies deleted one a frame where a frame has no time.</summary>
    async System.Threading.Tasks.Task Leave()
    {
        double was = RemoteLayer.DressMs;
        var l = Layer(out var stub, out _);
        try
        {
            await Frame();
            long orphans = Orphans();
            for (int i = 0; i < 10; i++) l.Tracker.AddUser(new UserAddedEvent(0, User(560 + i, i % 2, 10 * (1 + i % 8)), false));
            Check(await Until(() => l.HeldUsers == 0 && l.HasUser(569)), "ten players to leave were not shown");
            await Settle(l);
            var bodies = Enumerable.Range(560, 10).Select(i => (CharacterBody3D)l.NodeOf(i)).ToList();
            int Here() => bodies.Count(static x => IsInstanceValid(x) && !x.IsQueuedForDeletion());
            RemoteLayer.DressMs = 0;
            for (int i = 0; i < 10; i++) l.Tracker.Events.Enqueue(new UserRemovedEvent(0, 560 + i));
            // one of them comes back before its old body is deleted
            l.Tracker.AddUser(new UserAddedEvent(0, User(569, 1, 20), false));
            await Until(() => !l.HasUser(560));
            int left = Here();
            Check(left is 8 or 9, $"{left} of ten bodies left after the frame they left in (8 or 9 expected)");
            Check(bodies.Where(IsInstanceValid).All(static x => !x.IsVisibleInTree() && x.CollisionLayer == 0 && !x.CanProcess()), "the body of a player who left is seen, met or moved");
            for (int f = 1; f < 12; f++) { int before = Here(); await Frame(); Check(before - Here() <= 1, $"{before - Here()} bodies deleted in a frame without time"); }
            Check(Here() == 0 && l.Leavers == 0, $"{Here()} bodies of players who left stay");
            Check(await Until(() => l.HasUser(569)), "the player who came back was not shown");
            // the field goes before a body is deleted
            l.Tracker.Events.Enqueue(new UserRemovedEvent(0, 569));
            await Until(() => !l.HasUser(569));
            stub.QueueFree();
            for (int i = 0; i < 10; i++) await Frame();
            Check(Orphans() <= orphans, $"players who left leave {Orphans() - orphans} nodes");
        }
        finally { RemoteLayer.DressMs = was; if (IsInstanceValid(stub)) stub.QueueFree(); await Frame(); }
    }

    async System.Threading.Tasks.Task Turns(bool native)
    {
        Settings.NativePlayerPoses = native;
        string form = native ? "poses in the engine" : "poses in C#";
        NifCache.Clear();
        double was = RemoteLayer.DressMs;
        var l = Layer(out var stub, out var b);
        l.Viewer = () => Vector3.Zero;
        // the control dresses in one go: its frames have no limit
        var whole = Layer(out var wholeStub, out _);
        var applier = (EquipApplier)typeof(RemoteLayer).GetField("equip", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(l);
        string differs = null;
        bool Same(int id)
        {
            var x = Drawn(l.NodeOf(id)).Where(NoFace).Select(NoPose).ToList(); var y = Drawn(whole.NodeOf(id)).Where(NoFace).Select(NoPose).ToList();
            if (x.Count > 0 && x.SequenceEqual(y)) return true;
            differs ??= $"player {id}: {x.Count} and {y.Count} meshes, {x.Except(y).FirstOrDefault()} / {y.Except(x).FirstOrDefault()}";
            return false;
        }
        try
        {
            RemoteLayer.DressMs = double.PositiveInfinity;
            int first = native ? 400 : 300;
            // the last sent is the nearest; the first sent, the farthest, fights
            var burst = Enumerable.Range(0, 10).Select(i => User(first + 9 - i, i % 2, 10 * (1 + i % 8))).ToList();
            foreach (var u in burst) whole.Tracker.AddUser(new UserAddedEvent(0, u, false));
            await Until(() => whole.HasUser(first));
            // the pose table of a body the engine poses comes in a frame after its first, dressed in pieces or not
            Check(!Drawn(whole.NodeOf(first)).Exists(static m => m.Contains(" bake_tex=")), $"{form}: a body dressed in one go is posed in its first frame, the comparison below hides that");
            await Settle(whole);
            RemoteLayer.DressMs = 0;
            burst[0].InBattle = true;
            int turns0 = RemoteLayer.Turns.Count;
            // their files are here before the first one is looked at, so that the order is theirs and not the workers'
            RemoteLayer.GearPrepPaused = true;
            foreach (var u in burst) l.Tracker.AddUser(new UserAddedEvent(0, u, false));
            await Frame();
            Check(burst.TrueForAll(u => l.HasUserOrHeld(u.ObjectId) && l.PositionOf(u.ObjectId) == u.Position && l.AwaitsDress(u.User.Name)), $"{form}: a player who waits for its body is not known by name and place");
            l.Tracker.Events.Enqueue(new UserMovedEvent(0, burst[^1].ObjectId, false, new V3(50, 0, 0), 0, new StateSync { State = 1, Position = new Vector3S(50, 0, 0), SyncNumber = 1 }));
            l.Tracker.Events.Enqueue(new UserBattleEvent(0, burst[^1].ObjectId, 1));
            await Until(() => burst.TrueForAll(u => l.FilesHere(u.ObjectId)));
            await Frame();
            RemoteLayer.GearPrepPaused = false;
            var order = new List<int>();
            int most = 0, mostSteps = 0, bare = 0;
            for (int i = 0; i < 3000 && order.Count < burst.Count; i++)
            {
                int steps = RemoteLayer.BodySteps, before = order.Count;
                await Frame();
                mostSteps = Math.Max(mostSteps, RemoteLayer.BodySteps - steps);
                foreach (var u in burst) if (!order.Contains(u.ObjectId) && l.HasUser(u.ObjectId)) { order.Add(u.ObjectId); if (!Same(u.ObjectId)) bare++; }
                most = Math.Max(most, order.Count - before);
            }
            GD.Print($"remote gear prep: {form}: ten at once shown in {(RemoteLayer.Turns.Count > turns0 ? RemoteLayer.Turns.Skip(turns0).Max(static t => t.Frames) : -1)} frames, at most {mostSteps} pieces and {most} players a frame");
            Check(order.Count == burst.Count, $"{form}: {order.Count} of {burst.Count} players shown");
            Check(mostSteps == 1 && most == 1, $"{form}: a frame with no time left made {mostSteps} pieces and showed {most} players (1 expected)");
            Check(bare == 0, $"{form}: {bare} players were not whole when they were shown ({differs})");
            var want = burst.Skip(1).OrderBy(static u => u.Position.X).Select(static u => u.ObjectId).Prepend(burst[0].ObjectId).ToList();
            Check(order.SequenceEqual(want), $"{form}: shown in the order {string.Join(' ', order)}, {string.Join(' ', want)} expected");
            Check(l.InBattle(burst[^1].ObjectId), $"{form}: the packets of a player who waited were lost");
            await Frame();
            Check(b.StagedCount == 0, $"{form}: {b.StagedCount} worker pixels left staged after the crowd");

            // half a body: the player leaves
            async System.Threading.Tasks.Task Half(FieldAddUser u)
            {
                int steps = RemoteLayer.BodySteps; long nodes = Orphans();
                l.Tracker.AddUser(new UserAddedEvent(0, u, false));
                // its skeleton is there and an item is on it
                Check(await Until(() => RemoteLayer.BodySteps > steps + 1 && Orphans() > nodes + 5) && !l.HasUser(u.ObjectId), $"{form}: player {u.ObjectId} never had half a body");
            }
            long orphans = Orphans();
            int gone = RemoteLayer.BodiesLetGo, spawned = l.UsersSpawned;
            await Half(User(first + 20, 1, 90));
            l.Tracker.Events.Enqueue(new UserRemovedEvent(0, first + 20));
            await Settle(l);
            for (int i = 0; i < 40; i++) await Frame();
            Check(!l.HasUser(first + 20) && l.UsersSpawned == spawned && RemoteLayer.BodiesLetGo == gone + 1, $"{form}: a player who left with half a body was shown");
            Check(Orphans() == orphans && b.StagedCount == 0 && l.HeldUsers == 0, $"{form}: a player who left with half a body left {Orphans() - orphans} nodes, {b.StagedCount} pixels, {l.HeldUsers} holds");

            // half a body: sent again in other gear
            RemoteLayer.DressMs = double.PositiveInfinity;
            whole.Tracker.AddUser(new UserAddedEvent(0, User(first + 21, 0, 20), false));
            await Settle(whole);
            RemoteLayer.DressMs = 0;
            await Half(User(first + 21, 1, 100));
            l.Tracker.AddUser(new UserAddedEvent(0, User(first + 21, 0, 20), false));
            await Settle(l);
            Check(l.UsersSpawned == spawned + 1 && Same(first + 21), $"{form}: a player sent again with half a body was shown {l.UsersSpawned - spawned} times, in the newest gear {Same(first + 21)}");

            // half a body: an item taken off, and named by a packet: at once and whole
            foreach (var w in new[] { whole, l })
            {
                var u = User(first + 22, 1, 110);
                int forced = RemoteLayer.GearForcedTakes;
                RemoteLayer.DressMs = w == l ? 0 : double.PositiveInfinity;
                if (w == l) await Half(u); else { w.Tracker.AddUser(new UserAddedEvent(0, u, false)); await Settle(w); }
                var top = u.Equips.First(static e => e.Slot is EquipSlot.CL or EquipSlot.SH);
                Check(w.PutOff(new ItemPutOff(u.ObjectId, top.Uid), _ => 0) && w.HasUser(u.ObjectId), $"{form}: a change did not show the player with half a body at once");
                await Settle(w);
                Check(RemoteLayer.GearForcedTakes == forced, $"{form}: a player whose files are here counts as waited for");
            }
            Check(Same(first + 22), $"{form}: a player changed with half a body draws differently");
            Check(Orphans() == orphans, $"{form}: {Orphans() - orphans} nodes left after the changes");

            // a loading cover: all at once
            foreach (int k in new[] { 23, 24, 25 }) l.Tracker.AddUser(new UserAddedEvent(0, User(first + k, k % 2, 10), false));
            await Until(() => l.HeldUsers == 3, 5);
            Ms2.Ui.FieldMoveCover.Raise();
            try { Check(await Until(() => l.HeldUsers == 0, 600), $"{form}: {l.HeldUsers} players wait behind the cover"); }
            finally { Ms2.Ui.FieldMoveCover.Lower(); }

            // alone, in a frame with time: the frame its files are here
            RemoteLayer.DressMs = 10000;
            turns0 = RemoteLayer.Turns.Count;
            l.Tracker.AddUser(new UserAddedEvent(0, User(first + 26, 0, 40), false));
            await Settle(l);
            Check(RemoteLayer.Turns.Count == turns0 + 1 && RemoteLayer.Turns[^1].Frames == 0, $"{form}: a player alone waited {(RemoteLayer.Turns.Count > turns0 ? RemoteLayer.Turns[^1].Frames : -1)} frames with its files here (0 expected)");

            // the layer goes with half a body
            RemoteLayer.DressMs = 0;
            await Half(User(first + 27, 1, 30));
            gone = RemoteLayer.BodiesLetGo;
            stub.QueueFree();
            await Frame(); await Frame();
            Check(RemoteLayer.BodiesLetGo == gone + 1 && Orphans() <= orphans, $"{form}: the layer left {Orphans() - orphans} nodes of a half body");
        }
        finally { RemoteLayer.DressMs = was; RemoteLayer.GearPrepPaused = false; if (IsInstanceValid(stub)) stub.QueueFree(); wholeStub.QueueFree(); Settings.NativePlayerPoses = false; }

        // the face blinks, each player at its own time
        static bool NoFace(string m) => !m.Contains("_FA ");
        static string NoPose(string m) => System.Text.RegularExpressions.Regex.Replace(m, " bake_tex=[0-9]+", "");
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// What goes wrong while players arrive (RemoteLayer.BodyWork, GearPrep, Leavers):
/// - a piece of a body that throws: the player is shown all the same, in its gear, with its packets, and leaves no half body;
/// - a handler that throws when a player is shown: the packets that waited behind the player still run, and the players behind come;
/// - a player sent again while another waits, whom the handler of the first one's leaving takes: each has the body made for it.
/// </summary>
public partial class RemoteGearPrepCheck
{
    async System.Threading.Tasks.Task Faults()
    {
        foreach (var part in new Func<System.Threading.Tasks.Task>[] { Broken, Nested })
        {
            double was = RemoteLayer.DressMs;
            try { await part(); }
            catch (Exception ex) { fails.Add($"{part.Method.Name}: {ex.GetType().Name}: {ex.Message}"); }
            finally { RemoteLayer.DressMs = was; RemoteLayer.GearPrepPaused = false; await Frame(); }
        }
    }

    static List<string> NoFaces(Node3D body) => Drawn(body).Where(static m => !m.Contains("_FA ")).ToList();   // the face blinks at its own time

    async System.Threading.Tasks.Task Broken()
    {
        var l = Layer(out var stub, out var b);
        await Frame();
        long orphans = Orphans();
        RemoteLayer.DressMs = 0;
        int faults = l.EventFaults, pieces = 0;
        bool thrown = false;
        l.BodyStepping = w => { if (!thrown && w.Visual != null && ++pieces == 3) { thrown = true; throw new InvalidOperationException("a piece of the check"); } };
        void Send(int id, int gender, int job)
        {
            l.Tracker.AddUser(new UserAddedEvent(0, User(id, gender, job), false));
            l.Tracker.Events.Enqueue(new UserBattleEvent(0, id, 1));
        }
        Send(600, 1, 40);
        await Settle(l);
        l.BodyStepping = null;
        Check(thrown && l.EventFaults == faults + 1, $"a piece that throws: thrown {thrown}, {l.EventFaults - faults} faults counted (1 expected)");
        Check(l.HasUser(600) && l.InBattle(600), $"a piece of its body threw: the player is shown {l.HasUser(600)}, its packets ran {l.HasUser(600) && l.InBattle(600)}");
        Send(601, 1, 40);
        await Settle(l);
        Check(l.HasUser(600) && NoFaces(l.NodeOf(600)).SequenceEqual(NoFaces(l.NodeOf(601))), "a player whose body threw once does not wear its gear");
        Check(Orphans() <= orphans && b.StagedCount == 0, $"a piece that threw left {Orphans() - orphans} nodes and {b.StagedCount} pixels");

        // a handler of the shown player
        Action<RemoteLayer.ShownPc> bad = static s => { if (s.ObjectId == 602) throw new InvalidOperationException("a handler of the check"); };
        l.PcShown += bad;
        Send(602, 0, 40); Send(603, 0, 40);
        await Settle(l);
        l.PcShown -= bad;
        Check(l.HasUser(602) && l.InBattle(602), "the packets that waited behind a player are lost when a handler of its coming throws");
        Check(l.HasUser(603) && l.InBattle(603) && l.HeldUsers == 0, "the player behind one whose handler throws did not come");
        // and one of the packets that waited
        RemoteLayer.GearPrepPaused = true;
        l.Tracker.AddUser(new UserAddedEvent(0, User(604, 0, 40), false));
        l.Tracker.Events.Enqueue(new UserMovedEvent(0, 604, false, default, 0, null));
        l.Tracker.Events.Enqueue(new UserBattleEvent(0, 604, 1));
        await Frame(); await Frame();
        RemoteLayer.GearPrepPaused = false;
        await Settle(l);
        Check(l.HasUser(604) && l.InBattle(604), "the packets behind one that throws are lost");
        stub.QueueFree();
    }

    async System.Threading.Tasks.Task Nested()
    {
        var l = Layer(out var stub, out _);
        await Frame();
        var takeHeldId = typeof(RemoteLayer).GetMethod("TakeHeldId", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        l.Tracker.AddUser(new UserAddedEvent(0, User(610, 1, 10), false));
        await Settle(l);
        long orphans = Orphans();
        int spawned = l.UsersSpawned;
        Action<int> left = id => { if (id == 610) takeHeldId.Invoke(l, new object[] { 611 }); };
        l.PcLeft += left;
        RemoteLayer.DressMs = 0;
        RemoteLayer.GearPrepPaused = true;
        l.Tracker.AddUser(new UserAddedEvent(0, User(610, 1, 20), false));
        l.Tracker.AddUser(new UserAddedEvent(0, User(611, 0, 30), false));
        await Until(() => l.FilesHere(610) && l.FilesHere(611));
        RemoteLayer.GearPrepPaused = false;
        await Settle(l);
        l.PcLeft -= left;
        for (int i = 0; i < 20; i++) await Frame();
        Check(l.HasUser(610) && l.HasUser(611) && l.UsersSpawned == spawned + 2, $"a player taken while another is shown: shown {l.HasUser(610)} {l.HasUser(611)}, {l.UsersSpawned - spawned} spawned (2 expected)");
        Check(Orphans() <= orphans, $"a player taken while another is shown: {Orphans() - orphans} nodes of a body made twice");
        stub.QueueFree();
    }
}

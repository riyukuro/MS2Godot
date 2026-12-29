using System;
using System.Collections.Generic;
using System.Diagnostics;
using Ms2.Net.Packets;
using Ms2.Net.Replay;

namespace Ms2Godot.Net;

/// <summary>
/// A shown player puts something on whose model is not here: workers read it (<see cref="EquipApplier.PrepareChange"/>) and the body
/// changes when they are done, a few frames later. The player's lists change at once and it goes on in what it wears; only from its next
/// cast on do its events wait (<see cref="GearWaits"/>), so that the cast finds the weapon it is made with. What is taken off, or is
/// kept already, changes at once.
/// </summary>
public sealed partial class RemoteLayer
{
    sealed class HeldGear
    {
        public Remote User;
        public EquipApplier.GearPrep Prep;
        /// <summary>Slots an item update rebuilds whatever they hold.</summary>
        public readonly List<EquipSlot> Forced = new();
        public Queue<ReplayEvent> Pending;
    }

    readonly Dictionary<int, HeldGear> heldGear = new();
    readonly List<HeldGear> readyGear = new();
    /// <summary>Gear changes held for their models (for logs and checks).</summary>
    public static int GearChangesHeld;
    /// <summary>The players whose changed gear is still being read (for logs and checks).</summary>
    public int HeldGearChanges => heldGear.Count;

    /// <summary>The change waits for workers to read its models; false when they are here (or nothing may wait).</summary>
    bool HoldGear(Remote r, EquipSlot? force)
    {
        if (GearPrepOff || !IsInsideTree()) return false;
        heldGear.TryGetValue(r.ObjectId, out var held);
        var (items, hand) = DressOf(r);
        // the reads of the change before are let go after this one listed them: what both need is read once
        var prep = equip.PrepareChange(r.Visual, items, hand, EquipApplier.InBattleStance(r.Visual));
        if (held != null) { equip.Drop(held.Prep); prep?.WaitsSince(held.Prep); }
        if (prep == null && held == null) return false;
        bool wait = prep != null && !equip.Advance(prep, false);
        if (held == null)
        {
            held = new HeldGear { User = r };
            if (wait) { heldGear[r.ObjectId] = held; GearChangesHeld++; }
        }
        held.Prep = prep;
        if (force is { } slot && !held.Forced.Contains(slot)) held.Forced.Add(slot);
        if (!wait) TakeGearChange(held);
        return true;
    }

    /// <summary>The queue an event about a player waits in for its new gear: from its first cast on, else null.</summary>
    Queue<ReplayEvent> GearWaits(int about, ReplayEvent ev) =>
        !heldGear.TryGetValue(about, out var h) ? null
        : ev is SkillUsedEvent or SkillSyncedEvent or SkillCancelledEvent ? h.Pending ??= new() : h.Pending;

    /// <summary>The changes whose models are read, each frame before the queue, as far as the frame's dressing time goes.</summary>
    void TakeReadyGear()
    {
        try
        {
            foreach (var h in heldGear.Values) if (!GearPrepPaused && equip.Advance(h.Prep, false) || h.Prep.Ms >= GearHoldMs) readyGear.Add(h);
            foreach (var h in readyGear)
            {
                if (!heldGear.TryGetValue(h.User.ObjectId, out var cur) || cur != h) continue;
                if (!WarmHeld(h.Prep) || DressLater(h.Prep)) break;
                TakeGearChange(h);
            }
        }
        finally { readyGear.Clear(); }
    }

    /// <summary>Makes the new meshes of a gear change or a mount whose files are here, as far as the frame's time goes; false while one is
    /// missing.</summary>
    bool WarmHeld(EquipApplier.GearPrep p)
    {
        if (p == null || !Spreads) return true;
        for (;;)
        {
            if (DressLater(p)) return false;
            long t0 = Stopwatch.GetTimestamp();
            equip.Take(p);
            bool made = equip.WarmStep(p);
            ArrivalTime.Add(t0);
            if (!made) return true;
            steps++; BodySteps++;
        }
    }

    /// <summary>A mount or a change of gear waits no longer than this behind the players who come: past it each frame gives it
    /// <see cref="OverdueMs"/>. Its player's packets wait with it.</summary>
    internal const double HeldMostMs = 500;
    const double OverdueMs = 1;
    long overdueSince;   // this frame's first overdue piece

    bool DressLater(EquipApplier.GearPrep p)
    {
        if (!DressLater()) return false;
        if (p == null || p.Ms < HeldMostMs) return true;
        if (overdueSince == 0) { overdueSince = Stopwatch.GetTimestamp(); return false; }
        return Stopwatch.GetElapsedTime(overdueSince).TotalMilliseconds >= OverdueMs;
    }

    /// <summary>A player whose casts wait for its new gear changes before a packet that names it is handled.</summary>
    void TakeGearChangeOf(int objectId)
    {
        if (heldGear.Count > 0 && heldGear.TryGetValue(objectId, out var h) && h.Pending != null) TakeGearChange(h);
    }

    void TakeGearChange(HeldGear h)
    {
        heldGear.Remove(h.User.ObjectId);
        long t0 = Stopwatch.GetTimestamp();
        if (h.Prep != null) equip.Take(h.Prep);
        try
        {
            RedressNow(h.User, h.Forced.Count > 0 ? h.Forced[0] : null);
            for (int i = 1; i < h.Forced.Count; i++) RedressNow(h.User, h.Forced[i]);
        }
        catch (Exception ex) { EventFault("a player's new gear", ex); }
        finally { if (h.Prep != null) equip.Release(h.Prep); }
        ArrivalTime.Add(t0); steps++;
        // the casts that waited for it; one of them may change the gear again
        while (h.Pending?.TryDequeue(out var ev) == true) if (!HoldFor(ev)) ApplyWaited(ev);
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2Godot.Movement;

namespace Ms2Godot.Net;

/// <summary>
/// Another player gets on a mount whose model is not here: workers read it (<see cref="EquipApplier.Prepare"/>, as a rider's who
/// comes into view) and the ride on runs when they are done, a few frames later. Until then the events about that player wait
/// (<see cref="HoldFor"/>) and run after it in their order, so its mount misses no record; a packet that changes the player
/// (<see cref="TakeUser"/>) or a record that hits it gets the ride on done first.
/// </summary>
public sealed partial class RemoteLayer
{
    sealed class HeldRide
    {
        public Remote User;
        public RideOnAction Action;
        public EquipApplier.GearPrep Prep;
        public readonly Queue<ReplayEvent> Pending = new();
    }

    readonly Dictionary<int, HeldRide> heldRides = new();
    readonly List<HeldRide> readyRides = new();
    /// <summary>Rides on held for their model, and those that had to be done before it was read (for logs and checks).</summary>
    public static int RidesHeld, RidesForced;

    /// <summary>The ride on waits for workers to read the mount's model and the rider's sequences; false when they are here (or
    /// nothing may wait).</summary>
    bool HoldRide(Remote r, RideOnAction a)
    {
        if (a == null || r.Ridee != null || GearPrepOff || !IsInsideTree()) return false;
        bool kept = Mount.Kept(packs, a.RideId, r.Gender);
        var rider = ReadRider(r.Gender, a.RideId);
        if (kept && rider == null) return false;
        var prep = equip.Prepare(Array.Empty<EquipItem>(), r.Gender, null, rideId: kept ? 0 : a.RideId, also: rider);
        if (equip.Advance(prep, false)) { equip.Drop(prep); return false; }   // nothing to read (no such row)
        heldRides[r.ObjectId] = new HeldRide { User = r, Action = a, Prep = prep };
        RidesHeld++;
        return true;
    }

    /// <summary>The players whose mount is still being read (for logs and checks).</summary>
    public int HeldRides => heldRides.Count;

    /// <summary>Workers read the sequences the body of <paramref name="gender"/> plays on the mount, for the skeleton's library and
    /// the engine's poses; null when they are here, or no player has the body yet.</summary>
    Task ReadRider(byte gender, int rideId)
    {
        if (!bodies.TryGetValue(gender, out var body)) return null;
        RiderSequences s;
        try { s = RideData.Of(packs, rideId).Rider; }
        catch (Exception) { return null; }   // the ride on warns
        var seqs = new List<string>();
        foreach (var seq in new[] { s.Pc, s.Idle, s.Run, s.Jump, s.SpIdle, s.SpRun, s.SpJump })
            if (!string.IsNullOrEmpty(seq) && !seqs.Contains(seq)) seqs.Add(seq);
        body.anims?.Prefetch(seqs);
        var clips = poses?.Expect(gender, seqs, "");
        var tracks = body.anims?.PrefetchOf(seqs);
        return clips == null ? tracks : tracks == null ? clips : Task.WhenAll(clips, tracks);
    }

    /// <summary>The ride a player waits for, null for none (read only).</summary>
    RideOnAction HeldRideOf(int objectId) => heldRides.Count > 0 && heldRides.TryGetValue(objectId, out var h) ? h.Action : null;

    void TakeHeldRideOf(int objectId)
    {
        if (heldRides.Count == 0 || !heldRides.TryGetValue(objectId, out var h)) return;
        if (!equip.Advance(h.Prep, false)) RidesForced++;
        TakeRide(h);
    }

    void TakeRide(HeldRide h)
    {
        if (!heldRides.TryGetValue(h.User.ObjectId, out var cur) || cur != h) return;
        heldRides.Remove(h.User.ObjectId);
        long t0 = Stopwatch.GetTimestamp();
        equip.Take(h.Prep);
        try { RideOn(h.User, h.Action); }
        catch (Exception ex) { EventFault("a player's mount", ex); }
        finally { equip.Release(h.Prep); }
        ArrivalTime.Add(t0); steps++;
        while (h.Pending.TryDequeue(out var ev)) ApplyWaited(ev);
    }

    /// <summary>The rides whose model is read, each frame before the queue, as far as the frame's dressing time goes.</summary>
    void TakeReadyRides()
    {
        try
        {
            foreach (var h in heldRides.Values) if (!GearPrepPaused && (equip.Advance(h.Prep, false) || h.Prep.Ms >= GearHoldMs)) readyRides.Add(h);
            foreach (var h in readyRides)
            {
                if (!WarmHeld(h.Prep) || DressLater(h.Prep)) break;
                TakeRide(h);
            }
        }
        finally { readyRides.Clear(); }
    }

    // the own pc's mount, read while its summon runs
    EquipApplier.GearPrep ownRide;
    int ownRideId, ownRideGender;
    bool ownRideRead;
    /// <summary>How long a mount read for the own pc is kept for a ride on that does not come (the summon cancelled or refused).</summary>
    const double OwnRideKeepMs = 20000;

    /// <summary>The own pc summons a mount: workers read its model while the cast runs, so the ride on finds it here.</summary>
    public void ReadOwnRide(int rideId, int gender)
    {
        if (ownRide != null && ownRideId == rideId && ownRideGender == gender) return;
        DropOwnRide();
        if (GearPrepOff || Mount.Kept(packs, rideId, gender)) return;
        ownRide = equip.Prepare(Array.Empty<EquipItem>(), gender, null, rideId: rideId);
        (ownRideId, ownRideGender, ownRideRead) = (rideId, gender, false);
    }

    /// <summary>The own pc gets on: <paramref name="load"/> loads the mount, from what the workers read of it.</summary>
    public Mount LoadOwnRide(int rideId, int gender, Func<Mount> load)
    {
        if (ownRide == null || ownRideId != rideId || ownRideGender != gender) { DropOwnRide(); return load(); }
        var prep = ownRide;
        ownRide = null;
        if (!ownRideRead && !equip.Advance(prep, false)) RidesForced++;
        equip.Take(prep);
        try { return load(); }
        finally { equip.Release(prep); }
    }

    // each frame while one is read: its next stage (the textures follow the model)
    void AdvanceOwnRide()
    {
        if (!ownRideRead) ownRideRead = equip.Advance(ownRide, false);
        if (ownRide.Ms > OwnRideKeepMs) DropOwnRide();
    }

    void DropOwnRide()
    {
        if (ownRide != null) equip.Drop(ownRide);
        ownRide = null;
    }

    /// <summary>The player is gone or made anew: nothing gets on.</summary>
    void DropRide(int objectId)
    {
        if (heldRides.Count > 0 && heldRides.Remove(objectId, out var h)) equip.Drop(h.Prep);
        if (heldGear.Count > 0 && heldGear.Remove(objectId, out var g)) equip.Drop(g.Prep);
    }

    void DropRides()
    {
        foreach (var h in heldRides.Values) equip.Drop(h.Prep);
        heldRides.Clear();
        foreach (var g in heldGear.Values) equip.Drop(g.Prep);
        heldGear.Clear();
        DropOwnRide();
    }
}

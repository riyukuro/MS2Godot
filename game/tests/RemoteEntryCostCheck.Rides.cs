using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using Godot;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2Godot.Movement;
using Ms2Godot.Net;
using V3 = System.Numerics.Vector3;

namespace Ms2Godot.Tests;

/// <summary>
/// Players on foot get on mounts nobody rode before, one after the other (res://tests/remote_ride_on.tscn): the model is read
/// by workers (RemoteLayer.RidePrep.cs), so no mount file and no texture is read on the main thread. Prints the main thread's
/// processor time of each and the longest frame's. Then the rules of the wait: the records that come meanwhile are the
/// mount's, in their order; a packet about the player gets the ride on done first; a player who leaves gets on nothing;
/// and the own pc's mount, read while its summon runs, loads no file. MS2_RIDE_OLD=1 measures the ride on read by the main
/// thread instead (its counts then fail the check, as they should).
/// </summary>
public partial class RemoteEntryCostCheck
{
    static ResponseRide On(int objectId, int rideId) => new(0, objectId, new RideOnAction(0, rideId, objectId + 100000, false, 0, 0, 0, 0), null, 0, 0, 0, 0, false);
    static ResponseRide Off(int objectId) => new(1, objectId, null, new RideOffAction(0, 0), 0, 0, 0, 0, false);

    [System.Runtime.InteropServices.DllImport("libc")]
    static extern int clock_gettime(int clock, long[] at);

    /// <summary>The calling thread's processor time, ms (Linux only).</summary>
    static double ThreadMs() { var t = new long[2]; return OperatingSystem.IsLinux() && clock_gettime(3, t) == 0 ? t[0] * 1000.0 + t[1] / 1e6 : 0; }

    /// <summary>Riding rows with a kfm no earlier row names.</summary>
    List<int> RideRows(int count)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var l = new List<int>();
        foreach (var e in packs.List("Xml").Where(e => e.StartsWith("riding/", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal))
        {
            if (l.Count == count) break;
            if (!int.TryParse(Path.GetFileNameWithoutExtension(e), out int id)) continue;
            try { if (RideData.Load(packs, id)?.KfmFor(1) is { Length: > 0 } kfm && seen.Add(kfm)) l.Add(id); }
            catch (Exception) { }
        }
        return l;
    }

    async System.Threading.Tasks.Task GetOn()
    {
        var ci = CultureInfo.InvariantCulture;
        bool old = System.Environment.GetEnvironmentVariable("MS2_RIDE_OLD") == "1";
        layer.PetAdded = _ => { };
        for (int i = 0; i < 10; i++) await Frame();
        var rows = RideRows(16);
        Check(rows.Count == 16, $"{rows.Count} riding rows with a model of their own");
        if (rows.Count < 16) return;
        var group = new List<Pc>();
        foreach (var p in Group(12)) { p.User.Ride = null; p.User.User.Gender = 1; p.User.Equips.Clear(); group.Add(new Pc(p.User, null)); }
        group.ForEach(Send);
        for (int i = 0; i < 1500 && !(layer.UserCount == group.Count && layer.HeldUsers == 0); i++) await Frame();
        for (int i = 0; i < Settle; i++) await Frame();
        Check(layer.UserCount == group.Count, $"{layer.UserCount} of {group.Count} players shown");

        // 1. the cost, on ten mounts
        RemoteLayer.GearPrepOff = old;
        int tex0 = mb.Decodes, read0 = Mount.ModelsReadOff, held0 = RemoteLayer.RidesHeld, clips0 = RemotePoses.ClipsReadOnMain;
        var cpu = new List<double>(); var peaks = new List<double>(); var waits = new List<int>();
        for (int i = 0; i < 10; i++)
        {
            int id = group[i].User.ObjectId, frames = 0;
            double all = 0, peak = 0;
            // the frames of a standing group, to take off
            double idle = 0;
            for (int f = 0; f < 10; f++) { double at = ThreadMs(); await Frame(); idle += (ThreadMs() - at) / 10; }
            double sent = ThreadMs();
            layer.OnRide(On(id, rows[i]));
            double send = ThreadMs() - sent;
            for (int tail = 0; tail < 20 && frames < 1500; frames++)
            {
                double at = ThreadMs();
                await Frame();
                double ms = ThreadMs() - at + send;
                send = 0;
                all += ms - idle; peak = Math.Max(peak, ms);
                if (layer.HeldRides == 0 && tail++ == 0) waits.Add(frames);
            }
            Check(layer.PcOf(id)?.Ridee != null, $"ride {rows[i]}: the player is on foot");
            cpu.Add(all); peaks.Add(peak);
            GD.Print(string.Create(ci, $"ride on [{rows[i]}] cpu {all:0.0} ms, longest frame {peak:0.0} ms, on after {waits.LastOrDefault()} frames"));
        }
        cpu.Sort(); peaks.Sort();
        GD.Print(string.Create(ci, $"ride on [{(old ? "main thread" : "workers")}] median cpu {cpu[5]:0.0} ms, longest frame median {peaks[5]:0.0} and most {peaks[^1]:0.0} ms, posed {Mount.PosedMounts}, skeleton {Mount.SkeletonMounts}"));
        Check(mb.Decodes == tex0, $"{mb.Decodes - tex0} textures decoded on the main thread");
        Check(Mount.ModelsReadOff - read0 == 10, $"{Mount.ModelsReadOff - read0} of 10 models read by workers");
        Check(RemoteLayer.RidesHeld - held0 == 10, $"{RemoteLayer.RidesHeld - held0} of 10 rides on waited for their model");
        Check(RemotePoses.ClipsReadOnMain == clips0, $"{RemotePoses.ClipsReadOnMain - clips0} clips read on the main thread");
        if (old) return;

        // 2. the ride off comes while the model is read: on and off, in that order
        var u = group[10].User;
        int forced = RemoteLayer.RidesForced;
        layer.OnRide(On(u.ObjectId, rows[10]));
        Check(layer.HeldRides == 1, "the second ride on did not wait");
        layer.OnRide(Off(u.ObjectId));
        Check(layer.HeldRides == 0 && layer.PcOf(u.ObjectId)?.Ridee == null, "off again: the player still rides or waits");
        Check(RemoteLayer.RidesForced == forced + 1, "off again: the ride on was not done first");

        // 3. a record meanwhile waits and is the ridden player's
        layer.OnRide(On(u.ObjectId, rows[11]));
        layer.Tracker.Events.Enqueue(new UserStateEvent(0, u.ObjectId, 0));
        RemoteLayer.GearPrepPaused = true;   // the workers take their time
        for (int i = 0; i < 20; i++) await Frame();
        Check(layer.HeldRides == 1 && layer.Tracker.Events.IsEmpty, "the record did not wait with the ride on");
        RemoteLayer.GearPrepPaused = false;
        for (int i = 0; i < 600 && layer.HeldRides > 0; i++) await Frame();
        Check(layer.PcOf(u.ObjectId)?.Ridee != null, "the player with a waiting record is on foot");

        // 4. a player who leaves meanwhile
        int gone = group[11].User.ObjectId;
        layer.OnRide(On(gone, rows[12]));
        layer.Tracker.Events.Enqueue(new UserRemovedEvent(0, gone));
        for (int i = 0; i < 30; i++) await Frame();
        Check(layer.HeldRides == 0 && !layer.HasUser(gone), "the player who left waits or stands");

        // 5. the own mount: read during the summon, dropped when another is summoned
        layer.ReadOwnRide(rows[13], 1);
        layer.ReadOwnRide(rows[14], 1);
        for (int i = 0; i < 120; i++) await Frame();
        int read = Mount.ModelsReadOff, tex = mb.Decodes;
        double t0 = ThreadMs();
        var mine = layer.LoadOwnRide(rows[14], 1, () => Mount.Load(packs, mb, rows[14], 1));
        GD.Print(string.Create(ci, $"ride on [own {rows[14]}] load {ThreadMs() - t0:0.0} ms"));
        Check(mine != null && Mount.ModelsReadOff == read + 1 && mb.Decodes == tex, "the own mount was not taken from the workers");
        mine?.Visual.Free();
        t0 = ThreadMs();
        mine = layer.LoadOwnRide(rows[15], 1, () => Mount.Load(packs, mb, rows[15], 1));   // never announced: the load reads it
        GD.Print(string.Create(ci, $"ride on [own {rows[15]}, not announced] load {ThreadMs() - t0:0.0} ms"));
        Check(mine != null && Mount.ModelsReadOff == read + 1, "a mount not announced did not load");
        mine?.Visual.Free();
        foreach (var p in group) layer.Tracker.Events.Enqueue(new UserRemovedEvent(0, p.User.ObjectId));
        for (int i = 0; i < 30; i++) await Frame();
        Check(layer.UserCount == 0, $"{layer.UserCount} players left");
    }
}

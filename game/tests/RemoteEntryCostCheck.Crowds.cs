using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Options;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2Godot.Net;
using V3 = System.Numerics.Vector3;

namespace Ms2Godot.Tests;

public partial class RemoteEntryCostCheck
{
    /// <summary>
    /// The frame cost of a crowd of other players on their pose route (res://tests/pose_cost_players.tscn, drawn into a
    /// 1920x1080 viewport): MS2_POSE_PLAYERS (default 10,30,60) players in mixed gear without mounts and pets, a third
    /// standing and the others walking in small circles. The route is the setting's: MS2_NATIVE_PLAYER_POSES=0 the skeletons. Prints
    /// <see cref="ThreadCost"/> over MS2_POSE_SECONDS (default 4), the draw calls and the players on the poses.
    /// </summary>
    async Task Crowds()
    {
        var ci = CultureInfo.InvariantCulture;
        string counts = System.Environment.GetEnvironmentVariable("MS2_POSE_PLAYERS") is { Length: > 0 } v ? v : "10,30,60";
        double seconds = System.Environment.GetEnvironmentVariable("MS2_POSE_SECONDS") is { Length: > 0 } t ? double.Parse(t, ci) : 4;
        var view = GetViewport().GetViewportRid();
        RenderingServer.ViewportSetMeasureRenderTime(view, true);
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        ThreadCost.FindRenderThread();
        layer.PetAdded = _ => { };
        rides.Clear(); pets.Clear();
        for (int i = 0; i < 120; i++) await Frame();
        foreach (var count in counts.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var g = Group(int.Parse(count, ci));
            await Pass("crowd", g, () => g.ForEach(Send), true, true);
            GD.Print($"pose cost: {ShaderStore.DrawCount} forms compiled ahead when the {count} players were shown");
            // until every player is on the poses; at most 1500 frames (a player whose gear is refused never settles)
            for (int i = 0; i < 1500 && layer.Poses is { Settled: false }; i++) { Walk(g, i); await Frame(); }
            for (int i = 0; i < 60; i++) { Walk(g, i); await Frame(); }
            // and, where a crowd is drawn from the tables, until its materials are in them: the change is not what is measured
            if (DrawTables.Mode == DrawTablesChoice.Mode.Crowds && g.Count >= CrowdSwitch.From)
            {
                int moved = -1;
                ulong since = Time.GetTicksMsec(), begun = since;
                for (int i = 0; Time.GetTicksMsec() - since < 2500 && Time.GetTicksMsec() - begun < 30000; i++)
                {
                    if (CrowdTables.Moved != moved || CrowdTables.Waiting > 0) { moved = CrowdTables.Moved; since = Time.GetTicksMsec(); }
                    Walk(g, i);
                    await Frame();
                }
            }
            var c = new ThreadCost();
            c.Begin();
            double draws = 0, own = RemotePoses.ProcessMs; long ownFrames = RemotePoses.ProcessFrames;
            for (int f = 0; c.Elapsed < seconds; f++)
            {
                Walk(g, f);
                await Frame();
                c.Frame(view);
                draws += Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame);
            }
            c.End();
            int on = layer.Poses?.PosedNow ?? 0;
            GD.Print(string.Create(ci, $"pose cost [{count} players {(layer.Poses == null ? "skeleton" : "native")}] {c}, {draws / c.Frames:F0} draws, {on} of {g.Count} on the poses, their own step on the main thread {(RemotePoses.ProcessMs - own) / Math.Max(1, RemotePoses.ProcessFrames - ownFrames):F3} ms/frame, {CrowdTables.Moved} materials in the tables"));
            Check(layer.Poses == null || on > 0, $"{count} players: none on the poses");
            await Leave(g, false, "gone");
        }
    }

    /// <summary>One frame of the crowd's walk: a synced step every sixth frame, each player at its own place of its circle.</summary>
    void Walk(List<Pc> g, int frame)
    {
        for (int i = 0; i < g.Count; i++)
        {
            if (i % 3 == 0 || (frame + i) % 6 != 0) continue;
            float a = (frame + i * 7) * 0.03f;
            var p = new V3(i % 10 * 150 + 40 * MathF.Cos(a), i / 10 * 250 + 40 * MathF.Sin(a), 0);
            float yaw = (a + MathF.PI / 2) * 180 / MathF.PI % 360 - 180;
            var rec = new StateSync
            {
                State = 2, SubState = 0x18, Position = new Vector3S((short)p.X, (short)p.Y, (short)p.Z), Rotation = (short)(yaw * 10), Rotation2 = (short)(yaw * 10),
                Speed = new Vector3S(57, 90, 0), Unknown1 = 2, SyncNumber = 0x7fffffff, Animation = 0,
            };
            layer.Tracker.Events.Enqueue(new UserMovedEvent(0, g[i].User.ObjectId, false, p, yaw, rec));
        }
    }
}

using System;
using System.Collections.Generic;
using Godot;
using Ms2.Formats.Pack;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/updates_apart.tscn) that jobs done once an interval do not meet on one frame: 40 far figures'
/// poses (<see cref="OffscreenAnimation"/>, every 0.2 s) and 40 standing owners' shadows (<see cref="BlobShadow"/>, every
/// 1.5 s), all begun on one frame, at 400 frames a second, with a frame of a third of a second in between. After it no frame
/// may update more than <see cref="Most"/> of them, and each is still updated as often as its interval says.
/// Quits with 0 when it holds, else 1.
/// </summary>
public partial class UpdatesApartCheck : Node3D
{
    const int Owners = 40, Fps = 400, Most = 4;
    const double LongFrame = 1.0 / 3;
    readonly List<string> fails = new();
    int steps;

    public override void _Ready()
    {
        BlobShadow.Load(PackSet.Shared(Settings.DataDir));
        var floor = new StaticBody3D { CollisionLayer = 1, CollisionMask = 0 };
        floor.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(100000, 10, 100000) }, Position = new Vector3(0, -5, 0) });
        AddChild(floor);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (++steps != 3) return;      // the floor is in the physics space by now
        Poses();
        Shadows();
        foreach (var f in fails) GD.PrintErr("updates apart: " + f);
        GD.Print(fails.Count == 0 ? "updates apart: OK" : "updates apart: FAIL");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    /// <summary>Runs <paramref name="frame"/> (a frame's length in, the jobs it did out) for a second, the long frame and
    /// <paramref name="seconds"/> more; the most jobs on one of those and all of them.</summary>
    void Measure(string what, double interval, double seconds, Func<double, int> frame)
    {
        for (int i = 0; i < Fps; i++) frame(1.0 / Fps);
        frame(LongFrame);
        int most = 0, all = 0, frames = (int)(seconds * Fps);
        for (int i = 0; i < frames; i++) { int n = frame(1.0 / Fps); most = Math.Max(most, n); all += n; }
        double want = Owners * seconds / interval;
        GD.Print($"updates apart: {what}: at most {most} on one frame, {all} in {seconds} s (want {want:0})");
        if (most > Most) fails.Add($"{what}: {most} on one frame, want at most {Most}");
        if (Math.Abs(all - want) > Owners) fails.Add($"{what}: {all} in {seconds} s, want {want:0}");
    }

    void Poses()
    {
        var gate = new OffscreenAnimation { Focus = () => new Vector3(100000, 0, 0) };
        AddChild(gate);
        gate.SetProcess(false);
        var players = new AnimationPlayer[Owners];
        var at = new double[Owners];
        for (int i = 0; i < Owners; i++)
        {
            var model = new Node3D { Name = "Model" + i };
            model.AddChild(new Node3D { Name = "Bone" });
            var anim = new Godot.Animation { Length = 1000 };
            int track = anim.AddTrack(Godot.Animation.TrackType.Position3D);
            anim.TrackSetPath(track, "Bone");
            anim.PositionTrackInsertKey(track, 0, Vector3.Zero);
            anim.PositionTrackInsertKey(track, 1000, Vector3.Up);
            var library = new AnimationLibrary();
            library.AddAnimation("Idle", anim);
            players[i] = new AnimationPlayer { Name = "AnimationPlayer" };
            players[i].AddAnimationLibrary("", library);
            model.AddChild(players[i]);
            AddChild(model);
            players[i].Play("Idle");
            gate.Add(players[i], model, 10);
        }
        Measure("poses", gate.SkipInterval, 2, dt =>
        {
            gate._Process(dt);
            int n = 0;
            for (int i = 0; i < Owners; i++)
            {
                double p = players[i].CurrentAnimationPosition;
                if (p != at[i]) { at[i] = p; n++; }
            }
            return n;
        });
        if (gate.FarCount != Owners) fails.Add($"poses: {gate.FarCount} far figures, want {Owners}");
    }

    void Shadows()
    {
        var shadows = new BlobShadow[Owners];
        for (int i = 0; i < Owners; i++)
        {
            var owner = new Node3D { Position = new Vector3(i * 200, 0, 0) };
            AddChild(owner);
            shadows[i] = BlobShadow.Add(owner, 50f);
            if (shadows[i] == null) { fails.Add("no shadow (texture missing?)"); return; }
            shadows[i].SetProcess(false);
        }
        Measure("shadows", 1.5, 6, dt =>
        {
            int n = 0;
            foreach (var s in shadows)
            {
                s.Visible = false;      // a cast that finds the floor shows it
                s._Process(dt);
                if (s.Visible) n++;
            }
            return n;
        });
    }
}

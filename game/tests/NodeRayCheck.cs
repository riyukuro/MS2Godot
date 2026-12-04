using System.Diagnostics;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless probe (res://tests/node_ray.tscn): the camera near-plane rays cast through NodeRay against the same rays
/// through IntersectRay with RayQuery.CastRay (boxes of the masked groups, a box of another group, a one-sided mesh wall,
/// rays from outside, from inside a box and from on a face, both ways through the wall). Prints the mismatches, and bytes
/// and µs per ray for both; quits 0 when every ray gives the same hit and point and NodeRay allocates less.
/// </summary>
public partial class NodeRayCheck : Node3D
{
    const uint Groups = 0x209;
    const int Rays = 4000;

    public override void _Ready()
    {
        AddChild(Box(0, new Vector3(0, -5, 0), new Vector3(60, 10, 60)));
        AddChild(Box(3, new Vector3(5, 2, 0), new Vector3(3, 4, 3)));
        AddChild(Box(9, new Vector3(-6, 3, 4), new Vector3(2, 6, 8)));
        AddChild(Box(5, new Vector3(0, 2, -6), new Vector3(4, 4, 1)));   // not in the mask: rays pass it
        // a one-sided wall at z = 8 facing -z (counter-clockwise seen from -z, the field mesh winding)
        var faces = new[] { new Vector3(-10, 0, 8), new Vector3(10, 0, 8), new Vector3(10, 10, 8),
                            new Vector3(-10, 0, 8), new Vector3(10, 10, 8), new Vector3(-10, 10, 8) };
        var wall = new StaticBody3D { CollisionLayer = 1u << 3 };
        wall.AddChild(new CollisionShape3D { Shape = new ConcavePolygonShape3D { Data = faces, BackfaceCollision = false } });
        AddChild(wall);
        var self = new CharacterBody3D { CollisionLayer = 1u << 0 };
        self.AddChild(new CollisionShape3D { Shape = new CapsuleShape3D { Radius = 0.5f, Height = 2 } });
        self.Position = new Vector3(0, 1, 0);
        AddChild(self);
        CallDeferred(nameof(Run), self);
    }

    static StaticBody3D Box(int group, Vector3 pos, Vector3 size)
    {
        var b = new StaticBody3D { Position = pos, CollisionLayer = 1u << group };
        b.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        return b;
    }

    static (Vector3 From, Vector3 To)[] MakeRays()
    {
        var rng = new RandomNumberGenerator { Seed = 410 };
        var r = new (Vector3, Vector3)[Rays];
        for (int i = 0; i < Rays; i++)
        {
            Vector3 P(float s) => new(rng.RandfRange(-s, s), rng.RandfRange(-2, 12), rng.RandfRange(-s, s));
            var from = P(14);
            if (i % 8 == 0) from = new Vector3(5, rng.RandfRange(0.2f, 3.8f), 1.5f);   // on the +z face of the group-3 box
            if (i % 8 == 1) from = new Vector3(rng.RandfRange(-9, 9), rng.RandfRange(1, 9), i % 16 == 1 ? 4 : 12);   // both sides of the wall
            r[i] = (from, P(14));
        }
        return r;
    }

    async void Run(CharacterBody3D self)
    {
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        var space = GetWorld3D().DirectSpaceState;
        var rq = RayQuery.CastRay(Groups);
        var node = new NodeRay(Groups);
        var skip = self.GetRid();
        var rays = MakeRays();
        var oldHit = new bool[Rays]; var oldAt = new Vector3[Rays];
        var newHit = new bool[Rays]; var newAt = new Vector3[Rays];
        double oldB = 0, newB = 0, oldUs = 0, newUs = 0;
        for (int pass = 0; pass < 2; pass++)   // pass 0 warms up
        {
            long b0 = System.GC.GetAllocatedBytesForCurrentThread(); long t0 = Stopwatch.GetTimestamp();
            for (int i = 0; i < Rays; i++)
            {
                using var hit = space.IntersectRay(rq.Set(rays[i].From, rays[i].To, skip));
                oldHit[i] = hit.Count > 0;
                oldAt[i] = oldHit[i] ? (Vector3)hit[PhysicsKeys.Position] : default;
            }
            long b1 = System.GC.GetAllocatedBytesForCurrentThread(); long t1 = Stopwatch.GetTimestamp();
            for (int i = 0; i < Rays; i++) newHit[i] = node.Cast(this, rays[i].From, rays[i].To, skip, out newAt[i]);
            long b2 = System.GC.GetAllocatedBytesForCurrentThread(); long t2 = Stopwatch.GetTimestamp();
            oldB = (b1 - b0) / (double)Rays; newB = (b2 - b1) / (double)Rays;
            oldUs = Stopwatch.GetElapsedTime(t0, t1).TotalMilliseconds * 1000 / Rays; newUs = Stopwatch.GetElapsedTime(t1, t2).TotalMilliseconds * 1000 / Rays;
        }
        int bad = 0, hits = 0;
        for (int i = 0; i < Rays; i++)
        {
            if (oldHit[i]) hits++;
            if (oldHit[i] == newHit[i] && oldAt[i].DistanceTo(newAt[i]) < 1e-4f) continue;
            if (bad++ < 10) GD.Print($"ray {i} {rays[i].From} -> {rays[i].To}: IntersectRay {oldHit[i]} {oldAt[i]}, NodeRay {newHit[i]} {newAt[i]}");
        }
        GD.Print($"node ray: {Rays} rays, {hits} hits, {bad} differ; IntersectRay {oldB:F1} B/ray {oldUs:F1} us, NodeRay {newB:F1} B/ray {newUs:F1} us");
        GetTree().Quit(bad == 0 && hits > Rays / 4 && newB < oldB ? 0 : 1);
    }
}

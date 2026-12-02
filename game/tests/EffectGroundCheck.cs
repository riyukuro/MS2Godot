using System.Collections.Generic;
using Godot;
using Ms2.Formats.Model;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/effect_ground.tscn, no game data): an onGround effect root is snapped on each step, as
/// EffectNode::UpdateWorldData (@0x1411a3720, effectservice.cpp:941-988) does every frame: the ray from the root's world
/// translate + 60 straight down, the root at the hit + 1, + 51 on a PropCollisionGroup 8 collider, rotation and scale kept.
/// <list type="bullet">
/// <item>a root on a moving node (an actor's bone or node, attach types 1-4) walked over a step follows the ground below it,
/// with the node's turn kept;</item>
/// <item>a root with its own file translate snaps at that point, not at its node's;</item>
/// <item>a root in the world (type 0) over a place where a platform appears later rises onto it;</item>
/// <item>a root over a group 8 collider sits 51 above it; a collider of a group outside the down ray's (group 1) is passed
/// through to the floor below;</item>
/// <item>a root over nothing keeps its placement; a root without onGround is not moved;</item>
/// <item>a root on a node taken off it into the world (EffectInstance.MoveUnder, CNifEffect::vfunc_11) stays where it was
/// when its old node moves on, its snap going on from its world place (before, its node offset was read in the new
/// parent's frame).</item>
/// </list>
/// Before the per-step snap only a type 0 root was snapped, once at its start: the moving and the late-platform roots fail.
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class EffectGroundCheck : Node3D
{
    static ModelMesh Quad(string name) => new()
    {
        Name = name, FileName = name, Positions = new float[] { -1, -1, 0, 1, -1, 0, 1, 1, 0, -1, 1, 0 },
        Normals = new float[] { 0, 0, 1, 0, 0, 1, 0, 0, 1, 0, 0, 1 }, Indices = new[] { 0, 1, 2, 0, 2, 3 },
        Ambient = new float[] { 0, 0, 0 }, Diffuse = new float[] { 0, 0, 0 }, Emissive = new float[] { 1, 1, 1 },
    };

    public static EffectScene Scene()
    {
        var sc = new EffectScene { Duration = 100 };
        sc.Nodes.Add(new EffectNode { Name = "quad" });
        sc.Meshes.Add(new EffectMesh { Mesh = Quad("q"), Node = 0 });
        return sc;
    }

    /// <summary>A static box collider of size <paramref name="size"/> centred at <paramref name="at"/>, in PropCollisionGroup
    /// <paramref name="group"/> (its collision layer bit and the field's group meta).</summary>
    public static StaticBody3D Box(Vector3 at, Vector3 size, int group = 0)
    {
        var body = new StaticBody3D { Position = at, CollisionLayer = 1u << group, CollisionMask = 0 };
        if (group != 0) body.SetMeta(FieldBuilder.GroupMeta, group);
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        return body;
    }

    readonly List<string> fails = new();
    readonly EffectScene scene = Scene();
    EffectInstance Fx(Node3D parent, Transform3D place, Vector3 file, bool onGround)
    {
        var fx = new EffectInstance(scene, new ModelBuilder(null, null), 100, 1) { Transform = place };
        fx.FileSpace = new Transform3D(Basis.Identity, file);
        if (onGround) fx.PlaceOnGround(place, parent);
        parent.AddChild(fx);
        return fx;
    }

    Node3D mover, turned, carrier;
    EffectInstance onMover, withFile, late, raised, through, miss, off, released;
    Node3D lateHost;
    int frame;
    Vector3 releasedAt;

    public override void _Ready()
    {
        // ground: a floor whose top is y 0 for x < 0 and a step whose top is y 40 for x in [0, 200); a group 8 box at x 400
        // with top y 10; nothing below x -400
        AddChild(Box(new Vector3(-200, -5, 0), new Vector3(400, 10, 400)));
        AddChild(Box(new Vector3(100, 20, 0), new Vector3(200, 40, 400)));
        AddChild(Box(new Vector3(400, 5, 0), new Vector3(100, 10, 400), 8));
        AddChild(Box(new Vector3(-250, 20, -100), new Vector3(40, 10, 40), 1));   // group 1, top y 25, over the floor
        // a moving node with a turn (an actor's bone carrying a type 1-4 root), 100 above the floor
        mover = new Node3D { Name = "Mover", Position = new Vector3(-100, 100, 0), Rotation = new Vector3(0, 0.7f, 0) };
        AddChild(mover);
        onMover = Fx(mover, Transform3D.Identity, Vector3.Zero, true);
        // a node carrying a root with its own file translate (10, 0, 30 in file space: Godot (10, 30, 0) under z's turn)
        turned = new Node3D { Name = "Turned", Position = new Vector3(-20, 100, 50) };
        AddChild(turned);
        withFile = Fx(turned, Transform3D.Identity, new Vector3(30, 0, 0), true);
        // a node carrying a root that is taken off it into the world later (a released type 1 part)
        carrier = new Node3D { Name = "Carrier", Position = new Vector3(-120, 100, 60), Rotation = new Vector3(0, 0.4f, 0) };
        AddChild(carrier);
        released = Fx(carrier, new Transform3D(Basis.Identity, new Vector3(0, 0, 20)), Vector3.Zero, true);
        // world roots (type 0): above the floor at x -300 where a platform comes later, over the group 8 box, over nothing,
        // and one without onGround
        lateHost = new Node3D { Name = "World" };
        AddChild(lateHost);
        late = Fx(lateHost, new Transform3D(Basis.Identity, new Vector3(-300, 50, 100)), Vector3.Zero, true);
        raised = Fx(lateHost, new Transform3D(Basis.Identity, new Vector3(400, 50, 0)), Vector3.Zero, true);
        through = Fx(lateHost, new Transform3D(Basis.Identity, new Vector3(-250, 50, -100)), Vector3.Zero, true);
        miss = Fx(lateHost, new Transform3D(Basis.Identity, new Vector3(-600, 50, 0)), Vector3.Zero, true);
        off = Fx(lateHost, new Transform3D(Basis.Identity, new Vector3(-150, 50, 0)), Vector3.Zero, false);
        AddChild(new EffectGroundProbe { Check = this, ProcessPriority = 2000 });
    }

    // the test's moves run first (priority 0), the effects after them (1001), the probe last
    public override void _Process(double delta)
    {
        frame++;
        if (frame == 10) mover.Position = new Vector3(50, 100, 0);            // onto the step
        if (frame == 12) released.MoveUnder(lateHost);                        // off its node, into the world
        if (frame == 14) carrier.Position = new Vector3(50, 100, 0);          // its old node goes on, onto the step
        if (frame == 20) lateHost.AddChild(Box(new Vector3(-300, 10, 100), new Vector3(50, 20, 50)));   // a platform, top y 20
    }

    static Vector3 RootOf(EffectInstance fx) => fx.GlobalTransform * new Vector3(0, 0, 0);

    void Expect(string what, Vector3 got, Vector3 want)
    {
        if (got.DistanceTo(want) > 0.05f) fails.Add($"frame {frame}: {what} at {got}, want {want}");
    }

    public void Look()
    {
        if (frame == 8)
        {
            Expect("moving root over the floor", RootOf(onMover), new Vector3(-100, 1, 0));
            if (!onMover.GlobalBasis.IsEqualApprox(mover.GlobalBasis)) fails.Add($"moving root basis {onMover.GlobalBasis}, want the node's {mover.GlobalBasis}");
            // the file translate (30, 0, 0) is the root's point: x -20 + 30, over the step, while its node is over the floor
            Expect("root with a file translate", withFile.GlobalTransform * new Vector3(30, 0, 0), new Vector3(10, 41, 50));
            Expect("world root before the platform", RootOf(late), new Vector3(-300, 1, 100));
            Expect("root over a group 8 collider", RootOf(raised), new Vector3(400, 10 + 51, 0));
            Expect("root over a group 1 collider", RootOf(through), new Vector3(-250, 1, -100));
            Expect("root over nothing", RootOf(miss), new Vector3(-600, 50, 0));
            Expect("root without onGround", RootOf(off), new Vector3(-150, 50, 0));
            releasedAt = RootOf(released);
            Expect("root on the carrier", releasedAt, new Vector3(-120, 0, 60) + new Basis(Vector3.Up, 0.4f) * new Vector3(0, 1, 20));
        }
        if (frame == 16)
        {
            Expect("moving root on the step", RootOf(onMover), new Vector3(50, 41, 0));
            Expect("root taken off its node", RootOf(released), releasedAt);
            if (!onMover.GlobalBasis.IsEqualApprox(mover.GlobalBasis)) fails.Add($"moving root basis on the step {onMover.GlobalBasis}");
        }
        if (frame == 30)
        {
            Expect("world root on the late platform", RootOf(late), new Vector3(-300, 21, 100));
            Expect("root without onGround, later", RootOf(off), new Vector3(-150, 50, 0));
            foreach (var f in fails) GD.PrintErr("effect ground: " + f);
            GD.Print(fails.Count == 0 ? "effect ground: PASS" : $"effect ground: FAIL ({fails.Count})");
            GetTree().Quit(fails.Count == 0 ? 0 : 1);
        }
    }
}

/// <summary>Reads the check's roots after every effect's step (priority 2000).</summary>
public partial class EffectGroundProbe : Node
{
    public EffectGroundCheck Check;
    public override void _Process(double delta) => Check.Look();
}

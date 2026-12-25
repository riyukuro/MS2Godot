using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Godot;
using Ms2.Formats.Pack;
using Ms2Godot.Movement;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/click_climb.tscn) of click to move on a wall, on each of the four sides of a pillar:
/// - The click's direction lies in the wall (CMouseController::FUN_140ad3400, unit_140ad1860_mousecontroller.cpp:781-802) and the
///   pc climbs along it in one move (StateClimb::FUN_1417be990, state.cpp:1541-1567), its up part at climbSpeedV and its side
///   part at the slower climbSpeedH: straight up and straight sideways reach the point, any other way runs steeper than the click.
/// - It hangs where it has passed the point (FUN_140ad3040: the distance grows, within 75 at once, else by 15).
/// - A point on the pillar's top: the pc climbs over the edge and walks on to it (OnActionChanged, :375-393).
/// - A point over a wall whose top no one can climb over (a cube beside the hands, StateClimb::FUN_1417bd420): the pc drops off the edge,
///   and that ends the click's move, as the distance is measured with the height (FUN_140ad3040); it does not climb up again for ever.
/// - The keys end the click's move and climb as before.
/// Needs MS2_DATA and MS2_NIFXML (or local.cfg). Quits with 0 when all hold, else 1.
/// </summary>
public partial class ClickClimbCheck : Node3D
{
    const BindingFlags Own = BindingFlags.Instance | BindingFlags.NonPublic;
    const float Dt = 1f / 60, Face = 375, High = 3000, Up = 1500;

    readonly List<string> fails = new();
    Player pc;
    MouseMove click;
    Action<double> step;
    int frames;

    public override void _Ready()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        MoveConfig.LoadConstants(packs);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        builder.TextureArchives = builder.TextureArchives.Prepend(ModelBuilder.ModelArchive).ToArray();
        Box(new Vector3(0, 0, -50), new Vector3(8000, 8000, 100));
        Box(new Vector3(0, 0, High / 2), new Vector3(2 * Face, 2 * Face, High));
        var (visual, anim, md, bodyDir) = Look.PlayerLook.Build(builder, packs);
        pc = Player.Create(visual, anim, new NxController.FaceGrids());
        pc.Anims = ActionAnims.Load(packs, builder, md, anim, bodyDir);
        pc.Cubes = new CubeGrid();
        for (int i = -2; i <= 2; i++)
            for (int j = -2; j <= 2; j++)
                for (int k = 0; k < 20; k++)
                    pc.Cubes.Cells.AddMapCube((i, j, k), new System.Numerics.Vector3(i, j, k) * MoveConfig.CubeSize);
        // one more on the top's edge, which no one 60 beside it climbs over
        pc.Cubes.Cells.AddMapCube((1, -2, 20), new System.Numerics.Vector3(1, -2, 20) * MoveConfig.CubeSize);
        Box(new Vector3(150, -300, High + 75), Vector3.One * 150);
        AddChild(pc);
        pc.SetProcess(false);
        pc.SetPhysicsProcess(false);
        pc.ScriptDriven = pc.Live = pc.CheckClimb = true;
        pc.BoundsMin = Vector3.One * -20000;
        pc.BoundsMax = Vector3.One * 20000;
        step = typeof(Player).GetMethod("Step", Own).CreateDelegate<Action<double>>(pc);
        var camera = new Camera3D();
        AddChild(camera);
        click = new MouseMove(pc, camera);
        AddChild(click);
        click.SetProcess(false);
    }

    static Vector3 Godot(Vector3 field) => new(field.X, field.Z, -field.Y);
    Vector3 Feet => new(pc.GlobalPosition.X, -pc.GlobalPosition.Z, pc.GlobalPosition.Y);

    void Box(Vector3 centre, Vector3 size)
    {
        var body = new StaticBody3D { Position = Godot(centre) };
        var shape = new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(size.X, size.Z, size.Y) } };
        FieldBuilder.TagGround(shape, "stone");
        body.AddChild(shape);
        AddChild(body);
    }

    void Expect(bool ok, string what) { if (!ok) fails.Add(what); }

    void Steps(int n)
    {
        for (int i = 0; i < n; i++) { click._Process(Dt); step(Dt); pc.Anim.Advance(Dt); }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (++frames != 5) return;
        SetPhysicsProcess(false);
        foreach (var facing in new[] { new Vector3(0, 1, 0), new Vector3(1, 0, 0), new Vector3(0, -1, 0), new Vector3(-1, 0, 0) })
        {
            try { Side(facing); }
            catch (Exception e) { fails.Add($"facing {facing}: {(e.InnerException ?? e)}"); }
        }
        try { NoTop(new Vector3(0, 1, 0)); }
        catch (Exception e) { fails.Add($"no top: {(e.InnerException ?? e)}"); }
        GD.Print($"click climb: {(fails.Count == 0 ? "ok" : "FAIL\n  " + string.Join("\n  ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    /// <summary>On the pillar's side the pc looks at along <paramref name="facing"/>, hanging <paramref name="z"/> up.</summary>
    void Hang(Vector3 facing, float z, float right = 0)
    {
        pc.Input2 = Vector2.Zero;
        click.ResetToIdle();
        typeof(Player).GetMethod("Enter", Own, new[] { typeof(Player.MoveState) }).Invoke(pc, new object[] { Player.MoveState.Idle });
        pc.GlobalPosition = Godot(-facing * (Face + MoveConfig.ClimbSnapGap) + new Vector3(0, 0, z) + new Vector3(facing.Y, -facing.X, 0) * right);
        pc.ResetMotion();
        pc.SetRotZ(Mathf.RadToDeg(Mathf.Atan2(facing.X, -facing.Y)));
        // the take-up (0x60); a wall looked at along -Y or -X is only climbed from its top (PC::FUN_14165b500), so not by TryClimb
        typeof(Player).GetMethod("Enter", Own, new[] { typeof(Player.MoveState) }).Invoke(pc, new object[] { Player.MoveState.Climb });
        var enter = typeof(Player).GetMethod("ClimbEnter", Own);
        enter.Invoke(pc, new[] { Enum.ToObject(enter.GetParameters()[0].ParameterType, 0x60) });
        for (int i = 0; i < 120 && pc.MoveSubStateId != 0x56; i++) Steps(1);
        if (pc.State != Player.MoveState.Climb || pc.MoveSubStateId != 0x56) throw new Exception($"the climb does not hang: {pc.State} {pc.MoveSubStateId:x}");
        Steps(10);
    }

    void NoTop(Vector3 facing)
    {
        Hang(facing, High - 200, 60);
        click.Go(Godot(Feet + facing * 400 + new Vector3(0, 0, 500)));   // on what stands behind it
        int climbs = 0, n = 0;
        for (var was = pc.State; n < 600 && click.Moving; n++)
        {
            Steps(1);
            if (pc.State == Player.MoveState.Climb && was != Player.MoveState.Climb) climbs++;
            was = pc.State;
        }
        GD.Print($"click climb: a click over a top no one climbs over: ended {!click.Moving} after {n} frames in {pc.State}, climbed again {climbs} times");
        Expect(!click.Moving && climbs <= 1, $"a click over a top no one climbs over: {(click.Moving ? "still moving" : "ended")} after {n} frames, climbed again {climbs} times");
    }

    void Side(Vector3 facing)
    {
        var right = new Vector3(facing.Y, -facing.X, 0);
        bool noDown = facing.X < 0 || facing.Y < 0;   // the climb leaves out down there (state.cpp:1092)
        foreach (var (x, up) in new (float, float)[] { (200, 200), (-200, 200), (100, 300), (0, 300), (200, 0), (-200, 0), (150, -300), (-150, -300) })
        {
            if (noDown && up < 0) continue;
            string what = $"facing {facing}, a click {x} right and {up} up";
            Hang(facing, Up);
            var from = Feet;
            var point = from + right * x + new Vector3(0, 0, up) + facing * (-facing.Dot(from) - Face);
            click.Go(Godot(point));
            Steps(20);
            var moved = Feet - from;
            var way = new Vector2(x, up).Normalized() * new Vector2(MoveConfig.ClimbVelocityH, MoveConfig.ClimbVelocityV) * 100;
            var want = (right * way.X + new Vector3(0, 0, way.Y)) * (20 * Dt);
            float closest = Mathf.Abs(way.Normalized().Cross(new Vector2(x, up)));
            Expect((moved - want).Length() < 3, $"{what}: moved {moved:0.#} in 20 frames, not {want:0.#}");
            for (int i = 0; i < 400 && click.Moving; i++) Steps(1);
            Steps(5);
            var off = Feet - point;
            off -= facing * facing.Dot(off);
            GD.Print($"click climb: {what}: moved {moved:0.#}, stopped {off.Length():0.#} from it (its way passes at {closest:0.#}), {pc.State} {pc.MoveSubStateId:x}");
            Expect(!click.Moving && off.Length() > closest - 1 && off.Length() < closest + 25 && pc.State == Player.MoveState.Climb && pc.MoveSubStateId == 0x56,
                $"{what}: {(click.Moving ? "still moving" : "stopped")} {off:0.#} from it in {pc.State} {pc.MoveSubStateId:x}, not hanging where it passed it ({closest:0.#})");
        }

        // over the top, then on to the point
        Hang(facing, High - 450);
        var top = new Vector3(0, 0, High) + right * 100 + facing * 100;
        click.Go(Godot(top));
        bool climbed = false;
        for (int i = 0; i < 600 && click.Moving; i++) { Steps(1); climbed |= pc.MoveSubStateId == 0x5f; }
        Steps(10);
        var left = (Feet - top).Length();
        GD.Print($"click climb: facing {facing}, a click on the top: stopped {left:0.#} from it, {pc.State}");
        Expect(climbed && !click.Moving && left < 75 && pc.State == Player.MoveState.Idle, $"facing {facing}, a click on the top: over it {climbed}, {pc.State} {left:0.#} from the point");

        // a key ends it: the phases climb again
        Hang(facing, Up);
        click.Go(Godot(Feet + right * 200 + new Vector3(0, 0, 200)));
        Steps(5);
        click.ResetToIdle();
        pc.Input2 = new Vector2(0, 1);
        var at = Feet;
        Steps(20);
        pc.Input2 = Vector2.Zero;
        var byKey = Feet - at;
        Expect((byKey - new Vector3(0, 0, 20 * Dt * MoveConfig.ClimbVelocityV * 100)).Length() < 3, $"facing {facing}: the up key after a click moved {byKey:0.#}");
    }
}

using System.Collections.Generic;
using System.Reflection;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2Godot.Net;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/remote_rush.tscn, game data) of the move rate another player's cast takes from its packet:
/// OnSkillUse puts the SkillUse speed (a short / 10, scenestategame.cpp:3339) and OnSkillSync of a new cast the SkillSync speed
/// (a float, :3391) in the record's +0x74, which CSkillRecord::FUN_141759b60 (skillrecord.cpp:281-283) takes over the
/// motion's keyMove / movedistance as the motion controller's rate, along the record rotation's forward
/// (CMotionController::vfunc_5, motioncontroller.cpp:129-131).
/// Three shown players on a stone floor cast a rush (a linear motion with move keys, the own cast's auto target sends its
/// distance there): one by a SkillUse of speed 0, one by a SkillUse of speed <see cref="Speed"/>, one by a SkillSync of a new
/// cast uid of that speed. The first moves its motion's own rate, the other two <see cref="Speed"/> along the rotation.
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class RemoteRushCheck : Node3D
{
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    const int Zero = 21, Used = 22, Synced = 23;
    static readonly int[] Users = { Zero, Used, Synced };
    /// <summary>The packet's speed, a SkillUse short's tenths exactly, well off the rush's own 450.</summary>
    const float Speed = 250f;
    /// <summary>Knight Shield Rush (Knight_ShieldRush_A, move0 at 0.1 s): a linear motion of movedistance 450, on both data sets.</summary>
    const int Skill = 10100091, Level = 1;
    const float RotZ = 90f;
    readonly List<string> fails = new();
    void Check(bool ok, string what) { if (!ok) fails.Add(what); }

    PackSet packs;
    RemoteLayer layer;
    int frame;
    readonly Dictionary<int, System.Numerics.Vector3> start = new();

    public override void _Ready()
    {
        packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var field = new FieldStub(packs);
        AddChild(field);
        var floor = new StaticBody3D { CollisionLayer = 1, Position = new Vector3(0, -50, 0) };
        floor.SetMeta(FieldBuilder.GroupMeta, 0);
        var cs = new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(8000, 100, 8000) } };
        FieldBuilder.TagGround(cs, "stone");
        floor.AddChild(cs);
        field.AddChild(floor);
        layer = new RemoteLayer(field, builder, 1);
        for (int i = 0; i < Users.Length; i++)
        {
            int id = Users[i];
            var u = new FieldAddUser { ObjectId = id, User = new UserBlock { Name = "r" + id, CharacterId = 100 + id, Gender = 1 } };
            u.Position = new System.Numerics.Vector3(-1000, -1000 + 1000 * i, 10);
            u.Stats[0].Health = 100; u.Stats[2].Health = 100;
            layer.Tracker.Events.Enqueue(new UserAddedEvent(0, u, false));
        }
        layer._Process(0);
    }

    object RemoteOf(int id) => ((System.Collections.IDictionary)typeof(RemoteLayer).GetField("users", Private).GetValue(layer))[id];
    RemotePc PcOf(int id) => (RemotePc)RemoteOf(id)?.GetType().GetField("Pc").GetValue(RemoteOf(id));
    SkillMotion MotionOf(int id) => (SkillMotion)typeof(RemotePcStates).GetField("skillMotion", Private).GetValue(PcOf(id).States);

    public override void _PhysicsProcess(double delta)
    {
        frame++;
        if (frame < 60) { layer._Process(1f / 60f); return; }
        if (frame == 60)
        {
            foreach (int id in Users)
                Check(PcOf(id)?.ClientStateId == RemotePcStates.StateIdle, $"player {id} did not land: state {PcOf(id)?.ClientStateId}");
            if (fails.Count != 0) { Done(); return; }
            var dir = new System.Numerics.Vector3(0, 1, 0);   // m_kStart: not the rotation's forward
            foreach (int id in Users)
            {
                var p = PcOf(id).Position;
                start[id] = p;
                var at = new Vector3S((short)p.X, (short)p.Y, (short)p.Z);
                if (id == Synced)
                    layer.Tracker.Events.Enqueue(new SkillSyncedEvent(0, new SkillSync(700 + id, id, Skill, Level, 0, new System.Numerics.Vector3(at.X, at.Y, at.Z),
                        dir, new System.Numerics.Vector3(0, 0, RotZ), default, false, false, Speed)));
                else
                    layer.Tracker.Events.Enqueue(new SkillUsedEvent(0, new SkillUse(700 + id, 1, id, Skill, Level, 0, at, dir,
                        new System.Numerics.Vector3(0, 0, RotZ), id == Used ? Speed : 0f, false, false, 0, null)));
            }
            layer._Process(0);
            foreach (int id in Users)
            {
                Check(PcOf(id).ClientStateId == RemotePcStates.StateSkill, $"player {id}: the cast left state {PcOf(id).ClientStateId}");
                float want = id == Zero ? 0f : Speed;
                Check(MotionOf(id).Move.TargetDistance == want, $"player {id}: the record's +0x74 {MotionOf(id).Move.TargetDistance}, not {want}");
            }
            return;
        }
        layer._Process(1f / 60f);
        if (frame < 60 + 180) return;
        if (frame > 60 + 180) return;
        float r = RotZ * Mathf.Pi / 180f;
        var fwd = new System.Numerics.Vector3(Mathf.Sin(r), -Mathf.Cos(r), 0);
        var moved = new Dictionary<int, System.Numerics.Vector3>();
        foreach (int id in Users)
        {
            var m = PcOf(id).Position - start[id];
            m.Z = 0;
            moved[id] = m;
        }
        foreach (int id in new[] { Used, Synced })
        {
            float along = System.Numerics.Vector3.Dot(moved[id], fwd), off = (moved[id] - fwd * along).Length();
            Check(Mathf.Abs(along - Speed) < 2f && off < 2f, $"player {id}: moved {moved[id]} ({along:0.0} along the rotation, {off:0.0} off), not {Speed}");
        }
        Check(System.Numerics.Vector3.Distance(moved[Zero], moved[Used]) > 100f, $"speed 0 moved as speed {Speed}: {moved[Zero]}");
        GD.Print($"remote rush: skill {Skill}: speed 0 moved {moved[Zero]}, SkillUse speed {Speed} moved {moved[Used]}, SkillSync speed {Speed} moved {moved[Synced]}");
        Done();
    }

    void Done()
    {
        foreach (var f in fails) GD.PrintErr("FAIL " + f);
        GD.Print(fails.Count == 0 ? "remote rush: ok" : $"remote rush: {fails.Count} FAILED");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}

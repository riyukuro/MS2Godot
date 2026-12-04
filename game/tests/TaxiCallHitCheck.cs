using System.Collections.Generic;
using System.Reflection;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2.Ui;
using Ms2Godot.Movement;
using Ms2Godot.Net;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/taxi_call_hit.tscn, game data) of a hit on the own pc during the taxi call (StateTaxiCall 0x25),
/// through LiveSession's OnSkillDamage reaction (PC::vfunc_33, pc.cpp:885-958):
/// - A damage hit that keeps the state (no push, hitImmuneBreak 0) runs StateTaxiCall::vfunc_6 (@0x1417fdae0,
///   statetaxicalldata.cpp:320-326): in 0x65 the call ends and the body is back in its idle, the held Object_React_B gone
///   (StateIdle::vfunc_4, stateidle.cpp:167-191); in 0x69 the call runs on.
/// - The body hidden at the end of 0x67 (vfunc_23(1), :268) shows again when the call is left (vfunc_5, @0x1417fd600).
/// - A pushing hit changes the state to StateHit (pc.cpp:943): the call's vfunc_5 runs and the call is gone.
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class TaxiCallHitCheck : Node3D
{
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    const int Self = 9, Attacker = 99, TaxiField = 2000001;
    readonly List<string> fails = new();
    void Check(bool ok, string what) { if (!ok) fails.Add(what); }

    PackSet packs;
    ModelBuilder builder;
    RemoteLayer layer;
    LiveSession session;
    Player pc;
    readonly NxController.FaceGrids faceGrids = new();
    int frame;

    public override void _Ready()
    {
        packs = PackSet.Shared(Settings.DataDir);
        builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var field = new FieldStub(packs);
        AddChild(field);
        var floor = new StaticBody3D { CollisionLayer = 1, Position = new Vector3(0, -50, 0) };
        floor.SetMeta(FieldBuilder.GroupMeta, 0);
        var cs = new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(4000, 100, 4000) } };
        FieldBuilder.TagGround(cs, "stone");
        floor.AddChild(cs);
        field.AddChild(floor);
        layer = new RemoteLayer(field, builder, 1);
        var (visual, anim, md, bodyDir) = Ms2Godot.Look.PlayerLook.Build(builder, packs);
        pc = Player.Create(visual, anim, faceGrids);
        pc.Anims = ActionAnims.Load(packs, builder, md, anim, bodyDir);
        AddChild(pc);
        pc.SetProcess(false);
        pc.SetPhysicsProcess(false);
        session = new LiveSession { TaxiRandom01 = () => 0f };
        typeof(LiveSession).GetField("player", Private).SetValue(session, pc);
        typeof(LiveSession).GetField("remote", Private).SetValue(session, layer);
        typeof(LiveSession).GetField("selfObject", Private).SetValue(session, Self);
        layer._Process(0);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (++frame < 10) { layer._Process(1f / 60f); return; }
        if (frame > 10) return;
        var (kept, push) = Attacks();
        Check(kept.Skill != 0, "no attack without a push and hitImmuneBreak in the table");
        Check(push.Skill != 0, "no pushing attack in the table");
        if (fails.Count == 0) Run(kept, push);
        foreach (var f in fails) GD.PrintErr("FAIL " + f);
        GD.Print(fails.Count == 0 ? $"taxi call hit: kept {kept.Skill}, push {push.Skill}, ok" : $"taxi call hit: {fails.Count} FAILED");
        session.Free();
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    void Run((int, int, int) kept, (int, int, int) push)
    {
        // 0x65: a kept-state damage hit ends the call to the idle
        session.StartTaxiCall(TaxiField, 1);
        Check(session.TaxiCalling, "the call did not start");
        Check(InteractAnim() != null, "the call animation Object_React_B is not held");
        Hit(kept);
        Check(!session.TaxiCalling, "0x65: a kept-state damage hit leaves the taxi call running");
        Check(InteractAnim() == null, $"0x65: the call animation {InteractAnim()} still holds the idle body");
        Check(pc.State == Player.MoveState.Idle, $"0x65: kept-state hit put the body in {pc.State}");
        Reset();

        // 0x69: the hit is not taken, the body hidden since 0x67 stays hidden; leaving the call shows it
        session.StartTaxiCall(TaxiField, 1);
        var taxi = (TaxiCallState)typeof(LiveSession).GetField("taxiCall", Private).GetValue(session);
        while (taxi.Phase != TaxiCallState.Leave) taxi.Tick(0.05);
        Check(pc.Visual is { Visible: false }, "0x67 did not hide the body");
        Hit(kept);
        Check(session.TaxiCalling, "0x69: a kept-state damage hit ended the call");
        typeof(LiveSession).GetMethod("EndTaxiCall", Private).Invoke(session, null);
        Check(!session.TaxiCalling, "the call did not end");
        Check(pc.Visual is { Visible: true }, "leaving the call did not show the body");
        Reset();

        // a pushing hit: StateHit, the call left
        session.StartTaxiCall(TaxiField, 1);
        Hit(push);
        Check(pc.State == Player.MoveState.Hit, $"a pushing hit put the body in {pc.State}, not the hit");
        Check(!session.TaxiCalling, "a pushing hit (StateHit) leaves the taxi call running");
        Reset();
    }

    string InteractAnim() => (string)typeof(Player).GetField("interactAnim", Private).GetValue(pc);

    void Hit((int Skill, int Motion, int Attack) at) =>
        typeof(LiveSession).GetMethod("ReactToHits", Private).Invoke(session, new object[] { new SkillDamage
        {
            Mode = 1, OwnerId = Attacker, SkillId = at.Skill, Level = 1, Motion = (byte)at.Motion, AttackPoint = (byte)at.Attack,
            Position = new Vector3S(-200, 0, 0), DirectionShort = new Vector3S(1, 0, 0),
            Targets = { new HitTarget(Self, new[] { new Hit(0, -10) }, default, default) },
        } });

    void Reset()
    {
        typeof(LiveSession).GetMethod("EndTaxiCall", Private).Invoke(session, null);
        pc.Push.Reset();
        pc.CancelSkillSequence();
        pc.ReactIdle();
        pc.StopInteractAnim();
        if (pc.Visual != null) pc.Visual.Visible = true;
    }

    /// <summary>From the skill damage table: the first attack with no push, no grab and hitImmuneBreak 0 (a hit that keeps the
    /// idle on land), and the first that pushes on a level field with no lift and no grab.</summary>
    ((int Skill, int Motion, int Attack) Kept, (int Skill, int Motion, int Attack) Push) Attacks()
    {
        var tables = Ms2.Ui.GameTables.Shared(packs, GameOptions.StringLanguage);
        (int, int, int) kept = default, push = default;
        foreach (uint id in tables.SkillDamage.SkillIds)
        {
            for (int m = 0; m < 4; m++)
                for (int a = 0; a < 4; a++)
                {
                    if (layer.AttackDamage((int)id, 1, m, a) is not { } d || d.GrabTargetType != 0) continue;
                    if (kept.Item1 == 0 && d.GetPush(false) == 0 && d.HitImmuneBreak == 0) kept = ((int)id, m, a);
                    if (push.Item1 == 0 && d.GetPush(false) == 1 && d.PushDuration > 0f && d.PushDistance > 0f && d.PushUpDistance == 0f)
                        push = ((int)id, m, a);
                }
            if (kept.Item1 != 0 && push.Item1 != 0) break;
        }
        return (kept, push);
    }
}

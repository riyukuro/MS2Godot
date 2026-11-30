using System.Collections.Generic;
using System.Reflection;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2.Ui.Skills;
using Ms2Godot.Movement;
using Ms2Godot.Net;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/super_armor.tscn, game data) of the super armor a hit's push meets:
/// AdditionalCliList::GetSuperArmor (additionalcli_2.cpp:599-612), the larger of the cast skill's in StateSkill
/// (CSkillRecord::GetSuperArmor, skillrecord.cpp:410-415) and the buffs', and FUN_140970c10's hold (:622-660).
/// - The own player: a pushing record (OnSkillDamage mode 1 through LiveSession) on a cast of a superArmor 3 skill neither
///   pushes it nor puts it in StateHit; a superArmorBreak record does; a cast of a skill with no armor is pushed, and so is
///   the player once the armored cast's sequence is over.
/// - Other players (PC::vfunc_33 runs for every PC with its own state): a mode 1 pushing record pushes a plain one into
///   StateHit, and one casting a skill of no armor; it does not push one with a superArmor 3 buff, one casting a superArmor 3
///   skill, nor one in its invincible time (m_n1058); one with a push resistance of level 2 (special ability 0x27) is pushed
///   1 unit a frame slower (CEquipment::FUN_1411e0f90, equipment.cpp:705-718).
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class SuperArmorCheck : Node3D
{
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    const int Self = 9, Owner = 99;
    const string CastSeq = "attack_01_a";
    // the remote players: plain, a superArmor 3 buff, invincible, casting an armored skill, casting a plain one, push resist 2
    const int Plain = 21, Buffed = 22, Invincible = 23, ArmoredCast = 24, PlainCast = 25, Resist = 26;
    static readonly int[] Users = { Plain, Buffed, Invincible, ArmoredCast, PlainCast, Resist };
    const int ArmorBuff = 70000118;          // <MotionProperty superArmor="3">, no stun (both data sets)
    const int ArmoredSkill = 10100021, PlainSkill = 10100031;
    readonly List<string> fails = new();
    void Check(bool ok, string what) { if (!ok) fails.Add(what); }

    PackSet packs;
    RemoteLayer layer;
    LiveSession session;
    Player pc;
    readonly NxController.FaceGrids faceGrids = new();
    int frame;

    public override void _Ready()
    {
        packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var field = new FieldStub(packs);
        AddChild(field);
        var floor = new StaticBody3D { CollisionLayer = 1, Position = new Vector3(0, -50, 0) };
        floor.SetMeta(FieldBuilder.GroupMeta, 0);
        var cs = new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(4000, 100, 4000) } };
        FieldBuilder.TagGround(cs, "stone");
        floor.AddChild(cs);
        field.AddChild(floor);
        layer = new RemoteLayer(field, builder, 1);
        foreach (int id in Users)
        {
            // alive: the add's current hp (stat row 2) above 0 (RemoteLayer's hp 0 check)
            var u = new FieldAddUser { ObjectId = id, User = new UserBlock { Name = "r" + id, CharacterId = 100 + id, Gender = 1 } };
            u.Stats[0].Health = 100; u.Stats[2].Health = 100;
            layer.Tracker.Events.Enqueue(new UserAddedEvent(0, u, false));
        }
        var (visual, anim, md, bodyDir) = Ms2Godot.Look.PlayerLook.Build(builder, packs);
        pc = Player.Create(visual, anim, faceGrids);
        pc.Anims = ActionAnims.Load(packs, builder, md, anim, bodyDir);
        AddChild(pc);
        pc.SetProcess(false);
        pc.SetPhysicsProcess(false);
        session = new LiveSession();
        typeof(LiveSession).GetField("player", Private).SetValue(session, pc);
        typeof(LiveSession).GetField("remote", Private).SetValue(session, layer);
        typeof(LiveSession).GetField("selfObject", Private).SetValue(session, Self);
        layer._Process(0);
    }

    public override void _PhysicsProcess(double delta)
    {
        // the shown players land on the floor first
        if (++frame < 60) { layer._Process(1f / 60f); return; }
        if (frame > 60) return;
        var tables = Ms2.Ui.GameTables.Shared(packs, GameOptions.StringLanguage);
        var (push, breaker) = Attacks(tables);
        Check(push.Skill != 0, "no pushing attack without superArmorBreak in the table");
        Check(breaker.Skill != 0, "no pushing attack with superArmorBreak in the table");
        var armored = tables.Skills.Skills.GetSkillData(10100021);
        SkillData plain = null;
        foreach (var s in tables.Skills.Skills.Values)
            if (s.SuperArmor == 0 && s.Id >= 10000000) { plain = s; break; }
        Check(armored is { SuperArmor: 3, SuperArmorApplyFieldType: 0 }, $"skill 10100021's armor {armored?.SuperArmor}/{armored?.SuperArmorApplyFieldType}, not 3 everywhere");
        Check(plain != null, "no skill without a super armor");
        if (fails.Count == 0) OwnPlayer(push, breaker, armored, plain);
        if (fails.Count == 0) Remotes(push);

        foreach (var f in fails) GD.PrintErr("FAIL " + f);
        GD.Print(fails.Count == 0 ? $"super armor: push {push.Skill}, break {breaker.Skill}, ok" : $"super armor: {fails.Count} FAILED");
        session.Free();
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    /// <summary>The first level-1 attack that pushes (kind 1, a distance and a duration, no lift so a superArmor 2 would hold it
    /// too) without superArmorBreak, and the first that pushes with it.</summary>
    (( int Skill, int Motion, int Attack) Push, (int Skill, int Motion, int Attack) Break) Attacks(Ms2.Ui.GameTables tables)
    {
        (int, int, int) push = default, breaker = default;
        foreach (uint id in tables.SkillDamage.SkillIds)
        {
            for (int m = 0; m < 4; m++)
                for (int a = 0; a < 4; a++)
                {
                    if (layer.AttackDamage((int)id, 1, m, a) is not { } d || d.GetPush(false) != 1 || d.PushDuration <= 0f || d.PushDistance <= 0f) continue;
                    if (d.SuperArmorBreak == 0 && push.Item1 == 0 && d.PushUpDistance == 0f && d.GrabTargetType != 1) push = ((int)id, m, a);
                    if (d.SuperArmorBreak != 0 && breaker.Item1 == 0) breaker = ((int)id, m, a);
                }
            if (push.Item1 != 0 && breaker.Item1 != 0) break;
        }
        return (push, breaker);
    }

    static SkillDamage Record((int Skill, int Motion, int Attack) at, int target) => new()
    {
        Mode = 1, OwnerId = Owner, SkillId = at.Skill, Level = 1, Motion = (byte)at.Motion, AttackPoint = (byte)at.Attack,
        Position = new Vector3S(-200, 0, 0), DirectionShort = new Vector3S(1, 0, 0),
        Targets = { new HitTarget(target, new[] { new Hit(0, -10) }, default, default) },
    };

    /// <summary>The own player hit through LiveSession's OnSkillDamage reaction (PC::vfunc_33): whether its push started and
    /// whether it entered StateHit. The player is put back to idle with no push after.</summary>
    (bool Pushed, bool Hit) HitOwn((int, int, int) at)
    {
        typeof(LiveSession).GetMethod("ReactToHits", Private).Invoke(session, new object[] { Record(at, Self) });
        var r = (pc.Push.Running, pc.State == Player.MoveState.Hit);
        pc.Push.Reset();
        pc.CancelSkillSequence();
        pc.ReactIdle();
        return r;
    }

    /// <summary>A shown player's private Remote record.</summary>
    object RemoteOf(int id) => ((System.Collections.IDictionary)typeof(RemoteLayer).GetField("users", Private).GetValue(layer))[id];
    RemotePc PcOf(int id) => (RemotePc)RemoteOf(id)?.GetType().GetField("Pc").GetValue(RemoteOf(id));

    void Remotes((int, int, int) push)
    {
        foreach (int id in Users)
            Check(PcOf(id)?.ClientStateId == Ms2.Net.Replay.RemotePcStates.StateIdle, $"player {id} did not land: state {PcOf(id)?.ClientStateId}");
        if (fails.Count != 0) return;
        layer.BuffsOf(Buffed).Apply(new BuffPacket(BuffPacket.Add, Buffed, 1, Buffed, 0, new BuffState(0, 1_000_000, ArmorBuff, 1, 1, 1), 0));
        Check(layer.BuffsOf(Buffed).SuperArmor(false) == 3, $"buff {ArmorBuff} gives armor {layer.BuffsOf(Buffed).SuperArmor(false)}, not 3");
        var inv = (RemoteInvincible)RemoteOf(Invincible).GetType().GetField("Invincible").GetValue(RemoteOf(Invincible));
        inv.Blink.Start(60_000, 100000004, (uint)Time.GetTicksMsec());
        // the worn special abilities kept for the PC (CEquipment m_abilities): a knockback resistance of level 2
        RemoteOf(Resist).GetType().GetField("WornAbilities").SetValue(RemoteOf(Resist), new Dictionary<int, int> { [0x27] = 2 });
        void CastOf(int id, int skill) => layer.Tracker.Events.Enqueue(new SkillUsedEvent(0, new SkillUse(500 + id, 0, id, skill, 1, 0,
            default, new System.Numerics.Vector3(1, 0, 0), default, 1f, false, false, 0, null)));
        CastOf(ArmoredCast, ArmoredSkill);
        CastOf(PlainCast, PlainSkill);
        layer._Process(0);
        Check(PcOf(ArmoredCast).ClientStateId == Ms2.Net.Replay.RemotePcStates.StateSkill, $"the cast of {ArmoredSkill} left its player in state {PcOf(ArmoredCast).ClientStateId}");
        Check(PcOf(PlainCast).ClientStateId == Ms2.Net.Replay.RemotePcStates.StateSkill, $"the cast of {PlainSkill} left its player in state {PcOf(PlainCast).ClientStateId}");
        foreach (int id in Users) layer.Tracker.Events.Enqueue(new SkillDamageEvent(0, Record(push, id)));
        // a frame with a delta: a tick of 0 moves the push by 0, which ends it (CPushControl::vfunc_1)
        layer._Process(1f / 60f);
        string Of(int id) => $"pushed {PcOf(id).Pushed}, state {PcOf(id).ClientStateId}";
        bool Hit(int id) => PcOf(id) is { Pushed: true, ClientStateId: Ms2.Net.Replay.RemotePcStates.StateHit };
        Check(Hit(Plain), "a plain player: " + Of(Plain));
        Check(Hit(PlainCast), $"a player casting {PlainSkill}: " + Of(PlainCast));
        Check(PcOf(Buffed) is { Pushed: false, ClientStateId: Ms2.Net.Replay.RemotePcStates.StateIdle }, "a player with a superArmor 3 buff: " + Of(Buffed));
        Check(PcOf(Invincible) is { Pushed: false, ClientStateId: Ms2.Net.Replay.RemotePcStates.StateIdle }, "an invincible player: " + Of(Invincible));
        Check(PcOf(ArmoredCast) is { Pushed: false, ClientStateId: Ms2.Net.Replay.RemotePcStates.StateSkill }, $"a player casting {ArmoredSkill}: " + Of(ArmoredCast));
        float plainSpeed = PcOf(Plain).Push.Speed, resisted = PcOf(Resist).Push.Speed;
        Check(Hit(Resist) && Mathf.IsEqualApprox(resisted, Mathf.Max(0f, plainSpeed - 1f)),
            $"a player with push resistance 2: {Of(Resist)}, speed {resisted} against {plainSpeed}");
        GD.Print($"super armor: other players: plain and {PlainSkill} cast pushed, buff {ArmorBuff}, invincible and {ArmoredSkill} cast held, resist 2 speed {resisted} of {plainSpeed}");
    }

    bool Cast(SkillData skill) => pc.PlaySkillSequence(CastSeq, 1f, default, 0f, skill);

    void OwnPlayer((int, int, int) push, (int, int, int) breaker, SkillData armored, SkillData plain)
    {
        Check(HitOwn(push) == (true, true), "an idle player was not pushed into StateHit by the pushing attack");
        Check(Cast(armored), $"no {CastSeq} on the body");
        Check(pc.ClientStateId == Ms2.Ui.Skills.HitReaction.StateSkill, $"the cast left the player in state {pc.ClientStateId}");
        Check(pc.CastSuperArmor(false) == 3, $"the armored cast holds armor {pc.CastSuperArmor(false)}");
        var held = HitOwn(push);
        Check(held == (false, false), $"a cast of superArmor 3: pushed {held.Pushed}, StateHit {held.Hit}");
        Cast(armored);
        var broken = HitOwn(breaker);
        Check(broken.Pushed, "a superArmorBreak attack did not push the armored cast");
        Cast(plain);
        var normal = HitOwn(push);
        Check(normal == (true, true), $"a cast of no armor ({plain.Id}): pushed {normal.Pushed}, StateHit {normal.Hit}");
        Cast(armored);
        pc.CancelSkillSequence();
        Check(pc.CastSuperArmor(false) == 0, "the cast's armor stayed after its sequence");
        Check(HitOwn(push).Pushed, "the player was not pushed after the armored cast ended");
        GD.Print($"super armor: own cast of {armored.Id} holds the push, {plain.Id} is pushed, the break pushes {broken.Pushed}");
    }
}

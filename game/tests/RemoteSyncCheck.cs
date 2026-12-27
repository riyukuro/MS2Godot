using Godot;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2Godot.Movement;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/remote_sync.tscn) of the remote PC body (Net.RemotePc) on real physics and the female body's
/// action sequences: a stone floor and a water pool (entity shapes tagged as the field build tags them).
/// - Spawned above the stone, a remote PC falls (the pending StateFall, pcbase.cpp:792) and lands with one "land" on stone.
/// - A walk record moves it along the sender's camera at the run speed with the run sequence; its "run*" text keys
///   (loaded from female/female.xml as NiTextKeyExtraData::LoadBinary does) play steps on stone (PCBase::TextKeyEvent).
/// - A jump record jumps it; it lands by itself with one more "land" on stone.
/// - Spawned above the water, a remote PC lands with "land" on water and goes to the water idle (StateLand::vfunc_4).
/// - A cast on the water PC (RemotePc.PlaySkill with a one-shot skill sequence, as RemoteLayer.Casts.cs builds it) enters
///   StateSkill (PlayCastStartEffect's vfunc_59(0x10, .., 1)) and leaves it on its first frame for StateSwim
///   (StateSkill::vfunc_3: FUN_141675ed0, the hit report's entity is water).
/// - The same cast on the stone PC after its jump plays the cast sequence; a walk record without a skill id is dropped
///   there (FUN_1417db550); at the sequence's end (EndOfSequence -> FUN_1417f0070) it goes to StateIdle.
/// - A death record (state 0xc) on the stone PC (Net.RemoteDeath, as RemoteLayer wires it): the body hidden, DEAD playing, the
///   tomb built at the body with the bar; a hit gives the bar's stage and plays "hit{stage}". The revive-in-place death on
///   the water PC shows the body and plays MODEPVP_DEAD entry 1 with no tomb. An idle record leaves the death state:
///   the body shown, the tomb gone.
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class RemoteSyncCheck : Node3D
{
    readonly NxController.FaceGrids faceGrids = new();   // the scene is the field: one mesh face cache for its bodies (Field.FaceGrids)
    readonly List<string> fails = new();
    RemotePc stone, wet;
    readonly List<(string a, string g)> stoneFx = new(), wetFx = new();
    int frame;
    const float Dt = 1f / 60f;
    Vector3 walkStart;
    int jumpStates;
    string cast;
    int castStart, castEnd;
    const string CastSeq = "attack_01_a";
    PackSet packs;
    ModelBuilder builder;
    readonly RemoteDeath stoneDeath = new(), wetDeath = new();
    int? hitStage;

    public override void _Ready()
    {
        packs = PackSet.Shared(Settings.DataDir);
        builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        builder.TextureArchives = builder.TextureArchives.Prepend(ModelBuilder.ModelArchive).ToArray();
        Floor(new Vector3(0, -50, 0), new Vector3(2000, 100, 2000), 0, "stone");
        Floor(new Vector3(3000, -50, 0), new Vector3(2000, 100, 2000), MoveConfig.WaterGroup, "water");
        var md = builder.LoadModel("female/f_body.nif");
        RemotePc Make(string name, Vector3 at, List<(string, string)> fx)
        {
            var visual = builder.Build(md, "Female");
            var anim = visual.GetNode<AnimationPlayer>("Model/AnimationPlayer");
            var anims = ActionAnims.Load(packs, builder, md, anim, "female");
            var pc = RemotePc.Create(name, visual, anim, anims, MoveConfig.SceneGravity, at, 0, faceGrids);
            for (int kind = 0; kind < 3; kind += 2) { pc.SetStat(kind, MoveSpeedRate.MovementSpeedStat, 100); pc.SetStat(kind, MoveSpeedRate.MountSpeedStat, 100); }   // FieldAddUser's speeds: rate 1
            pc.Effects = (a, g, p, y) => fx.Add((a, g));
            AddChild(pc.Body);
            return pc;
        }
        stone = Make("Stone", new Vector3(0, 25, 0), stoneFx);
        var castKf = builder.LoadKf($"female/{CastSeq}.kf");
        var castAnim = ClipCache.Build(castKf, md);   // by its kf's cycle and with its text keys, as the game's cast clips
        ClipCache.Tell(castAnim, castKf);
        wet = Make("Wet", new Vector3(3000, 25, 0), wetFx);
        cast = "cast_" + CastSeq;
        wet.Anim.GetAnimationLibrary("").AddAnimation(cast, castAnim);
        if (!stone.Anim.GetAnimationLibrary("").HasAnimation(cast)) stone.Anim.GetAnimationLibrary("").AddAnimation(cast, castAnim);
        var run = stone.Anims.Name(ActionAnims.Act.Run);
        var keys = run != null && stone.Anims.Kf.TryGetValue(run, out var kf) ? string.Join(",", kf.TextKeys.Select(k => $"{k.time:0.###}:{k.text}")) : "-";
        GD.Print($"remote sync: run sequence '{run}' text keys [{keys}]");
    }

    void Floor(Vector3 center, Vector3 size, int group, string material)
    {
        var body = new StaticBody3D { CollisionLayer = 1u << group, Position = center };
        body.SetMeta(FieldBuilder.GroupMeta, group);
        var cs = new CollisionShape3D { Shape = new BoxShape3D { Size = size } };
        if (group != 0) cs.SetMeta(FieldBuilder.KindMeta, group);
        FieldBuilder.TagGround(cs, material);
        body.AddChild(cs);
        AddChild(body);
    }

    static SyncRecord Rec(int state, int sub, RemotePc pc, System.Numerics.Vector2 move)
    {
        var p = pc.Position;
        var s = new StateSync
        {
            State = (byte)state, SubState = (byte)sub, Position = new Vector3S((short)p.X, (short)p.Y, (short)p.Z),
            Speed = new Vector3S(57, 90, 0), Unknown1 = 2, SyncNumber = 0x7fffffff,   // the (0, 1) camera view
            Animation = (byte)((move.X == 0 ? 1 : move.X > 0 ? 2 : 0) + 4 * (move.Y == 0 ? 2 : move.Y > 0 ? 3 : 1)),
        };
        return SyncRecord.From(s);
    }

    public override void _PhysicsProcess(double delta)
    {
        frame++;
        if (frame == 3) { stone.Spawn(); wet.Spawn(); }
        if (frame < 3) return;
        stone.TakeKeys(); wet.TakeKeys();
        stone.Tick(Dt); wet.Tick(Dt);
        RestartCheck();
        switch (frame)
        {
            case 60:
                if (!stoneFx.SequenceEqual(new[] { ("land", "stone") })) fails.Add($"stone spawn landing {Fx(stoneFx)}");
                // the landing in water ends in SwimIdle_A, whose "walk" key sits at time 0: an activated sequence throws its keys from 0
                // (NiControllerSequence m_bNeedFirstTextKey), so the first update of the swim idle plays that step too
                if (!wetFx.SequenceEqual(new[] { ("land", "water"), ("walk", "water") })) fails.Add($"water spawn landing {Fx(wetFx)}");
                if (wet.States.Cur != RemotePcStates.StateIdle || wet.States.Sub != 7) fails.Add($"water: state {wet.States.Cur} sub {wet.States.Sub}");
                if (wet.Anim.CurrentAnimation != wet.Anims.Name(ActionAnims.Act.WaterIdle)) fails.Add($"water idle sequence {wet.Anim.CurrentAnimation}");
                wet.PlaySkill(cast, 1f, 10200001, false, wet.Position, 0f);
                walkStart = stone.Body.GlobalPosition;
                stoneFx.Clear();
                stone.States.Push(Rec(2, 0x18, stone, new System.Numerics.Vector2(0, 1)));
                break;
            case 62:
                if (wet.States.Cur != RemotePcStates.StateSwim) fails.Add($"water cast: state {wet.States.Cur}, not the swim");
                GD.Print($"remote sync: cast on water left for state {wet.States.Cur}");
                break;
            case 120:
            {
                float moved = (stone.Body.GlobalPosition - walkStart).Length();
                if (Mathf.Abs(moved - 350f * 59f / 60f) > 15f) fails.Add($"walk moved {moved:0.0}");
                if (stone.States.Cur != RemotePcStates.StateWalk) fails.Add($"walk state {stone.States.Cur}");
                if (stone.Anim.CurrentAnimation != stone.Anims.Name(ActionAnims.Act.Run)) fails.Add($"run sequence {stone.Anim.CurrentAnimation}");
                if (stoneFx.Count == 0) fails.Add("no step effects on stone");
                if (stoneFx.Any(f => f.g != "stone" || !f.a.StartsWith("run", StringComparison.Ordinal))) fails.Add($"steps {Fx(stoneFx)}");
                GD.Print($"remote sync: walk moved {moved:0.0} in 1 s, {stoneFx.Count} step effects {Fx(stoneFx)}");
                stoneFx.Clear();
                stone.States.StateChanged = s => { if (s == RemotePcStates.StateJump || s == RemotePcStates.StateLand) jumpStates = jumpStates * 10 + s; };
                stone.States.Push(Rec(6, 0x21, stone, default));
                break;
            }
            case 180:
            {
                if (jumpStates != 64) fails.Add($"jump states {jumpStates}");
                if (!stoneFx.SequenceEqual(new[] { ("land", "stone") })) fails.Add($"jump landing {Fx(stoneFx)}");
                stone.PlaySkill(cast, 1f, 10200001, false, stone.Position, 0f);
                castStart = frame;
                stone.States.StateChanged = s => { if (s != RemotePcStates.StateSkill && castEnd == 0) castEnd = frame; };
                break;
            }
            case 182:
                stone.States.Push(Rec(2, 0x18, stone, new System.Numerics.Vector2(0, 1)));
                break;
            case 190:
                if (stone.States.Cur != RemotePcStates.StateSkill) fails.Add($"cast state {stone.States.Cur}");
                if (stone.Anim.CurrentAnimation != cast) fails.Add($"cast sequence {stone.Anim.CurrentAnimation}, not {cast}");
                break;
            case 300:
            {
                float len = (float)stone.Anim.GetAnimation(cast).Length;
                if (castEnd == 0) fails.Add($"cast never ended (sequence {len:0.00} s)");
                else if (Mathf.Abs((castEnd - castStart) * Dt - len) > 0.1f) fails.Add($"cast ended after {(castEnd - castStart) * Dt:0.00} s, sequence {len:0.00} s");
                if (stone.States.Cur != RemotePcStates.StateIdle) fails.Add($"after the cast: state {stone.States.Cur} sub {stone.States.Sub}");
                if (stone.Anim.CurrentAnimation == cast) fails.Add($"after the cast: still the cast sequence");
                GD.Print($"remote sync: cast {cast} ({len:0.00} s) ended after {(castEnd - castStart) * Dt:0.00} s in state {stone.States.Cur} sub {stone.States.Sub}, sequence {stone.Anim.CurrentAnimation}");
                // LedgeAhead (skill controllers) on the shared ray: over the floor no ledge, 1500 on past the 1000 edge a ledge
                bool overFloor = stone.LedgeAhead(new System.Numerics.Vector3(1, 0, 0), 100f, 100f, 50f);
                bool pastEdge = stone.LedgeAhead(new System.Numerics.Vector3(0, 1, 0), 1500f, 100f, 50f);
                if (overFloor || !pastEdge) fails.Add($"LedgeAhead over floor {overFloor} (want False), past the edge {pastEdge} (want True)");
                GD.Print($"remote sync: LedgeAhead over floor {overFloor}, past edge {pastEdge}");
                stone.States.StateChanged = null;
                Vector3 Up(RemotePc p) => p.Body.GlobalPosition + new Vector3(0, 150, 0);
                stone.States.DeadEntered = () => stoneDeath.Enter(this, packs, builder, stone, () => Up(stone), false, 1);
                stone.States.DeadLeft = stone.LeaveDead;
                wet.States.DeadEntered = () => wetDeath.Enter(this, packs, builder, wet, () => Up(wet), true, 1);
                wet.States.DeadLeft = wet.LeaveDead;
                BlobShadow.Load(packs);
                foreach (var p in new[] { stone, wet })
                    if (p.Body.GetNodeOrNull<BlobShadow>(FieldShadows.ShadowNode) == null) BlobShadow.Add(p.Body, 50f, 1f);
                stone.States.Die(0);
                stone.States.Push(Rec(RemotePcStates.StateDead, 0, stone, default));
                wet.States.Die(0);
                wet.States.Push(Rec(RemotePcStates.StateDead, 0, wet, default));
                break;
            }
            case 320:
            {
                if (stone.States.Cur != RemotePcStates.StateDead) fails.Add($"death: state {stone.States.Cur}");
                if (stone.Visual.Visible) fails.Add("death: body shown");
                if (stone.Anim.CurrentAnimation != stone.Anims.Name(ActionAnims.Act.Dead)) fails.Add($"death: sequence {stone.Anim.CurrentAnimation}");
                var t = stoneDeath.Tomb;
                if (t == null || !IsInstanceValid(t)) fails.Add("death: no tomb");
                else if (t.GlobalPosition.DistanceTo(stone.Body.GlobalPosition) > 1f) fails.Add($"death: tomb at {t.GlobalPosition}, body at {stone.Body.GlobalPosition}");
                if (stoneDeath.Bar == null) fails.Add("death: no tomb bar");
                else if (!stoneDeath.Bar.IsProcessing()) fails.Add("death: tomb bar not processing with a tomb");
                if (wet.States.Cur != RemotePcStates.StateDead) fails.Add($"revive in place: state {wet.States.Cur}");
                if (!wet.Visual.Visible) fails.Add("revive in place: body hidden");
                var pvp = wet.Anims.NameAt(ActionAnims.Act.ModePvpDead, 1);
                if (pvp == null || wet.Anim.CurrentAnimation != pvp) fails.Add($"revive in place: sequence {wet.Anim.CurrentAnimation}, not {pvp}");
                if (wetDeath.Tomb != null) fails.Add("revive in place: a tomb");
                foreach (var p in new[] { stone, wet })
                    if (p.Body.GetNodeOrNull<BlobShadow>(FieldShadows.ShadowNode) is not { Enabled: false }) fails.Add($"death: {p.Body.Name}'s shadow not off (StateDead::vfunc_4's vfunc_31(false))");
                hitStage = stoneDeath.Hit(1, 5, 1, null, null, () => 0u);   // hit 1 of 5: stage 1 (the hit sound plays without a field audio: nothing)
                GD.Print($"remote sync: death sequence {stone.Anim.CurrentAnimation}, tomb {(t != null && IsInstanceValid(t) ? t.State.Initial : "none")}, revive in place {wet.Anim.CurrentAnimation}, hit stage {hitStage?.ToString() ?? "none"}");
                break;
            }
            case 330:
                if (hitStage == null) fails.Add("death: the hit gave no stage");
                else if (stoneDeath.Bar?.LastLabel != "hit" + hitStage) fails.Add($"death: bar label {stoneDeath.Bar?.LastLabel}, not hit{hitStage}");
                stone.States.SetDead(false);
                stone.States.Push(Rec(RemotePcStates.StateIdle, 0, stone, default));
                break;
            case 370:
            {
                if (stone.States.Cur == RemotePcStates.StateDead) fails.Add("revival: still dead");
                if (!stone.Visual.Visible) fails.Add("revival: body hidden");
                bool shadowOn = stone.Body.GetNodeOrNull<BlobShadow>(FieldShadows.ShadowNode) is { Enabled: true };
                if (!shadowOn) fails.Add("revival: shadow not on (StateDead::vfunc_5's vfunc_31(true))");
                if (stoneDeath.Tomb != null && IsInstanceValid(stoneDeath.Tomb)) fails.Add("revival: tomb kept");
                bool barRuns = stoneDeath.Bar != null && IsInstanceValid(stoneDeath.Bar) && stoneDeath.Bar.IsProcessing();
                if (barRuns) fails.Add("revival: tomb bar still processing without a tomb");
                GD.Print($"remote sync: after the idle record state {stone.States.Cur}, body shown {stone.Visual.Visible}, bar processing {barRuns}");
                stoneDeath.Free(); wetDeath.Free();
                bool ok = fails.Count == 0;
                GD.Print($"remote sync: {(ok ? "ok" : "FAIL\n  " + string.Join("\n  ", fails))}");
                GetTree().Quit(ok ? 0 : 1);
                break;
            }
        }
    }

    int restartFrame, restartBefore;
    List<(double time, string text)> RunKeys() => stone.Anims.Kf.TryGetValue(stone.Anims.Name(ActionAnims.Act.Run), out var kf)
        ? kf.TextKeys.Where(k => k.text.StartsWith("run", StringComparison.Ordinal)).ToList() : new();

    /// <summary>A forced play of the sequence that is playing (a walk's rate change) reactivates it from 0
    /// (animationmanager.cpp:274-284): the next frame throws the keys from 0 to the new position once, and not the keys up to the
    /// old position again with the position left where it was.</summary>
    void RestartCheck()
    {
        if (restartFrame == 0 && frame >= 100 && frame < 119 && stone.States.Cur == RemotePcStates.StateWalk)
        {
            double p = stone.Anim.CurrentAnimationPosition;
            if (RunKeys().Count(k => k.time <= p) == 0 || p < 0.1) return;
            restartFrame = frame; restartBefore = stoneFx.Count;
            stone.PlayAction((int)ActionAnims.Act.Run, 1f, true);
        }
        else if (restartFrame != 0 && frame == restartFrame + 1)
        {
            double p = stone.Anim.CurrentAnimationPosition;
            int want = RunKeys().Count(k => k.time <= p), added = stoneFx.Count - restartBefore;
            if (added != want) fails.Add($"same-name restart: {added} step effects on the next frame (position {p:0.###}), want {want}");
            if (p > 3 * Dt) fails.Add($"same-name restart: position {p:0.###} after the restart, not back at the start");
            GD.Print($"remote sync: restart at frame {restartFrame}: {added} step effects, position {p:0.###}");
        }
        if (frame == 119 && restartFrame == 0) fails.Add("same-name restart: no frame with a step key passed in the first second of the walk");
    }

    static string Fx(List<(string a, string g)> l) => "[" + string.Join(",", l.Select(f => f.a + "/" + f.g)) + "]";
}

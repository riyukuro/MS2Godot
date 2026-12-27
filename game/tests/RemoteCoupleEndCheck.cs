using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2.Ui;
using Ms2.Ui.Skills;
using Ms2Godot.Movement;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/remote_couple_end.tscn) of the animations of another player's couple emotion:
/// StateCoupleEmotion::EndOfSequence (statecoupleemotion.cpp:627-652) plays the next one at the "end" key of the current one,
/// so at the body's pace: a body whose animations run at half speed keeps each one to its end. A looping emotion plays its
/// last one again from the start, the others stay on it. The first couple skill of the data with several animations and the
/// first looping one are played, both by a female body with a male partner.
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class RemoteCoupleEndCheck : Node3D
{
    const float Dt = 1f / 60f, Pace = 0.5f;
    const int Me = 11, Partner = 12;
    readonly NxController.FaceGrids faceGrids = new();
    readonly List<string> fails = new();
    PackSet packs;
    GameTables tables;
    Func<string, Vector3, RemotePc> make;
    int frame, played;

    public override void _Ready()
    {
        packs = PackSet.Shared(Settings.DataDir);
        tables = GameTables.Shared(packs, "en");
        var spec = ModelBuilder.SharedSpec(Settings.NifXml);
        var builder = new ModelBuilder(spec, packs);
        builder.TextureArchives = builder.TextureArchives.Prepend(ModelBuilder.ModelArchive).ToArray();
        var floor = new StaticBody3D { CollisionLayer = 1, Position = new Vector3(0, -50, 0) };
        floor.SetMeta(FieldBuilder.GroupMeta, 0);
        var shape = new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(4000, 100, 4000) } };
        FieldBuilder.TagGround(shape, "stone");
        floor.AddChild(shape);
        AddChild(floor);
        var md = builder.LoadModel("female/f_body.nif");
        make = (name, at) =>
        {
            var visual = builder.Build(md, "Female");
            var anim = visual.GetNode<AnimationPlayer>("Model/AnimationPlayer");
            anim.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
            var pc = RemotePc.Create(name, visual, anim, ActionAnims.Load(packs, builder, md, anim, "female"), MoveConfig.SceneGravity, at, 0, faceGrids);
            AddChild(pc.Body);
            pc.CoupleObjectId = Me;
            pc.CoupleGender = 1;
            pc.CoupleGenderOf = _ => 0;
            pc.CouplePartnerOf = _ => new CouplePartnerView(default, 0, 0, -1);
            pc.CoupleSkillRow = id => tables.Skills.GetSkillData(id);
            pc.CoupleTable = () => tables.CoupleEmotions;
            pc.CouplePathLoader = (path, owner, peer) =>
            {
                string entry = path["Data/Resource/Model/Path/".Length..].ToLowerInvariant();
                return packs.Exists("Resource/Model/Path", entry)
                    ? CouplePath.Load(NifFile.Load(spec, packs.Read("Resource/Model/Path", entry)), owner, peer) : null;
            };
            pc.HookCouple();
            return pc;
        };
    }

    public override void _PhysicsProcess(double delta)
    {
        if (++frame != 3) return;   // the floor is in the physics space
        var rows = tables.Skills.Skills.Rows.Where(s => s.MainType == EmotionCast.MainTypeCouple).OrderBy(s => s.Id)
            .Select(s => (s.Id, Info: CoupleEmotionTable.Init(tables.CoupleEmotions.GetData(unchecked((uint)s.Param1)), 1, 0, true)))
            .Where(r => r.Info is { LastAni: >= 0 }).ToList();
        var several = rows.FirstOrDefault(r => r.Info.LastAni > 0);
        var loops = rows.FirstOrDefault(r => r.Info.Loop && r.Info != several.Info);
        var once = rows.FirstOrDefault(r => !r.Info.Loop && r.Info != several.Info);
        foreach (var (id, info) in new[] { several, loops, once })
            if (info != null) PlayThrough(unchecked((int)id), info);
        if (played < 2) fails.Add($"only {played} kinds of couple emotions in {rows.Count} skills");
        foreach (var f in fails) GD.PrintErr("remote couple end: " + f);
        GD.Print(fails.Count == 0 ? "remote couple end: OK" : "remote couple end: FAIL");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    void PlayThrough(int skill, CoupleEmotionTable.AnimInfo info)
    {
        string who = $"skill {skill} ({string.Join(", ", info.AniNames)}{(info.Loop ? ", loops" : "")})";
        var pc = make($"Couple{++played}", new Vector3(500 * played, 25, 0));
        void Frame()
        {
            pc.TakeKeys();
            pc.Tick(Dt);
            if (pc.Anim.Active && pc.Anim.IsPlaying()) pc.Anim.Advance(Dt);
        }
        pc.Spawn();
        for (int i = 0; i < 60; i++) Frame();
        var tail = new CoupleEmotionState();
        tail.Enter(new CoupleEmotionStart(unchecked((uint)skill), Partner, Me, default, default), CoupleEmotionState.Playing);
        var s = new StateSync { State = RemotePcStates.StateCoupleEmotion, SubState = CoupleEmotionState.Playing,
            Flags = StateSync.Flag.Flag1, Flag1Value = skill, SpecialTail = tail.SyncTail(), SyncNumber = 0x7fffffff };
        var p = pc.Position;
        s.Position = new Vector3S((short)p.X, (short)p.Y, (short)p.Z);
        pc.States.Push(SyncRecord.From(s));
        for (int i = 0; i < 10 && pc.States.Cur != RemotePcStates.StateCoupleEmotion; i++) Frame();
        string first = pc.Anims.Sequence(info.AniName(0));
        if (pc.States.Cur != RemotePcStates.StateCoupleEmotion || pc.Anim.CurrentAnimation != first)
        { fails.Add($"{who}: state {pc.States.Cur}, playing '{pc.Anim.CurrentAnimation}', not the couple state on '{first}'"); return; }
        // two passes of the last one after all of them
        for (int pass = 0; pass <= info.LastAni + 2; pass++)
        {
            int ani = Math.Min(pass, info.LastAni);
            string want = pc.Anims.Sequence(info.AniName(ani));
            double length = pc.Anims.Kf[want].Duration;
            bool waits = pass > info.LastAni && !info.Loop;   // the last one was played: nothing starts any more
            int ends = pc.SequenceEnds, frames = 0, limit = (int)(length / Pace / Dt) + 60;
            double Played() => frames * Dt * Pace;   // a looping clip's own position is past its start again at the end
            for (; frames < limit; frames++)
            {
                if (pc.States.CoupleAni != ani) break;
                if (!waits && pc.Anim.CurrentAnimation != want && pc.SequenceEnds == ends && !pc.SequenceEnded && Played() < length - 0.1)
                { fails.Add($"{who}: '{pc.Anim.CurrentAnimation}' plays at {frames} frames, not '{want}'"); return; }
                if (pc.SequenceEnds != ends) break;
                pc.Anim.SpeedScale = Pace;   // a new start plays at the full pace
                Frame();
            }
            if (waits)
            {
                // a clip without a loop has ended for good, a looping one goes round without a new start
                if (pc.States.CoupleAni != info.LastAni) fails.Add($"{who}: animation {pc.States.CoupleAni} after the last one");
                break;
            }
            if (pc.SequenceEnds == ends) { fails.Add($"{who}: '{want}' has no end in {limit} frames (at {Played():0.00} of {length:0.00} s, animation {pc.States.CoupleAni})"); return; }
            if (Played() < length - 0.1) fails.Add($"{who}: '{want}' was left at {Played():0.00} of {length:0.00} s");
            int next = info.Loop ? Math.Min(ani + 1, info.LastAni) : Math.Min(pass + 1, info.LastAni);
            if (pc.States.CoupleAni != next) fails.Add($"{who}: animation {pc.States.CoupleAni} after '{want}', not {next}");
            GD.Print($"remote couple end: {who}: '{want}' ({length:0.00} s) left at {Played():0.00} s after {frames} frames, then {pc.States.CoupleAni}");
        }
        pc.Body.QueueFree();
    }
}

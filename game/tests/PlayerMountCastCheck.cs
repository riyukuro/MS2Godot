using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Godot;
using Ms2.Formats.Pack;
using Ms2Godot.Movement;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/player_mount_cast.tscn) of the own cast while riding. MyPC in StateRide passes the skill
/// state's vfunc_59(0x10) to its ridee (PCBase::vfunc_59, pcbase.cpp:1107-1110), so StateSkill runs on the mount:
/// FUN_1417f0940 (stateskill.cpp:2206-2251) plays the motion's sequence from the mount's kfm, and the rider keeps playing by
/// the ridee's state (StateRide::vfunc_9, statemanager.cpp:1119-1185: rideAniPC for 0x10). At the sequence's end
/// (FUN_1417ee120) the mount goes back to its idle.
/// The mount is the first riding row (in id order) with a kfm whose skill set (basic skillSetID) has a skill castable while
/// riding (not IsUnrideOnUse) with a sequence on that kfm; that skill's first level and motion is cast.
/// - the cast plays on the mount, not on the rider; the rider's own sequence stays its riding pose;
/// - the ridee state is the skill state (0x10) while it plays, idle (1) after; the mount plays its idle again.
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class PlayerMountCastCheck : Node3D
{
    readonly NxController.FaceGrids faceGrids = new();
    readonly List<string> fails = new();
    Player pc;
    MethodInfo step;
    PackSet packs;
    ModelBuilder builder;
    int frames;
    const float Dt = 1f / 60;

    public override void _Ready()
    {
        packs = PackSet.Shared(Settings.DataDir);
        builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        builder.TextureArchives = builder.TextureArchives.Prepend(ModelBuilder.ModelArchive).ToArray();
        var sb = new StaticBody3D { Position = new Vector3(0, -50, 0) };
        sb.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(4000, 100, 4000) } });
        AddChild(sb);
        var (visual, anim, md, bodyDir) = Ms2Godot.Look.PlayerLook.Build(builder, packs);
        pc = Player.Create(visual, anim, faceGrids);
        pc.Anims = ActionAnims.Load(packs, builder, md, anim, bodyDir);
        AddChild(pc);
        pc.SetProcess(false);
        pc.SetPhysicsProcess(false);
        pc.ScriptDriven = true;
        pc.Live = true;
        pc.BoundsMin = new Vector3(-2000, -2000, -1000);
        pc.BoundsMax = new Vector3(2000, 2000, 1000);
        pc.GlobalPosition = new Vector3(0, 5, 0);
        step = typeof(Player).GetMethod("Step", BindingFlags.Instance | BindingFlags.NonPublic);
    }

    void Steps(int n)
    {
        for (int i = 0; i < n; i++)
        {
            step.Invoke(pc, new object[] { (double)Dt });
            pc.Anim.Advance(Dt);
            pc.Mount?.Anim?.Advance(Dt);
        }
    }

    void Expect(bool ok, string what) { if (!ok) fails.Add(what); }

    public override void _Process(double delta)
    {
        if (++frames != 5) return;
        try { MountedCast(); }
        catch (System.Exception e) { fails.Add($"{e.InnerException ?? e}"); }
        SetProcess(false);
        GD.Print($"player mount cast: {(fails.Count == 0 ? "ok" : "FAIL\n  " + string.Join("\n  ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    /// <summary>The first riding row with a castable set skill whose first motion's sequence the row's kfm has.</summary>
    (Mount, uint, string, float) FindRideSkill()
    {
        var tables = Ms2.Ui.GameTables.Shared(packs, "en");
        var ids = packs.List("Xml").Where(e => e.StartsWith("riding/") && e.Count(c => c == '/') == 1 && e.EndsWith(".xml"))
            .Select(e => int.TryParse(e[7..^4], out var id) ? id : -1).Where(id => id > 0).OrderBy(id => id);
        foreach (int rid in ids)
        {
            RideData d;
            try { d = RideData.Load(packs, rid); } catch (System.Exception) { continue; }
            if (d == null || string.IsNullOrEmpty(d.Kfm) || d.SkillSetId == 0 || tables.SkillSets.Get(d.SkillSetId) is not { } set) continue;
            foreach (int sid in set.SkillIds)
            {
                var skill = tables.Skills.Skills.GetSkillData((uint)sid);
                if (skill == null || skill.IsUnrideOnUse) continue;
                var mo = skill.GetLevelData(1)?.Motions.FirstOrDefault();
                if (string.IsNullOrEmpty(mo?.SequenceName)) continue;
                Mount m;
                try { m = Mount.Load(packs, builder, rid); } catch (System.IO.FileNotFoundException) { break; }
                if (m.SequenceKey(mo.SequenceName, false) != null) return (m, (uint)sid, mo.SequenceName, Mathf.Max(mo.SequenceSpeed, 0.1f));
                break;
            }
        }
        return (null, 0, null, 0);
    }

    void MountedCast()
    {
        var (m, sid, seq, speed) = FindRideSkill();
        Expect(m != null, "no riding row with a castable skill set sequence on its kfm");
        if (m == null) return;
        pc.RideOn(m);
        Steps(20);
        string riderIdle = pc.CurrentAnim, mountIdle = m.Current;
        string castKey = m.SequenceKey(seq, false);
        string riderPose = pc.Anims.Sequence(Ms2.Net.Replay.StateRideAnim.For(0x10, 0, m.Data.Rider, false), true);
        Expect(pc.PlaySkillSequence(seq, speed, default, pc.FacingRotZ), $"riding {m.Data.Id}: skill {sid} {seq} did not play");
        Steps(1);
        Expect(m.Current == castKey && m.Anim.CurrentAnimation == castKey, $"cast: the mount plays {m.Anim.CurrentAnimation} ({m.Current}), want {castKey}");
        Expect(pc.SkillSequence == castKey, $"cast: the own skill sequence is {pc.SkillSequence}, want {castKey}");
        Expect(pc.RideeStateIds.State == 0x10, $"cast: the ridee state is {pc.RideeStateIds.State:x}, want 10");
        Expect(pc.CurrentAnim != castKey && pc.Anim.CurrentAnimation != castKey, $"cast: the rider plays the mount's {castKey}");
        Expect(riderPose != null && pc.CurrentAnim == riderPose, $"cast: the rider plays {pc.CurrentAnim}, want its riding pose {riderPose} (idle {riderIdle})");
        // half way the cast still plays on the mount, the rider still seated
        double len = m.Anim.GetAnimation(castKey).Length / speed;
        Steps((int)(len / 2 / Dt));
        Expect(m.Current == castKey && m.Anim.IsPlaying() && pc.SkillSequence == castKey, $"half way: mount {m.Current} playing {m.Anim.IsPlaying()}, skill {pc.SkillSequence}");
        Expect(pc.CurrentAnim == riderPose, $"half way: the rider plays {pc.CurrentAnim}, want {riderPose}");
        // past its end: back to idle, the mount on its idle sequence
        Steps((int)(len / 2 / Dt) + 30);
        Expect(pc.SkillSequence == null && pc.RideeStateIds.State == 1, $"end: skill {pc.SkillSequence}, ridee state {pc.RideeStateIds.State:x}");
        Expect(m.Current == mountIdle, $"end: the mount plays {m.Current}, want its idle {mountIdle}");
        Expect(pc.CurrentAnim == riderIdle, $"end: the rider plays {pc.CurrentAnim}, want {riderIdle}");
        GD.Print($"player mount cast: riding {m.Data.Id} skill {sid} {seq} ({len:F2} s) on the mount, rider {riderPose} during, {riderIdle} / mount {mountIdle} after");
        pc.RideOff();
    }
}

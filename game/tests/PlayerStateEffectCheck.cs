using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Ui;
using Ms2.Ui.Skills;
using Ms2Godot.Movement;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/player_state_effect.tscn) of the own pc's state effects (State::FUN_1417b92a0 /
/// FUN_1417b9310, state.cpp:934-949) over every emotion of Table/StateEffectPC.xml, for both genders, on the built model:
/// - EnterEmotion (StateEmotion::vfunc_4, stateemotionidle.cpp:233) keeps the gosEmotion rows' effects of that emotion
///   (a chair emotion's chair) when the skill is main type 0xe, none for another main type;
/// - StateEmotionIdle's entry (:686) stops them and keeps the gosEmotionIdle rows' effects;
/// - the exit to StateIdle stops each kept effect once and keeps none.
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class PlayerStateEffectCheck : Node3D
{
    readonly NxController.FaceGrids faceGrids = new();
    readonly List<string> fails = new();
    readonly List<string> spawned = new();
    readonly List<int> stopped = new();
    readonly object layer = new();
    Player pc;
    PackSet packs;
    MethodInfo enter, enterIdle;
    int frames, next;

    public override void _Ready()
    {
        packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        builder.TextureArchives = builder.TextureArchives.Prepend(ModelBuilder.ModelArchive).ToArray();
        var (visual, anim, md, bodyDir) = Ms2Godot.Look.PlayerLook.Build(builder, packs);
        pc = Player.Create(visual, anim, faceGrids);
        pc.Gender = bodyDir == "male" ? 0 : 1;
        pc.Anims = ActionAnims.Load(packs, builder, md, anim, bodyDir);
        AddChild(pc);
        pc.SetProcess(false);
        pc.SetPhysicsProcess(false);
        pc.ScriptDriven = true;
        pc.SetFace(Ms2Godot.Look.FaceTexture.For(visual, builder, packs, pc.Gender));
        enter = typeof(Player).GetMethod("Enter", BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(Player.MoveState) }, null);
        enterIdle = typeof(Player).GetMethod("EnterEmotionIdle", BindingFlags.Instance | BindingFlags.NonPublic);
    }

    void Expect(bool ok, string what) { if (!ok) fails.Add(what); }

    public override void _Process(double delta)
    {
        if (++frames != 5) return;
        try { Run(); }
        catch (System.Exception e) { fails.Add($"{e.InnerException ?? e}"); }
        SetProcess(false);
        GD.Print($"player state effect: {(fails.Count == 0 ? "ok" : "FAIL\n  " + string.Join("\n  ", fails.Take(40)))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    void Run()
    {
        var table = StateEffectPcTable.Load(packs);
        var skills = GameTables.Shared(packs, GameOptions.StringLanguage).Skills.Skills;
        pc.StateEffects.Table = () => table;
        pc.StateEffects.Spawn = f => { spawned.Add(f); return ++next; };
        pc.StateEffects.Stop = stopped.Add;
        pc.StateEffects.Scope = () => layer;
        Expect(table.Rows.Count > 0, "no StateEffectPC rows");

        int emotions = 0, kept = 0, notEmotion = 0, noRow = 0;
        foreach (int id in table.Rows.Select(r => r.EmotionSkillId).Distinct())
        {
            var row = skills.GetSkillData((uint)id);
            if (row == null) { noRow++; continue; }
            emotions++;
            foreach (int g in new[] { 0, 1 })
            {
                pc.Gender = g;
                string at = $"emotion {id} gender {g}";
                List<string> Want(int state) => row.MainType == EmotionCast.MainTypeEmotion
                    ? table.Effects(state, g, id).ToList() : new List<string>();
                spawned.Clear(); stopped.Clear();
                enter.Invoke(pc, new object[] { Player.MoveState.Idle });
                pc.EnterEmotion(row);
                var want = Want(StateEffectPcTable.Emotion);
                Expect(pc.State == Player.MoveState.Emotion, $"{at}: not in StateEmotion ({pc.State})");
                Expect(spawned.SequenceEqual(want), $"{at}: StateEmotion kept [{string.Join(", ", spawned)}], the rows' [{string.Join(", ", want)}]");
                if (row.MainType != EmotionCast.MainTypeEmotion) { notEmotion++; enter.Invoke(pc, new object[] { Player.MoveState.Idle }); continue; }
                kept += spawned.Count;
                var ids = pc.StateEffects.Ids.ToList();

                spawned.Clear();
                enterIdle.Invoke(pc, null);
                want = Want(StateEffectPcTable.EmotionIdle);
                Expect(pc.State == Player.MoveState.EmotionIdle, $"{at}: not in StateEmotionIdle ({pc.State})");
                Expect(stopped.SequenceEqual(ids), $"{at}: StateEmotion's exit stopped [{string.Join(", ", stopped)}] of [{string.Join(", ", ids)}]");
                Expect(spawned.SequenceEqual(want), $"{at}: StateEmotionIdle kept [{string.Join(", ", spawned)}], the rows' [{string.Join(", ", want)}]");
                kept += spawned.Count;
                ids = pc.StateEffects.Ids.ToList();

                stopped.Clear();
                enter.Invoke(pc, new object[] { Player.MoveState.Idle });
                Expect(stopped.SequenceEqual(ids) && pc.StateEffects.Ids.Count == 0,
                    $"{at}: StateEmotionIdle's exit stopped [{string.Join(", ", stopped)}] of [{string.Join(", ", ids)}]");
            }
        }
        Expect(kept > 0, "no state effect kept");
        GD.Print($"player state effect: {emotions} emotions with rows ({noRow} without a skill row, {notEmotion / 2} not main type 0xe), {kept} effects kept, {fails.Count} bad");
        ExitPaths(table, skills);
    }

    /// <summary>
    /// Every way out of the two emotion states (a move, a jump, a skill's idle, a hit, death, a swim, a ladder, the couple and
    /// trigger emotions, StateEmotion entered again with bForce, ...): Enter runs the old state's exit (State::vfunc_5, whose
    /// FUN_1417b9310 stops the kept ids, state.cpp:614-619), so no kept effect outlives the state, whatever the next one is.
    /// </summary>
    void ExitPaths(StateEffectPcTable table, Ms2.Ui.Skills.SkillDataTable skills)
    {
        int paths = 0, before = fails.Count;
        foreach (int id in table.Rows.Select(r => r.EmotionSkillId).Distinct())
        {
            var row = skills.GetSkillData((uint)id);
            if (row == null || row.MainType != EmotionCast.MainTypeEmotion) continue;
            foreach (int g in new[] { 0, 1 })
            {
                pc.Gender = g;
                foreach (bool idle in new[] { false, true })
                    foreach (Player.MoveState s in System.Enum.GetValues<Player.MoveState>())
                    {
                        if (s == Player.MoveState.EmotionIdle && idle) continue;   // entered only from StateEmotion's end
                        string at = $"emotion {id} gender {g}: {(idle ? "StateEmotionIdle" : "StateEmotion")} -> {s}";
                        try
                        {
                            enter.Invoke(pc, new object[] { Player.MoveState.Idle });
                            pc.EnterEmotion(row);
                            if (idle) enterIdle.Invoke(pc, null);
                            var ids = pc.StateEffects.Ids.ToList();
                            if (ids.Count == 0) continue;   // this gender and state keep nothing
                            stopped.Clear();
                            if (s == Player.MoveState.Emotion) pc.EnterEmotion(row);
                            else if (s == Player.MoveState.EmotionIdle) enterIdle.Invoke(pc, null);
                            else enter.Invoke(pc, new object[] { s });
                            paths++;
                            var left = pc.StateEffects.Ids.ToList();
                            bool again = s is Player.MoveState.Emotion or Player.MoveState.EmotionIdle;
                            Expect(stopped.SequenceEqual(ids) && (again || left.Count == 0),
                                $"{at}: stopped [{string.Join(", ", stopped)}] of [{string.Join(", ", ids)}], kept [{string.Join(", ", left)}]");
                        }
                        catch (System.Exception e) { fails.Add($"{at}: {e.InnerException ?? e}"); }
                    }
            }
        }
        enter.Invoke(pc, new object[] { Player.MoveState.Idle });
        Expect(paths > 0, "no exit path tested");
        GD.Print($"player state effect: {paths} exit paths out of the emotion states, {fails.Count - before} bad");
    }
}

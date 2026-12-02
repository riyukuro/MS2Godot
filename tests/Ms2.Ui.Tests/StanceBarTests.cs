using System.Xml.Linq;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The stance gauge (uistancebar, UIStanceBar 0x4f9a): Table/stance.xml names the stance effects, the own PC's add of one starts
/// the gauge (additionalcli_2.cpp:195-196 -> additionalcli_1.cpp:245-257), a modify of an effect the own PC cast moves its time
/// or its step (:170-183, :472-497), and the stop of the stance effect stops it (:299-310).
/// </summary>
public partial class HudTests
{
    sealed class StanceRecorder : IStanceBar
    {
        public readonly List<string> Calls = new();
        public void StartStance(uint remain, uint duration) => Calls.Add($"start {remain} {duration}");
        public void StopStance() => Calls.Add("stop");
        public void UpdateTime(uint remain) => Calls.Add($"time {remain}");
        public void UpdateStep(int step) => Calls.Add($"step {step}");
    }

    const uint StanceEffect = 500, HitCountEffect = 501, OtherEffect = 502;

    /// <summary>Two rows on the same stance effect (the first stays) and a hit count row with steps at 0, 20 and 35 hits.</summary>
    static StanceTable StanceRows() => StanceTable.Parse(XDocument.Parse(
        "<ms2>" +
        "<v stanceAdditionalID='500' hitCountAdditinoalID='501' damageSkillIDs='7,8' finishStanceSkillIDs='9'>" +
        "<level level='1' hitCount='0' multiplyDamageRate='0' maxAccDamageRate='0'/>" +
        "<level level='2' hitCount='20' multiplyDamageRate='300' maxAccDamageRate='50000'/>" +
        "<level level='3' hitCount='35' multiplyDamageRate='500' maxAccDamageRate='100000'/></v>" +
        "<v stanceAdditionalID='500' hitCountAdditinoalID='503' finishStanceSkillIDs='9,10'><level level='7' hitCount='0'/></v>" +
        "</ms2>"));

    static AdditionalLevelData StanceLevel(uint id, ushort level) =>
        new() { Level = level, DurationTick = 30000, MaxBuffCount = 99, Parent = new AdditionalData { Id = id } };

    static BuffPacket StanceAdd(int key, uint id, uint start, uint end, int caster = 1, int count = 1) =>
        new(BuffPacket.Add, 1, key, caster, 0, new BuffState(start, end, id, 1, count, 1), 0);
    static BuffPacket StanceModify(int key, uint id, uint start, uint end, int count, int caster = 1) =>
        new(BuffPacket.Modify, 1, key, caster, BuffPacket.ModifyState, new BuffState(start, end, id, 1, count, 1), null);
    static BuffPacket StanceRemove(int key, int caster = 1) => new(BuffPacket.Remove, 1, key, caster, 0, null, null);

    [Test]
    public void StanceTableKeepsTheFirstRowOfAnIdAndPicksTheLevelByHitCount()
    {
        var t = StanceRows();
        Assert.That((t.HasStance(500), t.HasStance(501), t.HasHitCountStance(501), t.HasHitCountStance(503)), Is.EqualTo((true, false, true, true)));
        Assert.That(t.Stance(500).HitCountAdditionalId, Is.EqualTo(501), "std::map insert: the first row of an id stays");
        Assert.That(t.FinishSkillStance(9).HitCountAdditionalId, Is.EqualTo(501), "finish skills come from the kept stance rows");
        Assert.That(t.HasFinishSkill(10), Is.False, "the second row is not in m_stances, so its finish skills are not listed");
        var d = t.HitCountStance(501);
        Assert.That(new uint[] { 0, 19, 20, 34, 35, 999 }.Select(n => d.LevelData(n).Level), Is.EqualTo(new uint[] { 1, 1, 2, 2, 3, 3 }));
        Assert.That(d.HasDamageSkill(8), Is.True);
        Assert.That(d.LevelData(20).DamageRate(400), Is.EqualTo(120u), "300 * 400 / 1000");
        Assert.That(d.LevelData(35).DamageRate(400000), Is.EqualTo(100000u), "capped at maxAccDamageRate");
        Assert.That(new StanceData().LevelData(5), Is.Null);
        Assert.That(StanceTable.Parse(null).Rows, Is.Empty);
    }

    [Test]
    public void TheOwnStanceEffectStartsMovesAndStopsTheStanceBar()
    {
        var bar = new StanceRecorder();
        uint now = 10000;
        var own = new AdditionalBuffList(StanceLevel)
        {
            OwnerIsMyPc = true, UpperTargetId = 1, ServerTick = () => now, Stances = StanceRows(), StanceBar = () => bar,
        };
        own.Apply(StanceAdd(1, OtherEffect, now, now + 30000));
        Assert.That(bar.Calls, Is.Empty, "an effect that is no stance");
        own.Apply(StanceAdd(2, StanceEffect, now - 5000, now + 25000));
        Assert.That(bar.Calls, Is.EqualTo(new[] { "start 25000 30000" }), "m_b the ticks left, m_a the level's durationTick");
        own.Apply(StanceAdd(3, StanceEffect, now, now + 90000));
        Assert.That(bar.Calls[^1], Is.EqualTo("start 30000 30000"), "the ticks left at most the duration");

        bar.Calls.Clear();
        own.Apply(StanceAdd(4, HitCountEffect, now, now + 30000));
        own.Apply(StanceModify(4, HitCountEffect, now, now + 30000, 19));
        own.Apply(StanceModify(4, HitCountEffect, now, now + 30000, 20));
        own.Apply(StanceModify(4, HitCountEffect, now, now + 30000, 36));
        Assert.That(bar.Calls, Is.EqualTo(new[] { "step 1", "step 2", "step 3" }), "a new overlap count: the hit count row's level");

        bar.Calls.Clear();
        own.Apply(StanceModify(2, StanceEffect, now - 5000, now + 25000, 1));
        Assert.That(bar.Calls, Is.Empty, "same end tick, same count");
        now += 1000;
        own.Apply(StanceModify(2, StanceEffect, now, now + 28000, 1));
        Assert.That(bar.Calls, Is.EqualTo(new[] { "time 28000" }), "a new end tick: the ticks left");
        own.Apply(StanceModify(2, StanceEffect, now, now + 20000, 1, caster: 9));
        Assert.That(bar.Calls, Has.Count.EqualTo(1), "an effect another actor cast moves nothing");

        bar.Calls.Clear();
        own.Apply(StanceRemove(1));
        own.Apply(StanceRemove(4));
        Assert.That(bar.Calls, Is.Empty, "the stop of an effect that is no stance");
        own.Apply(StanceRemove(3));
        Assert.That(bar.Calls, Is.EqualTo(new[] { "stop" }));
    }

    [Test]
    public void OnlyTheOwnListStartsTheStanceBar()
    {
        var bar = new StanceRecorder();
        var other = new AdditionalBuffList(StanceLevel) { UpperTargetId = 1, ServerTick = () => 0, Stances = StanceRows(), StanceBar = () => bar };
        other.Apply(StanceAdd(1, StanceEffect, 0, 30000, caster: 5));
        other.Apply(StanceRemove(1, caster: 5));
        Assert.That(bar.Calls, Is.Empty, "another PC's stance: no start (IsOwnerMyPC) and its caster is not the own PC");
    }

    /// <summary>
    /// The modify and stop hooks run on every AdditionalCliList (DecodeModifyPacket's bMe, additionalcli_1.cpp:174-181, and
    /// StopEffects, :302-309): another owner's list (its UpperTargetId 0, the session's id handed through StanceUpperTargetId)
    /// moves and stops the gauge for an effect the own PC cast, never for one another actor cast, and never starts it.
    /// </summary>
    [Test]
    public void AnotherOwnersListMovesAndStopsTheStanceBarForTheOwnCast()
    {
        var bar = new StanceRecorder();
        uint now = 10000;
        var other = new AdditionalBuffList(StanceLevel)
        {
            ServerTick = () => now, Stances = StanceRows(), StanceBar = () => bar, StanceUpperTargetId = () => 1,
        };
        other.Apply(StanceAdd(1, StanceEffect, now, now + 30000));
        other.Apply(StanceAdd(2, HitCountEffect, now, now + 30000));
        Assert.That(bar.Calls, Is.Empty, "the add's start is the own list's alone (IsOwnerMyPC)");
        other.Apply(StanceModify(1, StanceEffect, now, now + 20000, 1));
        other.Apply(StanceModify(2, HitCountEffect, now, now + 30000, 20));
        Assert.That(bar.Calls, Is.EqualTo(new[] { "time 20000", "step 2" }), "bMe: the own PC cast it");
        other.Apply(StanceModify(1, StanceEffect, now, now + 10000, 1, caster: 5));
        Assert.That(bar.Calls, Has.Count.EqualTo(2), "another caster moves nothing");
        other.Apply(StanceRemove(2));
        other.Apply(StanceAdd(3, StanceEffect, now, now + 30000, caster: 5));
        other.Apply(StanceRemove(3, caster: 5));
        Assert.That(bar.Calls, Has.Count.EqualTo(2), "a hit count effect's stop, and another caster's stance stop, stop nothing");
        other.Apply(StanceAdd(4, StanceEffect, now, now + 30000, caster: 1));
        other.Apply(StanceRemove(4));
        Assert.That(bar.Calls[^1], Is.EqualTo("stop"), "the own cast stance stops the gauge from another owner's list");
    }

    /// <summary>Whole list: every Table/stance.xml row of the data set. Its stance effect and its hit count effect exist, its
    /// damage and finish skills exist, the own add of the stance effect starts the gauge with that effect's durationTick, and
    /// every level's hit count gives that level's step. The GMS2 data ships neither the table nor the movie: no row, no gauge.</summary>
    [Test, GameData]
    public void EveryStanceRowStartsTheBarAndStepsByItsHitCounts()
    {
        var m = Model();
        var stances = m.Tables.Stances;
        bool movie = src.Movie("uistancebar") != null;
        Assert.That(movie, Is.EqualTo(stances.Rows.Count != 0), "the table and the movie ship together");
        if (!movie) return;
        foreach (var row in stances.Rows)
        {
            var stanceLevel = m.Tables.Additional.GetLevel(row.StanceAdditionalId, 1);
            Assert.That(stanceLevel, Is.Not.Null, $"stance effect {row.StanceAdditionalId}");
            Assert.That(stanceLevel.DurationTick, Is.GreaterThan(0u), $"stance effect {row.StanceAdditionalId} has a time");
            Assert.That(m.Tables.Additional.GetLevel(row.HitCountAdditionalId, 1), Is.Not.Null, $"hit count effect {row.HitCountAdditionalId}");
            foreach (uint skill in row.DamageSkillIds.Concat(row.FinishStanceSkillIds))
                Assert.That(m.Tables.Skills.GetSkillData(skill), Is.Not.Null, $"skill {skill} of stance {row.StanceAdditionalId}");
            Assert.That(row.Levels.Select(l => l.Level), Is.EqualTo(new uint[] { 1, 2, 3 }), "the movie has three steps");

            var bar = new StanceRecorder();
            uint now = 1000;
            var own = new AdditionalBuffList(m.Tables.Additional.GetLevel)
            {
                OwnerIsMyPc = true, UpperTargetId = 1, ServerTick = () => now, Stances = stances, StanceBar = () => bar,
            };
            own.Apply(StanceAdd(1, row.StanceAdditionalId, now, now + stanceLevel.DurationTick));
            Assert.That(bar.Calls, Is.EqualTo(new[] { $"start {stanceLevel.DurationTick} {stanceLevel.DurationTick}" }), $"stance {row.StanceAdditionalId}");
            own.Apply(StanceAdd(2, row.HitCountAdditionalId, now, now + stanceLevel.DurationTick));
            var max = m.Tables.Additional.GetLevel(row.HitCountAdditionalId, 1).MaxBuffCount;
            foreach (var level in row.Levels.Skip(1))
            {
                Assert.That(level.HitCount, Is.LessThanOrEqualTo(max), $"hit count effect {row.HitCountAdditionalId} reaches step {level.Level}");
                own.Apply(StanceModify(2, row.HitCountAdditionalId, now, now + stanceLevel.DurationTick, (int)level.HitCount));
                Assert.That(bar.Calls[^1], Is.EqualTo($"step {level.Level}"), $"hit count {level.HitCount}");
            }
            own.Apply(StanceRemove(1));
            Assert.That(bar.Calls[^1], Is.EqualTo("stop"));
        }
    }

    /// <summary>The gauge's own movie: startStance shows it at step 1, updateStep reaches only a new step, stopStance plays
    /// its hide once (m_84), and vfunc_3 resets the step.</summary>
    [Test, GameData]
    public void StanceBarMovieShowsStepsAndHides()
    {
        Model();
        if (src.Movie("uistancebar") == null)
        {
            Assert.That(tables.Stances.Rows, Is.Empty, "no movie: no stance rows either (the GMS2 data)");
            return;
        }
        var c = new StanceBarController();
        var h = Load(c, Model());
        var root = (AsMovieClip)h.Entity;
        Assert.That(root.visible, Is.False, "hidden at load (m_58 0)");

        c.StartStance(20000, 30000);
        for (int i = 0; i < 5; i++) h.Player.Tick();
        Assert.That(root.visible, Is.True, "startStance shows it");
        var steps = new[] { "m_step1", "m_step2", "m_step3" }.Select(n => h.FindNamed(n) as AsDisplayObject).ToArray();
        Assert.That(steps, Has.All.Not.Null);
        Assert.That(steps.Select(s => s.visible), Is.EqualTo(new[] { true, false, false }));

        h.SetDisplayVisible(steps[0], false);
        c.UpdateStep(1);
        Assert.That(steps[0].visible, Is.False, "m_80: the same step does not reach the movie");
        c.UpdateStep(3);
        Assert.That(c.Step, Is.EqualTo(3));
        Assert.That(steps.Select(s => s.visible), Is.EqualTo(new[] { false, false, true }));

        c.UpdateTime(10000);
        c.StopStance();
        Assert.That(root.currentLabel, Is.EqualTo("hide"));
        Assert.That((c.Stopped, c.Step), Is.EqualTo((true, 1)));
        h.Invoke("startStance", 20000.0);
        for (int i = 0; i < 5; i++) h.Player.Tick();
        Assert.That(root.currentLabel, Is.Not.EqualTo("hide"), "the movie runs again (shown behind the controller's back)");
        c.StopStance();
        Assert.That(root.currentLabel, Is.Not.EqualTo("hide"), "m_84: the second stop does not reach the movie");
        int unloads = 0;
        c.UnloadMovie = () => unloads++;
        c.Hide();
        Assert.That((c.Stopped, c.Step), Is.EqualTo((false, 1)));
        Assert.That(unloads, Is.EqualTo(1), "UIHeadUpDisplay::vfunc_3: the movie unloads");
    }
}

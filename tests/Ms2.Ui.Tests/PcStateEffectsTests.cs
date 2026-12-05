using System.Xml.Linq;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The own PC's state effects (State m_ids, State::FUN_1417b92a0 / FUN_1417b9310, state.cpp:934-949) over every row of
/// Table/StateEffectPC.xml: each emotion state of each gender keeps exactly GetEffects' effects in the file's order, the next
/// start stops them first, the exit stops each once, and a kept id is stopped only in the field's effect layer it was kept in.
/// </summary>
[DataFixture]
public class PcStateEffectsTests
{
    [Test]
    [GameData]
    public void EveryEmotionRowKeepsItsEffectsAndStopsThemOnce()
    {
        var packs = TestData.Packs(DataSets.Dir());
        Assume.That(packs.Exists("Xml", "table/stateeffectpc.xml"), "no StateEffectPC.xml in this data set");
        var t = StateEffectPcTable.Load(packs);
        Assert.That(t.Rows, Is.Not.Empty);

        object layer = new();
        var spawned = new List<string>();
        var stopped = new List<int>();
        int next = 0;
        var fx = new PcStateEffects
        {
            Table = () => t,
            Spawn = f => { spawned.Add(f); return ++next; },
            Stop = stopped.Add,
            Scope = () => layer,
        };
        var wrong = new List<string>();
        int cases = 0, effects = 0;
        foreach (var (state, emotion) in t.Rows.Select(r => (r.StateType, r.EmotionSkillId)).Distinct())
            foreach (int g in new[] { 0, 1 })
            {
                cases++;
                string at = $"{StateEffectPcTable.StateName(state)} {emotion} gender {g}";
                spawned.Clear(); stopped.Clear();
                var want = t.Rows.Where(r => r.StateType == state && r.EmotionSkillId == emotion && (r.Gender == 2 || r.Gender == g))
                    .Select(r => r.Effect).ToList();
                fx.Start(state, g, emotion);
                var kept = fx.Ids.ToList();
                if (!spawned.SequenceEqual(want)) wrong.Add($"{at}: kept [{string.Join(", ", spawned)}], the rows' [{string.Join(", ", want)}]");
                if (kept.Count != want.Count) wrong.Add($"{at}: {kept.Count} ids for {want.Count} effects");
                spawned.Clear();
                fx.Start(state, g, emotion);
                if (!stopped.SequenceEqual(kept)) wrong.Add($"{at}: the next start stopped [{string.Join(", ", stopped)}] of [{string.Join(", ", kept)}]");
                kept = fx.Ids.ToList();
                stopped.Clear();
                fx.StopAll();
                fx.StopAll();
                if (!stopped.SequenceEqual(kept) || fx.Ids.Count != 0) wrong.Add($"{at}: the exit stopped [{string.Join(", ", stopped)}] of [{string.Join(", ", kept)}]");
                effects += want.Count;
            }
        TestContext.Out.WriteLine($"{DataSets.Name}: {cases} state, emotion and gender cases, {effects} effects kept, {wrong.Count} bad");
        Assert.That(effects, Is.GreaterThan(0));
        Assert.That(wrong, Is.Empty);
    }

    [Test]
    public void IdsKeptInAnotherLayerAreNotStoppedAndAZeroIdIsNotKept()
    {
        var t = StateEffectPcTable.Load(XDocument.Parse("""
            <ms2>
              <StateEffect stateType="gosEmotion" effect="chair.xml"><Info emotionSkillID="7" /></StateEffect>
              <StateEffect stateType="gosEmotion" effect="missing.xml"><Info emotionSkillID="7" /></StateEffect>
              <StateEffect stateType="gosEmotion" effect="aura.xml"><Info emotionSkillID="7" gender="0" /></StateEffect>
            </ms2>
            """).Root!);
        object layer = new();
        var stopped = new List<int>();
        int next = 10;
        var fx = new PcStateEffects
        {
            Table = () => t,
            Spawn = f => f == "missing.xml" ? 0 : ++next,
            Stop = stopped.Add,
            Scope = () => layer,
        };
        fx.Start(0xb, 1, 7);
        Assert.That(fx.Ids, Is.EqualTo(new[] { 11 }), "the missing effect's 0 is not kept, the other gender's row not spawned");
        layer = new object();
        fx.StopAll();
        Assert.That(stopped, Is.Empty, "an id of the old field's layer names another effect in the new one");
        Assert.That(fx.Ids, Is.Empty);
        fx.Start(0xb, 0, 7);
        Assert.That(fx.Ids, Is.EqualTo(new[] { 12, 13 }));
        fx.Start(0xf, 0, 7);
        Assert.That(stopped, Is.EqualTo(new[] { 12, 13 }), "the next state's start stops the kept ids first");
        Assert.That(fx.Ids, Is.Empty, "no rows for StateEmotionIdle");
        fx.Table = () => null;
        fx.Start(0xb, 0, 7);
        Assert.That(fx.Ids, Is.Empty, "no table, nothing kept");
    }
}

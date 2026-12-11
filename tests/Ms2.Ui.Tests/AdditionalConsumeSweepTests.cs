using System.Globalization;
using System.Xml.Linq;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// Every additional effect level of the data set against the client's reads of &lt;Consume spRate spConsumeChangeHpRate&gt;
/// (additionalactionadditional.cpp:1297-1302; GMS2 ConsumeProperty) and &lt;UI infinitySP&gt; (:1324): each value is read into
/// the level, a list holding it with two stacks sums it the way FUN_140972a00 does (additionalcli_2.cpp:1092-1112), and the sp
/// cost of a skill under it is CSkillSystem::FUN_14176b960's (skillslot.cpp:3359-3367). Every level with the skill option 0x3eb
/// (&lt;InvokeEffect types&gt; 1003) changes the cost of its skill or skill group and of no other skill. The infinity effects
/// are the Ranger's 10500181 and 90051004, 90051231; 10500181 makes every sp skill of the data set free.
/// </summary>
[DataFixture]
public class AdditionalConsumeSweepTests
{
    const int SpCostOption = 0x3eb;

    static float F(XElement e, string name) =>
        e != null && (string)e.Attribute(name) is { } s && s.Trim().Length > 0 ? float.Parse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture) : 0f;

    /// <summary>FUN_14176b960 written out for the test: (float)(sp - flat) - (float)sp * rate, cut, never below 0.</summary>
    static long Expected(long sp, int flat, float rate)
    {
        long cost = (long)((float)(sp - flat) - (float)sp * rate);
        return cost < 0 ? 0 : cost;
    }

    [Test]
    [GameData]
    public void EveryConsumeAndInfinityLevelIsReadSummedAndCosted()
    {
        var packs = TestData.Packs(DataSets.Dir());
        int rows = 0, levels = 0, consumes = 0, hpRates = 0, options = 0;
        var infinity = new SortedSet<uint>();
        var wrong = new List<string>();
        foreach (var row in AdditionalControlFieldSweepTests.Rows(packs))
        {
            var d = AdditionalData.Load(row, _ => true);
            if (d == null) continue;
            rows++;
            var raws = row.Elements("level").ToList();
            Assert.That(d.Levels.Count, Is.EqualTo(raws.Count), $"effect {d.Id}: every level read");
            for (int i = 0; i < raws.Count; i++)
            {
                var raw = raws[i];
                var lv = d.Levels[i];
                levels++;
                string at = $"effect {d.Id} level {lv.Level}";
                var consume = raw.Element("Consume");
                float spRate = F(consume, "spRate"), hpRate = F(consume, "spConsumeChangeHpRate");
                bool inf = (string)raw.Element("UI")?.Attribute("infinitySP") is { } s && s.Trim() is not ("" or "0" or "false");
                if (lv.ConsumeSpRate != spRate) wrong.Add($"{at}: spRate {lv.ConsumeSpRate}, data {spRate}");
                if (lv.ConsumeSpChangeHpRate != hpRate) wrong.Add($"{at}: spConsumeChangeHpRate {lv.ConsumeSpChangeHpRate}, data {hpRate}");
                if (lv.InfinitySp != inf) wrong.Add($"{at}: infinitySP {lv.InfinitySp}, data {inf}");
                int opt = lv.InvokeTypes == null ? -1 : Array.IndexOf(lv.InvokeTypes, SpCostOption);
                if (spRate == 0f && hpRate == 0f && !inf && (opt < 0 || !lv.HasInvokeEffect)) continue;

                // two stacks of the level, enabled, for the own pc
                var list = SkillSpCostTests.Held(lv, overlap: 2);
                if (spRate != 0f) consumes++;
                if (hpRate != 0f) hpRates++;
                if (inf) infinity.Add(d.Id);
                if (list.SpRate != spRate * 2f) wrong.Add($"{at}: SpRate {list.SpRate}, data {spRate} x2");
                if (list.SpConsumeChangeHpRate != hpRate * 2f) wrong.Add($"{at}: SpConsumeChangeHpRate {list.SpConsumeChangeHpRate}, data {hpRate} x2");
                if (list.IsInfinitySp != inf) wrong.Add($"{at}: IsInfinitySp {list.IsInfinitySp}");

                // a skill the option does not name pays the consume rate only
                const uint other = 1;
                long plain = SlotWorld.SpCostOf(list, true, other, 0, 100);
                if (plain != Expected(100, 0, -2f * spRate)) wrong.Add($"{at}: cost {plain} of 100 for another skill");
                if (opt < 0 || !lv.HasInvokeEffect) continue;

                options++;
                int flat = (opt < lv.InvokeValues.Length ? lv.InvokeValues[opt] : 0) * 2;
                float rate = (opt < lv.InvokeRates.Length ? lv.InvokeRates[opt] : 0f) * 2f;
                long want = Expected(100, flat, -2f * spRate + rate);
                if (lv.InvokeSkillId != 0)
                {
                    long got = SlotWorld.SpCostOf(list, true, lv.InvokeSkillId, 0, 100);
                    if (got != want) wrong.Add($"{at}: skill {lv.InvokeSkillId} costs {got} of 100, want {want}");
                }
                else if (lv.InvokeEffectId == 0 && lv.InvokeSkillGroupId != 0)
                {
                    long got = SlotWorld.SpCostOf(list, true, other, lv.InvokeSkillGroupId, 100);
                    if (got != want) wrong.Add($"{at}: group {lv.InvokeSkillGroupId} costs {got} of 100, want {want}");
                    long outside = SlotWorld.SpCostOf(list, true, other, lv.InvokeSkillGroupId + 1, 100);
                    if (outside != plain) wrong.Add($"{at}: another group costs {outside}");
                }
            }
        }
        TestContext.Progress.WriteLine($"consume ({DataSets.Name}): {rows} effects, {levels} levels; spRate {consumes} levels, "
            + $"spConsumeChangeHpRate {hpRates}, option 1003 {options}, infinitySP [{string.Join(",", infinity)}]");
        Assert.That(wrong, Is.Empty, string.Join("\n", wrong.Take(40)));
        Assert.That(consumes, Is.GreaterThan(0), "the data has spRate levels");
        Assert.That(options, Is.GreaterThan(0), "the data has option 1003 levels");
        Assert.That(infinity, Is.EquivalentTo(new uint[] { 10500181, 90051004, 90051231 }));
    }

    [Test]
    [GameData]
    public void TheRangersInfinityEffectMakesEverySpSkillFree()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var row = AdditionalControlFieldSweepTests.Rows(packs).Select(r => AdditionalData.Load(r, _ => true)).FirstOrDefault(d => d?.Id == 10500181);
        Assert.That(row, Is.Not.Null, "effect 10500181");
        var tables = GameTables.Shared(packs, "en");
        AdditionalBuffList own = null;
        var w = new SlotWorld { Tables = tables.Skills, Jobs = new JobSystem(tables.Skills), Level = 99, Field = new SlotField(), Sp = 0 };
        w.TakeBuffs(() => own);
        int skills = 0;
        var wrong = new List<string>();
        foreach (var s in tables.Skills.Skills.Values)
            foreach (var lv in s.Levels)
            {
                if (lv.Sp <= 0) continue;
                skills++;
                own = null;
                if (CastGate.Cost(w, lv, true) != 6) wrong.Add($"skill {s.Id} level {lv.Level}: sp {lv.Sp} with 0 held not refused");
                foreach (var l in row.Levels)
                {
                    own = SkillSpCostTests.Held(l);
                    if (w.SpCost(s.Id, lv.Sp) != 0) wrong.Add($"skill {s.Id} level {lv.Level}: costs {w.SpCost(s.Id, lv.Sp)} under 10500181 level {l.Level}");
                }
            }
        TestContext.Progress.WriteLine($"10500181 ({DataSets.Name}): {row.Levels.Count} levels, {skills} sp skill levels free");
        Assert.That(skills, Is.GreaterThan(0));
        Assert.That(wrong, Is.Empty, string.Join("\n", wrong.Take(40)));
    }
}

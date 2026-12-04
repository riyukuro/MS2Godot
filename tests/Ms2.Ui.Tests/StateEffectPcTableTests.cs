using System.Xml.Linq;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// StateEffectMgr (stateeffectmgr.cpp) against every row of Table/StateEffectPC.xml of the data set: LoadXml (:169-205)
/// keeps each row (the raw &lt;StateEffect&gt; elements are the oracle), each names StateEmotion or StateEmotionIdle, each
/// effect xml is in the pack, and GetEffects (:116-146) hands a row only to a PC of its gender in its emotion.
/// </summary>
[DataFixture]
public class StateEffectPcTableTests
{
    [Test]
    [GameData]
    public void EveryRowIsKeptAndGivenOnlyInItsEmotionToItsGender()
    {
        var packs = TestData.Packs(DataSets.Dir());
        Assume.That(packs.Exists("Xml", "table/stateeffectpc.xml"), "no StateEffectPC.xml in this data set");
        var raw = Ms2.Formats.Text.PackXml.Parse(packs.Read("Xml", "table/stateeffectpc.xml")).Root!.Elements("StateEffect").ToList();
        var t = StateEffectPcTable.Load(packs);
        Assert.That(t.Rows, Has.Count.EqualTo(raw.Count), "every <StateEffect> row is kept");
        Assert.That(t.Rows, Is.Not.Empty);

        int byGender = 0, emotions = 0;
        var wrong = new List<string>();
        for (int i = 0; i < raw.Count; i++)
        {
            var e = raw[i];
            var r = t.Rows[i];
            string at = $"row {i} {(string)e.Attribute("stateType")} {r.Effect}";
            if (r.Effect != (string)e.Attribute("effect")) wrong.Add($"{at}: effect {r.Effect}");
            if (StateEffectPcTable.StateName(r.StateType) != (string)e.Attribute("stateType")) wrong.Add($"{at}: state {r.StateType:x}");
            if (r.StateType is not (StateEffectPcTable.Emotion or StateEffectPcTable.EmotionIdle)) wrong.Add($"{at}: not an emotion state");
            if (!packs.Exists("Xml", "effect/" + r.Effect.Replace('\\', '/').ToLowerInvariant())) wrong.Add($"{at}: no effect xml");
            if (r.EmotionSkillId == 0) { wrong.Add($"{at}: no emotionSkillID"); continue; }
            emotions++;
            if (r.Gender != 2) byGender++;
            int[] genders = r.Gender == 2 ? new[] { 0, 1 } : new[] { r.Gender };
            foreach (int g in genders)
                if (!t.Effects(r.StateType, g, r.EmotionSkillId).Contains(r.Effect)) wrong.Add($"{at}: not given to gender {g}");
            if (r.Gender != 2 && t.Rows.All(o => o.Effect != r.Effect || o.Gender == r.Gender)
                && t.Effects(r.StateType, 1 - r.Gender, r.EmotionSkillId).Contains(r.Effect))
                wrong.Add($"{at}: given to the other gender");
            if (t.Effects(r.StateType, r.Gender == 2 ? 0 : r.Gender, r.EmotionSkillId + 1).Contains(r.Effect)
                && t.Rows.All(o => o.Effect != r.Effect || o.EmotionSkillId == r.EmotionSkillId))
                wrong.Add($"{at}: given in another emotion");
            int other = r.StateType == StateEffectPcTable.Emotion ? StateEffectPcTable.EmotionIdle : StateEffectPcTable.Emotion;
            if (t.Effects(other, r.Gender == 2 ? 0 : r.Gender, r.EmotionSkillId).Contains(r.Effect)
                && t.Rows.All(o => o.Effect != r.Effect || o.StateType == r.StateType))
                wrong.Add($"{at}: given in the other state");
        }
        TestContext.Out.WriteLine($"{DataSets.Name}: {t.Rows.Count} rows, {emotions} with an emotion, {byGender} for one gender");
        Assert.That(wrong, Is.Empty);
    }

    [Test]
    public void StateNamesMapBackToTheirFirstState()
    {
        // FUN_1417b90f0's map over GetStateName(0..0x47): the first state of a name is kept, so "" is 0x13
        Assert.That(StateEffectPcTable.StateType("gosEmotion"), Is.EqualTo(0xb));
        Assert.That(StateEffectPcTable.StateType("gosEmotionIdle"), Is.EqualTo(0xf));
        Assert.That(StateEffectPcTable.StateType("gosCoupleEmotion"), Is.EqualTo(0x3a));
        Assert.That(StateEffectPcTable.StateType("gosNone"), Is.EqualTo(0));
        Assert.That(StateEffectPcTable.StateType(""), Is.EqualTo(0x13));
        Assert.That(StateEffectPcTable.StateType(null), Is.EqualTo(0x13));
        Assert.That(StateEffectPcTable.StateType("gosemotion"), Is.EqualTo(0), "the names are case sensitive");
        for (int i = 0; i < 0x48; i++)
            if (StateEffectPcTable.StateName(i) is { Length: > 0 } n)
                Assert.That(StateEffectPcTable.StateType(n), Is.EqualTo(i), n);
    }

    [Test]
    public void GetEffectsKeepsTheFileOrderAndTestsTheEmotionOnlyInEmotionStates()
    {
        var t = Parse("""
            <ms2>
              <Other stateType="gosEmotion" effect="skip.xml"><Info/></Other>
              <StateEffect stateType="gosEmotion" effect="a.xml"><Info emotionSkillID="7" /></StateEffect>
              <StateEffect stateType="gosEmotion" effect="b.xml"><Info emotionSkillID="7" gender="1" /></StateEffect>
              <StateEffect stateType="gosIdle" effect="c.xml"><Info emotionSkillID="7" /></StateEffect>
              <StateEffect stateType="gosIdle" effect="d.xml"><Info /></StateEffect>
              <StateEffect stateType="gosUnknown" effect="e.xml"><Info /></StateEffect>
              <StateEffect stateType="gosIdle"><Info /></StateEffect>
              <StateEffect stateType="gosIdle" effect="f.xml" />
              <Other stateType="gosIdle" effect="g.xml"><Info /></Other>
            </ms2>
            """);
        Assert.That(t.Rows.Select(r => r.Effect), Is.EqualTo(new[] { "a.xml", "b.xml", "c.xml", "d.xml", "g.xml" }),
            "elements before the first StateEffect are skipped, after it every sibling element is read");
        Assert.That(t.Effects(0xb, 0, 7), Is.EqualTo(new[] { "a.xml" }));
        Assert.That(t.Effects(0xb, 1, 7), Is.EqualTo(new[] { "a.xml", "b.xml" }));
        Assert.That(t.Effects(0xb, 1, 8), Is.Empty);
        Assert.That(t.Effects(1, 0, 7), Is.EqualTo(new[] { "d.xml", "g.xml" }), "an emotion row outside the emotion states: none");
        Assert.That(t.Effects(2, 0, 0), Is.Empty);
    }

    static StateEffectPcTable Parse(string xml) => StateEffectPcTable.Load(XDocument.Parse(xml).Root!);
}

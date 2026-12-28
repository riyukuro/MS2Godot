using Ms2.Formats.World;
using Ms2.Quest;
using NUnit.Framework;
using QuestRecord = Ms2.Net.Packets.QuestRecord;
using Status = Ms2.Formats.World.QuestMaskTable.QuestStatus;

namespace Ms2.Ui.Tests;

/// <summary>
/// An interact object whose quest mask runs from its quest taken to the same quest taken (the main quest's 10001229 for
/// 50001670, "50001670,50001670" states "1,1") is usable while the quest is taken and not yet complete, and closes at the
/// complete stage (FUN_140764480 mode 1 gives 1 for complete). Its quest's condition has no "value", so the client's goal is
/// the constructor's 1 (conditionutil.cpp:287); with a goal of 0 the quest read complete as soon as it was taken, the mask
/// was closed, and LiveInteractObjects.CheckQuestMask refused the action key (nothing sent, the complete npc stayed on its
/// in-progress page).
/// </summary>
[DataFixture]
public class InteractQuestMaskGoalTests
{
    // one slot per data set (each set runs only its own case): the kms and gms2 builds run in parallel, and the fixture's end
    // drops the tables
    static readonly PerDataSet<(QuestTable Quests, Dictionary<int, InteractObjectRow> Objects)> loaded = new();

    static (QuestTable Quests, Dictionary<int, InteractObjectRow> Objects) Load(string env, string locale)
    {
        var dir = DataSets.Dir();
        if (loaded.Value.Quests != null) return loaded.Value;
        var packs = TestData.Packs(dir);
        var strings = new GameStrings(packs, "en");
        var rows = new Dictionary<int, InteractObjectRow>();
        foreach (var entry in new[] { "table/interactobject.xml", "table/interactobject_mastery.xml" })
            if (packs.Exists("Xml", entry)) InteractObjectTable.Parse(packs.Read("Xml", entry), rows);
        return loaded.Value = (QuestTable.Load(packs, strings.Languages, locale, _ => true), rows);
    }

    static QuestRecord Taken(QuestData d, long count) => new() { Id = d.Id, State = 1, Progress = d.Conditions.Select(_ => count).ToArray() };

    [DataCase("MS2_DATA", "KR")]
    [DataCase("MS2_GMS2_DATA", "NA")]
    [GameData]
    public void TheMainQuestObjectIsUsableWhileItsQuestIsTaken(string env, string locale)
    {
        var (quests, objects) = Load(env, locale);
        var row = objects.GetValueOrDefault(10001229);
        var d = quests.Quest(50001670);
        if (row == null || d == null) Assert.Ignore($"{env}: no interact 10001229 or quest 50001670");
        Assert.That(d.Conditions.Select(c => (c.Type, c.Goal)), Is.EqualTo(new[] { (d.Conditions[0].Type, 1L) }), "one condition, goal 1");
        QuestRecord rec = null;
        bool Usable() => QuestMaskTable.Check(row.MaskUse, id => id == d.Id ? QuestMaskStatus.Of(rec, quests.Quest) : Status.Absent);
        Assert.That(Usable(), Is.False, "not taken");
        rec = Taken(d, 0);
        Assert.That((QuestMaskStatus.Of(rec, quests.Quest), Usable()), Is.EqualTo((Status.Active, true)), "taken, the object not used yet");
        rec = Taken(d, 1);
        Assert.That((QuestMaskStatus.Of(rec, quests.Quest), Usable()), Is.EqualTo((Status.Completed, false)), "used: complete, the mask closes");
    }

    /// <summary>
    /// Every interact row of the table with a range from one quest taken to the same quest taken: with only that quest taken
    /// and every count 0, the row is usable: the object is the step that moves the quest, so the quest is not complete yet.
    /// </summary>
    [DataCase("MS2_DATA", "KR")]
    [DataCase("MS2_GMS2_DATA", "NA")]
    [GameData]
    public void EveryTakenToTakenObjectIsUsableWhileItsQuestIsShort(string env, string locale)
    {
        var (quests, objects) = Load(env, locale);
        var fails = new List<string>();
        int rows = 0;
        foreach (var (id, row) in objects)
        {
            if (!row.MaskUse.IsSatisfied || row.MaskUse.Enable == 0) continue;
            foreach (var r in row.MaskUse.Ranges)
            {
                if (r.StartQuest != r.EndQuest || r.StartState != 1 || r.EndState != 1) continue;
                if (quests.Quest(r.StartQuest) is not { } d || d.Conditions.Count == 0) continue;
                rows++;
                var rec = Taken(d, 0);
                if (!QuestMaskTable.Check(row.MaskUse, q => q == d.Id ? QuestMaskStatus.Of(rec, quests.Quest) : Status.Absent))
                    fails.Add($"{id}: quest {d.Id}");
                break;
            }
        }
        TestContext.Out.WriteLine($"{env}: {rows} interact rows with a taken-to-taken range, {fails.Count} closed while the quest is short");
        Assert.That(rows, Is.GreaterThan(0));
        Assert.That(fails, Is.Empty);
    }

    [Test]
    public void RowsWithTheSameMaskTextsShareTheMask()
    {
        var rows = new Dictionary<int, InteractObjectRow>();
        string Row(int id, string quest) => $"<interact id=\"{id}\" type=\"1\"><quest maskQuestID=\"{quest}\" maskQuestState=\"1\"/></interact>";
        InteractObjectTable.Parse(System.Text.Encoding.UTF8.GetBytes($"<ms2>{Row(1, "7")}{Row(2, "7")}{Row(3, "8")}</ms2>"), rows);
        Assert.That(rows[2].MaskUse, Is.SameAs(rows[1].MaskUse));
        Assert.That(new[] { rows[1], rows[3] }.Select(r => r.MaskUse.Ranges.Single().StartQuest), Is.EqualTo(new[] { 7, 8 }));
        Assert.That(rows[1].MaskNormal.Ranges, Is.Empty);
    }
}

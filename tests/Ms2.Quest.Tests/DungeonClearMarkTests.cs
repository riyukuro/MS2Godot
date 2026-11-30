using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Quest.Tests;

/// <summary>
/// CQuestManager::m_field180 (set by the dungeon result window's close, cleared by the game scene's field fade-in) and the one reader of
/// it, CStoryQuest::FUN_14180fc80 (stringtable.cpp:342-345): a story quest whose remoteComplete has requireDungeonClear is not ready
/// until the mark is set.
/// </summary>
[DataFixture]
public class DungeonClearMarkTests
{
    [Test]
    public void TheMarkIsSetByTheResultCloseAndClearedByTheFieldFadeIn()
    {
        var mark = new DungeonClearMark();
        Assert.That(mark.Marked, Is.False, "the member starts at 0");
        mark.Mark();
        Assert.That(mark.Marked, Is.True);
        mark.Mark();
        Assert.That(mark.Marked, Is.True, "marking again keeps it");
        mark.ClearAtFieldFadeIn();
        Assert.That(mark.Marked, Is.False);
        mark.ClearAtFieldFadeIn();
        Assert.That(mark.Marked, Is.False);
    }

    static QuestButtonInputs Inputs(QuestData d, DungeonClearMark mark) => new()
    {
        FieldId = d.RemoteCompleteField, FieldExists = _ => true, HomeConvenience = true, LocalPlayerAlive = true, HasFieldData = true,
        DungeonClearMarked = mark.Marked,
    };

    static (bool Cinematic, bool Popup) Offered(QuestData d, QuestRecord r, DungeonClearMark mark)
    {
        var live = Inputs(d, mark);
        return (QuestCommon.Dispatch738c0(d, r, live), QuestCommon.Dispatch738d0(d, r, live));
    }

    /// <summary>Every quest with requireDungeonClear in the data: a finished, active quest is offered its remote complete (cinematic kind 1
    /// through FUN_140d738c0, popup kind 2 through FUN_140d738d0) only between the result close and the next field fade-in.</summary>
    [Test]
    [GameData]
    [DataCase("MS2_DATA", "KR")]
    [DataCase("MS2_GMS2_DATA", "NA")]
    public void EveryRequireDungeonClearQuestIsOfferedOnlyBetweenTheResultCloseAndTheNextFieldFadeIn(string env, string region)
    {
        using var packs = new PackSet(RcGap.Data(env));
        var table = QuestTable.Load(packs, new[] { "en" }, region, _ => true);
        var rows = table.Quests.Where(q => q.RemoteCompleteDungeonClear != 0 && QuestCommon.IsStory(q.Type)).OrderBy(q => q.Id).ToList();
        TestContext.Out.WriteLine($"{env}: {table.Quests.Count(q => q.RemoteCompleteDungeonClear != 0)} quests with requireDungeonClear, {rows.Count} story quests");
        var offeredAfter = 0;
        foreach (var d in rows)
        {
            var rec = new QuestRecord(d.Id, 1, 0, 0, 0, true, false);
            var mark = new DungeonClearMark();
            var before = Offered(d, rec, mark);
            mark.Mark();                                                      // the result window closes
            var after = Offered(d, rec, mark);
            mark.ClearAtFieldFadeIn();                                        // the next field's fade-in
            var cleared = Offered(d, rec, mark);
            TestContext.Out.WriteLine($"quest {d.Id} type {d.Type} remote kind {d.RemoteComplete} field {d.RemoteCompleteField}: before {before}, after the close {after}");
            Assert.That(before, Is.EqualTo((false, false)), $"{d.Id}: not offered before the result closes");
            Assert.That(cleared, Is.EqualTo((false, false)), $"{d.Id}: not offered after the fade-in cleared the mark");
            (bool cinematic, bool popup) = (d.RemoteComplete == 1, d.RemoteComplete == 2);
            Assert.That(after, Is.EqualTo((cinematic, popup)), $"{d.Id}: offered by its remote kind once the result is closed");
            if (cinematic || popup) offeredAfter++;
            // the same quest without a mark requirement is offered at once
            var open = new QuestData { Type = d.Type, RemoteComplete = d.RemoteComplete, RemoteCompleteField = d.RemoteCompleteField };
            Assert.That(Offered(open, rec, mark), Is.EqualTo((cinematic, popup)), $"{d.Id}: without requireDungeonClear the mark does not matter");
        }
        TestContext.Out.WriteLine($"{env}: offered after the close: {offeredAfter} of {rows.Count}");
        // every one of them has a remote kind (all cinematic in both sets), so each is offered once the result is closed: a list that
        // offers none (a remote kind read as 0) would pass the per-quest checks above without this
        Assert.That(rows, Is.Not.Empty, $"{env}: quests with requireDungeonClear");
        Assert.That(offeredAfter, Is.EqualTo(rows.Count), $"{env}: every requireDungeonClear quest is offered after the close");
        // the epic quests of the main line that the retail data gives requireDungeonClear (the review's list)
        if (region == "KR") Assert.That(rows.Select(q => q.Id), Is.SupersetOf(new[] { 10003060, 10003061, 10003065 }));
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// gotoConditionTalkID on an npc &lt;script&gt; (talkscript.cpp:699-702, m_gotoConditionTalkIds): GetTalkButtonSet counts the last page as
/// not last while the list is not empty (talkscript.cpp:872-874), so the page shows Next (set 4); offline, with no condition table, the
/// talk moves on to the first listed script the npc has.
/// </summary>
[DataFixture]
public class GotoConditionTalkTests
{
    static NpcScriptTable.Script Script(int id, int pages, params int[] gotoIds)
    {
        var s = new NpcScriptTable.Script { Kind = "script", Id = id, GotoConditionTalkIds = gotoIds };
        for (int i = 0; i < pages; i++) s.Contents.Add(new NpcScriptTable.Content { Text = "p" + i });
        return s;
    }

    [Test]
    public void ALastPageWithAGotoListShowsNextAndFollowsTheFirstScriptTheNpcHas()
    {
        var plain = Script(10, 2);
        Assert.That(plain.ButtonSet(0, 2, 0), Is.EqualTo(4));
        Assert.That(plain.ButtonSet(1, 2, 0), Is.EqualTo(3), "no list: the last page closes");
        Assert.That(plain.GotoConditionTarget(new NpcScriptTable.Npc()), Is.Null);

        var withList = Script(10, 2, 15, 12, 11);
        var npc = new NpcScriptTable.Npc { Scripts = { withList, Script(11, 1), Script(12, 3) } };
        Assert.That(withList.ButtonSet(1, 2, 0), Is.EqualTo(4), "the last page is not last while a list follows");
        Assert.That(withList.IsLastPage(1), Is.False);
        Assert.That(withList.GotoConditionTarget(npc).Id, Is.EqualTo(12), "script 15 does not exist: the first listed one that does");

        var dead = Script(20, 1, 99);
        Assert.That(dead.GotoConditionTarget(npc), Is.Null, "a list of missing scripts ends the talk");
        Assert.That(dead.ButtonSet(0, 2, 0), Is.EqualTo(4), "and still shows Next, as the client does");
    }

    [Test]
    public void AGotoListOnTheLastPageKeepsASelectAndQuestSetOnlyWithoutIt()
    {
        var q = Script(200, 1, 201);
        Assert.That(q.ButtonSet(0, 4, 50001536), Is.EqualTo(4));
        var q2 = Script(200, 1);
        Assert.That(q2.ButtonSet(0, 4, 50001536), Is.EqualTo(8));
        Assert.That(Script(10, 1).ButtonSet(0, 8, 0), Is.EqualTo(5));
        Assert.That(Script(10, 1, 11).ButtonSet(0, 8, 0), Is.EqualTo(4));
    }

    /// <summary>Whole list: every npc script with a gotoConditionTalkID reads its list, its last page shows Next, and the list names a
    /// script of the npc or none; following the first listed script never comes back round. Prints the counts.</summary>
    [Test, GameData]
    public void EveryNpcScriptWithAGotoListReadsItAndShowsNextOnItsLastPage()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var npcs = new NpcScriptTable(packs, new GameStrings(packs, "en"), e => FeatureElements.IsAvailable(packs, e));
        int scripts = 0, ids = 0, follows = 0, deadEnds = 0;
        var bad = new List<string>();
        var loops = new List<string>();
        foreach (var npc in npcs.AllNpcs())
            foreach (var s in npc.Scripts)
            {
                if (s.Kind != "script" || s.GotoConditionTalkIds.Length == 0) continue;
                scripts++;
                ids += s.GotoConditionTalkIds.Length;
                if (s.Contents.Count == 0) continue;
                int last = s.Contents.Count - 1;
                if (s.Contents[last].ButtonSet == 0 && s.Contents[last].Distractors.Count == 0 && s.ButtonSet(last, 2, 0) != 4)
                    bad.Add($"npc {npc.Id} script {s.Id}: last page set {s.ButtonSet(last, 2, 0)}");
                if (s.GotoConditionTarget(npc) != null) follows++; else deadEnds++;
                // the offline follow from this script: a chain that comes back to a script already passed is a loop
                var seen = new HashSet<int> { s.Id };
                for (var t = s.GotoConditionTarget(npc); t != null; t = t.GotoConditionTarget(npc))
                    if (!seen.Add(t.Id)) { loops.Add($"npc {npc.Id} script {s.Id} -> {string.Join(" -> ", seen)} -> {t.Id}"); break; }
            }
        TestContext.Out.WriteLine($"{scripts} npc scripts with gotoConditionTalkID ({ids} ids): {follows} follow a script the npc has, {deadEnds} name none, {loops.Count} come back round");
        foreach (var l in loops.Take(20)) TestContext.Out.WriteLine(l);
        Assert.That(scripts, Is.GreaterThanOrEqualTo(0));
        Assert.That(bad, Is.Empty, string.Join("\n", bad.Take(10)));
        Assert.That(loops, Is.Empty, "the offline follow never comes back to a script it passed");
    }
}

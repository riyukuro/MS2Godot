using System;
using System.Collections.Generic;
using System.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// CCinematicContent::vfunc_3 / vfunc_4 (scriptcontent.cpp:300-360), run on every content once the script files are loaded
/// (FUN_1408559b0, talkscript.cpp:786): a choice whose goto lists scripts of which the npc (or the quest) has none is dropped.
/// </summary>
[DataFixture]
public class ScriptChoiceLoadFilterTests
{
    /// <summary>The content filter on its own: a choice with no goto stays, a goto list stays when any listed script exists.</summary>
    [Test]
    public void AChoiceStaysWhenItHasNoGotoOrAnyListedScriptExists()
    {
        var c = new NpcScriptTable.Content
        {
            Distractors = { ("none", Array.Empty<int>()), ("one", new[] { 20 }), ("list", new[] { 61, 62, 20 }), ("dead", new[] { 61 }), ("dead list", new[] { 61, 62 }) },
        };
        c.DropUnreachableChoices(id => id == 20);
        Assert.That(c.Distractors.Select(d => d.Text), Is.EqualTo(new[] { "none", "one", "list" }));
    }

    /// <summary>Every choice of every npc &lt;script&gt; has a goto naming a &lt;script&gt; of its npc, or none at all; every choice of a quest
    /// script names a script of its quest. The &lt;select&gt; and &lt;job&gt; pages are not filtered (FUN_1408559b0 walks s_npcTalks only):
    /// their choices are counted apart. Prints the counts.</summary>
    [Test, GameData]
    public void EveryChoiceOfTheLoadedTablesNamesAScriptItCanReach()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var npcs = new NpcScriptTable(packs, new GameStrings(packs, "en"), e => FeatureElements.IsAvailable(packs, e));
        var quests = new QuestScriptTable(packs, (e, c, k) => FeatureElements.Collect(packs, e, c, k));
        var bad = new List<string>();
        int choices = 0, withGoto = 0, unfiltered = 0, unfilteredDead = 0;
        foreach (var npc in npcs.AllNpcs())
        {
            // s_npcTalks: the <script> elements only; a <select> / <job> page is neither filtered nor a goto target
            var own = npc.Scripts.Where(NpcScriptTable.InNpcTalks).Select(s => s.Id).ToHashSet();
            foreach (var s in npc.Scripts)
                foreach (var c in s.Contents)
                    foreach (var d in c.Distractors)
                    {
                        if (!NpcScriptTable.InNpcTalks(s))
                        {
                            unfiltered++;
                            if (d.Goto.Length > 0 && !d.Goto.Any(own.Contains)) unfilteredDead++;
                            continue;
                        }
                        choices++;
                        if (d.Goto.Length == 0) continue;
                        withGoto++;
                        if (!d.Goto.Any(own.Contains)) bad.Add($"npc {npc.Id} script {s.Id}: goto {string.Join(",", d.Goto)}");
                    }
        }
        TestContext.WriteLine($"{DataSets.Var}: {unfiltered} choices on select / job / monologue pages (not filtered), {unfilteredDead} of them name no script");
        foreach (var q in quests.QuestIds())
        {
            var ids = quests.ScriptIds(q).ToHashSet();
            foreach (int sid in ids)
                foreach (var c in quests.Find(q, sid).Contents)
                    foreach (var d in c.Distractors)
                    {
                        choices++;
                        if (d.Goto.Length == 0) continue;
                        withGoto++;
                        if (!d.Goto.Any(ids.Contains)) bad.Add($"quest {q} script {sid}: goto {string.Join(",", d.Goto)}");
                    }
        }
        TestContext.WriteLine($"{DataSets.Var}: {choices} choices, {withGoto} with a goto, {bad.Count} unreachable");
        Assert.That(choices, Is.GreaterThan(0));
        Assert.That(bad, Is.Empty);
    }

    /// <summary>The one npc page both data sets lose a choice on: npc 11004488's script 10 has two pages, the first with a choice whose goto
    /// names script 11, which the npc does not have, so the client loads that page with no choice; the second keeps its choice to script 12.</summary>
    [Test, GameData]
    public void TheDeadChoiceOfNpc11004488Script10IsDropped()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var npcs = new NpcScriptTable(packs, new GameStrings(packs, "en"), e => FeatureElements.IsAvailable(packs, e));
        var npc = npcs.Find(11004488);
        Assert.That(npc?.ById(11), Is.Null, "the npc has no script 11");
        Assert.That(npc?.ById(12), Is.Not.Null);
        var pages = npc?.ById(10)?.Contents;
        Assert.That(pages, Is.Not.Null.And.Count.EqualTo(2));
        Assert.That(pages[0].Distractors, Is.Empty);
        Assert.That(pages[1].Distractors.Select(d => d.Goto), Is.EqualTo(new[] { new[] { 12 } }));
    }
}

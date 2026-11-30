using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Quest;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

public partial class HudTests
{
    /// <summary>Every row the tracker shows for the movie: the traced row in the top container and the listed rows that are not fading out.</summary>
    static List<string> ShownRows(UiHost h)
    {
        var rows = new List<string>();
        var top = (AsContainer)h.Get(h.Entity, "m_topContainer");
        var list = (AsContainer)h.Get(h.Entity, "m_dragContainer");
        foreach (var k in top.Children) rows.Add(string.Join(" | ", AllTexts(k)));
        foreach (var k in list.Children.Where(e => Rt.ToString(h.Get(e, "currentLabel")) != "hide")) rows.Add(string.Join(" | ", AllTexts(k)));
        return rows;
    }

    [TestCase(false, "started")]
    [TestCase(true, "started")]
    [TestCase(true, "result started")]
    [TestCase(true, "started tick result")]
    [TestCase(true, "result tick")]
    [TestCase(false, "result tick")]
    [TestCase(false, "started tick result")]
    [GameData]
    public void QuestGuideAcceptingTheRecommendedQuestLeavesOneRow(bool traced, string events)
    {
        // The movie's createEntity and removeEntity find an entity of the same id only in the page list, not in the top
        // container, where an auto-traced accepted quest goes. A result after the tick that listed it, or the recommendation
        // refresh after a result, then left two rows of the quest (the recommended one or a second copy) under the traced row.
        var (c, state, _) = RecommendGuide(null, () => 10);
        c.Table.Common = k => k == "s_quest_desc_with_count" ? "{0} ({1}/{2})" : RecommendCommon(k);
        c.Table.AddDescriptions(System.Xml.Linq.XDocument.Parse(@"<ms2><quest questID=""11"" name=""Eleven"" manual=""Defeat the masked figures"" count=""8"" /></ms2>"));
        c.IsTraced = _ => traced;
        var h = Load(c, Model());
        Assert.That(ShownRows(h), Has.Count.EqualTo(1), "the recommended row is listed");
        state.Set(Running(11));
        foreach (var e in events.Split(' '))
        {
            if (e == "started") c.OnQuestStarted(11);
            else if (e == "result") c.OnQuestResult(11, 0);
            else c.Tick();
        }
        c.Tick();
        var rows = ShownRows(h);
        Assert.That(rows, Has.Count.EqualTo(1), string.Join("\n", rows));
        Assert.That(rows[0], Does.Contain("Defeat the masked figures"));
        Assert.That(rows[0], Does.Not.Contain("Find"));
    }
}

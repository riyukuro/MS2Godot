using System.Xml.Linq;
using NUnit.Framework;

namespace Ms2.Quest.Tests;

/// <summary>
/// The words a quest text takes from the string tables are replaced the way the client does when its quest table loads
/// (FUN_1416e43d0, questuidata.cpp:160-172) and its string tables load (stringtable.cpp:640).
/// </summary>
public class QuestTextWordsTests
{
    static QuestTable Table()
    {
        var t = new QuestTable("KR", _ => true) { Common = k => k == "s_quest_replace_item" ? "I[{0}]" : "" };
        t.AddQuests(XDocument.Parse(@"<ms2><quest id=""1""><basic />
              <condition type=""item_exist"" code=""41"" value=""2"" /></quest></ms2>"));
        t.BuildIndexes();
        t.Words.AddTable(ReservedWords.SkillName, XDocument.Parse(@"<ms2><key id=""10900031"" name=""Slash"" /><key id=""10900151"" name=""Dash"" /></ms2>"), null);
        t.Words.AddTable(ReservedWords.JobName, XDocument.Parse(@"<ms2><key id=""100"" name=""Knight"" /></ms2>"), null);
        t.Words.AddTable(ReservedWords.NpcFunctionName, XDocument.Parse(@"<ms2><key id=""5"" name=""Shop"" /></ms2>"), null);
        t.Words.AddTable(ReservedWords.NpcName, XDocument.Parse(@"<ms2><key id=""40000022"" name=""Cavan"" /></ms2>"), null);
        t.Words.AddTable(ReservedWords.ItemName, XDocument.Parse(@"<ms2><key id=""41"" name=""$npcName:40000022$'s Satchel"" /></ms2>"), null);
        t.Words.ResolveTables();
        t.AddDescriptions(XDocument.Parse(@"<ms2>
            <quest questID=""1"" name=""Practice using the $skill:10900031$ or $skill:10900151$"" desc=""A $job:100$ asks"" descFameUI=""Use $skill:10900031$, see $npcFunction:5$"" /></ms2>"));
        return t;
    }

    [Test]
    public void TheSummaryTakesItsSkillWords()
    {
        Assert.That(Table().QuestSummary(1, 0, null), Is.EqualTo("Practice using the Slash or Dash"));
    }

    [Test]
    public void TheDescriptionsTakeJobAndFunctionWords()
    {
        var t = Table();
        Assert.That(t.QuestDesc(1), Is.EqualTo("A Knight asks"));
        Assert.That(t.QuestDescFameUI(1), Is.EqualTo("Use Slash, see Shop"));
    }

    [Test]
    public void ARowNamingItselfEndsWithThatWordEmpty()
    {
        var w = new ReservedWords();
        w.AddTable(ReservedWords.ItemName, XDocument.Parse(@"<ms2><key id=""7"" name=""Box of $item:7$"" /></ms2>"), null);
        w.ResolveTables();
        Assert.That(w.Get(ReservedWords.ItemName, 7), Is.EqualTo("Box of "));
    }

    [Test]
    public void AnItemNameHoldingAWordReadsReplaced()
    {
        Assert.That(Table().ConditionText(1, 0, null), Is.EqualTo("I[Cavan's Satchel]"));
    }
}

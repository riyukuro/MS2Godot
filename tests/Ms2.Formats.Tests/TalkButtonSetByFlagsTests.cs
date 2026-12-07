using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>GetTalkButtonSet (talkscript.cpp:866, @0x140857990) by the talk's flags on a script's last page.</summary>
public class TalkButtonSetByFlagsTests
{
    static NpcScriptTable.Script Script(int id, int pages)
    {
        var s = new NpcScriptTable.Script { Kind = "script", Id = id };
        for (int i = 0; i < pages; i++) s.Contents.Add(new NpcScriptTable.Content());
        return s;
    }

    [TestCase(2 | 0x10, 3)]      // home doctor script talk: FUN_140855cd0 -> 3
    [TestCase(0x20, 3)]
    [TestCase(4 | 0x10, 6)]      // quest talk without npc: flag 4 before 0x10, id 100 -> 6
    [TestCase(0x10, 3)]          // only 0x10 -> 3
    [TestCase(0, 0)]             // no flag -> no buttons, the talk closes
    [TestCase(8, 5)]             // flag 8 first
    public void TheLastPageSetFollowsTheFlags(int flags, int expected) =>
        Assert.That(Script(100, 1).ButtonSetByFlags(flags, 0, true), Is.EqualTo(expected));

    [TestCase(100, 6)]
    [TestCase(150, 6)]
    [TestCase(200, 8)]
    [TestCase(300, 7)]
    public void FlagFourPicksTheQuestScriptSet(int id, int expected) =>
        Assert.That(Script(id, 1).ButtonSetByFlags(4 | 0x10, 0, true), Is.EqualTo(expected));

    [Test]
    public void NotLastPagesChoicesAndMissingNpcFollowTheClient()
    {
        var s = Script(100, 2);
        Assert.That(s.ButtonSetByFlags(4 | 0x10, 0, true), Is.EqualTo(4));
        Assert.That(s.ButtonSetByFlags(4 | 0x10, 1, false), Is.EqualTo(0), "no npc data: 0");
        Assert.That(s.ButtonSetByFlags(4 | 0x10, 2, true), Is.EqualTo(0), "past the pages: 0");
        s.Contents[0].ButtonSet = 12;
        Assert.That(s.ButtonSetByFlags(4 | 0x10, 0, true), Is.EqualTo(12), "the page's own set");
        Assert.That(s.ButtonSetByFlags(8, 0, true), Is.EqualTo(5), "flag 8 beats the page's set");
    }
}

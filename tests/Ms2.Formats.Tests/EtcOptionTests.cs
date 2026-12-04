using System.Xml.Linq;
using Ms2.Formats.Options;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The character file's "etc" block, the tracked quest (Unk_GsEtc: FUN_141261780, LoadGameOptionEtc @0x141261810,
/// SaveGameOptionEtc @0x1412619e0; CQuestNavigator OnCreateMyPC reads it and SelectQuest writes it, questnavigator.cpp:247-299).</summary>
public class EtcOptionTests
{
    static GameOption.Etc Loaded(string xml)
    {
        var e = new GameOption.Etc();
        e.Load(XDocument.Parse(xml));
        return e;
    }

    [Test]
    public void TheTrackedQuestResetsToNoneAndIsReadFromTracingQuestId()
    {
        Assert.That(Loaded("<ms2/>").TracingQuestId, Is.EqualTo(0u));
        Assert.That(Loaded("<ms2><etc displayEpicQuest=\"true\"/></ms2>").TracingQuestId, Is.EqualTo(0u));
        Assert.That(Loaded("<ms2><etc tracingQuestID=\"60100045\"/></ms2>").TracingQuestId, Is.EqualTo(60100045u));
        Assert.That(Loaded("<ms2><etc tracingQuestID=\"junk\"/></ms2>").TracingQuestId, Is.EqualTo(0u), "no digits read as 0");
    }

    [Test]
    public void SavingWritesTheQuestIdAndKeepsTheBlocksOtherKeys()
    {
        var d = XDocument.Parse("<ms2><etc displayEpicQuest=\"false\" tracingQuestID=\"5\"/><status x=\"1\"/></ms2>");
        var e = new GameOption.Etc { TracingQuestId = 91000070 };
        e.Save(d);
        Assert.That((string)d.Root.Element("etc").Attribute("tracingQuestID"), Is.EqualTo("91000070"));
        Assert.That((string)d.Root.Element("etc").Attribute("displayEpicQuest"), Is.EqualTo("false"));
        Assert.That(d.Root.Elements("etc").Count(), Is.EqualTo(1));
        Assert.That(Loaded(d.ToString()).TracingQuestId, Is.EqualTo(91000070u));

        // a file without the block gets it; the cleared quest is written as 0, so a relog does not bring the old one back
        var bare = XDocument.Parse("<ms2/>");
        new GameOption.Etc { TracingQuestId = 7 }.Save(bare);
        Assert.That((string)bare.Root.Element("etc").Attribute("tracingQuestID"), Is.EqualTo("7"));
        new GameOption.Etc().Save(bare);
        Assert.That((string)bare.Root.Element("etc").Attribute("tracingQuestID"), Is.EqualTo("0"));
    }
    /// <summary>m_bInformGuildArenaMatching: reset true (FUN_141261780), read and written as "etc"/"informGuildArenaMatching"
    /// (LoadGameOptionEtc / SaveGameOptionEtc); the guild dialog's championship check box sets it (OnChangedInformArenaMatching).</summary>
    [Test]
    public void TheGuildArenaMatchingFlagResetsOnAndRoundTrips()
    {
        Assert.That(Loaded("<ms2/>").InformGuildArenaMatching, Is.True);
        Assert.That(Loaded("<ms2><etc informGuildArenaMatching=\"false\"/></ms2>").InformGuildArenaMatching, Is.False);
        Assert.That(Loaded("<ms2><etc informGuildArenaMatching=\"junk\"/></ms2>").InformGuildArenaMatching, Is.True, "neither word keeps the value");
        var d = XDocument.Parse("<ms2><etc displayEpicQuest=\"false\"/></ms2>");
        new GameOption.Etc { InformGuildArenaMatching = false }.Save(d);
        Assert.That((string)d.Root.Element("etc").Attribute("informGuildArenaMatching"), Is.EqualTo("false"));
        Assert.That(Loaded(d.ToString()).InformGuildArenaMatching, Is.False);
        Assert.That((string)d.Root.Element("etc").Attribute("displayEpicQuest"), Is.EqualTo("false"));
    }

    /// <summary>m_bInformRankDuelMatchingObserve: reset false (FUN_141261780), read and written as
    /// "etc"/"informRankDuelMatchingObserve" right after the guild championship flag (LoadGameOptionEtc / SaveGameOptionEtc).</summary>
    [Test]
    public void TheRankDuelObserveFlagResetsOffAndRoundTrips()
    {
        Assert.That(Loaded("<ms2/>").InformRankDuelMatchingObserve, Is.False);
        Assert.That(Loaded("<ms2><etc informRankDuelMatchingObserve=\"true\"/></ms2>").InformRankDuelMatchingObserve, Is.True);
        var d = XDocument.Parse("<ms2><etc displayEpicQuest=\"false\"/></ms2>");
        new GameOption.Etc { InformRankDuelMatchingObserve = true }.Save(d);
        Assert.That((string)d.Root.Element("etc").Attribute("informRankDuelMatchingObserve"), Is.EqualTo("true"));
        Assert.That(Loaded(d.ToString()).InformRankDuelMatchingObserve, Is.True);
        Assert.That((string)d.Root.Element("etc").Attribute("displayEpicQuest"), Is.EqualTo("false"));
        new GameOption.Etc().Save(d);
        Assert.That((string)d.Root.Element("etc").Attribute("informRankDuelMatchingObserve"), Is.EqualTo("false"));
    }
}

using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The level and job group an NPC talk reads: the live user block's, the offline stub's without a session.</summary>
public class TalkPlayerStatsTests
{
    [Test]
    public void ALiveUserGivesItsLevelAndJobGroup()
    {
        Assert.That(TalkPlayerStats.Resolve(true, 99, 110, 21, 1), Is.EqualTo((99, 110)));
    }

    [Test]
    public void ALiveSessionWithoutAUserBlockKeepsTheStubLevelAndNoJobGroup()
    {
        Assert.That(TalkPlayerStats.Resolve(true, null, null, 21, 1), Is.EqualTo((21, 0)));
    }

    [Test]
    public void OfflineTheStubAnswers()
    {
        Assert.That(TalkPlayerStats.Resolve(false, 99, 110, 21, 1), Is.EqualTo((21, 1)), "an offline talk ignores a leftover live value");
        Assert.That(TalkPlayerStats.Resolve(false, null, null, 21, 1), Is.EqualTo((21, 1)));
    }
}

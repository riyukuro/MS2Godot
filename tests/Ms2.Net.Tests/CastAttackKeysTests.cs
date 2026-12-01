using Ms2.Net.Replay;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary><see cref="CastAttackKeys"/>: a sequence's joined keys put in time order once at its load.</summary>
public class CastAttackKeysTests
{
    [Test]
    public void KeysAreSortedInPlaceKeepingTheOrderOfOneTime()
    {
        // the kf's keys then the xml's (NiTextKeyExtraData.cpp:69-72) are out of time order; keys of one time keep their order
        var keys = new List<(double, string)> { (0, "start"), (1.2, "end"), (0.4, "Hit_01"), (0.4, "Hit_01b"), (0.9, "Hit_02") };
        Assert.That(CastAttackKeys.SortByTime(keys), Is.SameAs(keys));
        Assert.That(keys, Is.EqualTo(new List<(double, string)> { (0, "start"), (0.4, "Hit_01"), (0.4, "Hit_01b"), (0.9, "Hit_02"), (1.2, "end") }));
    }
}

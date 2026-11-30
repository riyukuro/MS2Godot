using Ms2.Net;
using NUnit.Framework;

namespace Ms2.Net.Tests;

public class HomeSettingPartsTests
{
    [Test]
    public void ALaterPacketKeepsTheEarlierPacketsParts()
    {
        // a background packet, then a camera packet, both before the field is built (scenestategame.cpp:10714, :10740)
        var waiting = HomeSettingParts.Merge(null, 3, null, null);
        Assert.That(waiting, Is.EqualTo(((byte?)3, (byte?)null, (byte?)null)));
        waiting = HomeSettingParts.Merge(waiting, null, null, 2);
        Assert.That(waiting, Is.EqualTo(((byte?)3, (byte?)null, (byte?)2)), "the background byte stays");
    }

    [Test]
    public void ALaterByteOfTheSamePartReplacesTheEarlierOne()
    {
        var waiting = HomeSettingParts.Merge(HomeSettingParts.Merge(null, null, 4, null), null, 7, null);
        Assert.That(waiting.Light, Is.EqualTo((byte?)7));
        Assert.That(HomeSettingParts.Merge((1, 2, 3), 9, 8, 7), Is.EqualTo(((byte?)9, (byte?)8, (byte?)7)), "an entry packet carries all three");
    }
}

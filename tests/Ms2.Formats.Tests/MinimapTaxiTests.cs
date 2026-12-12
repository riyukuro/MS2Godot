using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>UIMinimapEntityTaxi::Initialize (@0x141a34890, uiminimapentity.cpp:961-980): the found list, then the house branch.</summary>
public class MinimapTaxiTests
{
    [TestCase(true, "enabled")]
    [TestCase(false, "disabled")]
    public void AFieldWithoutTheHouseFlagFollowsTheFoundList(bool found, string frame)
    {
        Assert.That(MinimapIcons.Taxi(found, false, false, true).Frame, Is.EqualTo(frame), "the privilege is not read");
        Assert.That(MinimapIcons.Taxi(found, false, false, false).Frame, Is.EqualTo(frame));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void AHouseFieldIsEnabledWithThePrivilegeWhateverTheFoundList(bool found)
    {
        var e = MinimapIcons.Taxi(found, true, true, true);
        Assert.That(e.Frame, Is.EqualTo("enabled"));
        Assert.That(e.Icon, Is.EqualTo("taxibest"));
        Assert.That(e.Visible, Is.True);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void AHouseFieldWithoutThePrivilegeDrawsNothing(bool found) =>
        Assert.That(MinimapIcons.Taxi(found, false, true, false), Is.Null, "Initialize returns before the icon and m_visible");
}

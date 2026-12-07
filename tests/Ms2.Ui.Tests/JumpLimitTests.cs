using Ms2.Ui;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The house's jump permission (kind 0): the jump key gives no jump (Unk_PCMove, unit_141682f80.cpp:288, :304, :541)
/// and its press shows notice 0x60 with the sound (UIMainPlayerInfo::vfunc_13, uimainplayerinfo.cpp:645-660).</summary>
public class JumpLimitTests
{
    [Test]
    public void TheJumpPermissionHoldsTheJumpAndNoticesEachPress()
    {
        bool applies = false; int notices = 0;
        var j = new JumpLimit { Applies = () => applies, Refused = () => notices++ };
        Assert.That(j.Filter(true, false, false), Is.True, "no permission: the jump goes through");
        Assert.That(j.Filter(false, false, false), Is.False);
        Assert.That(notices, Is.Zero);

        applies = true;
        Assert.That(j.Filter(true, false, false), Is.False, "the permission holds the jump");
        Assert.That(j.Filter(true, false, false), Is.False, "held on");
        Assert.That(notices, Is.EqualTo(1), "one notice per press, not per held frame");
        j.Filter(false, false, false);
        j.Filter(true, false, false);
        Assert.That(notices, Is.EqualTo(2));
    }

    [Test]
    public void BuildingOrALiftedCraftHoldsTheJumpWithoutTheNotice()
    {
        int notices = 0;
        var j = new JumpLimit { Applies = () => true, Refused = () => notices++ };
        Assert.That(j.Filter(true, false, true), Is.False, "cube mode 1: still no jump");
        j.Filter(false, false, false);
        Assert.That(j.Filter(true, true, false), Is.False, "a held lift: still no jump");
        Assert.That(notices, Is.Zero);
    }

    /// <summary>The own wiring's test runs each physics tick the jump key is held (Player.Step): no allocation per call.</summary>
    [Test]
    public void TheHousePermissionTestAllocatesNothing()
    {
        var map = new Ms2.Net.CubeMapInfo();
        var party = new Ms2.Net.Packets.PartyBook();
        Func<Ms2.Net.CubeMapInfo> m = () => map;
        Func<long> own = () => 7;
        var applies = JumpLimit.HousePermission(m, own, party);
        applies();
        Assert.That(Alloc.Least(() => { for (int i = 0; i < 100; i++) applies(); }), Is.Zero);
    }

    /// <summary>FUN_140ad2830 (mousecontroller.cpp:586): the click walk's jump over a cube is dropped under the house restriction,
    /// and without the jump key's notice.</summary>
    [Test]
    public void TheClickWalkJumpIsDroppedUnderTheRestrictionWithoutANotice()
    {
        int notices = 0;
        bool applies = true;
        var j = new JumpLimit { Applies = () => applies, Refused = () => notices++ };
        Assert.That(j.Mouse(true), Is.False, "no jump under the restriction");
        Assert.That(notices, Is.Zero, "the notice is the jump key's");
        Assert.That(j.Mouse(false), Is.False);
        applies = false;
        Assert.That(j.Mouse(true), Is.True, "without the restriction the click walk climbs the ledge");
        Assert.That(j.Mouse(false), Is.False);
    }
}

using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>CubeMapInformationService's option rows (cubemapinformationservice_3.cpp:1076-1085) and CanChange (:1186).</summary>
public class HomeOptionRowsTests
{
    [Test]
    public void ARowNeverSentIsOffAtLevelZero()
    {
        var r = new HomeOptionRows();
        Assert.That(r.RowOn(3), Is.False);
        Assert.That(r.RowLevel(3), Is.EqualTo(0));
    }

    [Test]
    public void TheSwitchAndTheLevelAreKeptPerRow()
    {
        var r = new HomeOptionRows();
        r.Apply(new ResponseCubeRowSwitch(2, true));
        r.Apply(new ResponseCubeRowLevel(2, 3));
        r.Apply(new ResponseCubeRowSwitch(5, true));
        r.Apply(new ResponseCubeRowSwitch(5, false));
        Assert.That(r.RowOn(2), Is.True);
        Assert.That(r.RowLevel(2), Is.EqualTo(3));
        Assert.That(r.RowOn(5), Is.False);
        Assert.That(r.RowLevel(5), Is.EqualTo(0));
    }

    [Test]
    public void TheRowsAndTheLoadedHomeAreOneStore()
    {
        var map = new Ms2.Net.CubeMapInfo();
        var r = new HomeOptionRows(map);
        // a fresh home: row 4 on at level 2 from the cube map packet
        map.Apply(new LoadUgcMap(0, 7, new UgcMapHome(99, "", "", 0, 0, 0, 0, 0, 0, 10, 5, 0, 0, 0,
            new (bool, byte)[] { (false, 0), (false, 0), (false, 0), (false, 0), (true, 2) }, new UgcMapLayout[0], new UgcMapLayout[0])));
        Assert.That((r.RowOn(4), r.RowLevel(4)), Is.EqualTo((true, 2)));
        // a later 0x2a / 0x2b reaches the rule that reads the map
        r.Apply(new ResponseCubeRowSwitch(1, true));
        r.Apply(new ResponseCubeRowLevel(1, 1));
        Assert.That(map.PermissionApplies(1, 5, true, null), Is.True);
        Assert.That(map.PermissionApplies(1, 99, true, null), Is.False, "level 1 spares the owner");
        r.Reset();
        Assert.That((map.PermissionSet(1), map.PermissionSet(4), r.RowLevel(4)), Is.EqualTo((false, false, 0)));
    }

    [Test]
    public void TheServiceResetClearsTheRowsAndTheMapsOwnerAndPlotModeTogether()
    {
        var map = new Ms2.Net.CubeMapInfo();
        map.Apply(new Ms2.Net.Packets.LoadUgcMap(0, 7, new Ms2.Net.Packets.UgcMapHome(99, "", "", 0, 0, 0, 0, 0, 1, 10, 5, 0, 0, 0, new (bool, byte)[0], new Ms2.Net.Packets.UgcMapLayout[0], new Ms2.Net.Packets.UgcMapLayout[0])));
        var r = new HomeOptionRows();
        r.Apply(new ResponseCubeRowSwitch(2, true));
        r.ResetService(map);
        Assert.That((map.Owner, map.PlotMode, r.RowOn(2)), Is.EqualTo((0L, 0, false)));
    }

    [Test]
    public void TheResetPutsRowsZeroToEightBackOff()
    {
        var r = new HomeOptionRows();
        r.Apply(new ResponseCubeRowSwitch(0, true));
        r.Apply(new ResponseCubeRowLevel(8, 2));
        r.Reset();
        Assert.That(r.RowOn(0), Is.False);
        Assert.That(r.RowLevel(8), Is.EqualTo(0));
    }

    [TestCase(true, false, 10L, 10L, true)]
    [TestCase(false, false, 10L, 10L, false)]
    [TestCase(true, true, 10L, 10L, false)]
    [TestCase(true, false, 11L, 10L, false)]
    [TestCase(true, false, 0L, 0L, true)]
    public void CanChangeNeedsAHomeFieldF330NotOneAndTheServiceOwnerIsMe(bool home, bool f330, long owner, long me, bool want)
        => Assert.That(HomeOptionRows.CanChange(home, f330, owner, me), Is.EqualTo(want));
}

using Ms2.Formats.Model;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>StateTaxiCall::SpawnTaxiEffect (@0x1417fdc00, statetaxicalldata.cpp:345-379) and the three places vfunc_3 calls it. No data.</summary>
public class TaxiEffectTests
{
    const double Eps = 1e-3;
    static readonly Vec3 Owner = new(1000, 2000, 300), Station = new(500, 500, 0);

    static void At(Xform x, double ex, double ey, double ez)
    {
        Assert.That(x.T.X, Is.EqualTo(ex).Within(Eps), "x");
        Assert.That(x.T.Y, Is.EqualTo(ey).Within(Eps), "y");
        Assert.That(x.T.Z, Is.EqualTo(ez).Within(Eps), "z");
    }

    static void Turn(Xform x, double radians)
    {
        var want = RegionSkillObject.EulerXyzRadians(0, 0, radians);
        Assert.That(x.R.Length, Is.EqualTo(want.Length));
        for (int i = 0; i < want.Length; i++) Assert.That(x.R[i], Is.EqualTo(want[i]).Within(1e-5), $"R[{i}]");
        Assert.That(x.S, Is.EqualTo(1.0));
    }

    [Test]
    public void WithoutStationTheEffectIsInFrontOfTheOwner()
    {
        // -UNIT_Y turned by z: (sin z, -cos z), the owner's forward; 150 away (:352-360)
        At(TaxiEffectPlacement.Compute(false, default, default, Owner, new Vec3(0, 0, 0), false), 1000, 1850, 300);
        At(TaxiEffectPlacement.Compute(false, default, default, Owner, new Vec3(0, 0, 90), false), 1150, 2000, 300);
        At(TaxiEffectPlacement.Compute(false, default, default, Owner, new Vec3(0, 0, 180), false), 1000, 2150, 300);
    }

    [Test]
    public void WithAStationTheEffectIsThreeHundredFromItAlongItsRotation()
    {
        // UNIT_Y turned by the station's z: (-sin z, cos z); 150 * 2 away (:362-369); the owner's own place is not used
        At(TaxiEffectPlacement.Compute(true, Station, new Vec3(0, 0, 0), Owner, new Vec3(0, 0, 90), false), 500, 800, 0);
        At(TaxiEffectPlacement.Compute(true, Station, new Vec3(0, 0, 90), Owner, new Vec3(0, 0, 0), false), 200, 500, 0);
    }

    [Test]
    public void TheTurnIsAHalfTurnLessAQuarterUnlessSurprised()
    {
        // angle = (180 - z) in radians, less pi / 2 when not surprised (:371-374)
        Turn(TaxiEffectPlacement.Compute(false, default, default, Owner, new Vec3(0, 0, 0), false), System.Math.PI / 2);
        Turn(TaxiEffectPlacement.Compute(false, default, default, Owner, new Vec3(0, 0, 0), true), System.Math.PI);
        Turn(TaxiEffectPlacement.Compute(false, default, default, Owner, new Vec3(0, 0, 90), false), 0);
        Turn(TaxiEffectPlacement.Compute(true, Station, new Vec3(0, 0, 30), Owner, new Vec3(0, 0, 0), true), System.Math.PI * 150 / 180);
    }

    [Test]
    public void TheEffectKeysAreTheNormalOrTheBestDriverSet()
    {
        Assert.That(TaxiCallState.EffectKeys(false), Is.EqualTo(("EFFECT_TAXI_ARRIVE", "EFFECT_TAXI_WAIT", "EFFECT_TAXI_LEAVE")));
        Assert.That(TaxiCallState.EffectKeys(true),
            Is.EqualTo(("EFFECT_TAXI_ARRIVE_BESTDRIVER", "EFFECT_TAXI_WAIT_BESTDRIVER", "EFFECT_TAXI_LEAVE_BESTDRIVER")));
    }

    [Test]
    public void EachEffectGoesOutAtTheEndOfItsPhaseOnce()
    {
        var played = new List<(string Effect, int Phase)>();
        var s = new TaxiCallState { Send = (IOutPacket _) => { } };
        s.CallEffect = "call"; s.ArriveEffect = "wait"; s.LeaveEffect = "leave";
        s.SpawnEffect = e => played.Add((e, s.Phase));
        s.Begin(true, 9, 100, true);
        Assert.That(played, Is.Empty, "nothing at the start");
        s.Tick(0.1);                                   // 0x65 ends: call effect, the phase is already 0x66
        Assert.That(played, Is.EqualTo(new[] { ("call", TaxiCallState.Arrive) }));
        s.Tick(1.9);                                   // 0x66 ends: arrive effect
        Assert.That(played.Count, Is.EqualTo(2));
        Assert.That(played[1].Effect, Is.EqualTo("wait"));
        s.Tick(0.45);                                  // 0x67: none
        Assert.That(played.Count, Is.EqualTo(2));
        s.Tick(0.45);                                  // 0x68 ends: leave effect
        Assert.That(played.Count, Is.EqualTo(3));
        Assert.That(played[2].Effect, Is.EqualTo("leave"));
        s.Tick(1.0); s.Tick(3.0);
        Assert.That(played.Count, Is.EqualTo(3), "no more");
    }

    [Test]
    public void AnEmptyEffectOrNoHostSpawnsNothing()
    {
        var played = new List<string>();
        var s = new TaxiCallState { Send = (IOutPacket _) => { }, CallEffect = "", ArriveEffect = "wait", SpawnEffect = played.Add };
        s.Begin(true, 9, 100, true);
        s.Tick(0.1); s.Tick(1.9);
        Assert.That(played, Is.EqualTo(new[] { "wait" }));
        var bare = new TaxiCallState { Send = (IOutPacket _) => { }, CallEffect = "call" };
        bare.Begin(true, 9, 100, true);
        Assert.DoesNotThrow(() => bare.Tick(0.1));
    }

    [Test]
    public void StationsKeepTheirRotationAndTheSearchTakesADistance()
    {
        var a = new TaxiStationAction();
        a.AddStation(Station, false, new Vec3(0, 0, 45));
        a.AddStation(new Vec3(5000, 5000, 0), false);
        Assert.That(a.StationRotations[0].Z, Is.EqualTo(45));
        Assert.That(a.StationRotations[1], Is.EqualTo(new Vec3(0, 0, 0)));
        var at = new Vec3(500, 500 + 300, 0);          // 300 away: outside 250, inside 250 + 100
        Assert.That(a.FindStation(at), Is.EqualTo(-1));
        Assert.That(a.FindStation(at, a.FindDistance + TaxiEffectPlacement.SearchExtra), Is.EqualTo(0));
    }
}

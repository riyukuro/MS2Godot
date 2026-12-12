using System.Collections.Generic;
using Ms2.Formats.Model;
using Ms2.Net.Packets;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The storm's field effects and minimap markers (MushkingUI::StormFx_*, the restored client's survivalstormfx.cpp), driven
/// through the storm manager's SurvivalEvent modes at the restore's call points (maplesurvival.cpp:738-795, 0x13 at :522).
/// </summary>
[TestFixture]
public class SurvivalStormFxTests
{
    sealed class Node { public string Nif; public bool Shrink; public bool Attached = true; public Vec3 Pos; public float? Scale; }

    sealed class Field : IStormFxField
    {
        public readonly List<string> Log = new();
        public bool Fail;
        public object Attach(string nifPath, bool shrink)
        {
            Log.Add("attach " + nifPath[(nifPath.LastIndexOf('/') + 1)..]);
            return Fail ? null : new Node { Nif = nifPath, Shrink = shrink };
        }
        public void Place(object node, Vec3 pos, float? scale)
        {
            var n = (Node)node;
            n.Pos = pos;
            if (scale != null) n.Scale = scale;
        }
        public void Detach(object node)
        {
            var n = (Node)node;
            Log.Add("detach " + n.Nif[(n.Nif.LastIndexOf('/') + 1)..]);
            n.Attached = false;
        }
        public bool IsAttached(object node) => ((Node)node).Attached;
    }

    sealed class Markers : IStormMarkers
    {
        public readonly List<string> Log = new();
        public void AddStormMarker(string name, int radius, Vec3 pos) => Log.Add($"add {name} {radius} {pos.X},{pos.Y},{pos.Z}");
        public void UpdateStormMarker(string name, int radius, Vec3 pos) => Log.Add($"update {name} {radius} {pos.X},{pos.Y},{pos.Z}");
        public void RefreshStormMarker(string name) => Log.Add("refresh " + name);
        public void RemoveStormMarker(string name) => Log.Add("remove " + name);
    }

    static SurvivalEventPacket Add(short id, short r, float x, short pr, float px) =>
        new(SurvivalEventPacket.AddZoneMode) { Zone = new SurvivalStormZone(id, r, 1, x, 20, 30, pr, px, 50, 60) };

    static (MapleSurvivalManager M, Field F, Markers K) Make()
    {
        var m = new MapleSurvivalManager { CommonByKey = k => k, SystemLine = _ => { } };
        var f = new Field();
        var k = new Markers();
        m.Storm.Fx.Field = f;
        m.Storm.Fx.Markers = k;
        return (m, f, k);
    }

    [Test]
    public void IdsAboveTwoTakeTheLargeStormAtHalfTheBaseRadius()
    {
        // GMS 0x74b1f0 / 0x74b220 / 0x74b290: (ushort)id > 2 -> A02, radius / 2500; else A01, radius / 5000
        Assert.That(SurvivalStormFx.NifPath(1), Is.EqualTo(SurvivalStormFx.SmallNif));
        Assert.That(SurvivalStormFx.NifPath(2), Is.EqualTo(SurvivalStormFx.SmallNif));
        Assert.That(SurvivalStormFx.NifPath(3), Is.EqualTo(SurvivalStormFx.LargeNif));
        Assert.That(SurvivalStormFx.NifPath(7), Is.EqualTo(SurvivalStormFx.LargeNif));
        Assert.That(SurvivalStormFx.NifPath(-1), Is.EqualTo(SurvivalStormFx.LargeNif), "the id is tested unsigned");
        Assert.That(SurvivalStormFx.Scale(1, 1500), Is.EqualTo(0.3f));
        Assert.That(SurvivalStormFx.Scale(7, 1500), Is.EqualTo(0.6f));
        Assert.That(SurvivalStormFx.Scale(1, -500), Is.EqualTo(0.1f));
    }

    [Test]
    public void AddPlacesTheZoneNifAndBothMarkers()
    {
        var (m, f, k) = Make();
        m.Storm.Apply(Add(1, 1500, 10, 750, 40));
        Assert.That(f.Log, Is.EqualTo(new[] { "attach Eff_Survival_Storm_A01.nif" }));
        var n = (Node)m.Storm.Fx.Nodes[1];
        Assert.That((n.Pos, n.Scale), Is.EqualTo((new Vec3(10, 20, 30), (float?)0.3f)));
        Assert.That(k.Log, Is.EqualTo(new[] { "add storm 1500 10,20,30", "add storm_preview 750 40,50,60" }));
    }

    [Test]
    public void ReAddUnderTheSameIdDetachesTheOldNode()
    {
        var (m, f, _) = Make();
        m.Storm.Apply(Add(7, 1200, 0, 600, 0));
        var first = (Node)m.Storm.Fx.Nodes[7];
        m.Storm.Apply(Add(7, 900, 0, 450, 0));
        Assert.That(first.Attached, Is.False);
        Assert.That(m.Storm.Fx.Nodes[7], Is.Not.SameAs(first));
        Assert.That(((Node)m.Storm.Fx.Nodes[7]).Scale, Is.EqualTo(0.36f));
        Assert.That(m.Storm.Fx.Nodes, Has.Count.EqualTo(1));
    }

    [Test]
    public void FailedLoadKeepsNoNodeAndNoMarkers()
    {
        var (m, f, k) = Make();
        f.Fail = true;
        m.Storm.Apply(Add(1, 1500, 0, 750, 0));
        Assert.That(m.Storm.Fx.Nodes, Is.Empty);
        Assert.That(k.Log, Is.Empty, "GMS 0x74baa0 returns before the markers when the load fails");
        Assert.That(m.Storm.Zones, Has.Count.EqualTo(1), "the zone itself is kept");
    }

    [Test]
    public void UpdateMovesAHeldZoneWithTheRoundedRadius()
    {
        var (m, f, k) = Make();
        m.Storm.Apply(Add(1, 1500, 0, 750, 0));
        k.Log.Clear();
        m.Storm.Apply(new SurvivalEventPacket(SurvivalEventPacket.UpdateZoneMode) { ZoneId = 1, Radius = 999.5f, X = 4, Y = 5, Z = 6 });
        var n = (Node)m.Storm.Fx.Nodes[1];
        Assert.That((n.Pos, n.Scale), Is.EqualTo((new Vec3(4, 5, 6), (float?)0.2f)));
        Assert.That(k.Log, Is.EqualTo(new[] { "update storm 1000 4,5,6", "refresh storm_preview" }));
        // an update for a zone not held does nothing at all (maplesurvival.cpp: only inside the found branch)
        k.Log.Clear();
        m.Storm.Apply(new SurvivalEventPacket(SurvivalEventPacket.UpdateZoneMode) { ZoneId = 3, Radius = 10, X = 1, Y = 1, Z = 1 });
        Assert.That(k.Log, Is.Empty);
    }

    [Test]
    public void ShrinkNeedsZoneSevenOnceAndFollowsTheZone()
    {
        var (m, f, _) = Make();
        m.Storm.Apply(Add(1, 1500, 0, 750, 0));
        m.Storm.Apply(new SurvivalEventPacket(SurvivalEventPacket.ShrinkStartMode));
        Assert.That(m.Storm.Fx.Shrink, Is.Null, "no zone 7, no B01");
        m.Storm.Apply(Add(7, 1200, 0, 600, 0));
        m.Storm.Apply(new SurvivalEventPacket(SurvivalEventPacket.ShrinkStartMode));
        var b = (Node)m.Storm.Fx.Shrink;
        Assert.That(b, Is.Not.Null);
        Assert.That((b.Shrink, b.Nif), Is.EqualTo((true, SurvivalStormFx.ShrinkNif)));
        m.Storm.Apply(new SurvivalEventPacket(SurvivalEventPacket.ShrinkStartMode));
        Assert.That(m.Storm.Fx.Shrink, Is.SameAs(b), "once");
        m.Storm.Apply(new SurvivalEventPacket(SurvivalEventPacket.UpdateZoneMode) { ZoneId = 7, Radius = 900, X = 7, Y = 8, Z = 9 });
        Assert.That((b.Pos, b.Scale), Is.EqualTo((new Vec3(7, 8, 9), (float?)null)), "B01 follows the position, keeps its scale");
        // a field change dropped it: the next shrink start loads a new one
        b.Attached = false;
        m.Storm.Apply(new SurvivalEventPacket(SurvivalEventPacket.ShrinkStartMode));
        Assert.That(m.Storm.Fx.Shrink, Is.Not.SameAs(b).And.Not.Null);
    }

    [Test]
    public void RemoveKeepsTheShrinkAndClearDropsEverything()
    {
        var (m, f, k) = Make();
        m.Storm.Apply(Add(1, 1500, 0, 750, 0));
        m.Storm.Apply(Add(7, 1200, 0, 600, 0));
        m.Storm.Apply(new SurvivalEventPacket(SurvivalEventPacket.ShrinkStartMode));
        var b = (Node)m.Storm.Fx.Shrink;
        var one = (Node)m.Storm.Fx.Nodes[1];
        var seven = (Node)m.Storm.Fx.Nodes[7];
        k.Log.Clear();
        m.Storm.Apply(new SurvivalEventPacket(SurvivalEventPacket.RemoveZoneMode) { ZoneId = 1 });
        Assert.That((one.Attached, seven.Attached, b.Attached), Is.EqualTo((false, true, true)));
        Assert.That(k.Log, Is.EqualTo(new[] { "remove storm", "remove storm_preview" }));
        m.Storm.Apply(new SurvivalEventPacket(SurvivalEventPacket.ClearZonesMode));
        Assert.That((seven.Attached, b.Attached), Is.EqualTo((false, false)));
        Assert.That(m.Storm.Fx.Nodes, Is.Empty);
        Assert.That(m.Storm.Fx.Shrink, Is.Null);
    }

    [Test]
    public void GameStartClearsTheEffects()
    {
        var (m, f, k) = Make();
        m.Storm.Apply(Add(7, 1200, 0, 600, 0));
        var seven = (Node)m.Storm.Fx.Nodes[7];
        k.Log.Clear();
        m.Apply(new SurvivalPacket(SurvivalPacket.GameStartMode));
        Assert.That(seven.Attached, Is.False);
        Assert.That(m.Storm.Fx.Nodes, Is.Empty);
        Assert.That(k.Log, Is.EqualTo(new[] { "remove storm", "remove storm_preview" }));
    }

    [Test]
    public void NoFieldOrMinimapSkipsThatSide()
    {
        var m = new MapleSurvivalManager { CommonByKey = k => k, SystemLine = _ => { } };
        m.Storm.Apply(Add(1, 1500, 0, 750, 0));
        m.Storm.Apply(new SurvivalEventPacket(SurvivalEventPacket.UpdateZoneMode) { ZoneId = 1, Radius = 900 });
        m.Storm.Apply(new SurvivalEventPacket(SurvivalEventPacket.ClearZonesMode));
        Assert.That(m.Storm.Fx.Nodes, Is.Empty);
        var k = new Markers();
        m.Storm.Fx.Markers = k;
        m.Storm.Apply(Add(1, 1500, 0, 750, 0));
        Assert.That(k.Log, Is.Empty, "no effect root: the add returns before the markers");
    }
}

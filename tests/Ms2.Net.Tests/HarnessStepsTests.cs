using System.Linq;
using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2Godot.Net;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The live harness step grammar (HarnessSteps): which steps run among the field moves, and how the place, sysshop,
/// displayimage and trigger steps parse and build their packet.</summary>
public class HarnessStepsTests
{
    [TestCase("combat:interact:10000464")]
    [TestCase("interact:10000464")]
    [TestCase("place:100 200 300")]
    [TestCase("sysshop:9")]
    [TestCase("displayimage:<a name=\"x\"/>")]
    [TestCase("trigger:camera:first:1")]
    [TestCase("reactable:5")]
    [TestCase("telescope:1")]
    [TestCase("learningauto:off")]
    [TestCase("equip:15400293:1:--limit-break 80")]
    public void ObjectStepsRunAmongMoves(string step) => Assert.That(HarnessSteps.RunsAmongMoves(step), Is.True);

    [TestCase("warp:2000062")]
    [TestCase("dungeon:23048003")]
    [TestCase("portal:any")]
    [TestCase("chat:/kill all")]
    [TestCase("~5")]
    [TestCase("mark:a")]
    [TestCase("equip:15400293")]
    [TestCase("equip:15400293:5")]
    public void FieldMovesAreNotCombatSteps(string step) => Assert.That(HarnessSteps.RunsAmongMoves(step), Is.False);

    [Test]
    public void CombatListIsUnwrapped()
    {
        Assert.That(HarnessSteps.CombatSteps("combat:interact:1,keys:2"), Is.EqualTo("interact:1,keys:2"));
        Assert.That(HarnessSteps.CombatSteps("interact:1"), Is.EqualTo("interact:1"));
    }

    [Test]
    public void PlaceMakesTheForcedCoordLine()
    {
        Assert.That(HarnessSteps.PlaceLine("100 200 300.5"), Is.EqualTo("/coord 100 200 300.5 --force"));
        Assert.That(HarnessSteps.PlaceLine("100,200,300"), Is.EqualTo("/coord 100 200 300 --force"));
        Assert.That(HarnessSteps.PlaceLine("~ ~ ~+500"), Is.EqualTo("/coord ~ ~ ~+500 --force"));
        Assert.That(HarnessSteps.PlaceLine("-75 0 12"), Is.EqualTo("/coord -75 0 12 --force"));
        Assert.That(HarnessSteps.PlaceLine("1 2"), Is.Null);
        Assert.That(HarnessSteps.PlaceLine("a b c"), Is.Null);
        Assert.That(HarnessSteps.PlaceLine("1 2 3 4"), Is.Null);
        Assert.That(HarnessSteps.PlaceLine("1 2 3; /quit"), Is.Null);
    }

    [Test]
    public void PlacePointIsAbsoluteOnly()
    {
        Assert.That(HarnessSteps.PlacePoint("1.5 -2 3"), Is.EqualTo((1.5f, -2f, 3f)));
        Assert.That(HarnessSteps.PlacePoint("~ 2 3"), Is.Null);
        Assert.That(HarnessSteps.PlacePoint("x y z"), Is.Null);
    }

    [Test]
    public void SysShopTabAndClose()
    {
        Assert.That(HarnessSteps.SysShop("9"), Is.EqualTo((9, false)));
        Assert.That(HarnessSteps.SysShop("9:close"), Is.EqualTo((9, true)));
        Assert.That(HarnessSteps.SysShop("x"), Is.Null);
        Assert.That(HarnessSteps.SysShop("-1"), Is.Null);
        Assert.That(HarnessSteps.SysShop("9:open"), Is.Null);
    }

    [Test]
    public void DisplayImageTakesXmlWithEscapedSeparators()
    {
        var d = HarnessSteps.DisplayImage("<r name=\"Guild\" rank=\"3\" score=\"1%2C000\"/>");
        Assert.That(d, Is.Not.Null);
        Assert.That(d.Value.Name, Is.EqualTo(""));
        Assert.That(d.Value.Xml, Is.EqualTo("<r name=\"Guild\" rank=\"3\" score=\"1,000\"/>"));
        var named = HarnessSteps.DisplayImage("Flag01=<r name=\"G\"/>");
        Assert.That(named!.Value.Name, Is.EqualTo("Flag01"));
        Assert.That(named.Value.Xml, Is.EqualTo("<r name=\"G\"/>"));
        Assert.That(HarnessSteps.DisplayImage("no xml here"), Is.Null);
        Assert.That(HarnessSteps.DisplayImage(" "), Is.Null);
        Assert.That(HarnessSteps.DisplayImage("junk<r/>"), Is.Null);
    }

    [Test]
    public void DisplayImageNameCanPickTheDisplayType()
    {
        Assert.That(HarnessSteps.DisplayType("type1"), Is.EqualTo(1));
        Assert.That(HarnessSteps.DisplayType("type5"), Is.EqualTo(5));
        Assert.That(HarnessSteps.DisplayType("type6"), Is.Null);
        Assert.That(HarnessSteps.DisplayType("type"), Is.Null);
        Assert.That(HarnessSteps.DisplayType("Flag01"), Is.Null);
        Assert.That(HarnessSteps.DisplayImage("type1=<r name=\"G\"/>")!.Value.Name, Is.EqualTo("type1"));
    }

    [Test]
    public void EquipStepItemLineCarriesTheOptions()
    {
        Assert.That(HarnessSteps.ItemLine(15400293, ""), Is.EqualTo("/item 15400293"));
        Assert.That(HarnessSteps.ItemLine(15400293, "--limit-break 30"), Is.EqualTo("/item 15400293 --limit-break 30"));
        Assert.That(HarnessSteps.ItemLine(1, " --enchant 15 "), Is.EqualTo("/item 1 --enchant 15"));
    }

    static TriggerObjectKind? KindOf(int id) => id switch { 7 => TriggerObjectKind.Camera, 8 => TriggerObjectKind.Actor, _ => null };

    [Test]
    public void CameraTriggerBodyReadsBackThroughTheClientReader()
    {
        var body = HarnessSteps.TriggerBody("camera:7:1", _ => 0);
        var events = TriggerObjects.Read(new ByteReader(body), KindOf, out byte type);
        Assert.That(type, Is.EqualTo(TriggerObjects.Update));
        Assert.That(events, Has.Count.EqualTo(1));
        Assert.That((events[0].Id, events[0].Kind, events[0].Known, events[0].Flag), Is.EqualTo((7, TriggerObjectKind.Camera, true, (byte)1)));
        var off = TriggerObjects.Read(new ByteReader(HarnessSteps.TriggerBody("camera:7:0", _ => 0)), KindOf, out _);
        Assert.That(off[0].Flag, Is.EqualTo((byte)0));
    }

    [Test]
    public void FirstIdIsResolvedByTheCaller()
    {
        string asked = null;
        var body = HarnessSteps.TriggerBody("camera:first:1", k => { asked = k; return 7; });
        Assert.That(asked, Is.EqualTo("camera"));
        Assert.That(TriggerObjects.Read(new ByteReader(body), KindOf)[0].Id, Is.EqualTo(7));
    }

    [Test]
    public void ActorTriggerBodyCarriesShowAndAnimation()
    {
        var body = HarnessSteps.TriggerBody("actor:8:1:Open_A", _ => 0);
        var e = TriggerObjects.Read(new ByteReader(body), KindOf)[0];
        Assert.That((e.Id, e.Kind, e.Show, e.Text), Is.EqualTo((8, TriggerObjectKind.Actor, true, "Open_A")));
        var hidden = TriggerObjects.Read(new ByteReader(HarnessSteps.TriggerBody("actor:8:0", _ => 0)), KindOf)[0];
        Assert.That((hidden.Show, hidden.Text), Is.EqualTo((false, "")));
    }

    [Test]
    public void CameraListBodyIsTheType5Packet()
    {
        var body = HarnessSteps.TriggerBody("cameras:7;9:1", _ => 0);
        var r = new ByteReader(body);
        Assert.That(r.ReadByte(), Is.EqualTo(TriggerObjects.CameraObjects));
        var (ids, end) = TriggerObjects.ReadCameraObjects(r);
        Assert.That(ids, Is.EqualTo(new[] { 7, 9 }));
        Assert.That(end, Is.True);
    }

    [TestCase("camera:7:off", (byte)0)]
    [TestCase("camera:7:on", (byte)1)]
    [TestCase("camera:7:0", (byte)0)]
    public void CameraTriggerOnOffWords(string step, byte flag) =>
        Assert.That(TriggerObjects.Read(new ByteReader(HarnessSteps.TriggerBody(step, _ => 0)), KindOf)[0].Flag, Is.EqualTo(flag));

    [Test]
    public void ActorHideWordHides()
    {
        Assert.That(TriggerObjects.Read(new ByteReader(HarnessSteps.TriggerBody("actor:8:hide", _ => 0)), KindOf)[0].Show, Is.False);
        Assert.That(TriggerObjects.Read(new ByteReader(HarnessSteps.TriggerBody("actor:8:show", _ => 0)), KindOf)[0].Show, Is.True);
        var (_, end) = TriggerObjects.ReadCameraObjects(SkipType(HarnessSteps.TriggerBody("cameras:7:end", _ => 0)));
        Assert.That(end, Is.True);
    }

    static ByteReader SkipType(byte[] body) { var r = new ByteReader(body); r.ReadByte(); return r; }

    [Test]
    public void EscapesAndRelativePartsParse()
    {
        Assert.That(HarnessSteps.Decode("a%7Cb%2Cc%25d"), Is.EqualTo("a|b,c%d"));
        Assert.That(HarnessSteps.Decode("%252C"), Is.EqualTo("%2C"));
        Assert.That(HarnessSteps.PlaceLine("~5 ~-2.5 ~"), Is.EqualTo("/coord ~5 ~-2.5 ~ --force"));
        Assert.That(HarnessSteps.PlaceLine("~x 0 0"), Is.Null);
        Assert.That(HarnessSteps.PlacePoint("~5 0 0"), Is.Null);
    }

    [Test]
    public void BadTriggerStepsParseToNull()
    {
        Assert.That(HarnessSteps.TriggerBody("camera:7", _ => 0), Is.Null);
        Assert.That(HarnessSteps.TriggerBody("camera:7:maybe", _ => 0), Is.Null);
        Assert.That(HarnessSteps.TriggerBody("camera:99999999999:1", _ => 0), Is.Null);
        Assert.That(HarnessSteps.TriggerBody("cameras:7;99999999999:end", _ => 0), Is.Null);
        Assert.That(HarnessSteps.TriggerBody("camera", _ => 0), Is.Null);
        Assert.That(HarnessSteps.TriggerBody("door:1:1", _ => 0), Is.Null);
        Assert.That(HarnessSteps.TriggerBody("camera:x:1", _ => 0), Is.Null);
    }
}

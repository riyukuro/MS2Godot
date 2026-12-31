using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.Tests;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>Tables with a value that is no number, as a server's data pack can hold: the row counts as 0 or as none, and what the player
/// needs to leave the pack, the launcher, always comes up.</summary>
[DataFixture]
public class OddTablesTests
{
    [TestCase("x"), TestCase(""), TestCase("99999999999999"), TestCase("1.5x")]
    public void Fishing(string odd)
    {
        var spots = new FishingSpots(null, XDocument.Parse($"<ms2><mastery type='{odd}'><v grade='9' value='9'/></mastery>"
            + $"<mastery type='1'><v grade='1' value='10'/><v grade='2' value='20'/></mastery></ms2>"), _ => true);
        Assert.That(spots.Value(2), Is.EqualTo(20));
        Assert.That(() => new FishingSpots(null, XDocument.Parse($"<ms2><mastery type='1'><v grade='{odd}' value='10'/></mastery></ms2>"), _ => true), Throws.Nothing);
    }

    [TestCase("x"), TestCase(""), TestCase("99999999999999")]
    public void Servers(string odd)
    {
        var list = ServerListTable.Parse(XDocument.Parse($"<ms2><server id='{odd}' name='a'/><server id='2' name='b'/></ms2>"), key => key);
        Assert.That(list.Count, Is.EqualTo(1));
    }

    [TestCase("x"), TestCase(""), TestCase("99999999999999")]
    public void Widgets(string odd) =>
        Assert.That(() => AlignWidgetManager.Load(XElement.Parse($"<ms2><widget offsetX='{odd}' offsetY='{odd}' alignType='{odd}'><entity name='a'/></widget></ms2>")), Throws.Nothing);

    [Test]
    public void Customising()
    {
        var c = Ms2Godot.Ui.Create.ItemCustomize.Read(XElement.Parse("<m><slots><slot name='HR'><scale min='x' max='2' value='1,x,3'/></slot></slots></m>"), "");
        Assert.That(c.RangeAt(0).Max, Is.EqualTo(2));
    }

    [Test, GameData]
    public void Tables_that_a_pack_makes_unreadable_are_the_players_own()
    {
        string dir = DataSets.Dir();
        using var folder = new PackFolder();
        folder.Rows("{`file`:`table/fishingspot.xml`,`remove`:`spot[@id='0']`}");
        using var packs = new PackSet(dir, folder.Open());
        var asked = new List<PackSet>();
        var tables = GameTables.Made(packs, p => { asked.Add(p); return p == packs ? throw new FormatException("the odd value") : new GameTables(p, "en"); });
        Assert.That(tables, Is.Not.Null);
        Assert.That(asked, Is.EqualTo(new[] { packs, packs.Plain }));
        Assert.That(folder.Log, Has.One.Items);
        Assert.That(folder.Log[0], Does.Contain("\"Test\"").And.Contains("the odd value"));
        // without a pack the failure is the caller's, as before
        Assert.That(() => GameTables.Made(packs.Plain, _ => throw new FormatException("the odd value")), Throws.TypeOf<FormatException>());
    }
}

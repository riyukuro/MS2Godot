using System.Xml.Linq;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>Tables with a value that is no number, as a server's data pack can hold: the row counts as 0 or as none.</summary>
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
}

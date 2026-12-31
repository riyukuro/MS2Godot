using NUnit.Framework;
using System.Xml.Linq;
using Ms2.Ui.Items;

namespace Ms2.Ui.Tests;

/// <summary>What the set item table keeps: most items are in one set only, and all of those share one list of that set.</summary>
public class SetItemKeptTests
{
    static readonly SetItemTable Table = new(XDocument.Parse(
        "<ms2><set id=\"1\" itemIDs=\"10,11,12\"><part count=\"2\" str=\"9\"/></set><set id=\"2\" itemIDs=\"12,13\"/></ms2>"),
        (p, c, k) => p.Elements(c), _ => true, k => k == 0 ? "str" : "", _ => "");

    [Test]
    public void TheItemsOfOneSetShareItsList()
    {
        Assert.That(Table.SetsOf(10).Select(s => s.Id), Is.EqualTo(new[] { 1 }));
        Assert.That(Table.SetsOf(11), Is.SameAs(Table.SetsOf(10)));
    }

    [Test]
    public void AnItemOfTwoSetsHasBothInFileOrder()
    {
        Assert.That(Table.SetsOf(12).Select(s => s.Id), Is.EqualTo(new[] { 1, 2 }));
        Assert.That(Table.SetsOf(13).Select(s => s.Id), Is.EqualTo(new[] { 2 }));
        Assert.That(Table.SetsOf(14), Is.Empty);
    }
}

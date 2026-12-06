using System.Xml.Linq;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>UGCCubeCategoryTable::LoadMenus / ReadTabsInto / ReadTabChildren / HasAnyField (ugccubecategorytable.cpp:213-345).</summary>
[DataFixture]
public class CubeCategoryTableTests
{
    const string Xml = """
        <ms2>
          <menus>
            <menu name="101" filter="100" category="1" delegator="1"/>
            <menu name="103" filter="90" category="2" delegator="0"/>
            <menu name="109" filter="95" category="3" locale="XX"/>
            <menu name="110"/>
          </menus>
          <sort><sort name="505" order="5"/><sort name="502" order="2" locale="XX"/></sort>
          <category id="1">
            <tab name="601">
              <tab name="201" category=""/>
              <tab name="1" category="1" delegator="1"/>
              <tab name="10000" category="10000" delegator="0"/>
              <tab name="5001" category="5001" delegator="0" locale="XX"/>
            </tab>
            <tab name="699" locale="XX"><tab name="7" category="7" delegator="0"/></tab>
          </category>
          <category id="9">
            <tab name="602"><tab name="3000" category="3000" delegator="1"/></tab>
          </category>
          <category id="3">
            <tab name="603"><tab name="4000" category="4000" delegator="0"/></tab>
          </category>
        </ms2>
        """;

    static CubeCategoryTable T() => new(XDocument.Parse(Xml), e => (string)e.Attribute("locale") is null or "KR");

    [Test]
    public void MenusAreTheAvailableOnesInFileOrderWithTheDefaults()
    {
        var m = T().Menus;
        Assert.That(m, Has.Count.EqualTo(3));
        Assert.That(m[0], Is.EqualTo(new CubeCategoryTable.Menu(101, 1, 100, 1)));
        Assert.That(m[1], Is.EqualTo(new CubeCategoryTable.Menu(103, 2, 90, 0)));
        Assert.That(m[2], Is.EqualTo(new CubeCategoryTable.Menu(110, 0, 0, 1)), "name/category/filter 0, delegator 1");
    }

    [Test]
    public void SortsSkipNoAvailabilityCheck() =>
        Assert.That(T().Sorts, Is.EqualTo(new[] { new CubeCategoryTable.Sort(505, 5), new CubeCategoryTable.Sort(502, 2) }));

    [Test]
    public void CategoriesAreNumberedByPositionNotId()
    {
        var t = T();
        Assert.That(t.GetTabs(1).Select(x => x.Name), Is.EqualTo(new[] { 601 }), "the unavailable main tab is skipped");
        Assert.That(t.GetTabs(2)[0].Name, Is.EqualTo(602), "the second <category> is GetTabs(2), whatever its id");
        Assert.That(t.GetTabs(3)[0].Name, Is.EqualTo(603));
        Assert.That(t.GetTabs(4), Is.Null);
        var sub = t.GetTabs(1)[0].Children;
        Assert.That(sub.Select(x => (x.Name, x.Category)), Is.EqualTo(new[] { (201, 0), (1, 1), (10000, 10000) }));
    }

    [Test]
    public void OwnedItemCategoriesComeFromNonDelegatorMenusOrTabs()
    {
        var t = T();
        Assert.That(t.HasAnyField(new[] { 10000 }), Is.True, "own delegator 0");
        Assert.That(t.HasAnyField(new[] { 1 }), Is.False, "menu 1 and the tab are delegators");
        Assert.That(t.HasAnyField(new[] { 3000 }), Is.True, "menu 2 is not a delegator");
        Assert.That(t.HasAnyField(new[] { 4000 }), Is.False, "no available menu has category 3: the children are not read");
        Assert.That(t.GetTabs(3)[0].Children, Is.Empty);
        Assert.That(t.HasAnyField(new[] { 5001, 7 }), Is.False, "unavailable tabs are not read");
        Assert.That(t.HasAnyField(new[] { 2, 3000 }), Is.True);
    }
}

using Ms2.Ui.Hud;
using NUnit.Framework;
namespace Ms2.Ui.Tests;

/// <summary>A search row of the world map's list that carries a font tag (a boss's spawn time) is drawn through the markup reader.</summary>
public class WorldMapRowMarkupTests
{
    [Test]
    public void ARowWithAFontTagHasMarkupAndAPlainLineWithoutIt()
    {
        var row = new MapRow(MapLine.Row, "Boss <font color=\"#ff0000\">(11:05)</font>");
        Assert.That(row.HasMarkup, Is.True);
        Assert.That(row.Plain, Is.EqualTo("Boss (11:05)"));
    }

    [Test]
    public void APlainRowIsItsOwnPlainLine()
    {
        var row = new MapRow(MapLine.Row, "Henesys");
        Assert.That(row.HasMarkup, Is.False);
        Assert.That(row.Plain, Is.SameAs(row.Text));
        Assert.That(new MapRow(MapLine.Row, null).HasMarkup, Is.False);
    }
}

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

    /// <summary>A row that is too wide explains itself: it is measured as it is seen, without the tags, and the tooltip gets the text with them.</summary>
    [Test]
    public void OnlyARowThatIsTooWideAsItIsSeenHasATooltip()
    {
        const string Tag = "<font color=\"#ff0000\">(11:05)</font>";
        string fits = "Boss " + Tag, wide = new string('W', 40) + " " + Tag;
        var map = new WorldMapWindow { RowTextWidth = static t => t.Length * 10 };
        map.SetDetails(new Dictionary<string, object> { ["npc"] = new[] { Line(fits), Line(wide) } });
        Assert.That(map.Rows.Select(static r => r.Text), Is.EqualTo(new[] { "$s_worldmap_search_npc", fits, wide }));
        Assert.That(map.TooltipText(new(WorldMapSpot.Row, 1)), Is.Null, "the tags are no part of the width");
        Assert.That(map.TooltipText(new(WorldMapSpot.Row, 2)), Is.EqualTo(wide));

        static Dictionary<string, object> Line(string text) => new() { ["text"] = text };
    }
}

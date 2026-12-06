using System.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The $script:N$ texts never show a localisation marker: a row the preferred language left as
/// "&lt;TABLE&gt;_&lt;id&gt;_&lt;ATTRIBUTE&gt;:[F]&lt;Feature&gt;" takes the next language's real text (the limit break npc's page,
/// script 10 of npc 11004802, read SCRIPTNPCFUNCTION_1205093910002285_NAME:[F]UnlimitedEnchant in the talk box).
/// </summary>
[DataFixture]
public class NpcScriptMarkerTextTests
{
    [Test, GameData]
    public void NoScriptTextIsAMarker()
    {
        var packs = new PackSet(DataSets.Dir());
        var table = new NpcScriptTable(packs, new GameStrings(packs, "en"), e => FeatureElements.IsAvailable(packs, e));
        var markers = table.ScriptTexts.Where(GameStrings.IsUntranslated).Take(5).ToList();
        TestContext.WriteLine($"{DataSets.Var}: {table.StringCount} script texts, limit break page: {table.ScriptText(1205093910002285)}");
        Assert.That(table.StringCount, Is.GreaterThan(1000));
        Assert.That(markers, Is.Empty);
    }
}

using System.Text.RegularExpressions;
using Ms2.Formats.World;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>What an item's text tells a finger to do is what the phone's bag does: a tap picks the item, the main button uses it.</summary>
[DataFixture]
[NonParallelizable]
public class BagItemTextTests
{
    static readonly string[] Tags = { "guideDescription", "tooltipDescription", "mainDescription" };

    // a long touch in the words of TouchWords, in the languages of the data
    static readonly Regex Hold = new(@"touch(?:ing)? and hold|long touch|\blanges? (?:an)?tipp|\btippe\b[^.!?]*? lange\b|to(?:que|car|cando) e segur|toque longo|長押し|长按|"
        + "\uAE38\uAC8C [\uB204\uB20C]", RegexOptions.IgnoreCase);
    // what is still held: a character, an emote of the list, and an item that is dragged
    static readonly Regex Held = new(@"character|emote|charakter|personagem|arrast|キャラクター|的角色|\uCE90\uB9AD\uD130", RegexOptions.IgnoreCase);

    [TearDown]
    public void Off() => TouchWords.On = false;

    [GameData]
    [TestCase("en")]
    [TestCase("de")]
    [TestCase("pt")]
    [TestCase("jp")]
    [TestCase("cn")]
    [TestCase("kr")]
    public void NoItemOfTheBagPromisesALongTouch(string language)
    {
        var packs = TestData.Packs(DataSets.Dir());
        if (!packs.Exists("Xml", $"string/{language}/koritemdescription.xml") && !packs.Exists("Xml", $"string/{language}/korflash.xml"))
            Assert.Ignore($"this data set has no {language} texts");
        var tables = GameTables.Shared(packs, language);
        string own = OwnWords.Row("$s_ms2godot_bag_how").Split("{0}")[0];
        var seen = new HashSet<string>();
        var bad = new List<string>();
        int promised = 0;
        foreach (var row in new GameStrings(packs, language).Rows("koritemdescription"))
        {
            // the same words on hundreds of boxes: one item for each text
            var raw = Tags.Select(t => (string)row.Attribute(t) ?? "").ToArray();
            if ((int?)row.Attribute("id") is not { } id || id == 0 || !seen.Add(Regex.Replace(string.Join("|", raw), @"\d+", "#")) || !raw.Any(TouchWords.NamesMouse)) continue;
            TouchWords.On = false;
            var plain = Tags.Select(t => tables.ItemDescription(id, t)).ToArray();
            if (plain.Any(t => t.Contains(own))) bad.Add($"{id}: our line without a finger");
            var act = InventoryController.UsualAct(tables.Items.Get(id));
            TouchWords.On = true;
            var shown = Tags.Select(t => tables.ItemDescription(id, t)).ToArray();
            int lines = shown.Count(t => t.Contains(own));
            bool asks = act != BagMain.None && plain.Any(t => TouchWords.OfItem(t, out _));
            if (asks) promised++;
            if (lines != (asks ? 1 : 0)) bad.Add($"{id} {act}: {lines} lines of ours");
            if (act == BagMain.None) continue;
            foreach (var part in shown.SelectMany(t => Regex.Split(Regex.Replace(t, "<[^<>]*>", ""), @"(?<=[.!?。！])|\\n|\n")))
                if (Hold.IsMatch(part) && !Held.IsMatch(part)) bad.Add($"{id} {act}: {part}");
        }
        TestContext.Out.WriteLine($"{language}: {seen.Count} texts, {promised} with our line");
        Assert.That(bad, Is.Empty);
        Assert.That(promised, Is.GreaterThan(20));
    }

    /// <summary>A mount: the line names the button as the bag's window does.</summary>
    [Test, GameData]
    public void AMountsTextNamesTheButton()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var tables = GameTables.Shared(packs, "en");
        var row = new GameStrings(packs, "en").Rows("koritemdescription").First(r => (int?)r.Attribute("id") is { } i && tables.Items.Get(i) is { IsRideItem: true }
            && Tags.Any(t => TouchWords.NamesMouse((string)r.Attribute(t))));
        int id = (int)row.Attribute("id");
        TouchWords.On = true;
        var text = string.Join("\n", Tags.Select(t => tables.ItemDescription(id, t)));
        var use = InventoryController.UsualLabel(BagMain.Use, tables.Common);
        Assert.That(use, Is.Not.Empty);
        Assert.That(text, Does.Contain(OwnWords.Row("$s_ms2godot_bag_how").Replace("{0}", use)));
        Assert.That(text, Does.Not.Contain("ouch and hold"));
    }
}

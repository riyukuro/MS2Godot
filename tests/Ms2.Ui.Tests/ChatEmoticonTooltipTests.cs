using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// Sticker pack (<c>ChatEmoticonAdd</c>) item tooltips: <see cref="ItemTooltip.ChatEmoticonStatText"/>
/// (ASTooltip::FUN_1409daff0 @0x1409daff0, astooltip.cpp:3777) and <see cref="ItemTooltip.ChatEmoticonExtraComment"/>
/// (ASTooltip::FUN_1409daa30 @0x1409daa30, astooltip.cpp:3730), in both <see cref="ItemTooltip.Fill"/> and
/// <see cref="ItemTooltip.FillById"/>.
/// </summary>
[DataFixture]
public sealed class ChatEmoticonTooltipTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();

    static PackSet Packs() => packs ??= TestData.Packs(DataSets.Dir());

    static UiModel NewModel() => new(GameTables.Shared(Packs(), "en")) { FeatureEnabledByName = f => LobbyFeatures.IsEnabled(Packs(), f) };

    [Test]
    [GameData]
    public void AllChatEmoticonAddItemsPopulateStatDescriptionAndExtraComment()
    {
        var p = Packs();
        var model = NewModel();
        var tables = model.Tables;
        int total = 0, withDuration = 0, withEndDate = 0, withImages = 0;

        foreach (int id in EmotionCastTests.ItemIds(p))
        {
            var d = tables.Items.Get(id);
            if (d == null || d.FunctionName != "ChatEmoticonAdd") continue;
            total++;

            var rec = new EquipItem { Id = id, Uid = 1, Rarity = 1, Amount = 1 };
            var item = InventoryController.ToItem(rec, tables.Items);
            var tip = new ItemTooltip(model, 0x80);
            Assert.That(tip.Fill(item), Is.True, $"Fill failed for {id}");

            var byId = new ItemTooltip(model, 0x40);
            Assert.That(byId.FillById(id, 1), Is.True, $"FillById failed for {id}");

            // Count emoticons across all group IDs from function.xml "id"
            string rawIds = d.FunctionXmlString("id");
            int expectedCount = 0;
            foreach (var tok in rawIds.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                expectedCount += tables.ChatEmoticonData.GetEmoticonsByGroup(unchecked((uint)ReservedWords.Atoi(tok))).Count;

            string main = tables.ItemDescription(id, "mainDescription");
            if (main.Length == 0)
            {
                bool badEndDate = d.HasFunctionXmlKey("endDate") && InventoryController.ParseDate(d.FunctionXmlString("endDate")) == null;
                Assert.That(tip.Data.ContainsKey("statDescription"), Is.True, $"Fill statDescription missing for {id}");
                var statRow = (Dictionary<string, object>)tip.Data["statDescription"];
                Assert.That(statRow["type"], Is.EqualTo(0));
                string statText = (string)statRow["text"];

                if (badEndDate)
                {
                    Assert.That(statText, Is.Empty, $"invalid endDate should produce empty text for {id}");
                    Assert.That(byId.Data.ContainsKey("statDescription"), Is.False, $"FillById skips empty stat text for {id}");
                }
                else
                {
                    Assert.That(statText, Does.Contain(expectedCount.ToString()), $"statText missing count for {id}");
                    Assert.That(byId.Data.ContainsKey("statDescription"), Is.True, $"FillById statDescription missing for {id}");
                    var byIdStat = (Dictionary<string, object>)byId.Data["statDescription"];
                    Assert.That(byIdStat["text"], Is.EqualTo(statText), $"Fill vs FillById statText mismatch for {id}");
                }

                if (d.HasFunctionXmlKey("endDate")) withEndDate++;
                else if (d.HasFunctionXmlKey("durationSec")) withDuration++;
            }

            // Compact flag 0x800 skips ChatEmoticonAdd in SetStatDescription (astooltip.cpp:2450)
            var compact = new ItemTooltip(model, 0x800);
            compact.Fill(item);
            if (main.Length == 0)
                Assert.That(compact.Data.ContainsKey("statDescription"), Is.False, $"compact 0x800 should skip ChatEmoticonAdd statDescription for {id}");

            // extraComment & extraCommentAlign
            Assert.That(tip.Data["extraCommentAlign"], Is.EqualTo("center"), $"Fill extraCommentAlign for {id}");
            Assert.That(byId.Data["extraCommentAlign"], Is.EqualTo("center"), $"FillById extraCommentAlign for {id}");
            if (expectedCount > 0)
            {
                withImages++;
                string extra = (string)tip.Data["extraComment"];
                Assert.That(extra, Does.Contain("img://icon:"), $"extraComment missing image tag for {id}");
                Assert.That(byId.Data["extraComment"], Is.EqualTo(extra), $"Fill vs FillById extraComment mismatch for {id}");
                int newlines = extra.Count(c => c == '\n');
                Assert.That(newlines, Is.EqualTo(expectedCount / 4), $"4-per-row newline count mismatch for {id}");
            }
        }

        TestContext.Out.WriteLine($"{DataSets.Var}: ChatEmoticonAdd items={total}, durationSec={withDuration}, endDate={withEndDate}, withImages={withImages}");
        Assert.That(total, Is.GreaterThan(0), "expected at least one ChatEmoticonAdd item");
        Assert.That(withImages, Is.GreaterThan(0), "expected at least one sticker pack with emoticon images");
    }

    [Test]
    [GameData]
    public void SyntheticEndDateInvalidDateAndDurationFormatCorrectly()
    {
        var model = NewModel();
        var tables = model.Tables;
        var firstGroup = tables.ChatEmoticonData.Emoticons.FirstOrDefault()?.GroupId ?? 0u;
        Assert.That(firstGroup, Is.GreaterThan(0u));
        int count = tables.ChatEmoticonData.GetEmoticonsByGroup(firstGroup).Count;

        // endDate valid
        var dEnd = new ItemData { Id = 1, FunctionName = "ChatEmoticonAdd", FunctionParameter = $"<v id=\"{firstGroup}\" endDate=\"2026-12-31-23-59-00\"/>" };
        var tipEnd = new ItemTooltip(model, 0x80);
        string endText = tipEnd.ChatEmoticonStatText(dEnd);
        Assert.That(endText, Does.Contain(count.ToString()));
        Assert.That(endText, Does.Contain("2026"));
        Assert.That(endText, Does.Contain("31"));
        Assert.That(endText, Does.Contain("23"));
        Assert.That(endText, Does.Contain("59"));

        // endDate invalid -> ""
        var dBad = new ItemData { Id = 2, FunctionName = "ChatEmoticonAdd", FunctionParameter = $"<v id=\"{firstGroup}\" endDate=\"bad-date\"/>" };
        Assert.That(tipEnd.ChatEmoticonStatText(dBad), Is.EqualTo(""));

        // durationSec -> FormatTimeSpan
        var dDur = new ItemData { Id = 3, FunctionName = "ChatEmoticonAdd", FunctionParameter = $"<v id=\"{firstGroup}\" durationSec=\"2592000\"/>" };
        string durText = tipEnd.ChatEmoticonStatText(dDur);
        Assert.That(durText, Does.Contain(count.ToString()));
        Assert.That(durText, Does.Contain("30"));
    }
}

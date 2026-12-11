using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

[DataFixture]
public sealed class ScoreItemTooltipAndUseTests
{
    static readonly PerDataSet<PackSet> packsBySet = new();

    static PackSet Packs() => packsBySet.Value ??= TestData.Packs(DataSets.Dir());

    [Test, GameData]
    public void TooltipFillsScoreFieldsOnPackedScoreItem()
    {
        var tables = GameTables.Shared(Packs(), "en");
        var model = new UiModel(tables) { HasLocalPlayer = true };

        // Packed custom score (35100001, CustomNote == true): fills statDescription, extraComment, and itemCreateTime (0x9c2)
        var customData = tables.Items.Get(35100001);
        Assert.That(customData, Is.Not.Null);
        Assert.That(customData.CustomNote, Is.True);
        var written = Item.Create(customData, 1);
        written.Uid = 102;
        written.Record = new EquipItem
        {
            Id = customData.Id, Uid = 102, HasMusic = true, MusicWriter = "Composer", MusicTitle = "MySong",
            MusicCategory = 1, MusicDuration = 125_000, RemainUses = 4, MusicState = 0,
        };
        var tip = new ItemTooltip(model, 0);
        Assert.That(tip.Fill(written), Is.True);
        Assert.That(tip.Data.ContainsKey("itemCreateTime"), Is.True, "written custom score tooltip must include itemCreateTime (0x9c2)");
        Assert.That(tip.Data["itemCreateTime"].ToString(), Does.Contain("Composer"));
        Assert.That(tip.Data.ContainsKey("extraComment"), Is.True, "score tooltip must include extraComment (0x9bb)");
        Assert.That(tip.Data["extraComment"].ToString(), Does.Contain("4"));
        Assert.That(tip.Data.ContainsKey("statDescription"), Is.True, "score tooltip must include statDescription (0x9c1)");

        // Packed fixed score (35000001, CustomNote == false): fills statDescription and extraComment
        var fixedData = tables.Items.Get(35000001);
        Assert.That(fixedData, Is.Not.Null);
        var fixedItem = Item.Create(fixedData, 1);
        fixedItem.Uid = 103;
        fixedItem.Record = new EquipItem { Id = fixedData.Id, Uid = 103, RemainUses = 7 };
        var fixedTip = new ItemTooltip(model, 0);
        Assert.That(fixedTip.Fill(fixedItem), Is.True);
        Assert.That(fixedTip.Data.ContainsKey("extraComment"), Is.True);
        Assert.That(fixedTip.Data["extraComment"].ToString(), Does.Contain("7"));
        Assert.That(fixedTip.Data.ContainsKey("statDescription"), Is.True);
    }

    [Test, GameData]
    public void TooltipFillsScoreStatExtraCommentDescriptionGuideAndWriter()
    {
        var tables = GameTables.Shared(Packs(), "en");
        var model = new UiModel(tables) { HasLocalPlayer = true };

        // 1. Empty custom score (FUN_140525730): statDescription 0x9c0 (noteLengthMax), extraComment 0x9bd (playCount), no itemCreateTime
        var blankData = new ItemData { Id = 35000001, Type = 0xc, CustomNote = true, MusicNoteLengthMax = 3000, MusicPlayCount = 10, MusicMasteryValueMax = 100 };
        var blank = Item.Create(blankData, 1);
        blank.Uid = 101;
        blank.Record = new EquipItem { Id = blankData.Id, Uid = 101, HasMusic = true, MusicWriter = "", RemainUses = 0, MusicState = 0 };
        var blankTip = new ItemTooltip(model, 0);
        Assert.That(blankTip.Fill(blank), Is.True);
        var blankStat = (Dictionary<string, object>)blankTip.Data["statDescription"];
        Assert.That(blankStat["type"], Is.EqualTo(0));
        Assert.That(blankStat["text"].ToString(), Does.Contain("3000"));
        Assert.That(blankTip.Data["extraComment"].ToString(), Does.Contain("10"));
        Assert.That(blankTip.Data.ContainsKey("itemCreateTime"), Is.False);

        // 2. Written custom score (FUN_140525790): itemDescription 0x9be (masteryValueMax), itemGuideDescription 0x9bf,
        //    statDescription 0x9c1 (recommend category + duration), extraComment 0x9bb (remainUses > 0) / 0x9bc (0), itemCreateTime 0x9c2 (writer)
        var written = Item.Create(blankData, 1);
        written.Uid = 102;
        written.Record = new EquipItem
        {
            Id = blankData.Id, Uid = 102, HasMusic = true, MusicWriter = "Composer", MusicTitle = "MySong",
            MusicCategory = 1, MusicDuration = 125_000, RemainUses = 4, MusicState = 0,
        };
        var writtenTip = new ItemTooltip(model, 0);
        Assert.That(writtenTip.Fill(written), Is.True);
        Assert.That(writtenTip.Data["itemDescription"], Is.EqualTo(Ms2.Quest.ClientFormat.Format(tables.Common(0x9be), 100)));
        Assert.That(writtenTip.Data["itemDescription"].ToString(), Is.Not.Empty);
        Assert.That(writtenTip.Data["itemGuideDescription"], Is.EqualTo(tables.Common(0x9bf)));
        var writtenStat = (Dictionary<string, object>)writtenTip.Data["statDescription"];
        Assert.That(writtenStat["text"].ToString(), Does.Contain("2")); // 125s -> 2 min 5 sec
        Assert.That(writtenTip.Data["extraComment"].ToString(), Does.Contain("4"));
        Assert.That(writtenTip.Data["itemCreateTime"].ToString(), Does.Contain("Composer"));

        // 3. Depleted score (RemainUses == 0): extraComment uses 0x9bc instead of 0x9bb
        written.Record.RemainUses = 0;
        var depletedTip = new ItemTooltip(model, 0);
        Assert.That(depletedTip.Fill(written), Is.True);
        Assert.That(depletedTip.Data["extraComment"], Is.EqualTo(Ms2.Quest.ClientFormat.Format(tables.Common(0x9bc), 0)));
    }

    [Test]
    public void ItemUseAndInventoryRefuseDepletedOrInvalidStateScoreItems()
    {
        var customData = new ItemData { Id = 35000001, Type = 0xc, CustomNote = true };
        var fixedData = new ItemData { Id = 35000002, Type = 0xc, CustomNote = false };

        var use = new ItemUse { Player = new PlayerState { Level = 50, JobGroup = 1, Gender = 0 }, ServerTime = () => 1000 };
        var pc = new PcItemUse.Pc { ServerTime = () => 1000 };

        // 1. Empty custom score with RemainUses 0 and MusicState 0 is valid (FUN_140525730)
        var blank = Item.Create(customData, 1);
        blank.Record = new EquipItem { Id = customData.Id, HasMusic = true, MusicWriter = "", RemainUses = 0, MusicState = 0 };
        Assert.That(use.Usable(blank), Is.True);
        Assert.That(ItemLevels.Usable(blank, 1000), Is.True);
        Assert.That(PcItemUse.ItemUsable(blank.Record, customData, pc), Is.True);

        // 2. Written custom score with RemainUses 0 is NOT usable (CItem::FUN_140528980, item.cpp:1726)
        var depleted = Item.Create(customData, 1);
        depleted.Record = new EquipItem { Id = customData.Id, HasMusic = true, MusicWriter = "Author", RemainUses = 0, MusicState = 0 };
        Assert.That(use.Usable(depleted), Is.False);
        Assert.That(use.Error(depleted), Is.EqualTo(10));
        Assert.That(ItemLevels.Usable(depleted, 1000), Is.False);
        Assert.That(PcItemUse.ItemUsable(depleted.Record, customData, pc), Is.False);

        // 3. Written custom score with MusicState == 2 (not 0 or 1) is NOT usable (item.cpp:1733)
        var badState = Item.Create(customData, 1);
        badState.Record = new EquipItem { Id = customData.Id, HasMusic = true, MusicWriter = "Author", RemainUses = 5, MusicState = 2 };
        Assert.That(use.Usable(badState), Is.False);
        Assert.That(ItemLevels.Usable(badState, 1000), Is.False);
        Assert.That(PcItemUse.ItemUsable(badState.Record, customData, pc), Is.False);

        // 4. Custom score without music block is NOT usable (item.cpp:1731)
        var noBlock = Item.Create(customData, 1);
        noBlock.Record = new EquipItem { Id = customData.Id, HasMusic = false, RemainUses = 5 };
        Assert.That(use.Usable(noBlock), Is.False);
        Assert.That(ItemLevels.Usable(noBlock, 1000), Is.False);
        Assert.That(PcItemUse.ItemUsable(noBlock.Record, customData, pc), Is.False);

        // 5. Fixed (non-custom) score with RemainUses 0 is NOT usable; RemainUses 1 IS usable
        var fixedDepleted = Item.Create(fixedData, 1);
        fixedDepleted.Record = new EquipItem { Id = fixedData.Id, RemainUses = 0 };
        Assert.That(use.Usable(fixedDepleted), Is.False);
        Assert.That(ItemLevels.Usable(fixedDepleted, 1000), Is.False);
        Assert.That(PcItemUse.ItemUsable(fixedDepleted.Record, fixedData, pc), Is.False);
        fixedDepleted.Record.RemainUses = 1;
        Assert.That(use.Usable(fixedDepleted), Is.True);
        Assert.That(ItemLevels.Usable(fixedDepleted, 1000), Is.True);
        Assert.That(PcItemUse.ItemUsable(fixedDepleted.Record, fixedData, pc), Is.True);
    }

    [Test]
    public void PcItemUseItemUsableEnforcesCustomScoreRules()
    {
        var customData = new ItemData { Id = 35000001, Type = 0xc, CustomNote = true };
        var fixedData = new ItemData { Id = 35000002, Type = 0xc, CustomNote = false };
        var pc = new PcItemUse.Pc { ServerTime = () => 1000 };

        var blank = new EquipItem { Id = customData.Id, HasMusic = true, MusicWriter = "", RemainUses = 0, MusicState = 0 };
        Assert.That(PcItemUse.ItemUsable(blank, customData, pc), Is.True, "empty custom score with 0 RemainUses must be usable");

        var depleted = new EquipItem { Id = customData.Id, HasMusic = true, MusicWriter = "Author", RemainUses = 0, MusicState = 0 };
        Assert.That(PcItemUse.ItemUsable(depleted, customData, pc), Is.False);

        var badState = new EquipItem { Id = customData.Id, HasMusic = true, MusicWriter = "Author", RemainUses = 5, MusicState = 2 };
        Assert.That(PcItemUse.ItemUsable(badState, customData, pc), Is.False);

        var noBlock = new EquipItem { Id = customData.Id, HasMusic = false, RemainUses = 5 };
        Assert.That(PcItemUse.ItemUsable(noBlock, customData, pc), Is.False);

        var fixedZero = new EquipItem { Id = fixedData.Id, RemainUses = 0 };
        var fixedOne = new EquipItem { Id = fixedData.Id, RemainUses = 1 };
        Assert.That(PcItemUse.ItemUsable(fixedZero, fixedData, pc), Is.False);
        Assert.That(PcItemUse.ItemUsable(fixedOne, fixedData, pc), Is.True);
    }

    [Test, GameData]
    public void MusicScoreTableLoadsPlayCountAndMasteryValueMax()
    {
        var packs = Packs();
        var tables = GameTables.Shared(packs, "en");
        bool sawPlayCount = false;
        for (int id = 35000001; id <= 35000050; id++)
        {
            var d = tables.Items.Get(id);
            if (d == null || !d.IsScoreItem) continue;
            if (d.MusicPlayCount > 0) { sawPlayCount = true; break; }
        }
        Assert.That(sawPlayCount, Is.True, "ItemData.LoadMusicScore must load playCount from MusicScore");
    }
}

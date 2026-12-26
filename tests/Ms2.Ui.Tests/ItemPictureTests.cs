using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Ui.ChatEmoticons;
using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The items whose row names an icon file the game's own archives do not hold (<see cref="ItemPictures"/>). The client opens the one
/// file of CItemData::GetIconPath (@0x14053fdd0) and draws nothing without it; here every item has a picture.
/// </summary>
[DataFixture]
public class ItemPictureTests
{
    const string Icons = "./Data/Resource/Image/item/icon/", Plain = Icons + "default_market.png";

    /// <summary>
    /// Whole list: every item of the data. A row whose file is there keeps the client's path; the others show a picture that exists, from
    /// item/icon only. The rows without any picture of their own are written to the test output by number and name; the mounts among them
    /// and the numbers of each cause are pinned, so a row that loses its picture by our doing fails here.
    /// </summary>
    [Test]
    [GameData]
    public void EveryItemHasAPictureAndTheRowsWithoutTheirOwnAreKnown()
    {
        using var packs = new PackSet(DataSets.Dir());
        var tables = new GameTables(packs);
        string region = TablePath.Region(e => packs.Exists("Xml", e));
        bool Has(string path) => TablePath.ResolveEntry(e => packs.Exists("Resource/Image", e), ChatEmoticonTable.ResourceImageEntry(path), region) != null;

        int total = 0, ownNumber = 0;
        var none = new List<ItemData>();
        var wrong = new List<string>();
        foreach (int id in tables.Items.Ids())
        {
            if (tables.Items.Get(id) is not { } d) continue;
            total++;
            string named = ItemIcon.Path(id, d.EffectiveSlotIcon), shown = d.IconPath;
            if (Has(named)) { if (shown != named) wrong.Add($"{id}: {named} is there, {shown} is shown"); continue; }
            if (!Has(shown) || !shown.StartsWith(Icons, StringComparison.Ordinal)) wrong.Add($"{id}: {shown}");
            if (shown == Plain) { none.Add(d); continue; }
            if (shown != $"{Icons}{id}.png") wrong.Add($"{id}: {shown} is another item's");
            ownNumber++;
            TestContext.Out.WriteLine($"another file\t{id}\t{tables.ItemNameInFiles(id)}\t{named}\t{shown}");
        }
        foreach (var d in none) TestContext.Out.WriteLine($"{d.Id}\t{tables.ItemNameInFiles(d.Id)}\t{d.EffectiveSlotIcon}");
        TestContext.Out.WriteLine($"{DataSets.Name}: items {total}, own number {ownNumber}, no picture in the files {none.Count}");

        Assert.That(wrong, Is.Empty);
        bool global = region == "na";
        Assert.That(none.Where(d => d.Type == 9).Select(d => d.Id), Is.EqualTo(global
            ? new[] { 50600208, 50600210, 50600293, 50610008, 50610009, 50610010, 50620006, 50620010 }
            : new[] { 50600208, 50600210, 50600269, 50600321, 50610010, 50620012 }), "mounts without a picture in the files");
        Assert.That((ownNumber, none.Count), Is.EqualTo(global ? (0, 746) : (1, 585)));
    }

    /// <summary>The mount 50600208: neither data set ships its file, so bag and detail show the plain icon instead of nothing.</summary>
    [Test]
    [GameData]
    public void AMountWithoutAFileShowsThePlainIconInSlotAndTooltip()
    {
        using var packs = new PackSet(DataSets.Dir());
        var tables = new GameTables(packs);
        var model = new UiModel(tables);
        var item = Item.Create(tables.Items.Get(50600208), 1);
        Assert.That(packs.Exists("Resource/Image", "item/icon/50600208.png"), Is.False);
        Assert.That(item.GetIconPath(tables), Is.EqualTo(Plain));
        var slot = new List<(string Name, object Value)>();
        Assert.That(ItemSlot.Build(slot, item, false, 1, model), Is.True);
        Assert.That(slot.First(f => f.Name == "iconPath").Value, Is.EqualTo(Plain));
        var tip = new ItemTooltip(model, 0x20);
        Assert.That(tip.Fill(item), Is.True);
        Assert.That(tip.Data["iconPath"], Is.EqualTo(Plain));
        // the next one has its file
        Assert.That(tables.Items.Get(50600207).IconPath, Does.EndWith("/50600207.png"));
    }

    /// <summary>A skill's picture with the item's number is no picture of the item, nor is a mount's whose number a skin's row names, nor
    /// a tombstone's wide preview; a second ask makes nothing new.</summary>
    [Test]
    [GameData]
    public void APictureOfAnotherThingIsNotTaken()
    {
        using var packs = new PackSet(DataSets.Dir());
        var ear = new ItemDataTable(packs).Get(10500001);
        Assert.That(packs.Exists("Resource/Image", "skill/icon/10500001.png"), Is.True);
        Assert.That(ear.IconPath, Is.EqualTo(Plain));
        Assert.That(ear.IconPath, Is.SameAs(ear.IconPath));
        var items = new ItemDataTable(packs);
        Assert.That(packs.Exists("Resource/Image", "item/icon/50600001.png") && packs.Exists("Resource/Image", "item/icon/etcpreview/70500016.png"), Is.True);
        if (items.Get(10100001) is { } skin) Assert.That(skin.IconPath, Is.EqualTo(Plain));
        if (!packs.Exists("Resource/Image", "item/icon/70500016.png")) Assert.That(items.Get(70500016).IconPath, Is.EqualTo(Plain));
    }

    /// <summary>The beauty lists' own picture is looked up once too: a list opened again makes no path.</summary>
    [Test]
    [GameData]
    public void TheListsOwnPictureIsLookedUpOnce()
    {
        using var packs = new PackSet(DataSets.Dir());
        var items = new ItemDataTable(packs);
        int custom = 0;
        foreach (int id in items.Ids())
        {
            if (items.Get(id) is not { } d) continue;
            bool own = d.CustomIconPath != d.IconPath;
            if (own) custom++;
            else if (id % 50 != 0) continue;
            // a list shows it again and again: a second look asks no archive and makes nothing
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 3; i++) _ = (d.IconPath, d.CustomIconPath);
            bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
            Assert.That(bytes, Is.Zero, $"{id}");
        }
        TestContext.Out.WriteLine($"{DataSets.Name}: {custom} items with a picture of their own for the lists");
        Assert.That(custom > 0, Is.EqualTo(TablePath.Region(e => packs.Exists("Xml", e)) == "na"));
    }
}

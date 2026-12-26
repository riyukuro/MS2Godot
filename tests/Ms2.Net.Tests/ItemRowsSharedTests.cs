using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Net.Packets;
using Ms2Godot.Tests;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>
/// The packet readers' item kinds and model slots take their rows from the item data table the windows read
/// (CItemData::Load of the selected environment), so entering the game parses each itemdata file once, not once per reader.
/// </summary>
[DataFixture]
public class ItemRowsSharedTests {
    /// <summary>Every KMS item gives the readers the same row the itemdata file's own parse gives: type, skin, cube mesh, slot
    /// max and icon (ItemKinds), the tool item preset and the cap subtype (ItemModelSlots); an item without a selected
    /// environment stays unknown.</summary>
    [Test]
    [GameData("kms")]
    public void EveryItemReadsTheSameRowAsItsOwnFileParse() {
        using var packs = new PackSet(DataSets.Dir());
        var table = new Ms2.Ui.Items.ItemDataTable(packs);
        var kinds = new Ms2Godot.Net.ItemKinds(packs, table);
        int items = 0, empty = 0;
        var off = new List<string>();
        bool Drawn(string path) => packs.Exists("Resource/Image", Ms2.Ui.ChatEmoticons.ChatEmoticonTable.ResourceImageEntry(path));
        foreach (var entry in packs.List("Xml").Where(n => n.StartsWith("itemdata/", StringComparison.OrdinalIgnoreCase)).ToList()) {
            foreach (var e in PackXml.Parse(packs.Read("Xml", entry)).Root.Elements("item")) {
                if (!int.TryParse((string) e.Attribute("id"), out int id)) continue;
                var env = Ms2.Ui.FeatureElements.SelectEnvironment(packs, e);
                if (env == null) {
                    empty++;
                    if (kinds.Known(id) && off.Count < 20) off.Add($"{id}: known without an environment");
                    continue;
                }
                items++;
                var prop = env.Element("property");
                int.TryParse((string) prop?.Attribute("type"), out int type);
                int.TryParse((string) prop?.Attribute("subtype"), out int sub);
                int.TryParse((string) prop?.Attribute("skinType"), out int skin);
                int.TryParse((string) env.Element("tool")?.Attribute("itemPreset"), out int preset);
                uint slotMax = uint.TryParse((string) prop?.Attribute("slotMax"), out uint sm) ? Math.Min(sm, 99999u) : 1;
                bool ucc = !string.IsNullOrEmpty((string) env.Element("ucc")?.Attribute("mesh"));
                string icon = (string) prop?.Attribute("slotIcon") ?? "";
                var d = table.Get(id);
                // a row whose own picture no archive holds shows another one (ItemPictures), which has to be there
                string shown = kinds.IconPath(id), picture = Ms2.Net.Packets.ItemIcon.Path(id, icon);
                if (shown != picture && !Drawn(picture) && Drawn(shown)) picture = shown;
                string got = d == null ? "null" : $"{kinds.TypeOf(id)} {d.SkinType != 0} {(kinds.ExtraOf(id) & ItemExtra.Ugc) != 0} {kinds.SlotMax(id)} {shown} {d.ItemPreset} {d.Type == 1 && d.Subtype == 0xd}";
                string want = $"{type} {skin != 0} {ucc || type == 0x16} {slotMax} {picture} {preset} {type == 1 && sub == 0xd}";
                if (got != want && off.Count < 20) off.Add($"{id}: {got}, the file {want}");
            }
        }
        TestContext.Out.WriteLine($"items {items}, without an environment {empty}");
        Assert.That(off, Is.Empty);
        Assert.That(items, Is.GreaterThan(30000));
    }

    /// <summary>With the table already holding an item's file (the windows read it in the lobby), a new reader's answers for
    /// that item parse nothing: the old readers each parsed the whole itemdata file again.</summary>
    [Test]
    [GameData]
    public void ReadersAnswerFromTheTableWithoutParsingTheFileAgain() {
        using var packs = new PackSet(DataSets.Dir());
        var table = new Ms2.Ui.Items.ItemDataTable(packs);
        // an item without a tool preset (a consumable of the 200 group), so the model slot needs no itemmodel file
        var ids = packs.Exists("Xml", "itemdata/200.xml")
            ? PackXml.Parse(packs.Read("Xml", "itemdata/200.xml")).Root.Elements("item").Select(e => int.TryParse((string) e.Attribute("id"), out int i) ? i : 0)
            : Ms2.Formats.World.PerItemFiles.Index(packs).Keys.Where(i => i / 100000 == 200).Order();
        int id = ids.Take(500).FirstOrDefault(c => table.Get(c) is { ItemPreset: 0 });
        if (id == 0) Assert.Ignore("no item without a tool preset among the candidates");
        long bytes = Alloc.Least(() => {
            var kinds = new Ms2Godot.Net.ItemKinds(packs, table);
            kinds.TypeOf(id); kinds.SlotMax(id); kinds.Known(id);
            new Ms2Godot.Net.ItemModelSlots(packs, table).SlotOf(id);
        });
        TestContext.Out.WriteLine($"{id}: {bytes} B");
        Assert.That(bytes, Is.LessThan(16 * 1024), "a reader parsed the item's file again");
    }
}

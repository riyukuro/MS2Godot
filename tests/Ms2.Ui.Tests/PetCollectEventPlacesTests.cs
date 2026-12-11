using Maple2.PacketLib.Tools;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Quest;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// TabContentsPetCollect::vfunc_5 (@0x140cad9a0, tabcontentspetcollect.cpp:393-446) event capture places from
/// CGameEventValueBattlePetSpawn::GetFields (@0x140426bc0, gameeventvalue.cpp:1139) driven by raw GameEvent packet bytes.
/// </summary>
[DataFixture]
public class PetCollectEventPlacesTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();

    static void LoadPacks()
    {
        if (packs != null) return;
        packs = TestData.Packs(DataSets.Dir());
        src = TestData.Movies(packs);
    }

    static GameEventMessage BattlePetSpawnPacket(byte kind, params (int Id, byte Mode, string Xml)[] entries)
    {
        var w = new ByteWriter();
        w.WriteByte(kind);
        w.WriteInt(entries.Length);
        foreach (var (id, mode, xml) in entries)
        {
            w.WriteUnicodeString("BattlePetSpawn");
            w.WriteInt(id);
            w.WriteByte(mode);
            w.WriteUnicodeString(xml);
        }
        return GameEventMessage.Read(new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray()));
    }

    static GameEventMessage RemovePacket(params int[] ids)
    {
        var w = new ByteWriter();
        w.WriteByte(2);
        w.WriteInt(ids.Length);
        foreach (int id in ids) w.WriteInt(id);
        return GameEventMessage.Read(new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray()));
    }

    static string SpawnXml(string fields, string probs, string counts, string pets) =>
        $"<v targetFieldIDs=\"{fields}\" spawnProbabilities=\"{probs}\" spawnCounts=\"{counts}\" spawnPetIDs=\"{pets}\"/>";

    [Test, GameData]
    public void CollectTooltipShowsEventCapturePlacesFromPacketAndOmitsThemWhenInactive()
    {
        LoadPacks();
        var tables = GameTables.Shared(packs, "en");
        var model = new UiModel(tables) { HasLocalPlayer = true };
        model.Features.Add(0x8d);

        // Pick a pet with an item and a bag slot count so we can verify line order: capture_place < event_capture_place < bag_size
        var petRow = tables.Pets.Ids.Select(tables.Pets.Find)
            .FirstOrDefault(p => p != null && p.SlotNum > 0 && tables.Items.Get((int)p.GetItemId()) != null);
        if (petRow == null) Assert.Ignore("no pet with bag size in this data");
        uint pet = petRow.Id;

        string eventTemplate = tables.Common("s_pet_collect_pet_tooltip_event_capture_place") ?? "";
        string captureTemplate = tables.Common("s_pet_collect_pet_tooltip_capture_place") ?? "";
        string bagTemplate = tables.Common("s_pet_collect_pet_tooltip_bag_size") ?? "";
        Assert.That(eventTemplate, Is.Not.Empty, "s_pet_collect_pet_tooltip_event_capture_place must exist in data");
        Assert.That(captureTemplate, Is.Not.Empty, "s_pet_collect_pet_tooltip_capture_place must exist in data");

        uint[] fields = Enumerable.Range(2000000, 3000)
            .Select(i => (uint)i)
            .Where(f => !string.IsNullOrEmpty(tables.StringTableText(3, f)))
            .Take(5)
            .ToArray();
        if (fields.Length < 5) Assert.Ignore("fewer than five named fields in this data");
        string MapName(uint f) => tables.StringTableText(3, f);

        var spawns = new BattlePetSpawnEvents();
        var c = new PetSystemDialogController
        {
            PetFields = p => p == pet ? new[] { fields[0] } : Array.Empty<uint>(),
            EventPetFields = spawns.GetFields,
            FieldOnWorldMap = f => f != fields[2],
        };
        var (rt, player) = src.Open(c.Movie, r => r.Budget = 20_000_000, c.Libraries);
        player.StageW = 1280; player.StageH = 720;
        player.Translate = k => k.TrimStart('$');
        var host = new UiHost(player, c, model);
        Assert.That(host.Load(), Is.True, "load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 10; i++) player.Tick();
        host.Set(host.Child("m_buttonBar"), "selectedIndex", 2);
        for (int i = 0; i < 5; i++) player.Tick();
        Assert.That(c.Current, Is.SameAs(c.Collect));

        string TipText()
        {
            var tip = c.GetUserData("getTooltip", new object[] { "collect_pet", pet });
            Assert.That(tip, Is.Not.Null);
            return (string)tip["text"];
        }

        string normalLine = ClientFormat.Format(captureTemplate, MapName(fields[0]));
        string bagLine = ClientFormat.Format(bagTemplate, petRow.SlotNum);

        // 1. Inactive: no event capture place line
        string inactiveText = TipText();
        Assert.That(inactiveText, Does.Contain(normalLine));
        Assert.That(inactiveText, Does.Contain(bagLine));
        string eventProbe = ClientFormat.Format(eventTemplate, MapName(fields[0]));
        Assert.That(inactiveText, Does.Not.Contain(eventProbe));
        string eventPrefix = eventTemplate.Split("{0}")[0];
        if (eventPrefix.Length > 0) Assert.That(inactiveText, Does.Not.Contain(eventPrefix), "inactive: no event capture label");

        // 2. Active spawn event: overlaps normal field[0], includes hidden field[2] (filtered out), includes field[1] and duplicate field[1]
        string xml1 = SpawnXml($"{fields[0]},{fields[2]},{fields[1]}", "100,100,100", "1,1,1", $"{pet}");
        string xml2 = SpawnXml($"{fields[1]},{fields[3]}", "50,50", "1,1", $"{pet}");
        spawns.Apply(BattlePetSpawnPacket(0, (101, 0, xml1), (102, 0, xml2)));

        string expectedPlaces = $"{MapName(fields[0])}, {MapName(fields[1])}, {MapName(fields[1])}, {MapName(fields[3])}";
        string expectedEventLine = ClientFormat.Format(eventTemplate, expectedPlaces);
        string activeText = TipText();
        Assert.That(activeText, Does.Contain(normalLine), "normal capture place line stays separate");
        Assert.That(activeText, Does.Contain(expectedEventLine), "event capture place line preserves order, duplicates and world-map filter");
        Assert.That(activeText, Does.Not.Contain(MapName(fields[2])), "field without world-map visibility is filtered out");

        int iNormal = activeText.IndexOf(normalLine, StringComparison.Ordinal);
        int iEvent = activeText.IndexOf(expectedEventLine, StringComparison.Ordinal);
        int iBag = activeText.IndexOf(bagLine, StringComparison.Ordinal);
        Assert.That(iNormal, Is.GreaterThanOrEqualTo(0));
        Assert.That(iEvent, Is.GreaterThan(iNormal), "event capture places follow normal capture places");
        Assert.That(iBag, Is.GreaterThan(iEvent), "bag size follows event capture places");

        // 3. Mode 1 (Improve) does not add event capture places
        spawns.Apply(BattlePetSpawnPacket(1, (103, 1, $"<v targetFieldIDs=\"{fields[4]}\" improveProbabilities=\"300\"/>")));
        Assert.That(TipText(), Is.EqualTo(activeText));

        // 4. Kind 3 update replaces event 102 with a world-map-hidden field only; remove 101 -> no visible event fields -> line omitted
        spawns.Apply(BattlePetSpawnPacket(3, (102, 0, SpawnXml($"{fields[2]}", "100", "1", $"{pet}"))));
        spawns.Apply(RemovePacket(101));
        Assert.That(TipText(), Is.EqualTo(inactiveText), "all active event fields hidden from world map: line omitted");

        // 5. Re-add on field[4], then remove / clear -> line omitted again
        spawns.Apply(BattlePetSpawnPacket(1, (104, 0, SpawnXml($"{fields[4]}", "100", "1", $"{pet}"))));
        string eventLine4 = ClientFormat.Format(eventTemplate, MapName(fields[4]));
        Assert.That(TipText(), Does.Contain(eventLine4));
        spawns.Apply(RemovePacket(104));
        Assert.That(TipText(), Is.EqualTo(inactiveText), "removed event: line omitted");

        spawns.Apply(BattlePetSpawnPacket(1, (105, 0, SpawnXml($"{fields[4]}", "100", "1", $"{pet}"))));
        Assert.That(TipText(), Does.Contain(eventLine4));
        spawns.Clear();
        Assert.That(TipText(), Is.EqualTo(inactiveText), "scene clear: line omitted");
        Assert.That(rt.Errors, Is.Empty);
    }
}

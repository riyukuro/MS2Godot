using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// Equipment ports: non-capAttach cap transform (CEquipment::FUN_1411ef2e0, equipment.cpp:2450, :2824-2836),
/// set-item special abilities (CEquipment::GetAbilityTotal / CSetItemManager, equipment.cpp:745, :2934-3051),
/// per-slot m_bShown (equipment.cpp:866, :2191), and UIMyInfoDialog::OnActiveMyCodiTabNotify (uimyinfodialog.cpp:1030).
/// </summary>
[DataFixture]
public class EquipmentAbilitiesAndCapTests
{
    [Test]
    public void NonCapAttachMathAppliesPositionRotationCapScaleAndMorph()
    {
        var appearance = new float[13];
        appearance[6] = 10f; appearance[7] = -5f; appearance[8] = 3.5f;   // m_kCapPos[0]
        appearance[9] = 0f; appearance[10] = 0f; appearance[11] = 90f;    // m_kCapRot[0] (deg)
        appearance[12] = 0.75f;                                            // m_f58 morph weight

        var delta = CapPlacementMath.LocalDelta(appearance);
        Assert.That((delta.T.X, delta.T.Y, delta.T.Z), Is.EqualTo((10.0, -5.0, 3.5)));
        Assert.That(CapPlacementMath.MorphWeight(appearance), Is.EqualTo(0.75f));

        var applied = CapPlacementMath.ApplyToRoot(Xform.Identity, delta, 1.25f);
        Assert.That(applied.S, Is.EqualTo(1.25).Within(1e-5));
        Assert.That((applied.T.X, applied.T.Y, applied.T.Z), Is.EqualTo((10.0, -5.0, 3.5)));
        // 90 deg Z rotation swaps X/Y basis columns
        Assert.That(Math.Abs(applied.R[0]), Is.LessThan(1e-4));
        Assert.That(Math.Abs(applied.R[3]), Is.GreaterThan(0.99));

        // Short appearance array produces identity delta and 0 morph weight
        var id = CapPlacementMath.LocalDelta(Array.Empty<float>());
        Assert.That((id.T.X, id.S, CapPlacementMath.MorphWeight(Array.Empty<float>())), Is.EqualTo((0.0, 1.0, 0f)));

        // Re-applying the same pos/rot produces an identity delta (no compounding across Reapply).
        var sameDelta = CapPlacementMath.LocalDelta(appearance, new Vec3(10, -5, 3.5), new Vec3(0, 0, 90));
        Assert.That((sameDelta.T.X, sameDelta.T.Y, sameDelta.T.Z), Is.EqualTo((0.0, 0.0, 0.0)));
        Assert.That(sameDelta.R[0], Is.EqualTo(1.0).Within(1e-5));
        Assert.That(sameDelta.R[4], Is.EqualTo(1.0).Within(1e-5));
        Assert.That(sameDelta.R[8], Is.EqualTo(1.0).Within(1e-5));
    }

    [Test]
    [GameData]
    public void SetItemSpecialAbilitiesAddIntoAbilitiesAndAbilityTotal()
    {
        var packs = new PackSet(DataSets.Dir());
        var tables = GameTables.Shared(packs, "en");
        // Find a real set in this data set with at least one special ability part and real equippable items
        SetItemTable.Set chosen = null;
        SetItemTable.Part chosenPart = null;
        var pieceData = new List<ItemData>();
        foreach (var set in tables.SetItems.All)
        {
            foreach (var part in set.Parts.Values.OrderBy(p => p.Count))
            {
                if (part.Specials.Count == 0) continue;
                pieceData.Clear();
                foreach (int itemId in set.ItemIds)
                {
                    if (tables.Items.Get(itemId) is { } d && (tables.ItemModels.Get(d.ItemPreset)?.FirstSlotType ?? 0) != 0)
                        pieceData.Add(d);
                    if (pieceData.Count >= part.Count) break;
                }
                if (pieceData.Count >= part.Count) { chosen = set; chosenPart = part; break; }
            }
            if (chosen != null) break;
        }
        Assert.That(chosen, Is.Not.Null, "data set has a SetItemInfo row with a special ability");

        var (abilityKey, expectedBonus) = chosenPart.Specials.First();
        var equips = new List<EquipItem>();
        for (int i = 0; i < chosenPart.Count; i++)
        {
            var d = pieceData[i];
            int slot = tables.ItemModels.Get(d.ItemPreset).FirstSlotType;
            equips.Add(new EquipItem { Id = d.Id, Uid = 100 + i, Slot = (EquipSlot)slot, Rarity = 1, Amount = 1 });
        }
        var pc = new PcInfo { Level = 99, Equips = equips };
        Func<Item, bool> canUse = _ => true;

        var withoutSet = WornEquipment.Abilities(pc, tables.Items, tables.ItemModels, canUse);
        var withSet = WornEquipment.Abilities(pc, tables.Items, tables.ItemModels, canUse, null, tables.SetItems);
        int baseVal = withoutSet.TryGetValue(abilityKey, out int b) ? b : 0;
        int setVal = withSet.TryGetValue(abilityKey, out int w) ? w : 0;
        Assert.That(setVal - baseVal, Is.GreaterThanOrEqualTo(expectedBonus),
            $"set {chosen.Id} part({chosenPart.Count}) adds special ability {abilityKey} (+{expectedBonus})");

        int total = WornEquipment.AbilityTotal(abilityKey, pc, tables.Items, tables.ItemModels, canUse, null, tables.SetItems);
        Assert.That(total, Is.EqualTo(setVal));

        // Putting the same items only in Outfit2 (layer 2 -> setLayer 3, bActive = false) must add 0 special abilities
        var codiOnly = new PcInfo { Level = 99, Equips = new List<EquipItem>(), Outfit2 = equips };
        var codiSet = WornEquipment.SetAbilities(codiOnly, tables.Items, tables.SetItems, canUse);
        Assert.That(codiSet, Is.Empty, "layer 2 outfit set pieces never grant special abilities (equipment.cpp:2980)");
    }

    [Test]
    [GameData]
    public void WornEquipmentTracksPerSlotShownFlagForMultiSlotItems()
    {
        var packs = new PackSet(DataSets.Dir());
        var tables = GameTables.Shared(packs, "en");
        // Find a real multi-slot item (e.g., two-handed weapon or full-body suit with SlotTypes.Count >= 2)
        ItemData multi = null;
        IReadOnlyList<int> slots = null;
        foreach (var d in ItemSweep.All(packs, tables.Items))
        {
            var m = tables.ItemModels.Get(d.ItemPreset);
            if (m != null && m.SlotTypes.Count >= 2 && m.SlotTypes[0] != 0 && m.SlotTypes[1] != 0 && m.SlotTypes[0] != m.SlotTypes[1])
            { multi = d; slots = m.SlotTypes; break; }
        }
        Assert.That(multi, Is.Not.Null, "data set has a multi-slot equip item");

        var pc = new PcInfo
        {
            Level = 99,
            Equips = new List<EquipItem> { new() { Id = multi.Id, Uid = 500, Slot = (EquipSlot)slots[0], Rarity = 1, Amount = 1 } },
        };
        int layer = multi.HasSkinType ? 1 : 0;
        var worn = WornEquipment.Of(pc, tables.Items, tables.ItemModels);
        Assert.That(worn.At(slots[0], layer), Is.Not.Null, "primary slot holds item");
        Assert.That(worn.At(slots[1], layer), Is.Not.Null, "secondary slot also references multi-slot item");
        Assert.That(worn.IsSlotShown(slots[0], layer), Is.True, "primary slot m_bShown = 1 (equipment.cpp:2191)");
        Assert.That(worn.IsSlotShown(slots[1], layer), Is.False, "secondary slot m_bShown = 0 (equipment.cpp:2191)");
        Assert.That(worn.InLayer(layer), Has.Count.EqualTo(1), "CollectShownItemsInLayer returns multi-slot item once");
        Assert.That(worn.Shown().Count(), Is.EqualTo(1), "Shown returns multi-slot item once");
    }

    [Test]
    [GameData]
    public void MyInfoNotifiesAvatarRefreshAndUpdatesPeriodOnActiveCodiTab()
    {
        var packs = new PackSet(DataSets.Dir());
        var tables = GameTables.Shared(packs, "en");
        var model = new UiModel(tables) { HasLocalPlayer = true };
        var info = new PcInfo { Name = "Hero", Level = 50, CodiStart = 1000, CodiEnd = 1000 + 86400 * 3, Equips = new List<EquipItem>() };
        int refreshes = 0;
        var c = new MyInfoController
        {
            Record = () => info,
            ServerTime = () => 1000,
            CodiAvatarRefresh = () => refreshes++,
        };
        var (_, p) = TestData.Movies(packs).Open(c.Movie, r => r.Budget = 20_000_000);
        p.StageW = 1280; p.StageH = 720; p.Translate = k => k.TrimStart('$');
        Assert.That(new UiHost(p, c, model).Load(), Is.True);

        c.OnActiveMyCodiTabNotify();
        Assert.That(refreshes, Is.EqualTo(1), "OnActiveMyCodiTabNotify refreshes paper-doll avatar (uimyinfodialog.cpp:1030)");
        c.OnActiveCodiTabChanged();
        Assert.That(refreshes, Is.EqualTo(2), "OnActiveCodiTabChanged refreshes paper-doll avatar (:1037)");
    }
}

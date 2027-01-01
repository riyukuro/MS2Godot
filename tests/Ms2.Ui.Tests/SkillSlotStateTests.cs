using System.Xml.Linq;
using Ms2.Net.Packets;
using Ms2.Ui.Items;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The quick slot state (SkillSlot) and the cast check (CSkillSystem::FUN_14176a8c0 / FUN_14176a530) as pure functions
/// over hand-made skill and item rows.</summary>
public class SkillSlotStateTests
{
    static List<XElement> Levels(XElement e, string name, string attr) => e.Elements(name).ToList();

    static SkillTables Skills(params string[] skills)
    {
        var doc = XDocument.Parse("<ms2>" + string.Concat(skills) + "</ms2>");
        return new SkillTables(JobTable.Empty, new SkillDataTable(() => new[] { doc }, Levels));
    }

    // main type 1 is not a book skill kind, so JobSystemCli gives it level 1 without a book entry
    const string Attack = "<skill id=\"100\"><basic mainType=\"1\"><ui icon=\"./icon/100.png\"/>"
        + "<condition useCoolDownShowUI=\"1\" sp=\"5\"><weapon lh=\"0\" rh=\"52\"/></condition></basic>"
        + "<level value=\"1\" sp=\"3\" cooldown=\"8000\"><motion sequenceName=\"Bow_Attack\"/></level></skill>";
    // main type 3: an item kind counted by its items (FUN_1407e9d70 / FUN_1407e9ea0)
    const string Potion = "<skill id=\"200\"><basic mainType=\"3\"><ui icon=\"./icon/200.png\"/></basic><level value=\"1\"/></skill>";

    static readonly Dictionary<int, ItemData> items = new()
    {
        [20000001] = ItemData.Load(20000001, XElement.Parse("<e><property type=\"2\" slotMax=\"100\"/><skill skillID=\"200\"/></e>")),
        [30000001] = ItemData.Load(30000001, XElement.Parse("<e><basic stringTag=\"ugcmapox\"/><property type=\"4\" slotMax=\"1\"/></e>")),
        [30000002] = ItemData.Load(30000002, XElement.Parse("<e><property type=\"4\" slotMax=\"1\"/><limit levelLimit=\"30\"/></e>")),
    };

    static SlotWorld World(SkillTables t, params EquipItem[] bag)
    {
        var w = new SlotWorld
        {
            Tables = t, ItemData = id => items.GetValueOrDefault(id), Jobs = new JobSystem(t), Level = 10,
            Hp = 100, Sp = 100, Ep = 100, Field = new SlotField(), Weapon = (52, 0),
            Inventory = bag, TabOf = id => items.ContainsKey(id) ? 2 : -1,
        };
        w.CanUseItem = i => w.CanUseItemDefault(i, DateTimeOffset.FromUnixTimeSeconds(1_000_000));
        return w;
    }

    [Test]
    public void TheEpRefusalsGiveTheirNotices()
    {
        var t = Skills(Attack.Replace("sp=\"3\"", "ep=\"30\""));
        var w = World(t);
        var lv = CastGate.LevelData(w, 100);
        w.Ep = 30;
        Assert.That(CastGate.Why(w, lv, true), Is.EqualTo(0), "EP equal to the cost casts");
        w.Ep = 29;
        Assert.That(CastGate.Why(w, lv, true), Is.EqualTo(7));
        Assert.That(CastNotice.Of(7), Is.EqualTo(new CastNotice.Notice(0x48, null, CastNotice.NoEpSound)), "skillslot.cpp:2918-2920");
        w.Ep = 100;
        w.Field = new SlotField { UseEPSkill = false };
        Assert.That(CastGate.Why(w, lv, true), Is.EqualTo(3));
        Assert.That(CastNotice.Of(3), Is.EqualTo(new CastNotice.Notice(0x53, null, null)), "skillslot.cpp:2907-2909");
    }

    /// <summary>CSkillSystem::FUN_141769440 (skillslot.cpp:2902-3004): every reason of the switch gives its stringcommon id
    /// (or key) and system sound; the reasons outside it show nothing.</summary>
    [Test]
    public void EveryRefusalGivesTheClientNotice()
    {
        var want = new Dictionary<int, CastNotice.Notice>
        {
            [2] = new(0x55, null, null), [3] = new(0x53, null, null), [4] = new(0x34, null, null),
            [6] = new(0x47, null, CastNotice.NoSpSound), [7] = new(0x48, null, CastNotice.NoEpSound),
            [14] = new(0x59, null, null),
            [15] = new(0x53, null, CastNotice.NotThisPlaceSound), [16] = new(0x53, null, CastNotice.NotThisPlaceSound),
            [17] = new(0x5f, null, CastNotice.NotThisPlaceSound), [19] = new(0x61, null, CastNotice.NotThisPlaceSound),
            [20] = new(0x57, null, null), [21] = new(0x56, null, null), [22] = new(0x53, null, null),
            [23] = new(0x53, null, CastNotice.NotThisPlaceSound),
            [24] = new(0x59, null, null), [25] = new(0x59, null, null), [26] = new(0x59, null, null),
            [5] = new(0x30, null, null), [11] = new(0x30, null, null),
            [27] = new(0x53, null, CastNotice.NotThisPlaceSound), [28] = new(0x45d, null, CastNotice.WeaponSound),
            [29] = new(0, "s_err_cannot_use_here_pet_trap", CastNotice.NotThisPlaceSound),
            [30] = new(0x59, null, CastNotice.NotThisTimeSound), [31] = new(0x59, null, CastNotice.NotThisTimeSound),
            [32] = new(0, "s_err_not_allow_pvpField", CastNotice.NotThisPlaceSound),
            [18] = new(0x528, null, null), [8] = new(0x529, null, null), [9] = new(0x52a, null, null), [10] = new(0x52b, null, null),
        };
        for (int why = 0; why <= 0x30; why++)
        {
            var n = CastNotice.Of(why);
            if (want.TryGetValue(why, out var w))
            {
                Assert.That(n, Is.EqualTo(w), $"reason {why}");
                if (w.StringId != 0) Assert.That(Ms2.Formats.Text.CommonStringIds.Key(w.StringId), Is.Not.Null, $"reason {why}: id {w.StringId:x} registered");
            }
            else Assert.That(n.Shows, Is.False, $"reason {why} is outside the switch");
        }
        Assert.That(CastNotice.Of(0x1c).Shows && CastNotice.Of(0x21).Shows == false, Is.True, "0x1c is 28; 0x21 has no case");
    }

    [Test]
    public void TheCastCheckGivesTheClientReasonCodes()
    {
        var t = Skills(Attack);
        var w = World(t);
        var lv = CastGate.LevelData(w, 100);
        Assert.That(CastGate.Why(w, lv, true), Is.EqualTo(0));
        w.Weapon = (51, 0);
        Assert.That(CastGate.Why(w, lv, true), Is.EqualTo(0x1c), "no matching weapon");
        w.Weapon = (52, 0);
        w.ItemSlotDisabled = slot => slot == 5;
        Assert.That(CastGate.Why(w, lv, true), Is.EqualTo(0x1c), "the right hand slot is blocked");
        w.ItemSlotDisabled = _ => false;
        w.Sp = 4;
        Assert.That(CastGate.Why(w, lv, true), Is.EqualTo(0xb), "condition sp 5");
        w.Sp = 100; w.Hp = 0;
        Assert.That(CastGate.Why(w, lv, true), Is.EqualTo(5));
        w.Hp = 100; w.Field = null;
        Assert.That(CastGate.Why(w, lv, true), Is.EqualTo(0xd), "no field");
        w.Field = new SlotField { SkillUseDisableMask = 1u << 1 };
        Assert.That(CastGate.Why(w, lv, true), Is.EqualTo(0x1e), "the field blocks main type 1");
        w.Field = new SlotField();
        w.CooldownRemain = (_, _) => 2f;
        Assert.That(CastGate.Why(w, lv, true), Is.EqualTo(2), "cooling down, shown in the UI");
    }

    /// <summary>NotifyCooldownStart / NotifyCooldownEnd (invenslot.cpp:493, :541): the slot of a skill shows a cooldown of its own key
    /// or its group, only while the row shows cooldowns and time is left; the end only when none is left.</summary>
    [Test]
    public void ASlotTakesTheCooldownEventsOfItsKeyAndGroup()
    {
        var t = Skills(Attack.Replace("<ui icon", "<stateAttr cooldownGroupID=\"7\"/><ui icon"));
        var w = World(t);
        w.HasPc = true;
        var s = new SkillSlotState(w, 100, 0, 0);
        ulong own = t.Skills.GetSkillData(100).CooldownKey;
        w.CooldownRemain = (_, _) => 3f;
        Assert.That(s.NotifyCooldownStart(own, out float remain, out float total), Is.True);
        Assert.That((remain, total), Is.EqualTo((3f, 8f)));
        Assert.That(s.NotifyCooldownStart(((ulong)t.Skills.GetSkillData(100).CooldownGroupId << 32) | 555, out _, out _), Is.True, "the group's other key");
        Assert.That(s.NotifyCooldownStart(((ulong)99 << 32) | 555, out _, out _), Is.False, "another group");
        Assert.That(s.NotifyCooldownStart(0, out _, out _), Is.False, "no key");
        Assert.That(s.NotifyCooldownEnd(own), Is.False, "time is left");
        w.CooldownRemain = (_, _) => 0f;
        Assert.That(s.NotifyCooldownStart(own, out _, out _), Is.False, "nothing left to show");
        Assert.That(s.NotifyCooldownEnd(own), Is.True);
        Assert.That(s.NotifyCooldownEnd(((ulong)99 << 32) | 555), Is.False);
        Assert.That(new SkillSlotState(w, 0, 0, 0).NotifyCooldownEnd(own), Is.False, "an empty slot");
        w.HasPc = false;
        Assert.That(s.NotifyCooldownEnd(own), Is.False, "no player");
    }

    [Test]
    public void ASkillSlotGraysAsTheClientDoes()
    {
        var t = Skills(Attack, Potion);
        var w = World(t);
        var s = new SkillSlotState(w, 100, 0, 0);
        Assert.That(s.IconName(), Is.EqualTo("./icon/100.png"));
        Assert.That(s.IsDisabled(hotkey: 30), Is.False);
        // a motion skill with no key and no skill set
        Assert.That(s.IsDisabled(hotkey: 0), Is.True);
        w.SkillSetActive = true;
        Assert.That(s.IsDisabled(hotkey: 0), Is.False);
        // cooling down with no charge left
        w.CooldownRemain = (_, _) => 3f;
        Assert.That(s.IsDisabled(30), Is.True);
        Assert.That((s.CooldownDuration(), s.CooldownRemain()), Is.EqualTo((8f, 3f)));
        w.CooldownRemain = (_, _) => 0f;
        // the buffs' main type mask
        w.BuffSkillMask = 1u << 1;
        Assert.That(s.IsDisabled(30), Is.True);
        w.BuffSkillMask = 0;
        Assert.That(new SkillSlotState(w, 999, 0, 0).IsDisabled(30), Is.True, "an unknown skill");
    }

    [Test]
    public void AnItemKindSkillCountsItsItems()
    {
        var t = Skills(Attack, Potion);
        var potions = new[]
        {
            new EquipItem { Id = 20000001, Uid = 1, Amount = 7, InventorySlot = 3 },
            new EquipItem { Id = 20000001, Uid = 2, Amount = 5, InventorySlot = 1 },
        };
        var w = World(t, potions);
        // a potion on a quick slot keeps its skill and item (GetItemCount: an item count kind counts the item id's stacks)
        var slot = new SkillSlotState(w, 200, 20000001, 1);
        Assert.That((slot.ItemCount(false), slot.Item()?.Uid, slot.IsDisabled(0)), Is.EqualTo((12, 1L, false)));
        Assert.That(slot.IconName(), Does.EndWith("20000001.png"));
        // with the skill alone the slot finds the first usable item of the skill in slot order, but counts nothing: the
        // client's count kind branch asks the item data of item id 0
        var skillOnly = new SkillSlotState(w, 200, 0, 0);
        Assert.That((skillOnly.Item()?.Uid, skillOnly.ItemCount(false), skillOnly.IsDisabled(30)), Is.EqualTo((2L, 0, false)));
        // none left: the skill-only slot grays (no item, count 0)
        Assert.That(new SkillSlotState(World(t), 200, 0, 0).IsDisabled(30), Is.True);
    }

    /// <summary>A slot asks the bag's lists by item and by skill (FindById, FindBySkillId, CountById, GetItemCountBySkillId:
    /// inventory.cpp:650, :570, :782, :875): the same answer as a walk over the bag, and no look at the other items.</summary>
    [Test]
    public void ABagAnswersLikeAWalkAndLooksOnlyAtTheItemsAskedFor()
    {
        var t = Skills(Potion);
        var data = new Dictionary<int, ItemData>(items)
        {
            [20000002] = ItemData.Load(20000002, XElement.Parse("<e><property type=\"2\" slotMax=\"100\"/><skill skillID=\"200\"/></e>")),
            [40000001] = ItemData.Load(40000001, XElement.Parse("<e><property type=\"2\" slotMax=\"100\"/><skill skillID=\"200\"/></e>")),
        };
        for (int i = 1; i <= 120; i++)
            data[50000000 + i] = ItemData.Load(50000000 + i, XElement.Parse("<e><property type=\"2\" slotMax=\"100\"/></e>"));
        int looks = 0;
        int Tab(int id) => id / 10000000 == 2 ? 3 : id / 10000000 == 4 ? 1 : id == 30000001 ? -1 : 2;
        var random = new Random(7);
        var book = new ItemBook { TabOf = Tab, BaseSlots = _ => 200, SkillOf = id => data.GetValueOrDefault(id)?.SkillId ?? 0 };
        var bag = new List<EquipItem>();
        long uid = 1;
        foreach (int id in new[] { 20000001, 20000001, 20000001, 20000002, 20000002, 40000001, 40000001, 30000001, 30000002 })
            bag.Add(new EquipItem { Id = id, Uid = uid++, Amount = random.Next(1, 20), Rarity = random.Next(1, 3), InventorySlot = (short)(150 - uid) });
        for (int i = 1; i <= 120; i++) bag.Add(new EquipItem { Id = 50000000 + i, Uid = uid++, Amount = 1, InventorySlot = (short)i });
        foreach (var item in bag) book.Apply(new ItemMessage.Add(item));
        Assert.That(book.All, Has.Count.EqualTo(bag.Count), "the stage: everything is in the bag");

        SlotWorld Of(ItemBook b) => new()
        {
            Tables = t, ItemData = id => { looks++; return data.GetValueOrDefault(id); }, Jobs = new JobSystem(t), Level = 30,
            Field = new SlotField(), Inventory = bag, Bag = b, TabOf = id => { looks++; return Tab(id); },
            CanUseItem = i => i.Uid != 7,
        };
        SlotWorld with = Of(book), walk = Of(null);
        walk.Inventory = bag;
        void Same(string after)
        {
            foreach (int id in new[] { 0, 20000001, 20000002, 40000001, 30000001, 30000002, 50000005, 99999999 })
                foreach (uint skill in new uint[] { 0, 200, 300 })
                    foreach (long u in new long[] { 0, 3, 7, 999 })
                    {
                        var a = new SkillSlotState(with, skill, id, u);
                        var b = new SkillSlotState(walk, skill, id, u);
                        string what = $"{after}: skill {skill} item {id} uid {u}";
                        Assert.That(a.Item(), Is.SameAs(b.Item()), what);
                        Assert.That((a.ItemCount(false), a.ItemCount(true)), Is.EqualTo((b.ItemCount(false), b.ItemCount(true))), what);
                    }
            for (int rarity = 0; rarity < 3; rarity++) Assert.That(with.CountById(20000001, rarity), Is.EqualTo(walk.CountById(20000001, rarity)), after);
        }
        Same("the full bag");
        Assert.That(with.CountById(20000001, 0), Is.GreaterThan(0));
        Assert.That(new SkillSlotState(with, 200, 0, 0).Item().Id, Is.EqualTo(40000001), "the lowest tab first");

        looks = 0;
        new SkillSlotState(with, 200, 0, 0).Item();
        new SkillSlotState(with, 200, 20000001, 3).Item();
        new SkillSlotState(with, 200, 20000001, 3).ItemCount(false);
        Assert.That(looks, Is.LessThan(40), "only the seven potions, not the 120 other items");
        Assert.That(Alloc.Least(() => { new SkillSlotState(with, 200, 0, 0).Item(); new SkillSlotState(with, 200, 20000001, 3).ItemCount(false); }), Is.Zero);

        foreach (long gone in new long[] { 2, 6 })
        {
            book.Apply(new ItemMessage.Remove(gone));
            bag.RemoveAll(i => i.Uid == gone);
            Same($"item {gone} gone");
        }
    }

    [Test]
    public void TheHeldWeaponActionFollowsTheTable()
    {
        var t = WeaponActionTable.Load(XDocument.Parse("<ms2><allowWeapon rh=\"32\" lh=\"41\" />"
            + "<weapon rh=\"0\" lh=\"0\" /><weapon rh=\"32\" lh=\"0\" /><weapon rh=\"32\" lh=\"41\" /><weapon rh=\"51\" lh=\"0\" /></ms2>"));
        static EquipItem Equip(int id) => new() { Id = id, Uid = id };
        // an equip whose item id is its subtype
        Func<int, ItemData> data = id => id is 32 or 40 or 41 or 51 ? new ItemData { Type = 1, Subtype = id } : null;
        Func<EquipItem, bool> canUse = _ => true;
        Assert.That(t.HeldAction(null, null, data, canUse), Is.EqualTo(new WeaponAction(0, 0, 0, "")), "bare hands");
        Assert.That(t.HeldAction(Equip(32), Equip(41), data, canUse)?.LeftHand, Is.EqualTo(41));
        Assert.That(t.HeldAction(Equip(32), Equip(40), data, canUse)?.LeftHand, Is.EqualTo(0), "rh 32 allows only lh 41");
        var bow = Equip(51);
        Assert.That(t.HeldAction(bow, bow, data, canUse)?.RightHand, Is.EqualTo(51), "one item in both hands counts once");
        Assert.That(t.HeldAction(bow, null, data, _ => false), Is.EqualTo(new WeaponAction(0, 0, 0, "")), "an unusable bow is no bow");
        Assert.That(t.HeldAction(Equip(41), null, data, canUse), Is.Null, "no row for (41, 0)");
    }

    [Test]
    public void AnItemSlotChecksItsItem()
    {
        var t = Skills();
        var w = World(t, new EquipItem { Id = 30000002, Uid = 9, Amount = 1 });
        // a missing item grays, unless it is a UGCMapOX item (string tag 0xd9)
        Assert.That(new SkillSlotState(w, 0, 20000001, 0).IsDisabled(0), Is.True);
        Assert.That(new SkillSlotState(w, 0, 30000001, 0).IsDisabled(0), Is.False);
        // type 4, level limit 30 at level 10
        var s = new SkillSlotState(w, 0, 30000002, 9);
        Assert.That(s.IsDisabled(0), Is.True);
        w.Level = 30;
        Assert.That(s.IsDisabled(0), Is.False);
        Assert.That(s.ItemCount(false), Is.EqualTo(0), "not stackable");
        // an expired item cannot be used
        var expired = World(t, new EquipItem { Id = 30000002, Uid = 9, Amount = 1, ExpiryTime = 10 });
        expired.Level = 30;
        Assert.That(new SkillSlotState(expired, 0, 30000002, 9).IsDisabled(0), Is.True);
    }
    [Test]
    public void AClickedSlotPressesItsKeyElseCastsAsTheClientDoes()
    {
        // SkillSlot::vfunc_13 @0x14175cdd0 (skillslot.cpp:399): the item checks, then the key (FUN_141bc9fd0), else the skill
        // (FUN_14092f4e0) after the job level data's sequence check
        const string Plain = "<skill id=\"101\"><basic mainType=\"1\"/><level value=\"1\"/></skill>";
        var t = Skills(Attack, Plain);
        var w = World(t, new EquipItem { Id = 30000002, Uid = 9 });
        w.HasPc = true;
        Assert.That(new SkillSlotState(w, 100, 0, 0).Click(30), Is.EqualTo(new SlotClick(SlotClickKind.Press, 30)));
        Assert.That(new SkillSlotState(w, 101, 0, 0).Click(0), Is.EqualTo(new SlotClick(SlotClickKind.Cast, 101)));
        Assert.That(new SkillSlotState(w, 100, 0, 0).Click(0),
            Is.EqualTo(new SlotClick(SlotClickKind.NoticeText, 0, SkillSlotState.InvalidShortkeyKey)), "a level with a sequence");
        Assert.That(new SkillSlotState(w, 999, 0, 0).Click(0).Kind, Is.EqualTo(SlotClickKind.None), "no skill row");
        w.SkillSetActive = true;
        Assert.That(new SkillSlotState(w, 100, 0, 0).Click(0), Is.EqualTo(new SlotClick(SlotClickKind.Cast, 100)), "a skill set skips it");
        w.SkillSetActive = false;
        w.HasPc = false;
        Assert.That(new SkillSlotState(w, 101, 0, 0).Click(0).Kind, Is.EqualTo(SlotClickKind.None), "no PC");
        w.HasPc = true;

        // an item slot: gone from the bag = notice 0xe6 (before the key); under its level limit = not enough level
        Assert.That(new SkillSlotState(w, 0, 20000001, 77).Click(30), Is.EqualTo(new SlotClick(SlotClickKind.Notice, SkillSlotState.ItemGoneNotice)));
        Assert.That(new SkillSlotState(w, 0, 30000002, 9).Click(30),
            Is.EqualTo(new SlotClick(SlotClickKind.NoticeText, 0, SkillSlotState.NotEnoughLevelKey)));
        w.Level = 30;
        Assert.That(new SkillSlotState(w, 0, 30000002, 9).Click(30), Is.EqualTo(new SlotClick(SlotClickKind.Press, 30)));
    }

    [Test]
    public void IconNameUsesItemIconCallbackForOwnedItem()
    {
        // SkillSlot::GetIconName (@0x141760690, skillslot.cpp:1192-1198): owned inventory item resolves through CItem::GetIconPath
        // (W.ItemIcon), falling back to ItemData.IconPath when ItemIcon is null or the item is not in the bag.
        var t = Skills();
        var badgeData = ItemData.Load(70100000, XElement.Parse("<e><property type=\"7\" subtype=\"11\" slotMax=\"1\"/></e>"));
        var bagItem = new EquipItem { Id = 70100000, Uid = 42, GemType = 11, GemPetId = 61000002 };
        var w = new SlotWorld
        {
            Tables = t,
            ItemData = id => id == 70100000 ? badgeData : null,
            Inventory = new[] { bagItem },
            TabOf = id => id == 70100000 ? 10 : -1,
        };
        var slot = new SkillSlotState(w, 0, 70100000, 42);
        Assert.That(slot.IconName(), Is.EqualTo(badgeData.IconPath), "null ItemIcon falls back to ItemData.IconPath");

        const string petIcon = "./Data/Resource/Image/item/icon/61000002.png";
        w.ItemIcon = e => e.GemType == 11 && e.GemPetId == 61000002 ? petIcon : badgeData.IconPath;
        Assert.That(slot.IconName(), Is.EqualTo(petIcon), "owned item resolves via ItemIcon");

        w.Inventory = Array.Empty<EquipItem>();
        var missingSlot = new SkillSlotState(w, 0, 70100000, 999);
        Assert.That(missingSlot.IconName(), Is.EqualTo(badgeData.IconPath), "missing bag item falls back to ItemData(ItemId)");
    }
}

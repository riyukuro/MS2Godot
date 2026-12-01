using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Avm2;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The own player's PC bang, VIP and wedding states (<see cref="ItemUse"/>) reach every inventory path that reads them in the
/// client: the equip request (GetItemRequirementError through FUN_140a65e30, inventory.cpp:1594-1599, :1646-1647), the use
/// request (RequestUseItem, inventory.cpp:1213) and the bag's bank button (UpdateButtonState, uiinventorydialog.cpp:1146).
/// </summary>
public partial class InventoryTests
{
    static readonly PerDataSet<List<ItemData>> allItemsBySet = new();

    /// <summary>The first item of the data set with a PC bang, a VIP and a wedding limit (each with no other of the three).</summary>
    static (ItemData Bang, ItemData Vip, ItemData Wedding) StateItems(UiModel model)
    {
        var all = allItemsBySet.Value ??= ItemSweep.All(Packs(), model.Tables.Items);
        ItemData First(Func<ItemData, bool> f) => all.FirstOrDefault(f);
        var r = (First(d => d.PCBang && !d.Vip && !d.Wedding), First(d => d.Vip && !d.PCBang && !d.Wedding), First(d => d.Wedding && !d.PCBang && !d.Vip));
        TestContext.WriteLine($"PC bang item {r.Item1?.Id}, VIP item {r.Item2?.Id}, wedding item {r.Item3?.Id}");
        return r;
    }

    static ItemUse StateUse(Func<bool> bang, Func<bool> vip, Func<bool> wedding) => new()
    {
        Player = new PlayerState { Level = 99 }, ServerTime = () => 1000, PcBang = bang, Vip = vip, Wedding = wedding,
    };

    [Test]
    [GameData]
    public void TheEquipRequestRefusesAPcBangVipOrWeddingItemWithoutItsState()
    {
        Packs();
        var model = NewModel();
        model.HasLocalPlayer = true;
        var (bang, vip, wedding) = StateItems(model);
        Assert.That(bang, Is.Not.Null, "the data has a PC bang item");
        var items = new List<EquipItem> { new() { Id = bang.Id, Uid = 1, InventorySlot = 0, Amount = 1, Rarity = 1 } };
        if (vip != null) items.Add(new() { Id = vip.Id, Uid = 2, InventorySlot = 1, Amount = 1, Rarity = 1 });
        if (wedding != null) items.Add(new() { Id = wedding.Id, Uid = 3, InventorySlot = 2, Amount = 1, Rarity = 1 });
        var book = new ItemBook { TabOf = _ => 1, BaseSlots = _ => 48 };
        book.Apply(new ItemMessage.LoadTab(1, items.ToArray()));
        var view = new InventoryView(book) { ServerTime = () => 1000 };
        var sent = new List<long>(); view.RequestEquip = (u, _, _) => sent.Add(u);
        var boxes = new List<MessageBoxData>();
        bool inBang = false, isVip = false, inWedding = false;
        var use = StateUse(() => inBang, () => isVip, () => inWedding);
        var eq = new InventoryEquip { Model = () => model, View = () => view, PlayerItemUse = () => use, ShowBox = boxes.Add };
        var t = model.Tables;
        Item Bag(long uid) => InventoryController.ToItem(view.FindByUid(uid), t.Items);
        string bangText = t.Common(InventoryController.PcBangBoxId), vipText = t.Common(InventoryController.VipKey);
        Assert.That(bangText, Is.Not.Empty, "box 226 has a text");

        Assert.That((eq.RequestEquipItem(Bag(1), 0, 0), sent.Count, boxes.LastOrDefault()?.Msg), Is.EqualTo((0, 0, bangText)),
            "no PC bang: error 6, box 226, nothing sent");
        inBang = true;
        int before = boxes.Count;
        eq.RequestEquipItem(Bag(1), 0, 0);
        Assert.That(boxes.Skip(before).Select(b => b.Msg), Has.None.EqualTo(bangText), "in a PC bang: no PC bang box");
        if (vip != null)
        {
            Assert.That((eq.RequestEquipItem(Bag(2), 0, 0), sent.Contains(2), boxes.Last().Msg), Is.EqualTo((0, false, vipText)),
                "no VIP: error 7, the VIP box, nothing sent");
            isVip = true;
            before = boxes.Count;
            eq.RequestEquipItem(Bag(2), 0, 0);
            Assert.That(boxes.Skip(before).Select(b => b.Msg), Has.None.EqualTo(vipText), "VIP: no VIP box");
        }
        if (wedding != null)
        {
            Assert.That((eq.RequestEquipItem(Bag(3), 0, 0), sent.Contains(3), boxes.Last().Msg), Is.EqualTo((0, false, vipText)),
                "no wedding in progress: error 7, the VIP box (FUN_140a65e30 has one box for 7), nothing sent");
            inWedding = true;
            before = boxes.Count;
            eq.RequestEquipItem(Bag(3), 0, 0);
            Assert.That(boxes.Skip(before).Select(b => b.Msg), Has.None.EqualTo(vipText), "a wedding in progress: no VIP box");
        }
    }

    [Test]
    [GameData]
    public void TheUseRequestRefusesAPcBangVipOrWeddingItemWithoutItsState()
    {
        Packs();
        var model = NewModel();
        model.HasLocalPlayer = true;
        var (bang, vip, wedding) = StateItems(model);
        Assert.That(bang, Is.Not.Null, "the data has a PC bang item");
        var items = new List<EquipItem> { Bag(bang.Id, 1, 0, 1) };
        if (vip != null) items.Add(Bag(vip.Id, 2, 1, 1));
        if (wedding != null) items.Add(Bag(wedding.Id, 3, 2, 1));
        var book = new ItemBook { TabOf = _ => 2, BaseSlots = _ => 48 };
        book.Apply(new ItemMessage.LoadTab(2, items.ToArray()));
        var (_, c, _) = Load(model, book);
        var boxes = new List<string>(); c.ShowBox = b => boxes.Add(b.Msg);
        var used = new List<long>(); c.View.RequestUse = (u, _) => used.Add(u);
        bool inBang = false, isVip = false, inWedding = false;
        var use = StateUse(() => inBang, () => isVip, () => inWedding);
        c.PlayerItemUse = () => use;
        var t = model.Tables;
        string bangText = t.Common(InventoryController.PcBangBoxId), vipText = t.Common(InventoryController.VipKey);

        Assert.That((c.RequestUseItem(c.FindItem(1), ""), used.Count, boxes.LastOrDefault()), Is.EqualTo((false, 0, bangText)),
            "no PC bang: box 226, nothing sent");
        inBang = true;
        Assert.That((c.RequestUseItem(c.FindItem(1), ""), used.Last()), Is.EqualTo((true, 1L)), "in a PC bang: sent");
        if (vip != null)
        {
            Assert.That((c.RequestUseItem(c.FindItem(2), ""), used.Contains(2), boxes.Last()), Is.EqualTo((false, false, vipText)), "no VIP");
            isVip = true;
            Assert.That((c.RequestUseItem(c.FindItem(2), ""), used.Last()), Is.EqualTo((true, 2L)), "VIP: sent");
        }
        if (wedding != null)
        {
            Assert.That((c.RequestUseItem(c.FindItem(3), ""), used.Contains(3), boxes.Last()), Is.EqualTo((false, false, vipText)), "no wedding");
            inWedding = true;
            Assert.That((c.RequestUseItem(c.FindItem(3), ""), used.Last()), Is.EqualTo((true, 3L)), "a wedding in progress: sent");
        }
    }

    [Test]
    [GameData]
    public void TheBankButtonFollowsThePcBangAndVipStates()
    {
        Packs();
        bool Enabled(UiHost h, string n) => Rt.ToBoolean(h.Get(h.Child(n), "enabled"));
        var model = NewModel();
        model.Player.Level = 1;
        var (h, c, _) = Load(model);
        Assert.That(h.Child("m_openBank"), Is.Not.Null, "the bag movie has the bank button");
        bool inBang = false, isVip = false;
        c.PlayerItemUse = () => StateUse(() => inBang, () => isVip, () => false);
        c.UpdateButtonState();
        Assert.That(Enabled(h, "m_openBank"), Is.False, "neither state: bOpenBank 0");
        inBang = true;
        c.UpdateButtonState();
        Assert.That(Enabled(h, "m_openBank"), Is.True, "PC bang: bOpenBank 1 (uiinventorydialog.cpp:1146)");
        inBang = false; isVip = true;
        c.UpdateButtonState();
        Assert.That(Enabled(h, "m_openBank"), Is.True, "VIP: bOpenBank 1");
        c.PlayerItemUse = null;
        c.UpdateButtonState();
        Assert.That(Enabled(h, "m_openBank"), Is.False, "no states (offline): 0");
    }
}

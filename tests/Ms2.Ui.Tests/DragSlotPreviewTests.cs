using Maple2.PacketLib.Tools;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// MS2DragSlot::vfunc_19 / vfunc_16 (@0x140a7bcc0, @0x140a7bbd0, ms2dragslot.cpp:46-68) across every slot class that enables
/// right-click preview via SetEnabled(true): InvenSlot (invenslot.cpp:630), EquipSlot (equipslot.cpp:112), StoreSlot
/// (storeslot.cpp:162), ItemBreakSlot (itembreakslot.cpp:78), ItemLockSlot (itemlockslot.cpp:73), TradeSlot
/// (trademanagerex_2.cpp:57), PetSlot (petslot.cpp:139), FittingDollSlot (fittingdollslot_2.cpp:134), and ItemInfoSlot bags
/// with CreateParam::m_bEnabled = true (uiitemgachaboxdialog.cpp:322, uiitemlulluboxdialog.cpp:511).
/// </summary>
[DataFixture]
public class DragSlotPreviewTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();

    static PackSet Packs()
    {
        if (packs == null)
        {
            packs = TestData.Packs(DataSets.Dir());
            src = TestData.Movies(packs);
        }
        return packs;
    }

    static UiModel NewModel() => new(GameTables.Shared(Packs(), "en"))
    {
        FeatureEnabledByName = f => LobbyFeatures.IsEnabled(Packs(), f),
        HasLocalPlayer = true,
    };

    static UiHost Load(UiController c, UiModel m)
    {
        var (rt, p) = src.Open(c.Movie, r => r.Budget = 20_000_000, c.Libraries);
        p.StageW = 1280; p.StageH = 720;
        p.Translate = k => k.TrimStart('$');
        var h = new UiHost(p, c, m);
        Assert.That(h.Load(), Is.True, c.Movie + ": " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 6; i++) p.Tick();
        return h;
    }

    static EquipItem Eq(int id, long uid, short slot = 0) => new()
    {
        Id = id, Uid = uid, Amount = 1, Rarity = 1, InventorySlot = slot,
    };

    static Item FirstEquipItem(UiModel m, long uid = 700)
    {
        int id = new[] { 11300001, 11400001, 11200001 }.First(i => m.Tables.Items.Get(i) != null);
        var item = Item.Create(m.Tables.Items, id, 1);
        item.Uid = uid;
        return item;
    }

    [Test, GameData]
    public void InventorySlotShiftRightClickPreviewsItemInsteadOfUsingOrEquipping()
    {
        var m = NewModel();
        var item = FirstEquipItem(m, 101);
        var book = new ItemBook { TabOf = _ => 0, BaseSlots = _ => 48, MaxStackOf = _ => 1 };
        var equipped = new List<long>();
        var view = new InventoryView(book) { RequestEquip = (uid, _, _) => equipped.Add(uid) };
        var previewed = new List<Item>();
        bool hudOn = true;
        var c = new InventoryController
        {
            View = view,
            BaseSlots = _ => 48,
            Wearer = () => new PcInfo { IsLocal = true, JobGroup = 10, Level = 50 },
            ActionKeyDown = a => a == 0x49406,
            IsPreviewHudOn = () => hudOn,
            PreviewItem = previewed.Add,
        };
        var invHost = Load(c, m);
        book.Apply(new ItemMessage.LoadTab(c.View.Tab, new[] { Eq(item.ItemId, item.Uid, 1) }));
        c.Process();
        invHost.Player.Tick();

        Assert.That(c.OnCallback("notifySlotUse", new object[] { "InventoryDialog.1", 1 }), Is.True);
        Assert.That(previewed.Select(p => p.Uid), Is.EqualTo(new[] { item.Uid }), "MS2DragSlot::vfunc_16 opens preview");
        Assert.That(equipped, Is.Empty, "never falls through to InvenSlot::vfunc_14");

        // ItemPreviewMgr::IsHudOn() == false (ms2dragslot.cpp:53): neither previews nor uses
        previewed.Clear();
        hudOn = false;
        c.OnCallback("notifySlotUse", new object[] { "InventoryDialog.1", 1 });
        Assert.That((previewed.Count, equipped.Count), Is.EqualTo((0, 0)), "IsHudOn false gates OpenPreview");

        // Empty slot (ms2dragslot.cpp:51): neither previews nor uses
        hudOn = true;
        c.OnCallback("notifySlotUse", new object[] { "InventoryDialog.2", 1 });
        Assert.That((previewed.Count, equipped.Count), Is.EqualTo((0, 0)), "empty slot returns 0");
    }

    [Test, GameData]
    public void EquipSlotShiftRightClickPreviewsWornItemInsteadOfUnequipping()
    {
        var m = NewModel();
        var worn = FirstEquipItem(m, 201);
        var rec = new PcInfo
        {
            IsLocal = true, JobGroup = 10,
            Equips = new[] { new EquipItem { Id = worn.ItemId, Uid = worn.Uid, Rarity = 1, Amount = 1, Slot = EquipSlot.CL } },
        };
        var book = new ItemBook { TabOf = _ => 0, BaseSlots = _ => 48, MaxStackOf = _ => 1 };
        var unequipped = new List<long>();
        var inv = new InventoryView(book) { RequestUnequip = uid => unequipped.Add(uid) };
        var previewed = new List<Item>();
        bool hudOn = true;
        var c = new MyInfoController
        {
            Record = () => rec,
            Inventory = inv,
            ActionKeyDown = a => a == 0x49406,
            IsPreviewHudOn = () => hudOn,
            PreviewItem = previewed.Add,
        };
        Load(c, m);

        // EquipSlot.CL is model group 14 -> slot index 14 on EquipSlotBag
        string slotName = c.GetBagSlotBindings(c.EquipBagName)
            .First(s => c.WornSlot(s) is { } w && w.Item.Uid == worn.Uid);
        Assert.That(c.OnCallback("notifySlotUse", new object[] { slotName, 1 }), Is.True);
        Assert.That(previewed.Select(p => p.Uid), Is.EqualTo(new[] { worn.Uid }), "EquipSlot::SetEnabled(true) -> MS2DragSlot::vfunc_16");
        Assert.That(unequipped, Is.Empty, "never falls through to EquipSlot::vfunc_14");

        previewed.Clear();
        hudOn = false;
        c.OnCallback("notifySlotUse", new object[] { slotName, 1 });
        Assert.That((previewed.Count, unequipped.Count), Is.EqualTo((0, 0)));
    }

    /// <summary>GemSlot (gemslot.cpp:104) leaves MS2DragSlot::m_bEnabled false, so MS2DragSlot::vfunc_19 (ms2dragslot.cpp:60)
    /// returns 0 and Shift+right-click falls through to GemSlot::vfunc_14 (gemslot.cpp:145, UnequipGem) without previewing.</summary>
    [Test, GameData]
    public void GemSlotShiftRightClickUnequipsInsteadOfPreviewing()
    {
        var m = NewModel();
        var me = UiFixture.Character();
        var book = new ItemBook { TabOf = id => id / 10000000, BaseSlots = _ => 4 };
        var inv = new InventoryView(book);
        var unequippedGems = new List<byte>();
        inv.RequestUnequipGem = unequippedGems.Add;
        var previewed = new List<Item>();
        var c = new MyInfoController
        {
            Record = () => me.ToPcInfo(0),
            StatPoints = me.StatPoints,
            Inventory = inv,
            ActionKeyDown = a => a == 0x49406,
            IsPreviewHudOn = () => true,
            PreviewItem = previewed.Add,
        };
        var h = Load(c, m);
        c.OnCallback("onChangeTab", new object[] { 2 });
        for (int i = 0; i < 3; i++) { h.Player.Tick(); c.Process(200 + i * 16); }

        Assert.That(c.OnCallback("notifySlotUse", new object[] { MyInfoController.GemBag + ".2", 1 }), Is.True);
        Assert.That(unequippedGems, Is.Not.Empty, "GemSlot leaves m_bEnabled false -> falls through to GemSlot::vfunc_14");
        Assert.That(previewed, Is.Empty, "GemSlot never previews");
    }

    [Test, GameData]
    public void StoreSlotShiftRightClickPreviewsBankedItemInsteadOfWithdrawing()
    {
        var m = NewModel();
        var item = FirstEquipItem(m, 301);
        var storeBook = new StorageBook();
        storeBook.Apply(new StorageMessage.Add(0, Eq(item.ItemId, item.Uid, 2)));
        var sent = new List<object>();
        var previewed = new List<Item>();
        bool hudOn = true;
        var invBook = new ItemBook { TabOf = _ => 0, BaseSlots = _ => 48, MaxStackOf = _ => 1 };
        var c = new StoreDialogController
        {
            Book = storeBook,
            Sender = new StorageSender(storeBook) { Send = p => sent.Add(p) },
            InventoryBag = () => new InventoryView(invBook),
            ActionKeyDown = a => a == 0x49406,
            IsPreviewHudOn = () => hudOn,
            PreviewItem = previewed.Add,
        };
        c.OpenInventory = () => c;
        Load(c, m);

        c.OnCallback("notifySlotUse", new object[] { StoreDialogController.SlotName(2), 1 });
        Assert.That(previewed.Select(p => p.Uid), Is.EqualTo(new[] { item.Uid }), "StoreSlot::SetEnabled(true) -> MS2DragSlot::vfunc_16");
        Assert.That(sent, Is.Empty, "never falls through to StoreSlot::vfunc_14 withdraw");

        previewed.Clear();
        hudOn = false;
        c.OnCallback("notifySlotUse", new object[] { StoreDialogController.SlotName(2), 1 });
        Assert.That((previewed.Count, sent.Count), Is.EqualTo((0, 0)));
    }

    [Test, GameData]
    public void ItemBreakAndItemLockAndTradeSlotsPreviewOnShiftRightClick()
    {
        var m = NewModel();
        var item = FirstEquipItem(m, 401);

        // ItemBreakSlot (itembreakslot.cpp:78): IsPreviewHudOn gates PreviewItem
        var breakMgr = new ItemBreakManager { Find = u => u == item.Uid ? item : null };
        var breakPreviewed = new List<Item>();
        bool hudOn = false;
        var bc = new ItemBreakDialogController(false)
        {
            Mgr = breakMgr,
            ActionKeyDown = a => a == 0x49406,
            IsPreviewHudOn = () => hudOn,
            PreviewItem = breakPreviewed.Add,
        };
        Load(bc, m);
        breakMgr.OnPacket(new ItemDismantlePacket(1) { Uid = item.Uid, Slots = new[] { new DismantleSlot(0, item.Uid, 1) } });
        Assert.That(bc.OnCallback("notifySlotUse", new object[] { bc.SlotName(0), 1 }), Is.True);
        Assert.That(breakPreviewed, Is.Empty, "IsHudOn false suppresses break preview");
        hudOn = true;
        Assert.That(bc.OnCallback("notifySlotUse", new object[] { bc.SlotName(0), 1 }), Is.True);
        Assert.That(breakPreviewed.Select(p => p.Uid), Is.EqualTo(new[] { item.Uid }));

        // ItemLockSlot (itemlockslot.cpp:73)
        var lockSent = new List<object>();
        var lockBook = new ItemLockBook
        {
            Send = p => lockSent.Add(p),
            Find = u => u == item.Uid ? Eq(item.ItemId, item.Uid) : null,
            CanBeLocked = _ => true,
        };
        var lockPreviewed = new List<Item>();
        var lc = new ItemLockDialogController
        {
            Book = lockBook,
            FindItem = u => u == item.Uid ? item : null,
            ActionKeyDown = a => a == 0x49406,
            IsPreviewHudOn = () => true,
            PreviewItem = lockPreviewed.Add,
        };
        Load(lc, m);
        lockSent.Clear();
        var lw = new ByteWriter(); lw.WriteByte(1); lw.WriteLong(item.Uid); lw.WriteShort(0);
        lockBook.Apply(ItemLockMessage.Read(new ByteReader(lw.Buffer.AsSpan(0, lw.Length).ToArray()), lockBook.Find));
        Assert.That(lc.OnCallback("notifySlotUse", new object[] { ItemLockDialogController.SlotName(0), 1 }), Is.True);
        Assert.That(lockPreviewed.Select(p => p.Uid), Is.EqualTo(new[] { item.Uid }));
        Assert.That(lockSent, Is.Empty, "never removes the locked slot on preview");

        // TradeSlot (trademanagerex_2.cpp:57): both own and partner sides preview
        var tradePreviewed = new List<Item>();
        var tc = new TradeDialogController
        {
            ActionKeyDown = a => a == 0x49406,
            IsPreviewHudOn = () => true,
            PreviewItem = tradePreviewed.Add,
        };
        Load(tc, m);
        tc.SetTradeSlotItem(true, 0, item);
        var other = FirstEquipItem(m, 402);
        tc.SetTradeSlotItem(false, 1, other);
        Assert.That(tc.OnCallback("notifySlotUse", new object[] { TradeDialogController.SlotName(true, 0), 1 }), Is.True);
        Assert.That(tc.OnCallback("notifySlotUse", new object[] { TradeDialogController.SlotName(false, 1), 1 }), Is.True);
        Assert.That(tradePreviewed.Select(p => p.Uid), Is.EqualTo(new[] { item.Uid, other.Uid }));
    }

    [Test, GameData]
    public void PetBagAndFittingDollAndBoxSlotsPreviewOnShiftRightClick()
    {
        var m = NewModel();
        var item = FirstEquipItem(m, 501);

        // PetSlot (petslot.cpp:139)
        var petInv = new PetInventory { MaxStackOf = _ => 1 };
        petInv.ResetSlots(10);
        petInv.AddItem(Eq(item.ItemId, item.Uid, 1));
        var petPreviewed = new List<Item>();
        var petSent = new List<object>();
        var pc = new PetSystemDialogController
        {
            PetBag = () => petInv,
            Send = p => { petSent.Add(p); return true; },
            ActionKeyDown = a => a == 0x49406,
            IsPreviewHudOn = () => true,
            PreviewItem = petPreviewed.Add,
        };
        Load(pc, m);
        pc.CreatePetBagSlots(10);
        Assert.That(pc.OnCallback("notifySlotUse", new object[] { PetSystemDialogController.PetBagSlot(1), 1 }), Is.True);
        Assert.That(petPreviewed.Select(p => p.Uid), Is.EqualTo(new[] { item.Uid }));
        Assert.That(petSent, Is.Empty, "never withdraws from pet bag on preview");

        // FittingDollSlot (fittingdollslot_2.cpp:134)
        var dollPreviewed = new List<Item>();
        var fc = new FittingDollDialogController
        {
            DollId = 77,
            HasPlayer = () => true,
            ActionKeyDown = a => a == 0x49406,
            IsPreviewHudOn = () => true,
            PreviewItem = dollPreviewed.Add,
        };
        Load(fc, m);
        string dollSlot = fc.TypeName + ".0";
        m.ItemSlots[dollSlot] = FittingDollDialogController.WornSlot(dollSlot, item);
        Assert.That(fc.OnCallback("notifySlotUse", new object[] { dollSlot, 1 }), Is.True);
        Assert.That(dollPreviewed.Select(p => p.Uid), Is.EqualTo(new[] { item.Uid }));

        // ItemGachaBoxDialog bag slot (uiitemgachaboxdialog.cpp:322, m_bEnabled = true)
        var gachaPreviewed = new List<Item>();
        var gc = new ItemGachaBoxDialogController
        {
            ActionKeyDown = a => a == 0x49406,
            IsPreviewHudOn = () => true,
            PreviewItem = gachaPreviewed.Add,
        };
        Load(gc, m);
        const string gachaSlot = "ItemGachaBoxBag0.0";
        m.ItemSlots[gachaSlot] = new ItemInfoSlot(gachaSlot, item, 0, ItemGachaBoxDialogController.IconType, ItemGachaBoxDialogController.SlotFlags);
        Assert.That(gc.OnCallback("notifySlotUse", new object[] { gachaSlot, 1 }), Is.True);
        Assert.That(gachaPreviewed.Select(p => p.Uid), Is.EqualTo(new[] { item.Uid }));

        // ItemLulluBoxDialog preview bag slot (uiitemlulluboxdialog.cpp:511, m_bEnabled = true)
        int[] jobGroups = { 10, 20, 30, 40, 50, 60, 70, 80, 90, 100, 110 };
        int lulluId = 0, lulluJob = 10;
        foreach (int id in ItemFunctionSweepTests.ItemIds(Packs()))
        {
            if (m.Tables.Items.Get(id) is not { } d
                || d.FunctionName is not (ItemLulluBoxDialogController.BoxFunction or ItemLulluBoxDialogController.SimpleFunction))
                continue;
            int j = jobGroups.FirstOrDefault(jg => ItemLulluBoxDialogController.PreviewDrops(m.Tables, d, jg, 0).Count > 0);
            if (j != 0) { lulluId = id; lulluJob = j; break; }
        }
        Assert.That(lulluId, Is.Not.Zero, "data has a Lullu box item with preview drops");
        var lulluPreviewed = new List<Item>();
        bool lulluHudOn = true;
        var lc = new ItemLulluBoxDialogController
        {
            Self = () => (lulluJob, 0),
            ActionKeyDown = a => a == 0x49406,
            IsPreviewHudOn = () => lulluHudOn,
            PreviewItem = lulluPreviewed.Add,
        };
        lc.SetBoxItemId(lulluId);
        Load(lc, m);
        Assert.That(lc.PreviewSlots, Is.Not.Empty, "ItemLulluBoxDialog populates preview slots");
        string slot = lc.PreviewSlots[0];
        Assert.That(lc.OnCallback("notifySlotUse", new object[] { slot, 1 }), Is.True);
        Assert.That(lulluPreviewed.Count, Is.EqualTo(1));

        lulluPreviewed.Clear();
        lulluHudOn = false;
        Assert.That(lc.OnCallback("notifySlotUse", new object[] { slot, 1 }), Is.True);
        Assert.That(lulluPreviewed, Is.Empty, "IsHudOn false suppresses lullu box preview");
    }
}

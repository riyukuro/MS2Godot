using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Options;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using NUnit.Framework;
using System.Xml.Linq;

namespace Ms2.Ui.Tests;

/// <summary>UIItemMultiOpenBoxDialog (0x4f88) over the real movie (needs MS2_DATA): the first RequestItemBox falls due 500 ms
/// after the load, the next 100 ms after each opened answer, a failed answer shows its box and closes, OnCancel closes with
/// nothing sent. No language's strings are compared.</summary>
[DataFixture]
public class ItemMultiOpenBoxTests
{
    sealed class Rig
    {
        public ItemMultiOpenBoxController C = new(3);
        public long Now = 10_000;
        public List<ItemBoxRequest> Sent = new();
        public List<string> Notices = new();
        public int Closes;

        public Rig(bool inBag = true)
        {
            var d = DataSets.Dir();
            var packs = new PackSet(d);
            var src = TestData.Movies(packs);
            var model = new UiModel(GameTables.Shared(packs, "en")) { HasLocalPlayer = true };
            C.NowMs = () => Now;
            C.InBag = _ => inBag;
            C.Send = Sent.Add;
            C.ShowNotice = Notices.Add;
            C.Closing += () => Closes++;
            C.State.Open(20300327, 1, "k", 5);
            var (rt, p) = src.Open(C.Movie, r => r.Budget = 20_000_000);
            p.StageW = 1280; p.StageH = 720;
            p.Translate = k => k.TrimStart('$');
            var host = new UiHost(p, C, model);
            Assert.That(host.Load(), Is.True, "load: " + string.Join("; ", rt.Errors));
            for (int i = 0; i < 10; i++) p.Tick();
        }
    }

    [GameData]
    [Test]
    public void TheSendsFallDueAndTheAnswersCountThemDown()
    {
        var r = new Rig();
        r.Now += 500; r.C.Tick();
        Assert.That(r.Sent, Is.Empty, "due 500 ms after the load, and strictly after");
        r.Now += 1; r.C.Tick(); r.C.Tick();
        Assert.That(r.Sent, Is.EqualTo(new[] { new ItemBoxRequest(20300327, 1, 3, "k") }), "once, at most the batch size");
        r.C.OnItemBox(new ItemBoxResult(20300327, 3, ItemBoxResult.ResultOpened));
        r.Now += 100; r.C.Tick();
        Assert.That(r.Sent, Has.Count.EqualTo(1), "100 ms after an answer, strictly after");
        r.Now += 1; r.C.Tick();
        Assert.That(r.Sent.Last(), Is.EqualTo(new ItemBoxRequest(20300327, 1, 2, "k")), "what is left");
        r.C.OnItemBox(new ItemBoxResult(20300327, 2, ItemBoxResult.ResultOpened));
        Assert.That((r.Closes, r.C.State.Active), Is.EqualTo((1, false)), "all opened: closed");
    }

    [Test]
    [GameData]
    public void ABatchIsAtMostTheMultiOpenMaxCountNotTheLimit()
    {
        var d = DataSets.Dir();
        var tables = new GameTables(new PackSet(d), "en");
        Assert.That(tables.ItemBoxMultiOpenMaxCount, Is.LessThan(tables.ItemBoxMultiOpenLimitCount), "the batch is the smaller constant");
        // the host builds the controller from ItemBoxMultiOpenMaxCount; 300 boxes go out in batches of it
        var state = new ItemMultiOpenBox(tables.ItemBoxMultiOpenMaxCount);
        state.Open(20300327, 1, "k", 300);
        state.Loaded(0, true);
        Assert.That(state.Tick(501), Is.EqualTo(new ItemBoxRequest(20300327, 1, tables.ItemBoxMultiOpenMaxCount, "k")));
    }

    [GameData]
    [Test]
    public void AFailedAnswerShowsItsBoxAndCloses()
    {
        var r = new Rig();
        r.C.OnItemBox(new ItemBoxResult(20300327, 0, ItemBoxResult.ResultInventoryFull));
        Assert.That((r.Notices.Count, r.Closes, r.C.State.Active), Is.EqualTo((1, 1, false)));
        var r2 = new Rig();
        r2.C.OnItemBox(new ItemBoxResult(20300327, 0, ItemBoxResult.ResultFailed));
        Assert.That((r2.Notices.Count, r2.Closes), Is.EqualTo((1, 1)));
        Assert.That(r2.Notices[0], Is.Not.EqualTo(r.Notices[0]).Or.Empty, "result 3 and 4 are different boxes");
    }

    [GameData]
    [Test]
    public void CancelClosesWithNothingSent()
    {
        var r = new Rig();
        Assert.That(r.C.OnCallback("OnCancel", Array.Empty<object>()), Is.True);
        r.Now += 5000; r.C.Tick();
        Assert.That((r.Sent, r.Closes), Is.EqualTo((new List<ItemBoxRequest>(), 1)));
    }

    [GameData]
    [Test]
    public void ABoxNoLongerInTheBagIsNeverSent()
    {
        var r = new Rig(inBag: false);
        r.Now += 5000; r.C.Tick();
        Assert.That(r.Sent, Is.Empty);
    }

    [GameData]
    [Test]
    public void MultiOpenDialogBindsItemInfoSlotAndRefreshesInventoryOnClose()
    {
        var packs = new PackSet(DataSets.Dir());
        var src = TestData.Movies(packs);
        var model = new UiModel(GameTables.Shared(packs, "en")) { HasLocalPlayer = true };
        var boxData = ItemSweep.All(packs, model.Tables.Items).First(d => d.FunctionName == "OpenItemBox");
        var boxItem = Item.Create(model.Tables.Items, boxData.Id, 1);
        boxItem.Uid = 77;
        int refreshed = 0;
        var c = new ItemMultiOpenBoxController(3)
        {
            NowMs = () => 10_000,
            FindItemById = id => id == boxData.Id ? boxItem : null,
            RefreshInventory = () => refreshed++,
        };
        c.State.Open(boxData.Id, 1, "", 5);
        var (rt, p) = src.Open(c.Movie, r => r.Budget = 20_000_000);
        p.StageW = 1280; p.StageH = 720;
        p.Translate = k => k.TrimStart('$');
        var host = new UiHost(p, c, model);
        Assert.That(host.Load(), Is.True, "load: " + string.Join("; ", rt.Errors));
        Assert.That(model.ItemSlots.TryGetValue(c.TypeName, out var slot), Is.True, "CreateItemInfoSlot binds the dialog slot");
        Assert.That((slot.Item.ItemId, slot.IconType, slot.Flags), Is.EqualTo((boxData.Id, 1, 0x20)));
        Assert.That(c.State.Active, Is.True, "FindItemById arms the send timer");

        c.Close();
        Assert.That(model.ItemSlots.ContainsKey(c.TypeName), Is.False, "DestroyItemInfoSlot removes binding on close");
        Assert.That(refreshed, Is.EqualTo(1), "vfunc_67 calls pInventory->AddFlags(2) on close");
    }

    [GameData]
    [Test]
    public void OpenItemBoxChecksCurrencyCapacityAndRespectsSevenDayTimers()
    {
        var packs = new PackSet(DataSets.Dir());
        var model = new UiModel(GameTables.Shared(packs, "en")) { HasLocalPlayer = true };
        // Find an OpenItemBox whose drop table yields a capped token currency (payType in TokenCaps, != 0x10).
        ItemData tokenBox = null;
        int tokenPayType = 0;
        var drops = new List<ItemDropEntry>();
        foreach (var d in ItemSweep.All(packs, model.Tables.Items))
        {
            if (d.FunctionName != "OpenItemBox") continue;
            int dropBoxId = d.OpenItemBoxId;
            if (dropBoxId == 0) continue;
            drops.Clear();
            model.Tables.IndividualDrops.GetBoxItems(model.Tables.Items, dropBoxId, 10, 0, false, drops);
            foreach (var e in drops)
            {
                int pay = TokenCurrency.PayTypeOfItem(e.ItemId);
                if (pay is not (0x11 or 0x10) && model.Tables.TokenCaps.TryGetValue(pay, out long cap) && cap > 0)
                { tokenBox = d; tokenPayType = pay; break; }
            }
            if (tokenBox != null) break;
        }
        Assert.That(tokenBox, Is.Not.Null, "data set has an OpenItemBox that drops a capped token");

        long now = 1_700_000_000;
        long savedOpen = 0, savedOverflow = 0;
        var book = new ItemBook { TabOf = _ => 2, BaseSlots = _ => 48 };
        book.Apply(new ItemMessage.LoadTab(2, new[] { new EquipItem { Id = tokenBox.Id, Uid = 501, InventorySlot = 0, Amount = 1, Rarity = 1 } }));
        var view = new InventoryView(book) { ServerTime = () => now };
        var sent = new List<(long, string)>(); view.RequestUse = (u, a) => sent.Add((u, a));
        var boxes = new List<MessageBoxData>();
        var c = new InventoryController
        {
            View = view,
            Wearer = () => new PcInfo { Gender = 0, JobGroup = 10, Level = 70 },
            ShowBox = boxes.Add,
            OpenMultiBox = (_, _, _, _) => { },
            DontAskOpenBoxTime = () => savedOpen,
            SaveDontAskOpenBoxTime = t => savedOpen = t,
            DontAskCurrencyOverflowTime = () => savedOverflow,
            SaveDontAskCurrencyOverflowTime = t => savedOverflow = t,
        };
        var (_, p) = TestData.Movies(packs).Open(c.Movie, r => r.Budget = 20_000_000);
        p.StageW = 1280; p.StageH = 720; p.Translate = k => k.TrimStart('$');
        Assert.That(new UiHost(p, c, model).Load(), Is.True);

        // Put player at cap so opening overflows the currency tab.
        model.Player.Tokens[tokenPayType] = model.Tables.TokenCaps[tokenPayType];
        var item = c.FindItem(501);
        Assert.That(c.UseItemCheckCapacity(item, out string overName, out long over), Is.True, "overflow detected");
        Assert.That((overName, over > 0), Is.EqualTo((overName, true)));
        Assert.That(overName, Is.Not.Empty);

        // First open: confirm box shown, nothing sent yet.
        Assert.That(c.OpenItemBox(item), Is.True);
        Assert.That((boxes.Count, sent.Count), Is.EqualTo((1, 0)));
        // Confirm with "do not ask again" checked: saves m_n10Time, then shows capacity box (preset 2), STILL nothing sent.
        var confirmBox = boxes[0];
        confirmBox.ClickedTag = "0,true";
        confirmBox.Callback(0, confirmBox);
        Assert.That((savedOpen, boxes.Count, sent.Count), Is.EqualTo((now, 2, 0)));
        Assert.That(boxes[1].Msg, Does.Contain(overName), "capacity overflow box formats overflowing currency name");
        // Cancel capacity box: nothing sent, m_n18Time untouched.
        boxes[1].ClickedTag = "1,true";
        boxes[1].Callback(1, boxes[1]);
        Assert.That((savedOverflow, sent.Count), Is.EqualTo((0L, 0)));

        // Re-open within 7 days of m_n10Time: skips confirm box straight to capacity box!
        Assert.That(c.OpenItemBox(item), Is.True);
        Assert.That((boxes.Count, sent.Count), Is.EqualTo((3, 0)));
        Assert.That(boxes[2].Msg, Does.Contain(overName));
        // Accept capacity box with "do not ask again" checked: saves m_n18Time and sends RequestItemUse!
        boxes[2].ClickedTag = "0,true";
        boxes[2].Callback(0, boxes[2]);
        Assert.That((savedOverflow, sent.Count), Is.EqualTo((now, 1)));

        // Re-open within 7 days of both timers: skips both boxes and sends directly.
        Assert.That(c.OpenItemBox(item), Is.True);
        Assert.That((boxes.Count, sent.Count), Is.EqualTo((3, 2)));

        // Advance past 7 days: confirm box appears again, nothing sent until confirmed.
        now += 7 * 86400 + 1;
        Assert.That(c.OpenItemBox(item), Is.True);
        Assert.That((boxes.Count, sent.Count), Is.EqualTo((4, 2)));

        // GameOption.Etc round-trip persistence of both timestamps.
        var etc = new GameOption.Etc { LastCheckDontAskOpenBoxMessage = 1234567890, LastCheckDontAskCurrencyOverflow = 1234567999 };
        var doc = new XDocument(new XElement("ms2"));
        etc.Save(doc);
        var loaded = new GameOption.Etc();
        loaded.Load(doc);
        Assert.That((loaded.LastCheckDontAskOpenBoxMessage, loaded.LastCheckDontAskCurrencyOverflow), Is.EqualTo((1234567890L, 1234567999L)));
    }

    [GameData]
    [Test]
    public void UseItemCheckCapacityChecksMaxCountNotJustMinCount()
    {
        var packs = new PackSet(DataSets.Dir());
        var model = new UiModel(GameTables.Shared(packs, "en")) { HasLocalPlayer = true };
        ItemData rangedBox = null;
        int payType = 0;
        ItemDropEntry rangedEntry = null;
        var drops = new List<ItemDropEntry>();
        foreach (var d in ItemSweep.All(packs, model.Tables.Items))
        {
            if (d.FunctionName != "OpenItemBox" || d.OpenItemBoxId == 0) continue;
            drops.Clear();
            model.Tables.IndividualDrops.GetBoxItems(model.Tables.Items, d.OpenItemBoxId, 10, 0, false, drops);
            foreach (var e in drops)
            {
                if (e.MaxCount <= e.Count) continue;
                int pay = TokenCurrency.PayTypeOfItem(e.ItemId);
                if (pay is not (0x11 or 0x10) && model.Tables.TokenCaps.TryGetValue(pay, out long cap) && cap > e.Count)
                { rangedBox = d; payType = pay; rangedEntry = e; break; }
            }
            if (rangedBox != null) break;
        }
        Assert.That(rangedBox, Is.Not.Null, "data set has an OpenItemBox with a currency drop where maxCount > minCount");

        long tokenCap = model.Tables.TokenCaps[payType];
        // amount + minCount == cap (fits minCount), but amount + maxCount > cap (overflows maxCount).
        model.Player.Tokens[payType] = tokenCap - Math.Max(1, rangedEntry.Count);
        var book = new ItemBook { TabOf = _ => 2, BaseSlots = _ => 48 };
        book.Apply(new ItemMessage.LoadTab(2, new[] { new EquipItem { Id = rangedBox.Id, Uid = 502, InventorySlot = 0, Amount = 1, Rarity = 1 } }));
        var c = new InventoryController
        {
            View = new InventoryView(book),
            Wearer = () => new PcInfo { Gender = 0, JobGroup = 10, Level = 70 },
        };
        var (_, p) = TestData.Movies(packs).Open(c.Movie, r => r.Budget = 20_000_000);
        p.StageW = 1280; p.StageH = 720; p.Translate = k => k.TrimStart('$');
        Assert.That(new UiHost(p, c, model).Load(), Is.True);

        var item = c.FindItem(502);
        Assert.That(c.UseItemCheckCapacity(item, out _, out long over), Is.True,
            $"box {rangedBox.Id} drop {rangedEntry.ItemId} (min={rangedEntry.Count}, max={rangedEntry.MaxCount}) must overflow on maxCount");
        Assert.That(over, Is.EqualTo(rangedEntry.MaxCount - Math.Max(1, rangedEntry.Count)));
    }

    [GameData]
    [Test]
    public void BlueprintUidZeroAndRecallWeddingDispatchCleanly()
    {
        var packs = new PackSet(DataSets.Dir());
        var model = new UiModel(GameTables.Shared(packs, "en")) { HasLocalPlayer = true };
        var all = ItemSweep.All(packs, model.Tables.Items);
        var bp = all.FirstOrDefault(d => d.FunctionName == "BlueprintImport");
        var wed = all.FirstOrDefault(d => d.FunctionName == "RecallWedding");
        Assert.That(bp, Is.Not.Null, "data has a BlueprintImport item");

        var items = new List<EquipItem> { new() { Id = bp.Id, Uid = 601, InventorySlot = 0, Amount = 1, Rarity = 1, HasUgc = true, Ugc = new UgcLook { Uid = 0, State = 0 } } };
        if (wed != null) items.Add(new EquipItem { Id = wed.Id, Uid = 602, InventorySlot = 1, Amount = 1, Rarity = 1 });
        var book = new ItemBook { TabOf = _ => 2, BaseSlots = _ => 48 };
        book.Apply(new ItemMessage.LoadTab(2, items.ToArray()));
        var view = new InventoryView(book) { ServerTime = () => 1_700_000_000 };
        var sent = new List<(long, string)>(); view.RequestUse = (u, a) => sent.Add((u, a));
        var openedBp = new List<long>();
        var recalledWed = new List<long>();
        bool bpOpen = false;
        var c = new InventoryController
        {
            View = view,
            OpenBlueprintCreate = uid => openedBp.Add(uid),
            IsDialogOpen = id => id == InventoryController.BlueprintCreateDialogId && bpOpen,
            RecallWedding = it => { recalledWed.Add(it.Uid); return true; },
        };
        var (_, p) = TestData.Movies(packs).Open(c.Movie, r => r.Budget = 20_000_000);
        p.StageW = 1280; p.StageH = 720; p.Translate = k => k.TrimStart('$');
        Assert.That(new UiHost(p, c, model).Load(), Is.True);

        // Blueprint with ugc uid 0 opens 0x4f7b when closed, skips when already open, never sends RequestUse.
        Assert.That(c.UseItem(c.FindItem(601), true), Is.True);
        Assert.That((openedBp, sent.Count), Is.EqualTo((new[] { 601L }, 0)));
        bpOpen = true;
        Assert.That(c.UseItem(c.FindItem(601), true), Is.True);
        Assert.That((openedBp, sent.Count), Is.EqualTo((new[] { 601L }, 0)));

        // RecallWedding dispatches to RecallWedding hook and never falls through to plain RequestUse.
        if (wed != null)
        {
            Assert.That(c.UseItem(c.FindItem(602), true), Is.True);
            Assert.That((recalledWed, sent.Count), Is.EqualTo((new[] { 602L }, 0)));
        }
    }
}

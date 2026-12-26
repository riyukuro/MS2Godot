using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Net;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Quest;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using NUnit.Framework;
using Maple2.PacketLib.Tools;

namespace Ms2.Ui.Tests;

/// <summary>The socket unlock scroll window (uiitemsocketscrolldialog as UIItemSocketScrollDialog, UI 0x4f10): the load, the
/// slot drop and its check, the 100% chance ask, the send, the used answer and its box, the error notices and the close. Every
/// refusal sends nothing and leaves the held item as it was.</summary>
[DataFixture]
public class ItemSocketScrollDialogTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();

    static void Packs()
    {
        if (packs != null) return;
        packs = TestData.Packs(DataSets.Dir());
        src = TestData.Movies(packs);
    }

    static string Hex(IOutPacket p) { var w = new ByteWriter(); p.Write(w); return Convert.ToHexString(w.Buffer.AsSpan(0, w.Length).ToArray()); }

    const long ScrollUid = 900;

    sealed class Rig
    {
        public ItemSocketScrollDialogController C = new();
        public List<IOutPacket> Sent = new();
        public List<string> Notices = new();
        public List<MessageBoxData> Boxes = new();
        public List<Item> Stored = new();
        public Dictionary<long, Item> Inv = new();
        public int ClosedCount;
        public UiModel Model;
        public UiHost Host;
        public Player Player;
        /// <summary>Ticks until the close tween ends with OnEndClose.</summary>
        public void TickClosed() { for (int i = 0; i < 120 && !C.IsClosed; i++) Player.Tick(); }
        public int RowId;
        public ItemSocketScrollData Row;
        public int Level, Subtype, Rank;

        /// <summary>The window opened by a type 0 answer (count <paramref name="count"/>, chance <paramref name="prob"/>) for a
        /// scroll of the data's first unlock row.</summary>
        public Rig(int count = 2, int prob = 100)
        {
            Packs();
            Model = new UiModel(new GameTables(packs, "en")) { HasLocalPlayer = true };
            Model.Features.Add(Feature.ItemSocketSystem);
            (RowId, Row) = FindRow(Model.Tables);
            Level = Row.LevelMin; Subtype = (int)Row.Slots[0]; Rank = (int)Row.Ranks[0];
            var d = new ItemData { Id = 20000002, Type = 3, FunctionName = "ItemSocketScroll" };
            d.FunctionArgs.Add(RowId.ToString(System.Globalization.CultureInfo.InvariantCulture));
            var scroll = Item.Create(d, 1);
            scroll.Uid = ScrollUid;
            Inv[ScrollUid] = scroll;
            C.ScrollUid = ScrollUid; C.Count = count; C.Prob = prob;
            C.Send = Sent.Add;
            C.FindItem = u => Inv.GetValueOrDefault(u);
            C.Store = Stored.Add;
            C.ShowData = Boxes.Add;
            C.NoticeText += Notices.Add;
            C.Closed += () => ClosedCount++;
            var (rt, p) = src.Open(C.Movie, r => r.Budget = 20_000_000);
            p.StageW = 1280; p.StageH = 720;
            p.Translate = k => k.TrimStart('$');
            Player = p;
            Host = new UiHost(p, C, Model);
            Assert.That(Host.Load(), Is.True, "load: " + string.Join("; ", rt.Errors));
            for (int i = 0; i < 10; i++) Player.Tick();
        }

        public string T(string key) => Model.Tables.Common(key);
        public string F(string key, params object[] a) => ClientFormat.Format(T(key), a);

        /// <summary>A held item the row takes, with a socket of <paramref name="max"/> slots, <paramref name="open"/> open.</summary>
        public Item Add(long uid, int max = 3, int open = 1, int? rank = null)
        {
            var d = new ItemData { Id = 11200001, Type = 1, Subtype = Subtype, LevelLimit = Level };
            var it = Item.Create(d, rank ?? Rank);
            it.Uid = uid; it.Rarity = rank ?? Rank;
            var e = new EquipItem { Id = d.Id, Uid = uid, Transfer = new ItemTransfer { Count = 5 }, Socket = new ItemSocket { MaxSlot = max } };
            for (int i = 0; i < open; i++) e.Socket.Gems.Add(null);
            it.Record = e;
            Inv[uid] = it;
            return it;
        }

        public void Action() => C.OnCallback("onClickAction", Array.Empty<object>());
    }

    internal static (int, ItemSocketScrollData) FindRow(GameTables t)
    {
        Packs();
        var path = TablePath.Resolve(packs, "itemsocketscroll.xml");
        Assert.That(path, Is.Not.Null, "itemsocketscroll.xml");
        var root = GameStrings.Parse(packs.Read("Xml", path)).Root!;
        foreach (var e in root.Elements("scroll"))
        {
            int id = ItemData.Atoi((string)e.Attribute("id") ?? "");
            if (t.SocketScroll(id) is { Type: ItemSocketScroll.TypeUnlock, Slots.Length: > 0, Ranks.Length: > 0 } r
                && ItemSocketScroll.CanUseSocket(Item.Create(new ItemData { Type = 1, Subtype = (int)r.Slots[0] }, 1), _ => true)) return (id, r);
        }
        Assert.Fail("no unlock scroll row of a socket kind in the data");
        return default;
    }

    [GameData]
    [Test]
    public void LoadRegistersTheSlotAndSendsNothing()
    {
        var r = new Rig();
        Assert.That((r.C.IsDragSlot(ItemSocketScrollDialogController.Slot), r.C.HasItem, r.C.IsClosed, r.Sent.Count), Is.EqualTo((true, false, false, 0)));
        Assert.That(r.C.LimitNotice(r.Row), Is.Not.Empty);
        Assert.That(r.C.Description(r.Inv[ScrollUid], r.Row), Is.Not.Empty);
    }

    [GameData]
    [Test]
    public void EveryRefusedDropSendsNothingAndKeepsTheSlotEmpty()
    {
        // FUN_140f65130 (:262)
        var r = new Rig();
        r.Add(41);
        r.Add(42, rank: r.Rank == 6 ? 1 : 6);                               // a rank the row lacks (rows hold ranks 4 and 5)
        r.Add(43, max: 2, open: 2);
        void Refused(string why) =>
            Assert.That((r.Sent.Count, r.Stored.Count, r.C.Target, r.C.SlotItem, r.C.HasItem), Is.EqualTo((0, 0, (Item)null, (Item)null, false)), why);
        r.C.ScrollUid = 0;
        r.C.Drop(41);
        Assert.That(r.Boxes.Last().Msg, Is.EqualTo(r.T("s_itemsocket_scroll_error_have_not_scroll")));
        Refused("no scroll uid");
        r.C.ScrollUid = ScrollUid;
        r.C.Drop(99);
        Assert.That(r.Boxes.Last().Msg, Is.EqualTo(r.T("s_itemsocket_scroll_error_have_not_item")));
        Refused("not held");
        if (!r.Row.Ranks.Contains((uint)r.Inv[42].Rarity))
        {
            r.C.Drop(42);
            Assert.That(r.Notices.Last(), Is.EqualTo(r.T("s_itemsocket_scroll_error_impossible_rank")));
            Refused("rank");
        }
        r.C.Drop(43);
        Assert.That(r.Notices.Last(), Is.EqualTo(r.T("s_itemsocket_scroll_error_socket_unlock_all")));
        Refused("all open");
        r.Inv.Remove(ScrollUid, out var scroll);
        r.C.Drop(41);
        Assert.That(r.Boxes.Last().Msg, Is.EqualTo(r.T("s_itemsocket_scroll_error_have_not_scroll")));
        Refused("the scroll gone");
        r.Inv[ScrollUid] = scroll;
        r.C.Drop(41);
        Assert.That((r.C.Target?.Uid, r.C.SlotItem?.Uid, r.C.HasItem, r.Sent.Count), Is.EqualTo(((long?)41, (long?)41, true, 0)));
    }

    [GameData]
    [Test]
    public void ActionAsksWhenTheItemHoldsFewerSlotsThanTheScrollOpens()
    {
        // OnClickAction (:457): 100% and the most below the count: the ask; a yes sends the box's item, a no sends nothing
        var r = new Rig(count: 3, prob: 100);
        r.Add(41, max: 2, open: 1);
        r.Action();
        Assert.That(r.Sent, Is.Empty, "nothing on the slot");
        r.C.Drop(41);
        r.Action();
        var ask = r.Boxes.Last();
        Assert.That((ask.Msg, ask.ItemUid, r.Sent.Count), Is.EqualTo((r.F("s_itemsocket_scroll_ask_continue_socket_unlock", 3u, 2u, 2u), 41L, 0)));
        ask.Callback(1, ask);
        Assert.That(r.Sent, Is.Empty, "no");
        ask.Callback(0, ask);
        Assert.That(Hex(r.Sent.Single()), Is.EqualTo(Hex(new ItemSocketScrollRequest(41, ScrollUid))));
    }

    [GameData]
    [Test]
    public void ActionRefusesAnItemTheScrollCannotOpenFurther()
    {
        var r = new Rig(count: 2, prob: 100);
        r.Add(41, max: 3, open: 2);
        r.C.Drop(41);
        r.Action();
        Assert.That((r.Boxes.Last().Msg, r.Sent.Count), Is.EqualTo((r.F("s_itemsocket_scroll_error_already_socket_unlock_msgbox", 2u), 0)));
        r.Inv.Remove(41);
        r.Action();
        Assert.That((r.Boxes.Last().Msg, r.Sent.Count), Is.EqualTo((r.T("s_itemsocket_scroll_error_have_not_item"), 0)), "the item gone");
    }

    [GameData]
    [Test]
    public void ActionSendsBelowFullChanceAndWhenSlotsOpen()
    {
        var low = new Rig(count: 3, prob: 50);
        low.Add(41, max: 2, open: 2);
        low.C.Drop(41);
        // all open is refused by the drop; a 50% scroll on an item with room sends without an ask
        low.Add(42, max: 2, open: 1);
        low.C.Drop(42);
        low.Action();
        Assert.That(Hex(low.Sent.Single()), Is.EqualTo(Hex(new ItemSocketScrollRequest(42, ScrollUid))));
        var full = new Rig(count: 2, prob: 100);
        full.Add(41, max: 3, open: 1);
        full.C.Drop(41);
        full.Action();
        Assert.That(Hex(full.Sent.Single()), Is.EqualTo(Hex(new ItemSocketScrollRequest(41, ScrollUid))));
        Assert.That(full.Stored, Is.Empty, "nothing changes before the answer");
        Assert.That(full.Inv[41].Record.Socket.Gems.Count, Is.EqualTo(1));
    }

    [GameData]
    [Test]
    public void UsedStoresTheNewSocketAndShowsTheBox()
    {
        // FUN_140f672a0 (:547): the window's item read with its uid, the transfer count and socket replaced, the 0x11 box
        var r = new Rig(count: 2, prob: 100);
        var item = r.Add(41, max: 3, open: 1);
        r.C.Drop(41);
        long asked = -1;
        var socket = new ItemSocket { MaxSlot = 3 }; socket.Gems.Add(null); socket.Gems.Add(null);
        r.C.OnPacket(new ItemSocketScrollPacket(2), uid => { asked = uid; return new ItemSocketScrollUsed(true, 41, 2, true, 0, socket); });
        Assert.That(asked, Is.EqualTo(41L));
        var stored = r.Stored.Single();
        Assert.That((stored.Uid, stored.Record.Socket.Gems.Count, stored.Record.Transfer.Count), Is.EqualTo((41L, 2, 0)));
        Assert.That((item.Record.Socket.Gems.Count, item.Record.Transfer.Count), Is.EqualTo((1, 5)), "the old record is untouched");
        Assert.That(r.C.Target, Is.SameAs(stored));
        var box = r.Boxes.Last();
        Assert.That((box.Type, box.Msg, box.EnterAllowed, box.ItemEntry != null), Is.EqualTo((ItemSocketScrollDialogController.UsedBoxType,
            r.F("s_itemsocket_scroll_complete_use", 2u), false, true)));
        box.Callback(1, box);
        Assert.That(r.C.IsClosed, Is.False);
        box.Callback(0, box);
        r.TickClosed();
        Assert.That((r.C.IsClosed, r.ClosedCount, r.C.ScrollUid, r.C.Target, r.C.Count, r.C.Prob), Is.EqualTo((true, 1, 0L, (Item)null, 0, 0)));
    }

    [GameData]
    [Test]
    public void AFailReadsWithoutTheSocketAndStoresNothing()
    {
        var r = new Rig();
        r.Add(41);
        long asked = -1;
        r.C.OnPacket(new ItemSocketScrollPacket(2), uid => { asked = uid; return default; });
        Assert.That((asked, r.Stored.Count, r.Boxes.Count), Is.EqualTo((0L, 0, 0)), "no item on the slot: nothing read, the uid 0 is not held");
        r.C.Drop(41);
        r.C.OnPacket(new ItemSocketScrollPacket(2), uid => new ItemSocketScrollUsed(false, 41, 0, false, 0, null));
        Assert.That((r.Stored.Count, r.Boxes.Last().Type), Is.EqualTo((0, ItemSocketScrollDialogController.UsedBoxType)));
    }

    [GameData]
    [Test]
    public void ErrorsShowTheirNotice()
    {
        // FUN_140f67650 (:569)
        var r = new Rig();
        void Err(int code) => r.C.OnPacket(new ItemSocketScrollPacket(3) { ErrorType = 0, Code = code }, _ => default);
        Err(0);
        Assert.That(r.Notices, Is.Empty);
        Err(6);
        Assert.That(r.Notices.Last(), Is.EqualTo(r.T("s_itemsocket_scroll_error_impossible_rank")));
        Err(9);
        Assert.That(r.Notices.Last(), Is.EqualTo(r.T("s_itemsocket_scroll_error_server_fail_consume_scroll")));
        Err(10);
        Assert.That(r.Notices.Last(), Is.EqualTo(r.T("s_itemsocket_scroll_error_server_fail_unlock_socket")));
        Err(11);
        Assert.That(r.Notices.Last(), Is.EqualTo(r.F("s_itemsocket_scroll_error_server_default", 0, 11)), "11 is not in the client's switch");
        Assert.That(ItemSocketScrollDialogController.ErrorText(r.Model.Tables, 0, 4), Is.EqualTo(r.T("s_itemsocket_scroll_error_socket_unlock_all")));
        Assert.That(r.Sent, Is.Empty);
    }

    [GameData]
    [Test]
    public void CloseButtonAndEscapeClose()
    {
        var r = new Rig();
        r.C.OnCallbackBeforeDialog("onCloseDialog", Array.Empty<object>());
        r.TickClosed();
        Assert.That((r.C.IsClosed, r.ClosedCount, r.C.IsDragSlot(ItemSocketScrollDialogController.Slot)), Is.EqualTo((true, 1, false)));
        var e = new Rig();
        e.C.EscapeClose();
        e.TickClosed();
        Assert.That(e.C.IsClosed, Is.True);
    }
}

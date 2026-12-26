using Ms2.Avm2;
using Ms2.Avm2.Flash;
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

/// <summary>The repacking scroll window (uiitemrepackingscrolldialog as UIItemRePackingScrollDialog, UI 0x4f11): the load and its
/// description, the slot drop and its check, onRePacking's refusals and send, the repacked answer with its box and chat line, the
/// error notices and the close. Every refusal sends nothing.</summary>
[DataFixture]
public class ItemRepackingScrollDialogTests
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
    const int ScrollId = 20300001;

    sealed class Rig
    {
        public ItemRepackingScrollDialogController C = new();
        public List<IOutPacket> Sent = new();
        public List<string> Notices = new();
        public List<(string, int)> Lines = new();
        public List<MessageBoxData> Boxes = new();
        public List<Item> Stored = new();
        public Dictionary<long, Item> Inv = new();
        public int Held = 10, ClosedCount;
        public UiModel Model;
        public UiHost Host;
        public Player Player;
        public void TickClosed() { for (int i = 0; i < 120 && !C.IsClosed; i++) Player.Tick(); }
        public int RowId;
        public ItemRepackingScrollData Row;

        public Rig()
        {
            Packs();
            Model = new UiModel(new GameTables(packs, "en")) { HasLocalPlayer = true };
            (RowId, Row) = FindRow(Model.Tables);
            var d = new ItemData { Id = ScrollId, Type = 3, FunctionName = "ItemRePackingScroll" };
            d.FunctionArgs.Add(RowId.ToString(System.Globalization.CultureInfo.InvariantCulture));
            var scroll = Item.Create(d, 1);
            scroll.Uid = ScrollUid;
            Inv[ScrollUid] = scroll;
            C.ScrollUid = ScrollUid;
            C.Send = Sent.Add;
            C.FindItem = u => Inv.GetValueOrDefault(u);
            C.CountItem = id => id == ScrollId ? Held : 0;
            C.ServerTime = () => 1000;
            C.Store = Stored.Add;
            C.ShowData = Boxes.Add;
            C.NoticeText += Notices.Add;
            C.ChatLine += (t, k) => Lines.Add((t, k));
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

        /// <summary>A held limit tradable item the row takes, never traded, taking <paramref name="need"/> scrolls.</summary>
        public Item Add(long uid, int need = 2, int? rank = null)
        {
            var d = new ItemData { Id = 11200001, Type = 1, Subtype = (int)Row.Slots[0], LevelLimit = Row.LevelMin, TransferType = 3,
                RePackingLimitCount = 3, RePackingItemConsumeCount = need };
            var it = Item.Create(d, rank ?? (int)Row.Ranks[0]);
            it.Uid = uid; it.Rarity = rank ?? (int)Row.Ranks[0];
            it.Record = new EquipItem { Id = d.Id, Uid = uid, Transfer = new ItemTransfer { Max = 1 } };
            Inv[uid] = it;
            return it;
        }

        public void RePack(long uid) => C.OnCallback("onRePacking", new object[] { uid.ToString(System.Globalization.CultureInfo.InvariantCulture) });

        public static ByteReader Head(short result, long uid)
        {
            var w = new ByteWriter(); w.WriteShort(result); w.WriteLong(uid);
            return new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray());
        }
    }

    internal static (int, ItemRepackingScrollData) FindRow(GameTables t)
    {
        Packs();
        var path = TablePath.Resolve(packs, "itemrepackingscroll.xml");
        Assert.That(path, Is.Not.Null, "itemrepackingscroll.xml");
        var root = GameStrings.Parse(packs.Read("Xml", path)).Root!;
        foreach (var e in root.Elements("rePackingScroll"))
        {
            int id = ItemData.Atoi((string)e.Attribute("id") ?? "");
            if (t.RepackingScroll(id) is { Pet: false, Slots.Length: > 0, Ranks.Length: > 0 } r && r.Ranks[0] != 0) return (id, r);
        }
        Assert.Fail("no plain repacking scroll row in the data");
        return default;
    }

    [GameData]
    [Test]
    public void LoadShowsTheRowAndSendsNothing()
    {
        var r = new Rig();
        Assert.That((r.C.IsDragSlot(ItemRepackingScrollDialogController.Slot), r.C.Target, r.C.IsClosed, r.Sent.Count),
            Is.EqualTo((true, (Item)null, false, 0)));
        string desc = r.C.Description(r.Row);
        Assert.That(desc, Is.Not.Empty);
        Assert.That(desc, Does.Contain(r.Model.Tables.SlotName((int)r.Row.Slots[0])), "the slot names fill the limit");
        var pet = r.Row with { Pet = true };
        Assert.That(r.C.Description(pet), Does.Contain(r.Model.Tables.Common(ItemRepackingScrollDialogController.PetLimit)));
    }

    [GameData]
    [Test]
    public void ARefusedDropShowsItsNoticeAndKeepsTheSlotEmpty()
    {
        var r = new Rig();
        uint other = r.Row.Ranks.Contains(6u) ? 1u : 6u;
        r.Add(41, rank: (int)other);
        r.C.Drop(41);
        Assert.That((r.C.Target, r.C.SlotItem, r.Sent.Count), Is.EqualTo(((Item)null, (Item)null, 0)));
        Assert.That(r.Notices.Last(), Is.EqualTo(r.T("s_item_repacking_scroll_error_impossible_rank")));
        r.C.Drop(99);
        Assert.That(r.Notices.Count, Is.EqualTo(1), "an item not held: nothing");
        r.C.ScrollUid = 0;
        r.Add(42);
        r.C.Drop(42);
        Assert.That((r.C.Target, r.Notices.Count), Is.EqualTo(((Item)null, 1)), "no scroll: nothing");
    }

    [GameData]
    [Test]
    public void ADropFillsTheSlotAndRePackingSends()
    {
        var r = new Rig();
        var item = r.Add(41, need: 2);
        r.C.Drop(41);
        Assert.That((r.C.Target, r.C.SlotItem, r.Notices.Count), Is.EqualTo((item, item, 0)));
        Assert.That(r.C.GetBinding(ItemRepackingScrollDialogController.Slot), Is.Not.Null);
        Assert.That(r.C.SlotDescription(r.Inv[ScrollUid], item),
            Is.EqualTo(r.Model.Tables.ReservedWords.ReplaceValueWords(r.Model.Tables.ReservedWords.ReplaceObjectWords(
                ClientFormat.Format(r.Model.Tables.Common(ItemRepackingScrollDialogController.SlotDesc) ?? "", (uint)ScrollId, 2)), "")));
        r.RePack(41);
        Assert.That(Hex(r.Sent.Single()), Is.EqualTo(Hex(new ItemRepackRequest(ScrollUid, 41))));
    }

    [GameData]
    [Test]
    public void RePackingRefusalsSendNothing()
    {
        // vfunc_28 (@0x140f61b60): the item gone 1, the scroll gone 7, too few scrolls 0xd
        var r = new Rig();
        r.Add(41, need: 11);
        r.RePack(55);
        Assert.That(r.Notices.Last(), Is.EqualTo(r.T("s_item_repacking_scroll_error_invalid_target")));
        r.RePack(41);
        Assert.That(r.Notices.Last(), Is.EqualTo(r.T("s_item_repacking_scroll_error_not_valid_stack_count")));
        r.Held = 11;
        r.Inv.Remove(ScrollUid);
        r.RePack(41);
        Assert.That(r.Notices.Last(), Is.EqualTo(r.T("s_item_repacking_scroll_error_invalid_scroll")));
        Assert.That((r.Sent.Count, r.Notices.Count), Is.EqualTo((0, 3)));
    }

    [GameData]
    [Test]
    public void TheRepackedAnswerStoresTheItemShowsItsBoxAndChatLine()
    {
        // FUN_140f62200: the body read into a copy, the 0x11 box (tag repacking_ok), the chat line of kind 0x14
        var r = new Rig();
        var item = r.Add(41);
        r.C.Drop(41);
        EquipItem asked = null;
        var fresh = new EquipItem { Id = item.Data.Id, Uid = 41, Transfer = new ItemTransfer { Max = 2 } };
        r.C.OnPacket(new ItemRepackPacket(2), Rig.Head(0, 41), held => { asked = held; return fresh; });
        Assert.That(asked, Is.SameAs(item.Record));
        var stored = r.Stored.Single();
        Assert.That((stored.Uid, stored.Record, item.Record.Transfer.Max), Is.EqualTo((41L, fresh, 1)), "the old record is untouched");
        Assert.That(r.C.Target, Is.SameAs(stored));
        var box = r.Boxes.Single();
        Assert.That((box.Type, box.Msg, box.Extra, box.EnterAllowed, box.ItemUid, box.ItemEntry != null), Is.EqualTo((ItemRepackingScrollDialogController.DoneBoxType,
            r.Model.Tables.Common(ItemRepackingScrollDialogController.DoneText), ItemRepackingScrollDialogController.DoneTag, false, 41L, true)));
        Assert.That(r.Lines.Single().Item2, Is.EqualTo(ItemRepackingScrollDialogController.ChatKind));
        Assert.That(r.Lines.Single().Item1, Is.EqualTo(r.F("s_item_repacking_scroll_success_system", new ItemTooltip(r.Model, 0).Name(stored))));
        box.Callback(1, box);
        Assert.That(r.C.IsClosed, Is.False);
        box.Callback(0, box);
        r.TickClosed();
        Assert.That((r.C.IsClosed, r.ClosedCount, r.C.ScrollUid, r.C.Target), Is.EqualTo((true, 1, 0L, (Item)null)));
    }

    [GameData]
    [Test]
    public void AFailOrAnItemNotHeldShowsNothing()
    {
        var r = new Rig();
        r.Add(41);
        int reads = 0;
        r.C.OnPacket(new ItemRepackPacket(2), Rig.Head(1, 41), held => { reads++; return held; });
        r.C.OnPacket(new ItemRepackPacket(2), Rig.Head(0, 77), held => { reads++; return held; });
        Assert.That((reads, r.Stored.Count, r.Boxes.Count, r.Lines.Count), Is.EqualTo((0, 0, 0, 0)));
    }

    [GameData]
    [Test]
    public void ErrorsShowTheirNotice()
    {
        // FUN_140f625e0: 0 nothing, 1-7 and 0xc the key map, else server_default with the flag and the code
        var r = new Rig();
        void Err(int code) => r.C.OnPacket(new ItemRepackPacket(3) { Flag = 1, Code = code }, null, null);
        Err(0);
        Assert.That(r.Notices, Is.Empty);
        Err(4);
        Assert.That(r.Notices.Last(), Is.EqualTo(r.T("s_item_repacking_scroll_error_impossible_rank")));
        Err(0xc);
        Assert.That(r.Notices.Last(), Is.EqualTo(r.T("s_item_repacking_scroll_error_server_fail_consume_scroll")));
        Err(0xb);
        Assert.That(r.Notices.Last(), Is.EqualTo(r.F("s_item_repacking_scroll_error_server_default", 1, 0xb)), "0xb goes to the default");
        Assert.That(ItemRepackingScrollDialogController.ErrorKey(0xb), Is.EqualTo("s_item_repacking_scroll_error_not_unlock_item"));
        Assert.That(ItemRepackingScrollDialogController.ErrorKey(6), Is.Empty);
        Assert.That(r.Sent, Is.Empty);
    }

    [GameData]
    [Test]
    public void CloseButtonAndEscapeClose()
    {
        var r = new Rig();
        r.C.OnCallbackBeforeDialog("onCloseDialog", Array.Empty<object>());
        r.TickClosed();
        Assert.That((r.C.IsClosed, r.ClosedCount, r.C.IsDragSlot(ItemRepackingScrollDialogController.Slot)), Is.EqualTo((true, 1, false)));
        var e = new Rig();
        e.C.EscapeClose();
        e.TickClosed();
        Assert.That(e.C.IsClosed, Is.True);
    }
}

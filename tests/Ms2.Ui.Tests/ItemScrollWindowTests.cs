using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Quest;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;
using NUnit.Framework;
using Maple2.PacketLib.Tools;

namespace Ms2.Ui.Tests;

/// <summary>What costs and gives in the windows of the scrolls that are used on one item of the bag, each rule for every one of them, as the
/// engine draws them and as the phone's page, over the real controllers.</summary>
[DataFixture]
public partial class ItemScrollWindowTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();

    const long Scroll = 900;

    static string Hex(IOutPacket p) { var w = new ByteWriter(); p.Write(w); return Convert.ToHexString(w.Buffer.AsSpan(0, w.Length).ToArray()); }

    /// <summary>One kind of scroll in its window: the bag has the scroll, items 1 and 2 it can be used on and 3 it cannot.</summary>
    public abstract class Rig
    {
        internal readonly List<string> Sent = new(), Said = new();
        internal readonly Dictionary<long, Item> Inv = new();
        internal readonly List<MessageBoxData> Shown = new();
        internal UiModel Model;
        internal ItemScrollController C;
        internal ScrollHand Hand;
        PhoneScreen? screen;
        double text;
        Action unload;

        internal Rig Start(BoardLook look, PhoneScreen? on = null, double size = 1)
        {
            if (packs == null) { packs = TestData.Packs(DataSets.Dir()); src = TestData.Movies(packs); }
            (screen, text) = (on, size);
            Model = new UiModel(new GameTables(packs, "en")) { HasLocalPlayer = true };
            Fill();
            Open(look, new(Scroll));
            return this;
        }

        internal abstract void Fill();
        internal abstract ItemScrollController Make(ItemScrollController.Held held);
        /// <summary>The server has done it, for this item; has refused what it was asked.</summary>
        internal abstract void Done(long uid);
        internal abstract void Refuse();
        internal abstract string Request(long uid);
        /// <summary>Makes an item one the scroll cannot be used on.</summary>
        internal abstract void Spoil(Item item);
        /// <summary>The window asks before it sends; it stays when it was refused; a box says that it is done.</summary>
        internal virtual bool Asks => false;
        internal virtual bool StaysRefused => true;
        internal virtual bool Refuses => true;
        internal virtual bool TellsDone => true;

        internal Item Put(long uid, Item item, EquipItem record = null)
        {
            item.Uid = uid;
            item.Record = record ?? new EquipItem { Id = item.ItemId, Uid = uid };
            return Inv[uid] = item;
        }

        internal Item Paper(string function, params string[] args)
        {
            var d = new ItemData { Id = 20300001, Type = 3, FunctionName = function };
            d.FunctionArgs.AddRange(args);
            return Put(Scroll, Item.Create(d, 1));
        }

        internal ICharacterFolder Folder;
        void Open(BoardLook look, ItemScrollController.Held held)
        {
            C = Make(held);
            C.BagItems = () => Inv.Values;
            C.BoxShown = Shown.Contains;
            C.CloseBox = b => Shown.Remove(b);
            var hand = Hand = look == BoardLook.Movie ? null : new ScrollHand(C, look, screen, text);
            var p = Hand?.Player ?? src.Open(C.Movie, r => r.Budget = 20_000_000, C.Libraries).Player;
            (p.StageW, p.StageH) = (1280, 720);
            p.Translate = k => k.TrimStart('$');
            var host = new UiHost(p, C, Model) { Folder = Folder, ClientStageW = 1280, ClientStageH = 720 };
            Assert.That(host.Load(), Is.True);
            for (int i = 0; i < 5; i++) p.Tick();
            unload = () => { host.Unload(); hand?.Release(); };
        }

        internal void Switch(BoardLook look)
        {
            var held = C.Unanswered;
            C.Redrawn = true;
            C.Close();
            unload();
            Open(look, held);
        }

        internal bool Leaving => C.CloseRuns || C.IsClosed;
        internal long In => C.Unanswered.Item;
        internal void Pick(long uid) => Hand.Pick(uid, C.Pick);
        internal void Answer(int button)
        {
            var box = Shown[^1];
            Shown.Remove(box);
            box.Callback(button, box);
        }
        /// <summary>The button, and the yes where it asks.</summary>
        internal void Press()
        {
            Hand.Press();
            if (Asks && Shown.Count > 0) Answer(0);
        }
    }

    internal sealed class Packing : Rig
    {
        ItemRepackingScrollData row;
        internal ItemRepackingScrollDialogController W;
        internal override void Fill()
        {
            (int id, row) = ItemRepackingScrollDialogTests.FindRow(Model.Tables);
            Paper("ItemRePackingScroll", id.ToString());
            for (int i = 1; i <= 3; i++)
            {
                var it = Put(i, Item.Create(new ItemData { Id = 11200001, Type = 1, Subtype = (int)row.Slots[0], LevelLimit = row.LevelMin, TransferType = 3, RePackingLimitCount = 3, RePackingItemConsumeCount = 2 }, (int)row.Ranks[0]));
                it.Rarity = (int)row.Ranks[0];
                it.Record.Transfer = new ItemTransfer { Max = 1 };
            }
            Spoil(Inv[3]);
        }
        internal override ItemScrollController Make(ItemScrollController.Held held)
        {
            C = W = new ItemRepackingScrollDialogController
            {
                TakeOver = held, ScrollUid = held.Scroll, Send = p => Sent.Add(Hex(p)), FindItem = Inv.GetValueOrDefault, CountItem = _ => 5, ServerTime = () => 1000,
                Store = i => Inv[i.Uid] = i, ShowData = Shown.Add,
            };
            W.NoticeText += Said.Add;
            return W;
        }
        internal override void Done(long uid)
        {
            var w = new ByteWriter(); w.WriteShort(0); w.WriteLong(uid);
            W.OnPacket(new ItemRepackPacket(2), new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray()), r => r);
        }
        internal override void Refuse() => W.OnPacket(new ItemRepackPacket(3) { Flag = 1, Code = 12 }, null, null);
        internal override string Request(long uid) => Hex(new ItemRepackRequest(Scroll, uid));
        internal override void Spoil(Item item) => item.Record.Transfer.Count = 1;
    }

    sealed class Sockets : Rig
    {
        internal ItemSocketScrollDialogController W;
        internal int Opens = 2;
        internal override void Fill()
        {
            Model.Features.Add(Feature.ItemSocketSystem);
            var (id, row) = ItemSocketScrollDialogTests.FindRow(Model.Tables);
            Paper("ItemSocketScroll", id.ToString());
            for (int i = 1; i <= 3; i++)
            {
                var it = Put(i, Item.Create(new ItemData { Id = 11200001, Type = 1, Subtype = (int)row.Slots[0], LevelLimit = row.LevelMin }, (int)row.Ranks[0]));
                it.Rarity = (int)row.Ranks[0];
                it.Record.Socket = new ItemSocket { MaxSlot = 3 };
                it.Record.Socket.Gems.Add(null);
            }
            Spoil(Inv[3]);
        }
        internal override ItemScrollController Make(ItemScrollController.Held held)
        {
            C = W = new ItemSocketScrollDialogController
            {
                TakeOver = held, ScrollUid = held.Scroll, Count = Opens, Prob = 100, Send = p => Sent.Add(Hex(p)), FindItem = Inv.GetValueOrDefault, Store = i => Inv[i.Uid] = i, ShowData = Shown.Add,
            };
            W.NoticeText += Said.Add;
            return W;
        }
        internal override void Done(long uid) => W.OnPacket(new ItemSocketScrollPacket(2), _ => new ItemSocketScrollUsed(true, uid, 2, false, 0, null));
        internal override void Refuse() => W.OnPacket(new ItemSocketScrollPacket(3) { Code = 9 }, null);
        internal override string Request(long uid) => Hex(new ItemSocketScrollRequest(uid, Scroll));
        internal override void Spoil(Item item) { while (item.Record.Socket.Gems.Count < 3) item.Record.Socket.Gems.Add(null); }
    }

    sealed class Looks : Rig
    {
        internal ItemExtractionScrollDialogController W;
        internal override void Fill()
        {
            Model.Features.Add(ItemExtractionScrollDialogController.FeatureId);
            var t = Model.Tables.Extraction;
            int id = t.ItemIds.First(i => Item.Create(Model.Tables.Items, i, 1)?.Data != null && Item.Create(Model.Tables.Items, t.ResultItemId(i), 1)?.Data != null);
            Paper("ItemExtraction");
            for (int i = 1; i <= 3; i++) Put(i, Item.Create(Model.Tables.Items, id, 1)).Record.GlamorForges = 2;
            Put(50, Item.Create(Model.Tables.Items, t.ResultItemId(id), 1));
            Spoil(Inv[3]);
        }
        internal override ItemScrollController Make(ItemScrollController.Held held)
        {
            C = W = new ItemExtractionScrollDialogController { TakeOver = held, Send = p => Sent.Add(Hex(p)), FindItem = Inv.GetValueOrDefault, Store = i => Inv[i.Uid] = i, ShowData = Shown.Add };
            W.NoticeText += (t, _) => Said.Add(t);
            W.SetScrollUid(held.Scroll);
            return W;
        }
        internal override void Done(long uid) => W.OnPacket(new ItemExtractionPacket(0) { ItemUid = uid, ResultUid = 50, Count = 1, Transfer = new ItemTransfer() });
        internal override void Refuse() => W.OnPacket(new ItemExtractionPacket(ItemExtractionPacket.InventoryFull));
        internal override string Request(long uid) => Hex(new ItemExtractionScrollRequest(Scroll, uid));
        internal override void Spoil(Item item) => item.Record.GlamorForges = 0;
        internal override bool Asks => true;
        internal override bool StaysRefused => false;
        internal override bool TellsDone => false;
    }

    internal sealed class PetLooks : Rig
    {
        internal PetExtractionScrollDialogController W;
        internal override void Fill()
        {
            Model.Features.Add(PetExtractionScrollDialogController.FeatureId);
            var pets = Model.Tables.Pets;
            var pet = pets.Ids.Select(pets.Find).FirstOrDefault(p => p.EnablePetExtraction && Model.Tables.Items.Get((int)p.GetItemId()) is { IsPetItem: true } d && d.PetId == p.Id);
            if (pet == null || Model.Tables.Items.Get((int)Model.Tables.GemPetSkinBaseItemID) == null) Assert.Ignore("no extractable pet item");
            Paper("PetExtraction");
            for (int i = 1; i <= 2; i++) Put(i, Item.Create(Model.Tables.Items, (int)pet.GetItemId(), 1));
            Put(3, Item.Create(new ItemData { Id = 11200001, Type = 1 }, 1));
        }
        internal override ItemScrollController Make(ItemScrollController.Held held)
        {
            C = W = new PetExtractionScrollDialogController
            {
                TakeOver = held, UseItem = (u, a) => Sent.Add($"{u} {a}"), Find = Inv.GetValueOrDefault, Notice = Said.Add, ShowBox = Shown.Add, Text = k => k, ItemName = i => "item" + i.ItemId,
            };
            W.SetScrollUid(held.Scroll);
            return W;
        }
        internal override void Done(long uid) => W.OnResult(new PetSkinBadge(PetSkinBadge.Extracted, uid, 50, 1));
        internal override void Refuse() => W.OnResult(new PetSkinBadge(PetSkinBadge.InventoryFull, 0, 0, 0));
        internal override string Request(long uid) => $"{Scroll} {uid}";
        internal override void Spoil(Item item) => item.Uid = Put(item.Uid, Item.Create(new ItemData { Id = 11200001, Type = 1 }, 1)).Uid;
        internal override bool Asks => true;
        internal override bool StaysRefused => false;
        internal override bool TellsDone => false;
    }

    internal sealed class Enchanting : Rig
    {
        internal EnchantScrollDialogController W;
        internal readonly EnchantScrollBook Book = new();
        /// <summary>The items given to the server, which says at once what the scroll makes of them, or only when it is told to.</summary>
        internal readonly Queue<long> Given = new();
        internal bool Slow;
        /// <summary>Boxes about what no open window asked for.</summary>
        internal readonly List<MessageBoxData> Late = new();

        internal override void Fill()
        {
            Paper("EnchantScroll", "1");
            for (int i = 1; i <= 3; i++)
            {
                var it = Put(i, Item.Create(new ItemData { Id = 11300001, Type = 1, Subtype = 13, LevelLimit = 60 }, 4));
                it.Rarity = it.Record.Rarity = 4;
            }
            Spoil(Inv[3]);
            Book.Find = uid => Inv.GetValueOrDefault(uid)?.Record;
            Book.StoreItem = e => { var it = Inv[e.Uid].Clone(); it.Record = e; Inv[e.Uid] = it; };
            Book.Send = p =>
            {
                if (p is not EnchantScrollPutRequest put) { Sent.Add(Hex(p)); return; }
                Given.Enqueue(put.ItemUid);
                if (!Slow) Tell();
            };
            var results = new EnchantScrollResults(Book) { Model = Model, FindItem = Inv.GetValueOrDefault, Window = () => W is { IsClosed: false, CloseRuns: false } ? W : null, ShowData = Late.Add };
            results.NoticeText += Said.Add;
            Use();
        }
        internal void Use() => Book.Apply(new EnchantScrollMessage.Open(Scroll, 1, false, 10, 100, 50, 70, [13], [4], 0, 0));
        internal void Tell() => Book.Apply(new EnchantScrollMessage.Preview(Given.Dequeue(), 1, true, true, [new(0x1b, 120, 0)], []));
        internal override ItemScrollController Make(ItemScrollController.Held held) =>
            C = W = new EnchantScrollDialogController { TakeOver = held, Book = Book, FindItem = Inv.GetValueOrDefault, ShowData = Shown.Add };
        internal override void Done(long uid) => Book.Apply(new EnchantScrollMessage.Result(0, uid, Inv[uid].Record.Clone()));
        internal override void Refuse() => Book.Apply(new EnchantScrollMessage.Result(3, 0, null));
        internal override string Request(long uid) => Hex(new EnchantScrollEnchantRequest(Scroll, uid));
        internal override void Spoil(Item item) => item.Record.Enchant.Level = 10;
    }

    static readonly BoardLook[] Drawn = { BoardLook.Desktop, BoardLook.Phone };
    static readonly ScrollKind[] Kinds = { ScrollKind.Repack, ScrollKind.Socket, ScrollKind.Extract, ScrollKind.PetExtract, ScrollKind.Enchant, ScrollKind.Upgrade, ScrollKind.Remake, ScrollKind.PetTraining };
    /// <summary>The kinds the server can say no to.</summary>
    static readonly ScrollKind[] Refused = [.. Kinds.Where(static k => k != ScrollKind.PetTraining)];
    /// <summary>The kinds whose window ends with the answer.</summary>
    static readonly ScrollKind[] Ending = [.. Kinds.Where(static k => k is not (ScrollKind.Remake or ScrollKind.PetTraining))];
    /// <summary>The kinds whose answer names its item.</summary>
    static readonly ScrollKind[] Named = { ScrollKind.Repack, ScrollKind.Socket, ScrollKind.Extract, ScrollKind.PetExtract, ScrollKind.Enchant };

    static Rig New(ScrollKind kind) => kind switch
    {
        ScrollKind.Repack => new Packing(), ScrollKind.Socket => new Sockets(), ScrollKind.Extract => new Looks(), ScrollKind.PetExtract => new PetLooks(),
        ScrollKind.Enchant => new Enchanting(), ScrollKind.Upgrade => new Upgrading(), ScrollKind.Remake => new Rolling(), ScrollKind.PetTraining => new Training(),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    static string[] Once(Rig r) => new[] { r.Request(1) };

    [GameData]
    [Test]
    public void ADoublePressUsesOneScrollAndNoTimeGivesTheButtonBack([ValueSource(nameof(Kinds))] ScrollKind kind, [ValueSource(nameof(Drawn))] BoardLook look)
    {
        var r = New(kind).Start(look);
        r.Hand.Press();
        r.Hand.Run(1);
        Assert.That((r.Sent.Count, r.Shown.Count, r.Hand.Lit), Is.EqualTo((0, 0, false)), "nothing is in");
        r.Pick(1);
        r.Hand.Press(); r.Hand.Press();
        if (r.Asks)
        {
            Assert.That((r.Sent.Count, r.Shown.Count), Is.EqualTo((0, 1)), "one question");
            r.Hand.Run(1);
            r.Hand.Press();
            Assert.That(r.Shown, Has.Count.EqualTo(1), "nothing beside it");
            var box = r.Shown[0];
            r.Answer(0);
            box.Callback(0, box);
        }
        for (int i = 0; i < 5; i++) { r.Hand.Run(20); r.Press(); }
        Assert.That((r.Sent, r.Shown.Count, r.Hand.Lit), Is.EqualTo((Once(r), 0, false)));
    }

    [GameData]
    [Test]
    public void ANoSendsNothingAndTheNextPressAsksAgain([Values(ScrollKind.Extract, ScrollKind.PetExtract, ScrollKind.PetTraining)] ScrollKind kind, [ValueSource(nameof(Drawn))] BoardLook look)
    {
        var r = New(kind).Start(look);
        r.Pick(1);
        r.Hand.Press();
        r.Answer(1);
        r.Hand.Run(1);
        Assert.That((r.Sent.Count, r.Hand.Lit), Is.EqualTo((0, true)));
        r.Hand.Press();
        Assert.That(r.Shown, Has.Count.EqualTo(1));
        var old = r.Shown[0];
        r.C.Pick(2);
        Assert.That((r.In, r.Shown.Count), Is.EqualTo((2L, 0)), "the question was about the other item");
        old.Callback(0, old);
        Assert.That(r.Sent, Is.Empty);
        r.Hand.Run(1);
        r.Press();
        Assert.That(r.Sent, Is.EqualTo(new[] { r.Request(2) }));
    }

    /// <summary>Only the answer about the item that was asked for ends the wait, and it does so once.</summary>
    [GameData]
    [Test]
    public void TheAnswerForAnotherItemChangesNothing([ValueSource(nameof(Named))] ScrollKind kind, [ValueSource(nameof(Drawn))] BoardLook look)
    {
        var r = New(kind).Start(look);
        r.Done(1);
        r.Hand.Run(1);
        Assert.That((r.Leaving, r.Shown.Count), Is.EqualTo((false, 0)), "nothing was asked for here");
        r.Pick(1);
        r.Press();
        r.C.Pick(2);
        r.Done(2);
        r.Hand.Run(1);
        r.Press();
        Assert.That((r.Leaving, r.Shown.Count, r.In, r.Hand.Lit, r.Sent.Count), Is.EqualTo((false, 0, 1L, false, 1)));
        r.Done(1);
        if (r.TellsDone)
        {
            r.Hand.Run(1);
            Assert.That((r.Leaving, r.Shown.Count, r.Hand.Lit), Is.EqualTo((false, 1, false)), "the box says it is done, and nothing can be asked beside it");
            r.Done(1);
            r.C.BagChanged();
            Assert.That((r.Leaving, r.Shown.Count), Is.EqualTo((false, 1)), "a second answer");
            r.Answer(0);
        }
        Assert.That((r.Leaving, r.Sent.Count), Is.EqualTo((true, 1)));
        r.Done(1);
        Assert.That(r.Shown, Is.Empty);
    }

    [GameData]
    [Test]
    public void ARefusalSaysWhyAndGivesTheButtonBackOrEndsTheWindow([ValueSource(nameof(Refused))] ScrollKind kind, [ValueSource(nameof(Drawn))] BoardLook look)
    {
        var r = New(kind).Start(look);
        r.Pick(1);
        r.Press();
        r.Refuse();
        r.Hand.Run(1);
        Assert.That((r.Said.Count, r.Leaving), Is.EqualTo((1, !r.StaysRefused)));
        if (!r.StaysRefused) return;
        Assert.That((r.Hand.Lit, r.In), Is.EqualTo((true, 1L)));
        r.Press();
        Assert.That(r.Sent, Is.EqualTo(new[] { r.Request(1), r.Request(1) }), "once for each press");
    }

    /// <summary>What is sold, traded, locked or used up meanwhile is not used any more, nor is a question about it answered.</summary>
    [GameData]
    [Test]
    public void WhatIsGoneLeavesTheWindow([ValueSource(nameof(Kinds))] ScrollKind kind, [ValueSource(nameof(Drawn))] BoardLook look)
    {
        var r = New(kind).Start(look);
        r.Pick(1);
        if (r.Asks) r.Hand.Press();
        r.Inv.Remove(1);
        r.C.BagChanged();
        r.Hand.Run(1);
        Assert.That((r.In, r.Hand.Lit, r.Shown.Count), Is.EqualTo((0L, false, 0)), "gone");
        r.Pick(2);
        r.Spoil(r.Inv[2]);
        r.C.BagChanged();
        r.Hand.Run(1);
        r.Press();
        Assert.That((r.In, r.Hand.Lit, r.Sent.Count), Is.EqualTo((0L, false, 0)), "the scroll is not for it any more");
        r.Inv.Remove(Scroll);
        r.C.BagChanged();
        Assert.That(r.Leaving, Is.True, "the scroll is gone");
    }

    /// <summary>The item changed and the window has not heard of it yet.</summary>
    [GameData]
    [Test]
    public void ThePressLooksAtTheItemAsItIsNow([ValueSource(nameof(Kinds))] ScrollKind kind, [ValueSource(nameof(Drawn))] BoardLook look)
    {
        var r = New(kind).Start(look);
        r.Pick(1);
        r.Spoil(r.Inv[1]);
        r.Press();
        Assert.That((r.Sent.Count, r.Shown.Count, r.In), Is.EqualTo((0, 0, 0L)));
    }

    /// <summary>The server takes the scroll before it answers: the window waits all the same.</summary>
    [GameData]
    [Test]
    public void TheUsedScrollLeavesTheWindowOpenUntilTheAnswer([ValueSource(nameof(Kinds))] ScrollKind kind, [ValueSource(nameof(Drawn))] BoardLook look)
    {
        var r = New(kind).Start(look);
        r.Pick(1);
        r.Press();
        r.Inv.Remove(Scroll);
        r.C.BagChanged();
        r.Hand.Run(1);
        Assert.That((r.Leaving, r.In), Is.EqualTo((false, 1L)));
        Assert.That(r.Hand.State.Board.Title, Is.Not.Empty);
        if (!r.Refuses) return;
        r.Refuse();
        Assert.That(r.Leaving, Is.True, "refused, and without a scroll");
    }

    [Test]
    public void ALongTitleEndsBeforeTheCloseButton()
    {
        foreach (var plan in ScrollPlan.All)
        {
            var (left, width) = plan.TitleRoom(10, plan.Width - 20);
            Assert.That(left + width, Is.LessThan(plan.Close.X), plan.Kind.ToString());
            Assert.That(left + width / 2, Is.EqualTo(plan.Width / 2).Within(1e-6), plan.Kind + ": the middle stays");
            Assert.That(plan.IsTitle(ScrollPlan.TitleName, 0) && plan.IsTitle(null, plan.Close.Y), Is.True, plan.Kind + ": the extraction windows' title has no name");
            Assert.That(plan.IsTitle(null, plan.Close.Y + plan.Close.Height) || plan.IsTitle("m_desc", 0), Is.False, plan.Kind + ": other texts are no title");
            Assert.That(plan.TitleRoom(100, 200), Is.EqualTo((100d, 200d)), plan.Kind + ": a field beside the button stays as it is");
        }
    }

    /// <summary>Long texts push the button down, and the mouse has to reach it there.</summary>
    [GameData]
    [Test]
    public void TheButtonOfAGrownWindowTakesTheMouse([Values(0, 40)] double more)
    {
        var r = New(ScrollKind.Repack).Start(BoardLook.Desktop);
        r.Pick(1);
        var pc = r.Hand.Pc;
        pc.Window.Grow(ScrollPlan.FlowEnd + more);
        for (int i = 0; i < 60; i++) pc.Advance(1 / 60.0);
        var b = pc.Window.BoxOf(new(ItemScrollPart.Submit));
        var (x, y) = pc.Entity.LocalToGlobal(b.X + b.Width / 2, b.Y + b.Height - 8);
        Assert.That(y, Is.LessThan(pc.Player.StageH), "the button is on the stage");
        pc.Player.Click(x, y);
        Assert.That(r.Sent, Is.EqualTo(Once(r)));
    }

    /// <summary>A window can't get higher than the stage: its button would be out of reach. Its canvas makes the texts smaller then.</summary>
    [GameData]
    [Test]
    public void AWindowGrowsOnlyAsFarAsTheStageGoes([Values(ScrollKind.Repack, ScrollKind.Enchant)] ScrollKind kind)
    {
        var r = New(kind).Start(BoardLook.Desktop);
        r.Pick(1);
        var pc = r.Hand.Pc;
        pc.Window.GrowBy(5000);
        for (int i = 0; i < 60; i++) pc.Advance(1 / 60.0);
        Assert.That(pc.Window.Taller, Is.GreaterThan(0).And.EqualTo(pc.Window.Room));
        var b = pc.Window.BoxOf(new(ItemScrollPart.Submit));
        var (x, y) = pc.Entity.LocalToGlobal(b.X + b.Width / 2, b.Y + b.Height - 8);
        Assert.That(y, Is.LessThan(pc.Player.StageH), "the button is on the stage");
        pc.Player.Click(x, y);
        Assert.That(r.Sent, Is.EqualTo(Once(r)));
    }

    /// <summary>A window in the middle of the stage grows up and down and stays in the middle. One the player
    /// has moved keeps its top.</summary>
    [GameData]
    [Test]
    public void AWindowGrowsFromTheMiddle([Values] bool moved)
    {
        var r = New(ScrollKind.Repack).Start(BoardLook.Desktop);
        r.Pick(1);
        var pc = r.Hand.Pc;
        void Wait() { for (int i = 0; i < 60; i++) pc.Advance(1 / 60.0); }
        double Top() => pc.Entity.LocalToGlobal(0, 0).Y;
        double Middle() => pc.Entity.LocalToGlobal(0, (pc.Window.Plan.Height + pc.Window.Taller) / 2).Y;
        Wait();
        if (moved)
        {
            var (x, y) = pc.Entity.LocalToGlobal(60, 12);
            pc.Player.MouseMove(x, y); pc.Player.MouseButton(true);
            pc.Player.MouseMove(x + 40, y - 50); pc.Player.MouseButton(false);
            Wait();
        }
        else Assert.That(Middle(), Is.EqualTo(pc.Player.StageH / 2).Within(1.5), "it opens in the middle");
        double top = Top();
        pc.Window.GrowBy(30);
        Wait();
        Assert.That(pc.Window.Taller, Is.EqualTo(30).Within(1e-6));
        if (moved) Assert.That(Top(), Is.EqualTo(top).Within(0.01), "the top stays where the player put it");
        else Assert.That(Middle(), Is.EqualTo(pc.Player.StageH / 2).Within(1.5), "it is higher and in the middle");
    }

    sealed class MemoryFolder : ICharacterFolder
    {
        public readonly Dictionary<string, string> Files = new();
        public string Read(string file) => Files.GetValueOrDefault(file);
        public void Write(string file, string text) => Files[file] = text;
    }

    /// <summary>A window that was made higher stores the place it has with its own height, and so opens there again. Where the player has
    /// put it, it stores that place.</summary>
    [GameData]
    [Test]
    public void AWindowThatGrewOpensWhereItOpenedBefore([Values] bool moved)
    {
        var folder = new MemoryFolder();
        var r = New(ScrollKind.Repack);
        r.Folder = folder;
        r.Start(BoardLook.Desktop);
        ScrollWindowHost Pc() => r.Hand.Pc;
        void Wait() { for (int i = 0; i < 60; i++) Pc().Advance(1 / 60.0); }
        double Top() => Pc().Entity.LocalToGlobal(0, 0).Y;
        Wait();
        double top = Top();
        Pc().Window.GrowBy(30);
        Wait();
        Assert.That(Top(), Is.EqualTo(top - 15).Within(1));
        if (moved)
        {
            var (x, y) = Pc().Entity.LocalToGlobal(60, 12);
            Pc().Player.MouseMove(x, y); Pc().Player.MouseButton(true);
            Pc().Player.MouseMove(x + 40, y + 6); Pc().Player.MouseButton(false);
            Wait();
            top = Top();
        }
        for (int i = 0; i < 2; i++)
        {
            r.Switch(BoardLook.Desktop);
            Wait();
            Assert.That(folder.Files, Has.Count.EqualTo(1));
            Assert.That(Pc().Window.Taller, Is.Zero);
            Assert.That(Top(), Is.EqualTo(top).Within(1), "opened again");
            Pc().Window.GrowBy(moved ? 0 : 30);
            Wait();
        }
    }

    /// <summary>One that has the height of the whole stage for a while comes back to the middle.</summary>
    [GameData]
    [Test]
    public void AWindowAsHighAsTheStageComesBackToTheMiddle()
    {
        var pc = New(ScrollKind.Repack).Start(BoardLook.Desktop).Hand.Pc;
        void Wait() { for (int i = 0; i < 60; i++) pc.Advance(1 / 60.0); }
        double Top() => pc.Entity.LocalToGlobal(0, 0).Y;
        Wait();
        double top = Top();
        pc.Window.StageHigh = null;
        pc.Window.GrowBy(pc.Player.StageH);
        Wait();
        Assert.That(Top(), Is.Zero.Within(0.01), "its title bar stays on the stage");
        pc.Window.GrowBy(0);
        Wait();
        Assert.That(Top(), Is.EqualTo(top).Within(1));
    }

    /// <summary>The list of the types a scroll takes makes the window higher. The window stays so with an item in, when the list is not out.</summary>
    [GameData]
    [Test]
    public void TheEnchantWindowKeepsTheHeightOfItsList([ValueSource(nameof(Drawn))] BoardLook look)
    {
        var r = New(ScrollKind.Enchant).Start(look);
        string list = r.Hand.State.Board.TextOf(ScrollPlan.Enchant.Grows);
        Assert.That(list, Is.Not.Empty.And.EqualTo(r.Hand.State.Board.Longest));
        r.Pick(1);
        Assert.That((r.Hand.State.Board.TextOf(ScrollPlan.Enchant.Grows), r.Hand.State.Board.Longest), Is.EqualTo(("", list)));
    }

    [GameData]
    [Test]
    public void AnotherLookTakesOverTheItemAndTheAnswer([ValueSource(nameof(Ending))] ScrollKind kind, [ValueSource(nameof(Drawn))] BoardLook from, [Values] BoardLook to)
    {
        var r = New(kind).Start(from);
        r.Pick(1);
        r.Switch(to);
        Assert.That((r.In, r.Sent.Count), Is.EqualTo((1L, 0)));
        r.Switch(from);
        r.Press();
        r.Switch(to);
        Assert.That((r.C.InFlight, r.Sent), Is.EqualTo((true, Once(r))));
        r.C.Press();
        r.Switch(from);
        r.Hand.Run(3);
        r.Press();
        Assert.That((r.Sent, r.Hand.Lit), Is.EqualTo((Once(r), false)), "it waits for the first one's answer");
        r.Done(1);
        if (r.TellsDone)
        {
            r.Switch(to);
            Assert.That((r.C.Finished, r.Shown.Count), Is.EqualTo((true, 1)));
            r.Answer(0);
        }
        Assert.That(r.Leaving, Is.True);
    }

    [GameData]
    [Test]
    public void TheItemComesOutAgainButNotWhileItsAnswerIsOut([ValueSource(nameof(Kinds))] ScrollKind kind, [ValueSource(nameof(Drawn))] BoardLook look)
    {
        var r = New(kind).Start(look);
        void Out() { if (look == BoardLook.Phone) r.Pick(1); else r.Hand.Click(ItemScrollPart.Slot, right: true); }
        r.Pick(1);
        r.Hand.Run(1);
        Out();
        Assert.That(r.In, Is.Zero);
        r.Hand.Run(1);
        r.Pick(1);
        r.Press();
        r.Hand.Run(1);
        Out();
        Assert.That(r.In, Is.EqualTo(1));
    }

    [GameData]
    [Test]
    public void ThePhoneListsWhatTheScrollCanBeUsedOnAndNamesIt([ValueSource(nameof(Kinds))] ScrollKind kind)
    {
        var r = New(kind).Start(BoardLook.Phone);
        Assert.That(r.Hand.State.Board.Choices.Select(r.C.ItemAt), Is.EquivalentTo(new[] { 1L, 2L }));
        r.Pick(1);
        r.Hand.Run(1);
        Assert.That((r.C.Takes(r.Inv[2]), r.C.Takes(r.Inv[3])), Is.EqualTo((true, false)), "and so the bag's own window gives it");
        r.Model.ItemSlotSources = new ItemSlot.Sources { UsableState = _ => 2 };
        foreach (var slot in r.Hand.State.Board.Choices)
        {
            var members = new List<(string, object)>();
            Assert.That(r.C.SlotMembers(slot, members), Is.True);
            Assert.That(members.Select(m => m.Item1), Has.None.EqualTo("disable"), "what can be chosen is not dark, whoever can wear it");
        }
    }

    /// <summary>The list marks what is in the window, also when it comes in only with the server's answer.</summary>
    [GameData]
    [Test]
    public void ThePhonesListMarksWhatIsIn([ValueSource(nameof(Kinds))] ScrollKind kind, [Values] bool later)
    {
        var r = New(kind);
        if (later) Hold(r);
        r.Start(BoardLook.Phone);
        bool[] Marked()
        {
            r.Hand.Run(1);
            return [.. new[] { 1L, 2L }.Select(uid => r.Hand.Finger.Part(r.Hand.Page.Window.Items, "items " + Enumerable.Range(0, r.Hand.State.Board.Choices.Count).First(i => r.C.ItemAt(r.Hand.State.Board.Choices[i]) == uid)).Chosen)];
        }
        void Answer() { if (r is Enchanting { Given.Count: > 0 } e) e.Tell(); if (r is Upgrading { Given.Count: > 0 } u) u.Tell(); }
        Assert.That(Marked(), Is.EqualTo(new[] { false, false }));
        r.Pick(1);
        Marked();                                            // drawn while the answer is out
        Answer();
        Assert.That(Marked(), Is.EqualTo(new[] { true, false }));
        r.Pick(2);
        Marked();
        Answer();
        Assert.That(Marked(), Is.EqualTo(new[] { false, true }));
    }

    /// <summary>The bag's right click goes to a drawn window that can use the item, the one in front.</summary>
    [GameData]
    [Test]
    public void TheBagGivesAnItemToTheDrawnWindowInFrontThatTakesIt([ValueSource(nameof(Kinds))] ScrollKind kind)
    {
        Rig r = New(kind).Start(BoardLook.Desktop), movie = New(kind).Start(BoardLook.Movie), later = New(kind).Start(BoardLook.Desktop);
        ItemScrollController For(long uid, params ScrollDialogController[] open) => ItemScrollController.For(r.Inv[uid], open);
        Assert.That(For(1, null, movie.C), Is.Null, "the original's window takes what is dragged onto it");
        Assert.That((For(1, r.C, movie.C, later.C), For(1, later.C, r.C)), Is.EqualTo((later.C, later.C)));
        Assert.That(For(3, r.C), Is.Null, "it cannot be used on this one");
        later.C.Close();
        Assert.That(For(1, later.C, r.C), Is.SameAs(r.C));
        r.C.Give(1); r.C.Give(1);
        Assert.That(r.In, Is.EqualTo(1));
    }

    [GameData]
    [Test]
    public void ThePadAsksBeforeItSpends([Values(ScrollKind.Repack, ScrollKind.Socket, ScrollKind.Enchant, ScrollKind.Upgrade, ScrollKind.Remake)] ScrollKind kind)
    {
        var r = New(kind).Start(BoardLook.Desktop);
        r.Pick(1);
        r.Hand.PadAsksOnce(() => r.Sent.Count);
        Assert.That(r.Sent, Is.EqualTo(Once(r)));
    }

    /// <summary>The server says first what the scroll makes of an item: only what it says of the item given last is shown, and nothing can
    /// be asked for before that.</summary>
    [GameData]
    [Test]
    public void OnlyTheItemGivenLastComesIn([ValueSource(nameof(Drawn))] BoardLook look)
    {
        var r = new Enchanting { Slow = true };
        r.Start(look);
        r.Pick(1);
        r.Hand.Run(1); r.Press();
        Assert.That((r.In, r.Hand.Lit, r.Sent.Count), Is.EqualTo((0L, false, 0)), "nothing is known of it yet");
        r.C.Pick(2);
        r.Tell();
        Assert.That(r.In, Is.Zero, "the answer about the one before");
        r.Tell();
        Assert.That(r.In, Is.EqualTo(2));
        r.C.TakeOut(EnchantScrollDialogController.Slot);
        r.C.Pick(1); r.C.Pick(2);
        r.Given.Dequeue(); r.Refuse();
        r.Tell();
        Assert.That((r.Said.Count, r.In), Is.EqualTo((1, 2L)), "the first one was refused, the second one was not");
        r.C.Pick(1);
        r.C.TakeOut(EnchantScrollDialogController.Slot);
        r.Tell();
        Assert.That((r.In, r.Given.Count), Is.EqualTo((0L, 0)), "it was taken back before the answer");
        r.C.Pick(2);
        r.Switch(look == BoardLook.Phone ? BoardLook.Desktop : BoardLook.Phone);
        r.Tell();
        r.Hand.Run(1);
        Assert.That((r.In, r.Hand.Lit), Is.EqualTo((2L, true)), "another look waits for it as well");
    }

    /// <summary>What the scroll makes of an item is asked for again when the item is another than it was.</summary>
    [GameData]
    [Test]
    public void AnItemThatHasChangedIsLookedAtAgain([ValueSource(nameof(Drawn))] BoardLook look)
    {
        var r = new Enchanting();
        r.Start(look);
        r.Pick(1);
        r.Slow = true;
        var raised = r.Inv[1].Record.Clone();
        raised.Enchant.Level = 4;
        r.Book.StoreItem(raised);
        r.Hand.Run(1); r.Press();
        Assert.That((r.Sent.Count, r.Given.Count), Is.EqualTo((0, 1)));
        r.Press(); r.C.BagChanged();
        Assert.That((r.Sent.Count, r.Given.Count), Is.EqualTo((0, 1)), "once");
        r.Tell();
        Assert.That(r.Hand.State.Board.TextOf("m_itemName"), Does.Contain("+4"));
        r.Hand.Run(1); r.Press();
        Assert.That(r.Sent, Is.EqualTo(Once(r)));
    }

    /// <summary>A charge of an older kind is given back first: asked once, and not any more when the window has gone.</summary>
    [GameData]
    [Test]
    public void AnOldChargeIsAskedAboutOnce([ValueSource(nameof(Drawn))] BoardLook look)
    {
        var r = new Enchanting();
        r.Start(look);
        (r.Inv[1].Record.Enchant.Charge, r.Inv[1].Record.Enchant.Version) = (5, ItemEnchantBook.ChargeVersion - 1);
        r.C.Pick(1); r.C.Pick(1);
        Assert.That((r.Shown.Count, r.Sent.Count), Is.EqualTo((1, 0)));
        r.Answer(1);
        r.C.Pick(1);
        r.Answer(0);
        Assert.That(r.Sent, Is.EqualTo(new[] { Hex(new ItemEnchantRefundRequest(1)) }));
        r.C.Pick(1);
        r.C.Close();
        Assert.That(r.Shown, Is.Empty);
    }

    /// <summary>The box of a scroll that is done closes its own window only.</summary>
    [GameData]
    [Test]
    public void TheBoxOfTheScrollBeforeDoesNotCloseTheNextOne([ValueSource(nameof(Drawn))] BoardLook look)
    {
        var r = new Enchanting();
        r.Start(look);
        r.Pick(1);
        r.Press();
        r.Done(1);
        r.Use();
        Assert.That((r.C.Finished, r.C.InFlight, r.In), Is.EqualTo((false, false, 0L)));
        r.Answer(0);
        Assert.That(r.Leaving, Is.False, "another scroll was used under the box");
        r.Done(2);
        r.Late[^1].Callback(0, r.Late[^1]);
        Assert.That((r.Leaving, r.Book.ScrollUid), Is.EqualTo((false, Scroll)), "a box of a window that is gone");
    }

    /// <summary>An item with fewer sockets than the scroll opens: it is said first, and the answer holds only for the sockets it was asked about.</summary>
    [GameData]
    [Test]
    public void TooFewSocketsAreAskedAboutOnce([ValueSource(nameof(Drawn))] BoardLook look)
    {
        var r = new Sockets { Opens = 4 };
        r.Start(look);
        r.Pick(1);
        r.Hand.Press(); r.Hand.Press();
        Assert.That((r.Sent.Count, r.Shown.Count), Is.EqualTo((0, 1)));
        var changed = r.Inv[1].Clone();
        changed.Record = changed.Record.Clone();
        changed.Record.Socket = new ItemSocket { MaxSlot = 2 };
        r.Inv[1] = changed;
        r.C.BagChanged();
        Assert.That((r.Shown.Count, r.In), Is.EqualTo((0, 1L)), "its sockets are others now");
        r.Hand.Run(1);
        r.Hand.Press();
        r.Answer(0);
        Assert.That(r.Sent, Is.EqualTo(Once(r)));
    }

    [GameData]
    [Test]
    public void EveryPartOfThePhonesPageFitsAndARestingWindowIsNotRun([ValueSource(nameof(Kinds))] ScrollKind kind, [Values(0, 1, 2)] int screen, [Values(1, 1.5)] double text)
    {
        var r = New(kind).Start(BoardLook.Phone, BoardHand.Screens[screen], text);
        foreach (string when in new[] { "empty", "item", "waiting" })
        {
            if (when == "item") r.Pick(1);
            if (when == "waiting") r.Press();
            r.Hand.Run(2);
            r.Hand.Finger.PartsFit(when);
            Assert.That(r.Hand.Counting, Is.False, when);
        }
    }

    /// <summary>What is left over of the room of whole lines stands under them: the text beside the bag begins at one height, with a price or a count below it or not.</summary>
    [GameData]
    [Test]
    public void ThePhonesTextBeginsAtTheTopOfItsArea([ValueSource(nameof(Kinds))] ScrollKind kind, [Values(0, 1, 2)] int screen, [Values(1, 1.5)] double text)
    {
        var r = New(kind).Start(BoardLook.Phone, BoardHand.Screens[screen], text);
        r.Pick(1);
        r.Hand.Run(2);
        var area = r.Hand.Page.Window.Materials;
        int top = area.Parts.Where(static p => p.Name.StartsWith("material") || p.Name.StartsWith("beside")).Select(static p => p.Box.Bottom).DefaultIfEmpty(area.Box.Y).Max();
        Assert.That(area.List.View.Y - top, Is.InRange(0, 2 * r.Hand.Page.Window.M.Gap));
    }

    /// <summary>With the button held the movie still explains every part the mouse comes to; only the pressed part loses its tooltip.</summary>
    [GameData]
    [Test]
    public void TheTooltipsWithAHeldButtonAreTheMovies([ValueSource(nameof(Kinds))] ScrollKind kind)
    {
        Rig movie = New(kind).Start(BoardLook.Movie), native = New(kind).Start(BoardLook.Desktop);
        foreach (var r in new[] { movie, native }) r.C.Pick(1);
        HeldTooltips.AreTheMovies(movie.C.Host, native.C.Host, native.Hand.Pc, 700, 760);
    }
}

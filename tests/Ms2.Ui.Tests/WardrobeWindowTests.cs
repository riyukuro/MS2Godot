using Ms2.Formats.Options;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The wardrobe of saved looks, as the engine draws it and as a phone's page, over its real controller.</summary>
[DataFixture, NonParallelizable]
public class WardrobeWindowTests
{
    static readonly PhoneScreen[] Screens = [new(3120, 1440, 512, 145), new(2400, 1080, 393, 100), new(1280, 720, 267, 60)];
    const int Right = 5, Left = 4, Top = 8, Trousers = 9, Gloves = 10;

    sealed class Rig
    {
        public readonly ClosetDialogController C;
        public readonly ProgressHand Hand;
        public readonly UiModel Model = ProgressData.Of.Model(50);
        public readonly List<IOutPacket> Sent = [];
        public readonly List<MessageBoxData> Boxes = [];
        public readonly List<string> Notices = [];
        public readonly Dictionary<long, Item> Held = [];
        public ClosetView View;
        public string Typed = "";
        public bool Fights;
        public int WornPieces = 3;
        public bool Keyboard = true;
        long uid;

        public Rig(bool phone, PhoneScreen? screen = null, double text = 1, int looks = 3)
        {
            var store = new ClosetTabStore { Limit = Model.Tables.MaxClosetMaxCount };
            C = new() { Store = store, Send = Sent.Add, ShowBox = Boxes.Add, Notice = Notices.Add, FindOwnedItem = u => Held.GetValueOrDefault(u), WornCount = _ => WornPieces, InBattle = () => Fights, InputText = _ => Typed, KeyName = id => Model.Keys?.GetActionKeyName(id, KeyTable.PromptPriority) ?? "" };
            if (looks > 0) store.Receive(new WardrobeTab(0, 0, 0, "Hunting", [Piece(Top, static d => d.EquipSubtype != 0x16), Piece(Gloves, static _ => true)]));
            if (looks > 1) store.Receive(new WardrobeTab(1, 1, 0, "Party", []));
            if (looks > 2) store.Receive(new WardrobeTab(2, 0, 0, "Boss", [Piece(Right, Pair), Piece(Top, static d => d.EquipSubtype == 0x16)]));
            Hand = new(C, Model, phone, () => { var v = Take(); var h = new ClosetWindowHost(C, v, Gone); return (h, h.Window); },
                kit => { var page = new PhoneClosetWindow(kit, Take()) { HasKeys = () => Keyboard }; return (page, new PhoneProgressHost(C, page, Gone)); }, screen, text);
            Hand.Run(0.2);
            Sent.Clear();
        }
        ClosetView Take() => C.Native = View = new();
        void Gone() => C.Native = null;
        public bool Phone => Hand.Page != null;
        bool Pair(ItemData d) => WornEquipment.IsTwoHanded(d, Model.Tables.ItemModels);

        public WardrobeSlot Piece(int slot, Func<ItemData, bool> where, bool held = true)
        {
            var d = Model.Tables.ItemNameIds().Order().Select(Model.Tables.Items.Get).FirstOrDefault(d => d?.IconPath?.Length > 0 && Model.Tables.ItemModels.ForItem(d)?.FirstSlotType == slot && where(d));
            Assert.That(d, Is.Not.Null, "the data has a piece for place " + slot);
            uid++;
            if (held) Held[uid] = Item.Create(Model.Tables.Items, d.Id, 2);
            return new(uid, d.Id, slot - 1, 2);
        }

        /// <summary>The first look comes again from the server, with these pieces.</summary>
        public void Save(params WardrobeSlot[] pieces) => C.OnWardrobe(new WardrobeMessage(5, new WardrobeTab(0, 0, 0, "Hunting", pieces)));
        public ItemInfoSlot At(int slot) => View[ClosetDialogController.GroupOf(slot)];
        public string[] Marks(int slot)
        {
            var into = new List<(string Name, object Value)>();
            Assert.That(View.Members(At(slot), into), Is.True);
            return into.Where(m => m.Name is "disable" or "grayColor").Select(m => m.Name).ToArray();
        }
        public IDictionary<string, object> Tip(int slot) => View.SlotTip(ClosetDialogController.GroupOf(slot));

        public void Look(int i) { if (Phone) Hand.Tap("look " + i); else Hand.Click(ClosetSpot.Tab, i); }
        public void Kind(int i) { if (Phone) { Hand.Tap("kind " + i); return; } Hand.Click(ClosetSpot.Layer); Hand.Click(ClosetSpot.LayerRow, i); }
        public void Add() { if (Phone) Hand.Tap("add"); else Hand.Click(ClosetSpot.Add); }
        /// <summary>On a phone a second tap comes no sooner than a finger taps twice on purpose.</summary>
        public void Key() { if (Phone) { Hand.Run(0.5); Hand.Tap("key"); } else Hand.Click(ClosetSpot.Key); }
        public void Save() { if (Phone) Hand.Tap("save"); else Hand.Click(ClosetSpot.Save); }
        public void Clear() { if (Phone) Hand.Tap("clear"); else Hand.Click(ClosetSpot.Clear); }
        public void PutOn() { if (Phone) Hand.Tap("puton"); else Hand.Click(ClosetSpot.PutOn); }
        public void Rename(int i)
        {
            if (Phone) { if (View.Current != i) Look(i); Hand.Tap("rename"); return; }
            var p = Hand.Pc.PlaceOf(new((int)ClosetSpot.Tab, i)).Value;
            var (x, y) = (p.X + p.Width / 2, p.Y + p.Height / 2);
            Hand.Pc.RightDown(x, y);
            Hand.Pc.RightUp(x, y);
            Hand.Click(ClosetSpot.Rename);
        }
        public void Answer(int button) { var b = Boxes[^1]; Boxes.Clear(); b.Callback(button, b); }
        public bool Can(string name, ClosetSpot spot) => Phone ? Hand.Part(name).Tap != null && !Hand.Part(name).Off : Hand.Lit(spot);
    }

    // ---- what a saved look shows

    [Test, GameData]
    public void APieceThatIsGoneStaysGreyAndTheRestIsPutOn([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Save(r.Piece(Top, static d => d.EquipSubtype != 0x16), r.Piece(Gloves, static _ => true, held: false));
        Assert.That((r.At(Top) != null, r.At(Gloves) != null), Is.EqualTo((true, true)), "what is gone still shows what it was");
        Assert.That((r.Marks(Top).Length, string.Join(",", r.Marks(Gloves))), Is.EqualTo((0, "disable")));
        Assert.That((r.Tip(Top).ContainsKey("textBgArr"), r.Tip(Gloves).ContainsKey("textBgArr")), Is.EqualTo((false, true)), "its tooltip says so");
        r.PutOn();
        Assert.That(r.Sent, Is.EqualTo(new IOutPacket[] { WardrobeRequest.ApplyTab(0, 0) }));
        r.Hand.Close();
    }

    [Test, GameData]
    public void APieceThatRunsOutGoesGreyWhileTheWindowIsOpen([Values] bool phone)
    {
        var r = new Rig(phone);
        var coat = r.Piece(Top, static d => d.EquipSubtype != 0x16);
        r.Save(coat);
        Assert.That(r.Marks(Top), Is.Empty);
        // past its time it is still in the bag, and its tooltip tells
        r.Held[coat.Uid].ExpiryTime = 1;
        r.C.InvalidateItem(coat.Uid);
        r.C.Process(10_000);
        Assert.That((r.View[ClosetDialogController.GroupOf(Top)].Item.ExpiryTime, r.View.IsOwned(ClosetDialogController.GroupOf(Top)), r.Tip(Top) != null), Is.EqualTo((1L, true, true)));
        // then the server takes it away
        r.Held.Remove(coat.Uid);
        r.C.InvalidateItem(coat.Uid);
        r.C.Process(20_000);
        Assert.That(r.Marks(Top), Is.EqualTo(new[] { "disable" }));
        r.Hand.Close();
    }

    [Test, GameData]
    public void APieceOfAnotherJobIsShownAndTheServerDecides([Values] bool phone)
    {
        var r = new Rig(phone);
        int job = PlayerState.JobGroupOfSubJob(r.Model.Player.SubJob);
        r.Save(r.Piece(Gloves, d => d.JobLimit.Count > 0 && !d.IsJobAllowed(job)));
        Assert.That((r.At(Gloves) != null, r.Tip(Gloves) != null), Is.EqualTo((true, true)));
        r.PutOn();
        Assert.That(r.Sent, Has.Count.EqualTo(1), "one request for the whole look");
        r.Hand.Close();
    }

    [Test, GameData]
    public void AWeaponForBothHandsAndASuitStandInTwoPlaces([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Look(2);
        Assert.That((r.At(Left)?.Item, r.At(Trousers)?.Item), Is.EqualTo((r.At(Right).Item, r.At(Top).Item)));
        Assert.That(string.Join(",", r.Marks(Right).Concat(r.Marks(Top)).Append("|").Concat(r.Marks(Left)).Concat(r.Marks(Trousers))), Is.EqualTo("|,grayColor,grayColor"));
        r.Hand.Close();
    }

    [Test, GameData]
    public void APieceTheGameNoLongerHasLeavesItsPlaceEmpty([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Save(new WardrobeSlot(77, int.MaxValue, Top - 1, 1), new WardrobeSlot(78, r.Piece(Gloves, static _ => true).ItemId, 200, 1));
        Assert.That(Enumerable.Range(0, ClosetView.Count).All(g => r.View[g] == null), Is.True);
        r.Hand.Run(0.5);
        r.Hand.Close();
    }

    // ---- the looks

    [Test, GameData]
    public void TheLooksAreLookedThroughWithoutPuttingThemOn([Values] bool phone)
    {
        var r = new Rig(phone);
        Assert.That((r.View.Current, r.View.Tabs.Count, r.View.Layer, r.View.CanLayer), Is.EqualTo((0, 3, 0, false)));
        r.Look(1);
        Assert.That((r.View.Current, r.View.CanLayer, r.View.CanClear, r.View.Layer), Is.EqualTo((1, true, false, 1)));
        Assert.That(r.Can("clear", ClosetSpot.Clear), Is.False);
        r.Look(2);
        r.Hand.Switch(!phone, r.C.ShowAgain);
        Assert.That((r.View.Current, r.View.Tabs.Count, r.At(Right) != null), Is.EqualTo((2, 3, true)), "the other form stays at the look");
        Assert.That(r.Sent, Is.Empty);
        r.Hand.Close();
    }

    [Test, GameData]
    public void TheKindOfClothesIsChosenWhileTheLookIsEmpty([Values] bool phone)
    {
        var r = new Rig(phone);
        r.View.PickLayer(1);
        Assert.That(r.View.Layer, Is.Zero, "a saved look keeps its kind");
        r.Look(1);
        r.Kind(0);
        Assert.That(r.View.Layer, Is.Zero);
        r.Save();
        Assert.That(r.Sent, Is.EqualTo(new IOutPacket[] { WardrobeRequest.SaveTab(1, 0) }));
        r.Hand.Close();
    }

    [Test, GameData]
    public void SavingOverALookAndEmptyingItAskFirst([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Save();
        Assert.That((r.Sent.Count, r.Boxes.Count), Is.EqualTo((0, 1)));
        r.Answer(1);
        Assert.That(r.Sent, Is.Empty);
        r.Clear();
        r.Answer(1);
        Assert.That(r.Sent, Is.Empty);
        r.Save();
        r.Answer(0);
        r.Clear();
        r.Answer(0);
        Assert.That(r.Sent, Is.EqualTo(new IOutPacket[] { WardrobeRequest.SaveTab(0, 0), WardrobeRequest.ClearTab(0) }));
        r.WornPieces = 0;
        r.Save();
        Assert.That((r.Sent.Count, r.Boxes.Count), Is.EqualTo((2, 1)), "with nothing on there is nothing to save");
        r.Hand.Close();
    }

    [Test, GameData]
    public void AnEmptyLookAndAFightPutNothingOn([Values] bool phone)
    {
        var r = new Rig(phone) { Fights = true };
        r.PutOn();
        Assert.That((r.Sent.Count, r.Notices.Count), Is.EqualTo((0, 1)));
        r.Fights = false;
        r.Look(1);
        r.PutOn();
        Assert.That((r.Sent.Count, r.Boxes.Count), Is.EqualTo((0, 1)));
        r.Hand.Close();
    }

    [Test, GameData]
    public void ALookIsAddedAndNamed([Values] bool phone)
    {
        var r = new Rig(phone, looks: 1);
        r.Typed = "Beach";
        r.Add();
        Assert.That(r.Sent, Is.Empty, "its name is asked first");
        r.Answer(0);
        Assert.That((r.View.Current, string.Join(",", r.View.Tabs)), Is.EqualTo((1, "Hunting,Beach")));
        Assert.That(r.Sent, Is.EqualTo(new IOutPacket[] { WardrobeRequest.RenameTab(1, "Beach") }));
        r.Typed = "Forest";
        r.Rename(0);
        r.Answer(0);
        Assert.That(r.View.Tabs, Is.EqualTo(new[] { "Forest", "Beach" }));
        Assert.That(r.Sent[^1], Is.EqualTo(WardrobeRequest.RenameTab(0, "Forest")));
        while (r.View.CanAdd) { r.Add(); r.Answer(0); }
        Assert.That(r.View.Tabs, Has.Count.EqualTo(r.C.MaxTabs));
        Assert.That(phone ? r.Hand.Has("add") : r.Hand.Pc.PlaceOf(new((int)ClosetSpot.Add, 0)) != null, Is.False);
        r.Hand.Close();
    }

    // ---- the key

    [GameData]
    [Test]
    public void APhoneShowsTheKeyOnlyWithAKeyboard([Values] bool keyboard)
    {
        var r = new Rig(true) { Keyboard = keyboard };
        r.Look(1);
        r.Hand.Run(0.5);
        Assert.That(((PhoneClosetWindow)r.Hand.Page).Tabs.List.Parts.Exists(p => p.Name == "key"), Is.EqualTo(keyboard));
    }

    [Test, GameData]
    public void ALookTakesAKey([Values] bool phone)
    {
        var r = new Rig(phone);
        var keys = KeysOf(r);
        int free = Enumerable.Range(2, 0xce).First(k => KeyTable.IsKeyRebindable(k) && keys.TryGetBinding(k, out var b) && b.Code == 0);
        r.Key();
        Assert.That((r.View.Asking, r.C.WaitingForKey), Is.EqualTo((true, true)));
        r.Look(1);
        Assert.That((r.View.Asking, r.C.WaitingForKey, r.View.Current), Is.EqualTo((false, false, 1)), "a press elsewhere ends it");
        r.Key();
        Assert.That(r.C.OnKeyInput(1), Is.True);
        Assert.That((r.View.Asking, r.Sent.Count, r.Boxes.Count), Is.EqualTo((false, 0, 1)), "a key that cannot be taken is refused");
        r.Key();
        Assert.That(r.C.OnKeyInput(free), Is.True);
        Assert.That((r.View.Asking, r.View.KeyName.Length > 0), Is.EqualTo((false, true)));
        Assert.That(r.Sent, Is.EqualTo(new IOutPacket[] { WardrobeRequest.SetKeyId(1, ClosetDialogController.FirstKeyId) }));
        r.Key();
        r.C.Close();
        r.Hand.Close();
        Assert.That(r.C.OnKeyInput(free), Is.False, "a closed wardrobe takes no key");
    }

    static KeyTable KeysOf(Rig r)
    {
        var keys = r.Model.Keys = new KeyTable(ProgressData.Of.Packs, "en");
        keys.LoadDefaultKeys();
        keys.ClosetTabName = r.C.Store.NameOf;
        return keys;
    }

    [Test, GameData]
    public void TheNextLookByPadTakesNoKeyThatWasAskedForTheLastOne()
    {
        var r = new Rig(false);
        var keys = KeysOf(r);
        int free = Enumerable.Range(2, 0xce).First(k => KeyTable.IsKeyRebindable(k) && keys.TryGetBinding(k, out var b) && b.Code == 0);
        r.Key();
        Assert.That(r.Hand.Pc.StepTab(1), Is.True);
        Assert.That((r.View.Current, r.View.Asking, r.C.WaitingForKey), Is.EqualTo((1, false, false)));
        Assert.That((r.C.OnKeyInput(free), r.Sent.Count), Is.EqualTo((false, 0)), "the key does what it does in the game");
        r.Hand.Close();
    }

    [Test, GameData]
    public void AQuestionAboutAKeyLeavesTheFieldOfTheNextLookFree()
    {
        var r = new Rig(false);
        var keys = KeysOf(r);
        int taken = Enumerable.Range(2, 0xce).First(k => KeyTable.IsKeyRebindable(k) && keys.TryGetBinding(k, out var b) && b.Code != 0
            && !keys.IsKeyUnassigned(k) && !keys.IsListedInCategory12(keys.GetKeyAction(k)));
        r.Key();
        Assert.That((r.C.OnKeyInput(taken), r.View.Asking, r.C.WaitingForKey), Is.EqualTo((true, true, false)), "the key is another action's: it is asked first");
        Assert.That(r.Hand.Pc.StepTab(1), Is.True);
        Assert.That((r.View.Current, r.View.Asking), Is.EqualTo((1, false)));
        r.Key();
        Assert.That((r.View.Asking, r.C.WaitingForKey), Is.EqualTo((true, true)), "one press asks for the key of this look");
        r.Hand.Close();
    }

    [Test, GameData]
    public void ALookThatComesFromTheServerLeavesTheKeyFieldWaiting([Values] bool phone)
    {
        var r = new Rig(phone);
        KeysOf(r);
        r.Key();
        r.Save(r.Piece(Top, static d => d.EquipSubtype != 0x16));
        Assert.That((r.View.Asking, r.C.WaitingForKey), Is.EqualTo((true, true)), "what is shown is what the next key does");
        r.View.LeaveKey();
        Assert.That((r.View.Asking, r.C.WaitingForKey), Is.EqualTo((false, false)));
        r.Hand.Close();
    }

    // ---- all sizes

    [Test, GameData]
    public void AGamepadReachesAll() => new Rig(false).Hand.PadReachesAll();

    [Test, GameData]
    public void AtRestItCostsNothing([Values] bool phone) => new Rig(phone).Hand.RestsForNothing();

    [Test, GameData]
    public void ThePartsFit([ValueSource(nameof(Screens))] PhoneScreen screen, [Values(1, 1.5, 2)] double text)
    {
        var r = new Rig(true, screen, text);
        r.Hand.PartsFit("a saved look");
        r.Look(1);
        r.Hand.PartsFit("an empty look");
        r.Look(2);
        r.Hand.PartsFit("a look with a suit");
        r.Hand.Close();
    }
}

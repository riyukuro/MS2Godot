using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Pad;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The pet window as the engine draws it for a mouse and as the page of a phone, over the real controller and the game's
/// tables (needs MS2_DATA).</summary>
[DataFixture]
public class PetSystemWindowTests
{
    static readonly BoardLook[] Looks = { BoardLook.Desktop, BoardLook.Phone };
    static readonly PhoneScreen[] Screens = { PhonePartsTests.Phone, new(2400, 1080, 400, Left: 110), new(1280, 720, 267, Left: 60), new(1280, 720, 320) };

    const long PetUid = 7, OtherUid = 8, ExpUid = 9, ThirdUid = 10, BagItem = 21;
    /// <summary>How long a request waits for its answer.</summary>
    const double GivenUp = 5;

    sealed class Rig
    {
        public readonly PetSystemDialogController C;
        public readonly UiModel Model = ProgressData.Of.Model(50);
        public readonly PetInventory Bag = new();
        public readonly List<IOutPacket> Sent = new();
        public readonly List<MessageBoxData> Boxes = new();
        public readonly List<string> Notices = new(), Sounds = new(), Errors = new();
        public readonly SortedDictionary<long, Item> Items = new();
        public readonly ProgressHand Hand;
        public long Summon = PetUid;
        public string Typed = "";
        public readonly int Max;
        readonly PetData row;
        long ms = 1000;

        public Rig(BoardLook look, string page = null, PhoneScreen? on = null, double size = 1, int exp = 5, Action<Rig> before = null)
        {
            foreach (int f in new[] { 0x8d, PetEvolutionPage.Feature, PetRemakeOptionPage.Feature }) Model.Features.Add(f);
            var t = Model.Tables;
            Max = (int)t.PetMaxLevel;
            row = t.Pets.Ids.Select(t.Pets.Find).FirstOrDefault(p => p.Type == 1 && t.Items.Get((int)p.GetItemId()) is { IsPetItem: true, Rank: 0 } d && d.PetId == p.Id);
            if (row == null) Assert.Ignore("no battle pet item in this data");
            bool evolves = page == PetEvolutionPage.Frame, talents = page == PetRemakeOptionPage.Frame;
            foreach (long uid in new[] { PetUid, OtherUid, ThirdUid }) MakePet(uid, evolves ? Max : 3, talents ? 3 : 1, talents);
            var food = Enumerable.Range(30000000, 100000).Select(t.Items.Get).FirstOrDefault(d => d is { IsPetExp: true } && d.FunctionArgs.Count > 0 && d.FunctionArgInt(0, 0) > 0);
            if (food == null) Assert.Ignore("no item for a pet's experience in this data");
            var it = Item.Create(food, 1);
            (it.Uid, it.Count) = (ExpUid, (uint)exp);
            it.Record = new EquipItem { Id = food.Id, Uid = ExpUid, Amount = exp };
            Items[ExpUid] = it;
            Bag.ResetSlots(28);
            Bag.AddItem(new EquipItem { Id = food.Id, Uid = BagItem, Amount = 1, Rarity = 1, InventorySlot = 2 });

            C = new PetSystemDialogController
            {
                Pet = () => Items.GetValueOrDefault(Summon),
                Info = () => Summon != 0 ? new PetIdentity("pet", 40, 0, 3, 1, 1) : null,
                Send = p => { Sent.Add(p); return true; },
                ShowBox = Boxes.Add,
                NextBox = () => { },
                InputText = _ => Typed,
                UpdateBoxError = Errors.Add,
                Checker = BanTextChecker.FromPacks(ProgressData.Of.Packs, "en"),
                TabItems = tab => tab == PetComposePage.PetTab ? Items.Values.Where(i => i.Data.IsPetItem).ToList()
                    : tab == PetComposePage.MiscTab ? Items.Values.Where(i => !i.Data.IsPetItem).ToList() : [],
                FindItem = uid => Items.GetValueOrDefault(uid),
                TabSlotCount = _ => 48,
                SummonUid = () => Summon,
                PetBag = () => Bag,
                ServerTime = () => 1000,
                Notice = Notices.Add,
                NoticeText = Notices.Add,
                SystemSound = Sounds.Add,
                Meso = () => 1_000_000,
                DebugMode = () => true,                 // the talents need no items
            };
            C.asked.Now = () => ms;
            before?.Invoke(this);
            Hand = new ProgressHand(C, Model, look == BoardLook.Phone,
                () => { var h = new PetSystemWindowHost(C); h.Window.Clock = () => ms; return (h, h.Window); },
                kit => { var p = new PhonePetWindow(kit); C.Native = p.View; return (p, new PhoneProgressHost(C, p, () => { if (C.Native == p.View) C.Native = null; })); },
                on, size);
            if (page != null) Show(page);
        }

        public Item MakePet(long uid, int level, int rarity = 1, bool options = false)
        {
            int id = (int)row.GetItemId();
            var it = Item.Create(Model.Tables.Items, id, rarity);
            it.Uid = uid;
            it.Record = new EquipItem { Id = id, Uid = uid, PetLevel = level, PetName = "pet", Rarity = rarity, RemakeCount = 2 };
            if (options) (it.Record.Options.Special[2][0x18], it.Record.Options.Special[2][0x19]) = (10, 20);
            return Items[uid] = it;
        }

        /// <summary>The item leaves the bag for another reason.</summary>
        public void Lose(long uid) { var gone = Items[uid]; Items.Remove(uid); C.OnItemRemoved(gone); }

        public PetSystemView View => C.Native;
        public bool Phone => Hand.Page != null;

        public void Run(double seconds) { ms += (long)(seconds * 1000); Hand.Run(seconds); C.Update(); }

        /// <summary>The page of that name by its tab.</summary>
        public void Show(string page)
        {
            int at = View.Tabs.ToList().FindIndex(t => t.Name == page);
            if (at < 0) Assert.Ignore(page + " is not in this data");
            if (View.Page != page) Do(PetSpot.Tab, at);
            Assert.That(View.Page, Is.EqualTo(page));
        }

        static string NameOf(PetSpot spot, int i) => spot switch
        {
            PetSpot.Tab => "page " + i, PetSpot.Card => "card " + i, PetSpot.Food => "food " + i, PetSpot.Put => "put " + i,
            PetSpot.Lock => "lock " + i, PetSpot.Choice => "choice " + i, PetSpot.Submit => "submit", PetSpot.Rename => "rename", PetSpot.Cell => "item " + i,
            _ => throw new ArgumentOutOfRangeException(nameof(spot)),
        };

        /// <summary>A press on what the player sees; more than one follow at once.</summary>
        public void Do(PetSpot spot, int index = 0, int times = 1)
        {
            Run(0.5);
            if (Phone && spot is PetSpot.Card or PetSpot.Food or PetSpot.Cell && Hand.Page is PhonePetWindow p)
            {
                bool second = spot != PetSpot.Card;
                if (p.Second != second && Hand.Has("list 0")) { Hand.Tap(second ? "list 1" : "list 0"); Run(0.5); }
            }
            for (int i = 0; i < times; i++) if (Phone) Hand.Tap(NameOf(spot, index)); else Hand.Click(spot, index);
        }

        static int At(IReadOnlyList<PetCell> cells, long uid)
        {
            int i = cells.ToList().FindIndex(c => c.Slot?.Item?.Uid == uid);
            Assert.That(i, Is.GreaterThanOrEqualTo(0), $"item {uid} is offered");
            return i;
        }
        public static bool Offers(IReadOnlyList<PetCell> cells, long uid) => cells.Any(c => c.Slot?.Item?.Uid == uid);
        public static int Filled(IReadOnlyList<PetCell> cells) => cells.Count(c => c.Slot != null);

        public void Card(long uid) => Do(PetSpot.Card, At(View.Page == PetRemakeOptionPage.Frame ? View.Remake.Cards : View.Work.Cards, uid));
        public void Food(long uid, int times = 1) { for (int i = 0; i < times; i++) Do(PetSpot.Food, At(View.Work.Food, uid)); }
        public void Submit(int times = 1) => Do(PetSpot.Submit, 0, times);
        public bool Lit => Phone ? Hand.Has("submit") && !Hand.Part("submit").Off : Hand.Lit(PetSpot.Submit);
        public void Answer(int button, MessageBoxData box = null) { box ??= Boxes[^1]; box.Callback(button, box); }
        public int Count<T>() => Sent.Count(p => p is T);
    }

    [GameData]
    [Test]
    public void TheLocksStandBesideTheLinesOfLargerTexts()
    {
        var w = new PetSystemWindowHost(new Rig(BoardLook.Desktop, PetRemakeOptionPage.Frame).C).Window;
        Assert.That(w.LockTop(2), Is.EqualTo(PetSystemWindow.LockY[2]), "the movie's own places");
        w.TalentsDrawn(440, 26);
        Assert.That(w.LockTop(2) + PetSystemWindow.LockSize / 2, Is.EqualTo(440 + 2 * 26).Within(1e-9));
        w.TalentsDrawn(440, 0);
        Assert.That(w.LockTop(2), Is.EqualTo(PetSystemWindow.LockY[2]), "back at the usual size");
    }

    // ---- the fusion

    [GameData]
    [Test]
    public void AFusionAsksFirstAndSendsOnce([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Rig(look, PetComposePage.Frame);
        Assert.That(r.Lit, Is.False, "nothing is picked");
        r.Card(PetUid);
        Assert.That(r.Lit, Is.False, "nothing is put in");
        r.Food(ExpUid, 2);
        r.Food(OtherUid);
        Assert.That((Rig.Filled(r.View.Work.Put), r.Lit), Is.EqualTo((3, true)));
        r.Submit(2);
        Assert.That(r.Sent, Is.Empty, "it asks first, also after a double press");
        foreach (var old in r.Boxes.SkipLast(1).ToList()) r.Answer(0, old);
        Assert.That(r.Sent, Is.Empty, "only the last question counts");
        var box = r.Boxes[^1];
        r.Answer(0, box); r.Answer(0, box); r.Answer(1, box);
        var sent = (PetComposeRequest)r.Sent.Single();
        Assert.That(sent.PetUid, Is.EqualTo(PetUid));
        Assert.That(sent.Items, Is.EqualTo(new[] { (OtherUid, 1), (ExpUid, 2) }));
        Assert.That(r.Lit, Is.False, "it waits");
        int boxes = r.Boxes.Count;
        r.Submit(2);
        Assert.That((r.Boxes.Count, r.Sent.Count), Is.EqualTo((boxes, 1)), "nothing more while the answer is out");
        r.C.NotifyPage(PetComposePage.FusionCount);
        Assert.That((Rig.Filled(r.View.Work.Put), r.View.SaidNo, r.Sent.Count), Is.EqualTo((0, 1, 1)), "done, and said once");
        r.Card(PetUid);
        r.Food(ExpUid);
        Assert.That(r.Lit, Is.True, "the next one");
    }

    [GameData]
    [Test]
    public void NoAndEscapeSendNothing([ValueSource(nameof(Looks))] BoardLook look, [Values(1, 2, -1)] int button)
    {
        var r = new Rig(look, PetComposePage.Frame);
        r.Card(PetUid);
        r.Food(ExpUid);
        r.Submit();
        r.Answer(button);
        Assert.That((r.Sent.Count, r.Lit), Is.EqualTo((0, true)));
        r.Submit();
        r.Answer(0);
        Assert.That(r.Count<PetComposeRequest>(), Is.EqualTo(1));
    }

    [GameData]
    [Test]
    public void ALostAnswerGivesTheButtonBackAndSendsNothing([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Rig(look, PetComposePage.Frame);
        r.Card(PetUid);
        r.Food(ExpUid);
        r.Submit(); r.Answer(0);
        r.Run(GivenUp - 1);
        Assert.That(r.Lit, Is.False);
        r.Run(2);
        Assert.That((r.Lit, r.Sent.Count), Is.EqualTo((true, 1)));
        r.C.NotifyPage(PetComposePage.FusionCount);
        Assert.That((Rig.Filled(r.View.Work.Put), r.Lit), Is.EqualTo((0, false)), "the late answer still counts");
    }

    /// <summary>The question names what is used up: when that changes the answer is to nothing.</summary>
    [GameData]
    [Test]
    public void AnAnswerToAnOldQuestionSendsNothing([ValueSource(nameof(Looks))] BoardLook look, [Values("back", "gone", "pet gone", "less", "page", "close")] string how)
    {
        var r = new Rig(look, PetComposePage.Frame);
        r.Card(PetUid);
        r.Food(ExpUid); r.Food(OtherUid);
        r.Submit();
        switch (how)
        {
            case "back": r.Do(PetSpot.Put, 0); break;
            case "gone": r.Lose(OtherUid); break;
            case "pet gone": r.Lose(PetUid); break;
            case "less": r.Items[ExpUid].Count = 0; break;
            case "page": r.Do(PetSpot.Tab, 0); break;
            default: r.C.Close(); break;
        }
        r.Answer(0);
        Assert.That(r.Sent.Where(p => p is PetComposeRequest), Is.Empty);
        if (how == "gone") Assert.That((Rig.Filled(r.View.Work.Put), r.Lit, Rig.Offers(r.View.Work.Cards, OtherUid)), Is.EqualTo((1, true, false)), "the rest stays");
        if (how == "pet gone") Assert.That((r.View.Work.Target, r.Lit, Rig.Offers(r.View.Work.Cards, PetUid)), Is.EqualTo(((PetCell)null, false, false)));
    }

    [GameData]
    [Test]
    public void AnotherItemThatGoesKeepsTheQuestion([ValueSource(nameof(Looks))] BoardLook look, [Values] bool evolution)
    {
        var r = new Rig(look, evolution ? PetEvolutionPage.Frame : PetComposePage.Frame);
        r.Card(PetUid);
        r.Food(OtherUid);
        r.Submit();
        r.Lose(ThirdUid);
        Assert.That(Rig.Offers(r.View.Work.Food, ThirdUid) || Rig.Offers(r.View.Work.Cards, ThirdUid), Is.False);
        r.Answer(0);
        Assert.That(r.Sent, Has.Count.EqualTo(1));
    }

    [GameData]
    [Test]
    public void AStackGivesOneForEachPressAndNoMoreThanItHolds([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Rig(look, PetComposePage.Frame, exp: 3);
        r.Card(PetUid);
        r.Food(ExpUid, 3);
        Assert.That((Rig.Filled(r.View.Work.Put), Rig.Offers(r.View.Work.Food, ExpUid)), Is.EqualTo((3, false)), "the stack is all put in");
        r.Do(PetSpot.Put, 0);
        Assert.That((Rig.Filled(r.View.Work.Put), Rig.Offers(r.View.Work.Food, ExpUid)), Is.EqualTo((2, true)), "one came back");
    }

    [GameData]
    [Test]
    public void NoMoreGoesInThanThereArePlaces([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Rig(look, PetComposePage.Frame, exp: 200);
        r.Card(PetUid);
        int places = r.View.Work.Put.Count;
        for (int i = 0; i < places + 2 && Rig.Offers(r.View.Work.Food, ExpUid); i++) r.Food(ExpUid);
        Assert.That(Rig.Filled(r.View.Work.Put), Is.LessThanOrEqualTo(places));
        r.Submit(); r.Answer(0);
        Assert.That(((PetComposeRequest)r.Sent.Single()).Items.Single(), Is.EqualTo((ExpUid, Rig.Filled(r.View.Work.Put))));
    }

    [GameData]
    [Test]
    public void ALockedPetAndOneWithItemsAreNotUsedUp([ValueSource(nameof(Looks))] BoardLook look, [Values] bool evolution, [Values] bool locked)
    {
        var r = new Rig(look, evolution ? PetEvolutionPage.Frame : PetComposePage.Frame, before: r =>
        {
            if (locked) r.Items[OtherUid].LockState = r.Items[OtherUid].Record.LockState = 1;
            else r.Items[OtherUid].Record.PetHasItems = true;
        });
        r.Card(PetUid);
        r.Notices.Clear();
        r.Food(OtherUid);
        Assert.That((Rig.Filled(r.View.Work.Put), r.Notices.Count, r.Lit), Is.EqualTo((0, 1, false)), "it says why");
    }

    [GameData]
    [Test]
    public void ThePetAtThePlayersSideIsNotUsedUp([ValueSource(nameof(Looks))] BoardLook look, [Values] bool evolution)
    {
        var r = new Rig(look, evolution ? PetEvolutionPage.Frame : PetComposePage.Frame);
        r.Card(OtherUid);
        Assert.That((Rig.Offers(r.View.Work.Food, PetUid), Rig.Offers(r.View.Work.Food, OtherUid), Rig.Offers(r.View.Work.Food, ThirdUid)), Is.EqualTo((false, false, true)));
    }

    /// <summary>A pet that is bound by it says so first, then comes the look at what is used up; both need their yes.</summary>
    [GameData]
    [Test]
    public void APetThatBindsAsksForThatToo([ValueSource(nameof(Looks))] BoardLook look, [Values] bool evolution)
    {
        var r = new Rig(look, evolution ? PetEvolutionPage.Frame : PetComposePage.Frame, before: r => r.Items[PetUid].Record.Transfer = new ItemTransfer { Rule = 8 });
        r.Card(PetUid);
        r.Food(OtherUid);
        r.Submit();
        Assert.That((r.Sent.Count, r.Boxes.Count, r.Boxes[^1].Type, r.Boxes[^1].ItemUid), Is.EqualTo((0, 1, 0x11, PetUid)));
        void Bind(int button)
        {
            Func<long, Item> find = uid => r.Items.GetValueOrDefault(uid);
            if (evolution) PetSystemDialogController.AnswerBindPet<PetEvolutionPage>(r.C, find, button, PetUid, p => p.OnPetEnchant(true));
            else PetSystemDialogController.AnswerBindPet<PetComposePage>(r.C, find, button, PetUid, p => p.SendComposeRequest(true));
        }
        Bind(1);
        Assert.That((r.Sent.Count, r.Boxes.Count, r.Lit), Is.EqualTo((0, 1, true)), "no");
        r.Submit();
        Bind(0);
        Assert.That((r.Sent.Count, r.Boxes.Count), Is.EqualTo((0, 3)), "now what is used up");
        r.Answer(0); r.Answer(0);
        Assert.That((r.Sent.Count, r.Lit), Is.EqualTo((1, false)));
    }

    /// <summary>The answer to a fusion comes to the window, not to the page that asked: another page waits for nothing.</summary>
    [GameData]
    [Test]
    public void AnAnswerOnAnotherPageFreesTheButton([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Rig(look, PetComposePage.Frame);
        r.Items[OtherUid].Record.PetLevel = r.Max;
        r.Card(PetUid);
        r.Food(ExpUid);
        r.Submit(); r.Answer(0);
        r.Show(PetEvolutionPage.Frame);
        r.C.NotifyPage(PetComposePage.FusionCount);
        r.Card(OtherUid);
        r.Food(ThirdUid);
        Assert.That(r.Lit, Is.True);
    }

    /// <summary>A refusal is the only answer there is: the button works again at once, and nothing is taken off the list.</summary>
    [GameData]
    [Test]
    public void ARefusalFreesTheButton([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Rig(look, PetComposePage.Frame);
        r.Card(PetUid);
        r.Food(ExpUid);
        r.Submit(); r.Answer(0);
        Assert.That(r.Lit, Is.False);
        var pets = new PetManager();
        pets.Refused += r.C.Refused;
        pets.OnResponsePet(PetManagerTests.R(PetResponseKind.Error, value: 0x27), new PetManagerTests.Host());
        Assert.That((r.Lit, r.Sent.Count, Rig.Filled(r.View.Work.Put)), Is.EqualTo((true, 1, 1)));
    }

    /// <summary>A stack that got smaller is listed again with what it still holds, before the question and after it.</summary>
    [GameData]
    [Test]
    public void ASmallerStackIsListedAgain([ValueSource(nameof(Looks))] BoardLook look, [Values] bool asked)
    {
        var r = new Rig(look, PetComposePage.Frame, exp: 5);
        r.Card(PetUid);
        r.Food(ExpUid, 3);
        if (asked) r.Submit();
        r.Items[ExpUid].Count = 2;
        if (asked) r.Answer(0); else r.Submit();
        Assert.That((r.Sent.Count, r.Boxes.Count, Rig.Filled(r.View.Work.Put), r.Lit), Is.EqualTo((0, asked ? 1 : 0, 0, false)));
        r.Food(ExpUid, 2);
        Assert.That((Rig.Filled(r.View.Work.Put), Rig.Offers(r.View.Work.Food, ExpUid)), Is.EqualTo((2, false)));
    }

    /// <summary>A second press on the picked pet does nothing, as in the original: what was put in stays. Each of the others is heard.</summary>
    [GameData]
    [Test]
    public void ThePickedPetKeepsWhatWasPutIn([ValueSource(nameof(Looks))] BoardLook look, [Values] bool evolution)
    {
        var r = new Rig(look, evolution ? PetEvolutionPage.Frame : PetComposePage.Frame);
        r.Card(PetUid);
        Assert.That(r.Sounds, Is.EqualTo(new[] { PetComposePage.ClickSound }));
        r.Food(ThirdUid);
        Assert.That(r.Sounds, Is.EqualTo(new[] { PetComposePage.ClickSound, PetComposePage.ClickSound }), "what is put in is heard");
        r.Card(PetUid);
        Assert.That((Rig.Filled(r.View.Work.Put), r.Sounds.Count), Is.EqualTo((1, 2)));
        r.Card(OtherUid);
        Assert.That((Rig.Filled(r.View.Work.Put), r.View.Work.Target.Slot.Item.Uid, r.Sounds.Count), Is.EqualTo((0, OtherUid, 3)));
    }

    // ---- the evolution

    [GameData]
    [Test]
    public void AnEvolutionAsksForPetsThatGoAndSendsOnce([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Rig(look, PetEvolutionPage.Frame);
        r.Card(PetUid);
        r.Food(OtherUid);
        r.Submit(2);
        Assert.That(r.Sent, Is.Empty, "it asks first");
        r.Answer(0); r.Answer(0);
        var sent = (PetEvolutionPointRequest)r.Sent.Single();
        Assert.That((sent.PetUid, sent.Uids.Single()), Is.EqualTo((PetUid, OtherUid)));
        r.Submit(2);
        Assert.That((r.Sent.Count, r.Lit), Is.EqualTo((1, false)), "it waits");
        r.C.NotifyPage(PetEvolutionPage.PointUp);
        Assert.That(Rig.Filled(r.View.Work.Put), Is.Zero);
    }

    /// <summary>OnEvolutionPointUp writes over what there is to do, and only picking a pet writes that again (EnchantTarget).</summary>
    [GameData]
    [Test]
    public void WhatAPetGotStaysUntilAnotherIsPicked([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Rig(look, PetEvolutionPage.Frame);
        r.Card(PetUid);
        string todo = r.View.Work.Note;
        Assert.That(todo, Is.Not.Empty);
        r.Food(OtherUid);
        r.Submit(2);
        r.Answer(0); r.Answer(0);
        r.C.NotifyPage(PetEvolutionPage.PointUp);
        string got = r.View.Work.Note;
        Assert.That(got, Is.Not.Empty.And.Not.EqualTo(todo));
        r.Run(PetSystemWindow.SayingFor + 1);
        Assert.That(r.View.Work.Note, Is.EqualTo(got));
        r.Food(ThirdUid);
        Assert.That((Rig.Filled(r.View.Work.Put), r.View.Work.Note), Is.EqualTo((1, got)));
        r.Card(OtherUid);
        Assert.That(r.View.Work.Note, Is.EqualTo(todo));
    }

    /// <summary>The slots for what is put in are drawn with a picked pet only: before that nothing there may light up or take a press.</summary>
    [GameData]
    [Test]
    public void ThePutSlotsArePlacesOnlyWithAPet([Values(PetComposePage.Frame, PetEvolutionPage.Frame)] string frame)
    {
        var r = new Rig(BoardLook.Desktop, frame);
        var w = (PetSystemWindow)r.Hand.Pc;
        var (x, y) = PetSystemWindow.PutAt(frame);
        PlaceHit Under() => w.HitTest(x + PetSystemWindow.SlotSize / 2, y + PetSystemWindow.SlotSize / 2);
        Assert.That(Under().Part, Is.Not.EqualTo((int)PetSpot.Put));
        r.Card(PetUid);
        Assert.That(Under(), Is.EqualTo(new PlaceHit((int)PetSpot.Put, 0)));
    }

    [GameData]
    [Test]
    public void APetWithAllItsPointsEvolvesOnce([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Rig(look, PetEvolutionPage.Frame, before: r =>
        {
            var pet = r.Items[PetUid];
            int need = (int)r.Model.Tables.PetEvolution(pet.Data.LevelLimit, pet.Rarity);
            if (need == 0) Assert.Ignore("this pet does not evolve in this data");
            pet.Record.PetEvolutionPoint = need;
        });
        r.Card(PetUid);
        Assert.That(r.Lit, Is.True);
        r.Submit(2);
        r.Submit();
        Assert.That((r.Sent.Single(), r.Boxes.Count), Is.EqualTo(((IOutPacket)new PetEvolveRequest(PetUid), 0)), "nothing is used up, so nothing is asked");
        r.Run(GivenUp + 1);
        Assert.That(r.Lit, Is.True, "no answer came");
    }

    // ---- the talents

    static void Talents(Rig r) => r.C.Remake.OnPacket(new ChangeAttributesPacket(6) { Result = 0 }, null);
    static Func<EquipItem, EquipItem> Rolled(int count, int value) => held =>
    {
        var e = new EquipItem { Id = held.Id, Uid = held.Uid, PetLevel = held.PetLevel, PetName = held.PetName, Rarity = held.Rarity, RemakeCount = count };
        (e.Options.Special[2][0x18], e.Options.Special[2][0x19]) = (value, value);
        return e;
    };

    [GameData]
    [Test]
    public void NewTalentsAreAskedForOnceAndChosenOnce([ValueSource(nameof(Looks))] BoardLook look, [Values(0, 1)] int choice, [Values] bool gms2)
    {
        var r = new Rig(look, PetRemakeOptionPage.Frame, before: r => r.C.Gms2 = gms2);
        int told = gms2 && choice == 0 ? 0 : 1;     // the global version says nothing when the old ones stay
        Assert.That((r.Sent.Count, r.View.Waits), Is.EqualTo((1, true)), "it asks whether there is something left to choose");
        Talents(r);
        Assert.That(r.View.Waits, Is.False);
        r.Sent.Clear();
        r.Card(PetUid);
        Assert.That(r.View.Remake.Phase, Is.EqualTo(PetRemakeLook.Picked));
        r.Submit(2);
        if (r.Boxes.Count > 0) { Assert.That(r.Sent, Is.Empty, "it asks first"); r.Answer(0); r.Answer(0); }
        Assert.That((r.Sent.Count, r.View.Waits), Is.EqualTo((1, true)));
        r.Submit(2);
        Assert.That(r.Sent, Has.Count.EqualTo(1), "it waits");
        r.C.Remake.OnPacket(new ChangeAttributesPacket(1) { ApplyUid = PetUid, HasBody = true }, Rolled(3, 30));
        Assert.That((r.View.Remake.Phase, r.View.Waits), Is.EqualTo((PetRemakeLook.Choosing, false)));
        r.Do(PetSpot.Choice, choice);
        Assert.That((r.View.Choice, r.Sent.Count), Is.EqualTo((choice, 1)), "a choice is no answer yet");
        r.Submit(2);
        Assert.That(r.Sent, Has.Count.EqualTo(1 + told), "one answer, and the second press starts nothing");
        Assert.That(r.View.Remake.Phase, Is.EqualTo(PetRemakeLook.Chosen), "what was chosen stays to be read");
        if (!r.Phone) Assert.That(((PetSystemWindow)r.Hand.Pc).RemakeTargetAt.Y, Is.EqualTo(PetSystemWindow.RemakeChosenY), "the pet stands lower over its new talents");
        Assert.That(r.View.Remake.OptionCount, Is.EqualTo(2), "with its number of lines");
        r.Run(1);
        r.Submit();
        Assert.That((r.View.Remake.Phase, r.Sent.Count), Is.EqualTo((PetRemakeLook.Picked, 1 + told)), "a press of its own goes back to the pet");
        r.Run(1);
        r.Boxes.Clear();
        r.Submit();
        if (r.Boxes.Count > 0) r.Answer(0);
        Assert.That(r.Sent, Has.Count.EqualTo(2 + told), "and the next one asks for new ones");
        if (told > 0) Assert.That(((ChangeAttributesRequest)r.Sent[1]).Mode, Is.EqualTo(choice == 1 ? ChangeAttributesRequest.Apply(PetUid).Mode : ChangeAttributesRequest.PetKeep().Mode));
    }

    [GameData]
    [Test]
    public void TalentsWithoutAnAnswerCanBeAskedForAgain([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Rig(look, PetRemakeOptionPage.Frame);
        r.Run(GivenUp + 1);
        Assert.That(r.View.Waits, Is.False, "the first question of the page is given up too");
        r.Sent.Clear();
        r.Card(PetUid);
        r.Submit();
        if (r.Boxes.Count > 0) r.Answer(0);
        Assert.That((r.Sent.Count, r.View.Waits), Is.EqualTo((1, true)));
        r.Run(GivenUp + 1);
        Assert.That((r.Sent.Count, r.View.Waits, r.Lit), Is.EqualTo((1, false, true)));
    }

    /// <summary>The page stopped waiting and another pet was picked: the talents that come then are the first pet's, and choosing them
    /// changes that one.</summary>
    [GameData]
    [Test]
    public void LateTalentsAreThePetsTheyWereMadeFor([ValueSource(nameof(Looks))] BoardLook look, [Values] bool gms2)
    {
        var r = new Rig(look, PetRemakeOptionPage.Frame, before: r => r.C.Gms2 = gms2);
        Talents(r);
        r.Card(PetUid);
        r.Submit(); if (r.Boxes.Count > 0) r.Answer(0);
        r.Run(GivenUp + 1);
        r.Card(OtherUid);
        r.Sent.Clear();
        r.C.Remake.OnPacket(new ChangeAttributesPacket(1) { ApplyUid = PetUid, HasBody = true, IsGms2 = gms2 }, Rolled(3, 30));
        Assert.That((r.View.Remake.Phase, r.C.Remake.Pet.Uid, r.View.Remake.Target.Slot.Item.Uid), Is.EqualTo((PetRemakeLook.Choosing, PetUid, PetUid)));
        r.Do(PetSpot.Choice, 1);
        r.Submit();
        Assert.That(r.Sent.Single(), Is.EqualTo(ChangeAttributesRequest.Apply(PetUid)));
    }

    /// <summary>The next change was asked for: only its own answer ends the wait, not a late one to the pet before.</summary>
    [GameData]
    [Test]
    public void AnAnswerToSomethingElseLeavesTheChangeOut([ValueSource(nameof(Looks))] BoardLook look, [Values("chosen", "other pet")] string which, [Values] bool gms2)
    {
        var r = new Rig(look, PetRemakeOptionPage.Frame, before: r => r.C.Gms2 = gms2);
        Talents(r);
        bool chosen = which == "chosen";
        r.Card(PetUid);
        r.Submit(); if (r.Boxes.Count > 0) r.Answer(0);
        if (chosen)
        {
            r.C.Remake.OnPacket(new ChangeAttributesPacket(1) { ApplyUid = PetUid, HasBody = true, IsGms2 = gms2 }, Rolled(3, 30));
            r.Do(PetSpot.Choice, 1);
            r.Submit();
            r.Run(1);
            r.Submit();
        }
        else { r.Run(GivenUp + 1); r.Card(OtherUid); }
        r.Run(1);
        r.Boxes.Clear();
        r.Submit(); if (r.Boxes.Count > 0) r.Answer(0);
        Assert.That(r.View.Waits, Is.True);
        int sent = r.Sent.Count;
        r.C.Remake.OnPacket(new ChangeAttributesPacket((byte)(chosen ? 2 : 1)) { ApplyUid = PetUid, HasBody = true, IsGms2 = gms2 }, Rolled(3, 30));
        Assert.That((r.View.Waits, r.C.Remake.State), Is.EqualTo((true, 4)));
        r.Submit(2);
        Assert.That(r.Sent, Has.Count.EqualTo(sent), "one change is paid for at a time");
        r.C.Remake.OnPacket(new ChangeAttributesPacket(1) { ApplyUid = chosen ? PetUid : OtherUid, HasBody = true, IsGms2 = gms2 }, Rolled(4, 40));
        Assert.That((r.View.Waits, r.View.Remake.Phase), Is.EqualTo((false, PetRemakeLook.Choosing)));
    }

    [GameData]
    [Test]
    public void ALateWordThatNothingIsLeftKeepsThePick([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Rig(look, PetRemakeOptionPage.Frame);
        r.Run(GivenUp + 1);
        r.Card(PetUid);
        Talents(r);
        Assert.That((r.View.Remake.Phase, r.C.Remake.UidPet), Is.EqualTo((PetRemakeLook.Picked, PetUid)));
    }

    /// <summary>What is missing of the second thing it costs is paid in mesos in one version, and refuses the change in the other.</summary>
    [GameData]
    [Test]
    public void OnlyOneVersionTakesAFeeForWhatIsMissing([ValueSource(nameof(Looks))] BoardLook look, [Values] bool gms2, [Values] bool missing)
    {
        const int crystals = 0x60;
        var r = new Rig(look, PetRemakeOptionPage.Frame, before: r =>
        {
            r.C.Gms2 = gms2;
            r.C.DebugMode = () => false;
            r.C.CountByTag = (tag, _) => missing && tag == crystals ? 1 : 5000;
        });
        if (r.Model.Tables.Items.TagItemId(crystals) == 0) Assert.Ignore("nothing of that kind in this data");
        Talents(r);
        r.Sent.Clear();
        r.Card(PetUid);
        Assert.That((r.View.Remake.Fee.Length > 0, r.View.Remake.CanSubmit), Is.EqualTo((!gms2, !(gms2 && missing))));
        if (r.Phone) Assert.That(r.Hand.Has("fee"), Is.EqualTo(!gms2));
        r.Submit(2);
        if (r.Boxes.Count > 0) r.Answer(0);
        Assert.That(r.Sent, Has.Count.EqualTo(gms2 && missing ? 0 : 1));
    }

    // ---- the pet at the player's side

    [GameData]
    [Test]
    public void TheNameIsAskedForAndSentOnce([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Rig(look);
        Assert.That(r.View.Info.CanRename, Is.True);
        r.Do(PetSpot.Rename);
        Assert.That((r.Boxes.Count, r.Sent.Count), Is.EqualTo((1, 0)));
        r.Typed = "";
        Assert.That(r.Boxes[0].Callback(0, r.Boxes[0]), Is.False, "an empty name keeps the box");
        r.Typed = "pet";
        r.Boxes[0].Callback(0, r.Boxes[0]);
        Assert.That((r.Boxes.Count, r.Errors.Count), Is.EqualTo((1, 1)), "the name it has");
        r.Typed = "Sunny";
        r.Boxes[0].Callback(0, r.Boxes[0]);
        Assert.That((r.Boxes.Count, r.Sent.Count), Is.EqualTo((2, 0)), "a second look");
        r.Boxes[1].Callback(1, r.Boxes[1]);
        Assert.That(r.Sent, Is.Empty);
        r.Boxes[1].Callback(0, r.Boxes[1]);
        Assert.That(r.Sent.Single(), Is.EqualTo(new PetRenameRequest("Sunny")));
    }

    [GameData]
    [Test]
    public void AnItemComesOutOfThePetsBagOnce([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Rig(look);
        Assert.That((r.View.Info.HasBag, Rig.Filled(r.View.Info.Bag)), Is.EqualTo((true, 1)));
        if (r.Phone)
        {
            r.Do(PetSpot.Cell, 2, 2);
            Assert.That(r.Sent, Is.Empty, "a tap tells what it is");
            r.Run(0.5);
            r.Hand.Tap("take");
        }
        else
        {
            r.Do(PetSpot.Cell, 2);
            Assert.That(r.Sent, Is.Empty, "one click does nothing");
            var p = r.Hand.Pc.PlaceOf(new((int)PetSpot.Cell, 2)).Value;
            r.Hand.Pc.RightDown(p.X + 20, p.Y + 20);
            r.Hand.Pc.RightUp(p.X + 20, p.Y + 20);
        }
        // with a full bag there is no slot for it, and the server says so
        Assert.That(r.Sent.Single(), Is.EqualTo(new PetInventoryTakeRequest(BagItem, -1, 1)));
    }

    [GameData]
    [Test]
    public void AnItemToUseIsNotUsedOutOfThePetsBag()
    {
        var r = new Rig(BoardLook.Desktop, before: r =>
        {
            void Add(bool use, int slot)
            {
                int id = Enumerable.Range(20000000, 100000).First(i => r.Model.Tables.Items.Get(i) is { } d && d.IsUseType == use);
                r.Bag.AddItem(new EquipItem { Id = id, Uid = BagItem + slot, Amount = 1, Rarity = 1, InventorySlot = (short)slot });
            }
            Add(true, 3);
            Add(false, 4);
        });
        r.Do(PetSpot.Cell, 4, 2);
        Assert.That(r.Boxes, Is.Empty, "the other kinds say nothing");
        r.Run(1);
        r.Do(PetSpot.Cell, 3, 2);
        Assert.That((r.Boxes.Count, r.Boxes[0].Msg, r.Sent.Count), Is.EqualTo((1, r.Model.Tables.Common(0xc14), 0)), "it says where to use it");
    }

    [GameData]
    [Test]
    public void AFullBagShowsEveryItem([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Rig(look, before: r =>
        {
            int id = r.Bag.All.First().Id;
            for (short i = 0; i < r.Bag.SlotCount; i++) r.Bag.AddItem(new EquipItem { Id = id, Uid = 100 + i, Amount = 1, Rarity = 1, InventorySlot = i });
        });
        Assert.That(Rig.Filled(r.View.Info.Bag), Is.EqualTo(r.Bag.SlotCount));
        r.Run(0.5);
        if (!r.Phone) return;
        r.Hand.Tap("list 1");
        r.Hand.PartsFit("a full bag");
        Assert.That(r.Hand.Has("item 0"), Is.True);
    }

    [GameData]
    [Test]
    public void APetPutAwayWhileTheWindowIsOpenLeavesNothingToPress([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Rig(look);
        Assert.That(r.View.Info.Has, Is.True);
        r.Hand.Redraws("the pet went", () => { r.Summon = 0; r.Bag.ResetSlots(0); r.C.NotifyPage(2); });
        Assert.That((r.View.Info.Has, r.View.Info.CanRename, Rig.Filled(r.View.Info.Bag)), Is.EqualTo((false, false, 0)));
        if (!r.Phone)
        {
            Assert.That(r.Hand.Pc.PlaceOf(new((int)PetSpot.Rename, 0)), Is.Not.Null, "the button for the name stays to be seen");
            Assert.That(r.Hand.Lit(PetSpot.Rename), Is.False);
        }
        r.Run(1);
        Assert.That((r.Sent.Count, r.Boxes.Count), Is.EqualTo((0, 0)));
        r.Show(PetComposePage.Frame);
        r.Card(PetUid);
        r.C.NotifyPage(2);
        Assert.That(r.C.IsClosed, Is.False);
    }

    [GameData]
    [Test]
    public void AListThatFitsHasNothingToScroll()
    {
        var r = new Rig(BoardLook.Desktop);
        var window = new PetSystemWindowHost(r.C).Window;
        foreach (var (slots, last) in new[] { (8, 0), (14, 0), (16, 0), (17, 63), (28, 126) })
        {
            r.Bag.ResetSlots(slots);
            Assert.That(window.Bag.Bar.Last, Is.EqualTo(last), $"{slots} slots");
        }
        r.Show(PetCollectPage.Frame);
        bool fits = false, more = false;
        for (int i = 0; i < window.View.Album.Count; i++)
        {
            window.View.PickGroup(i);
            int rows = (window.View.GroupPets.Count + PetSystemWindow.KindsInRow - 1) / PetSystemWindow.KindsInRow;
            Assert.That(window.Kinds.Bar.Last, Is.EqualTo(Math.Max(0, rows - 5) * (int)PetSystemWindow.KindStep), $"group {i} with {rows} rows");
            if (rows <= 5) fits = true; else more = true;
        }
        Assert.That((fits, more), Is.EqualTo((true, true)));
    }

    [GameData]
    [Test]
    public void ABagThatComesAfterThePetsInfoIsShown([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Rig(look);
        r.Bag.ResetSlots(0);
        r.C.NotifyPage(1);
        Assert.That((r.View.Info.Has, r.View.Info.HasBag), Is.EqualTo((true, false)), "another pet's info, its bag still to come");
        r.Hand.Redraws("the bag came", () => r.Bag.ResetSlots(14));
        Assert.That((r.View.Info.HasBag, r.View.Info.Bag.Count, Rig.Filled(r.View.Info.Bag)), Is.EqualTo((true, 14, 0)));
        Assert.That(r.View.Info.Count, Does.Contain("14"));
        r.Hand.Redraws("an item came", () => r.Bag.Apply(new PetInventoryMessage.Add(r.Items[ExpUid].Record), null, null));
        Assert.That(Rig.Filled(r.View.Info.Bag), Is.EqualTo(1));
        r.Show(PetComposePage.Frame);
        r.Bag.ResetSlots(4);
        Assert.That(r.C.HasPetBagSlots, Is.False, "another tab has no bag to make");
        r.C.Close();
        r.Bag.ResetSlots(28);
        Assert.That(r.C.HasPetBagSlots, Is.False, "nothing listens after the close");
    }

    [GameData]
    [Test]
    public void ItClosesWhileItWaits([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Rig(look, PetComposePage.Frame);
        r.Card(PetUid);
        r.Food(ExpUid);
        r.Submit(); r.Answer(0);
        Assert.That(r.C.EscapeKey(), Is.True);
        r.Run(2);
        Assert.That(r.C.IsClosed, Is.True);
        r.C.NotifyPage(PetComposePage.FusionCount);
        Assert.That(r.Sent, Has.Count.EqualTo(1));
    }

    /// <summary>The switch of the options and of the screen keeps the page and the request that is out.</summary>
    [GameData]
    [Test]
    public void TheOtherFormKeepsThePageAndTheRequest([ValueSource(nameof(Looks))] BoardLook look)
    {
        bool phone = look == BoardLook.Phone;
        var r = new Rig(look, PetComposePage.Frame);
        r.Card(PetUid);
        r.Food(ExpUid);
        r.Submit(); r.Answer(0);
        r.Hand.Switch(!phone, r.C.Keep);
        Assert.That((r.View.Page, r.Sent.Count), Is.EqualTo((PetComposePage.Frame, 1)));
        r.Card(PetUid);
        r.Food(ExpUid);
        Assert.That(r.Lit, Is.False, "it still waits");
        r.Hand.Switch(phone, r.C.Keep);
        r.C.NotifyPage(PetComposePage.FusionCount);
        r.Card(PetUid);
        r.Food(ExpUid);
        Assert.That((r.Sent.Count, r.Lit), Is.EqualTo((1, true)));
    }

    // ---- what holds for every page

    static void Talented(Rig r) { foreach (long u in new[] { PetUid, OtherUid }) r.MakePet(u, 3, 3, true); }

    static void EveryPage(Rig r, Action<string> check)
    {
        foreach (var (name, _) in r.View.Tabs.ToList())
        {
            r.Show(name);
            if (name == PetRemakeOptionPage.Frame) Talents(r);
            r.Run(0.5);
            check(name);
            if (name != PetComposePage.Frame && name != PetRemakeOptionPage.Frame) continue;
            r.Card(PetUid);
            check(name + ", picked");
            if (name == PetRemakeOptionPage.Frame) continue;
            r.Food(ExpUid, 3);
            check(name + ", three put in");
        }
    }

    [GameData]
    [Test]
    public void ThePhonePageFits([ValueSource(nameof(Screens))] PhoneScreen on, [Values(1, 1.5, 2)] double size)
    {
        var r = new Rig(BoardLook.Phone, null, on, size, before: Talented);
        r.C.ComposeSaleRate = () => 5000;
        EveryPage(r, when => { r.Hand.PartsFit(when); TextsWhole(r, when, size); });
        if (r.View.Tabs.All(t => t.Name != PetRemakeOptionPage.Frame)) return;
        r.Show(PetRemakeOptionPage.Frame);
        Talents(r);
        r.Card(PetUid);
        r.Submit();
        if (r.Boxes.Count > 0) r.Answer(0);
        r.Hand.PartsFit("new talents, waiting");
        r.C.Remake.OnPacket(new ChangeAttributesPacket(1) { ApplyUid = PetUid, HasBody = true }, Rolled(3, 30));
        r.Hand.PartsFit("new talents to choose from");
    }

    [GameData]
    [Test]
    public void TheEvolutionFitsAPhone([ValueSource(nameof(Screens))] PhoneScreen on, [Values(1, 1.5, 2)] double size, [Values] bool ready)
    {
        var r = new Rig(BoardLook.Phone, PetEvolutionPage.Frame, on, size, before: r =>
        {
            var pet = r.Items[PetUid];
            int need = (int)r.Model.Tables.PetEvolution(pet.Data.LevelLimit, pet.Rarity);
            if (need == 0) Assert.Ignore("this pet does not evolve in this data");
            if (ready) pet.Record.PetEvolutionPoint = need;
        });
        r.Card(PetUid);
        if (!ready) r.Food(OtherUid);
        r.Run(0.5);
        Assert.That((r.View.Work.Message.Length > 0, r.Hand.Has("put 14")), Is.EqualTo((ready, true)));
        r.Hand.PartsFit("evolution");
        TextsWhole(r, "evolution", size);
    }

    /// <summary>What the album says of a pet does not stay on the next page.</summary>
    [GameData]
    [Test]
    public void TheAlbumsWordsStayInTheAlbum()
    {
        var r = new Rig(BoardLook.Phone);
        r.Show(PetCollectPage.Frame);
        r.View.PickPet(Enumerable.Range(0, r.View.GroupPets.Count).First(i => r.View.PetTip(i) != null));
        Assert.That(r.Hand.Has("about 0 0"), Is.True);
        r.Show(r.View.Tabs[0].Name);
        Assert.That(r.Hand.Has("about 0 0"), Is.False);
    }

    /// <summary>On the smallest phone the slots roll above the button: the one a pet was put into shows, and gives it back.</summary>
    [GameData]
    [Test]
    public void TheSlotsOfASmallPhoneRoll([Values(1, 2)] double size)
    {
        var r = new Rig(BoardLook.Phone, PetComposePage.Frame, Screens[^1], size);
        r.Card(PetUid);
        r.Food(ExpUid, 5);
        r.Food(OtherUid);
        int last = Rig.Filled(r.View.Work.Put) - 1;
        var area = r.Hand.Page.Areas.First(a => a.List?.Find("put " + last) != null);
        var slot = area.List.Find("put " + last);
        Assert.That((slot.Box.Y >= area.List.Scroll.Offset, slot.Box.Bottom <= area.List.Scroll.Offset + area.List.View.H), Is.EqualTo((true, true)));
        Assert.That(area.List.View.H, Is.GreaterThanOrEqualTo(slot.Box.H), "a whole row shows");
        Assert.That(area.List.View.Bottom, Is.LessThanOrEqualTo(area.Parts.First(p => p.Name == "cost").Box.Y));
        r.Hand.Tap("put 0");
        Assert.That(Rig.Filled(r.View.Work.Put), Is.EqualTo(last));
    }

    /// <summary>What is read grows with the text size option: whole where it swipes, as far as there is room beside slots and buttons.</summary>
    [GameData]
    [Test]
    public void ThePhonesTextsGrowWithTheOption()
    {
        var sizes = new Dictionary<string, int>[2];
        for (int k = 0; k < 2; k++)
        {
            var r = new Rig(BoardLook.Phone, null, Screens[0], k + 1, before: Talented);
            var all = sizes[k] = new();
            EveryPage(r, when =>
            {
                foreach (var a in r.Hand.Page.Areas.Where(a => !a.Hidden))
                    foreach (var t in a.Parts.Concat(a.List?.Parts ?? []).SelectMany(p => (p.Texts ?? []).Select((x, i) => (Name: when + ": " + p.Name + " " + i, x.Size)))) all.TryAdd(t.Name, t.Size);
            });
        }
        int Of(int k, string text) => sizes[k].First(x => x.Key.Contains(text, StringComparison.Ordinal)).Value;
        Assert.That(Of(1, "talent 0"), Is.EqualTo(2 * Of(0, "talent 0")).Within(1), "the options swipe");
        Assert.That(Of(1, "pet name"), Is.GreaterThan(Of(0, "pet name")));
        Assert.That(Of(1, "three put in: pet text"), Is.GreaterThan(Of(0, "three put in: pet text")));
    }

    /// <summary>At the usual text size no text of the pet's side is cut, and at none does one lie on a slot.</summary>
    static void TextsWhole(Rig r, string when, double size)
    {
        foreach (var a in r.Hand.Page.Areas.Where(a => !a.Hidden))
            foreach (var t in a.Parts.Where(p => p.Kind == PhoneKind.Text))
            {
                if (size == 1) Assert.That(string.Concat(t.Texts.Select(x => x.Text)), Does.Not.EndWith("…"), $"{when}: {t.Name}");
                foreach (var s in a.Parts.Where(p => p.Kind == PhoneKind.Slot && p.Box.W > 0))
                    Assert.That(t.Box.X < s.Box.Right && s.Box.X < t.Box.Right && t.Box.Y < s.Box.Bottom && s.Box.Y < t.Box.Bottom, Is.False, $"{when}: {t.Name} on {s.Name}");
            }
    }

    [GameData]
    [Test]
    public void AnAlbumPetWithoutItsItemIsNotPicked()
    {
        var r = new Rig(BoardLook.Desktop);
        r.Show(PetCollectPage.Frame);
        var tip = r.View.AlbumTip;
        int known = Enumerable.Range(0, r.View.GroupPets.Count).First(i => r.View.PetTip(i) != null);
        uint pet = r.View.GroupPets[known].Pet;
        r.View.AlbumTip = _ => null;
        r.View.PickPet(known);
        Assert.That(r.View.AlbumPet, Is.Zero, "there is nothing to say of it");
        r.View.AlbumTip = tip;
        r.View.PickPet(known);
        Assert.That(r.View.AlbumPet, Is.EqualTo(pet));
    }

    /// <summary>PetSkillRenderer's one tooltip is the button's text, also for a talent without a button.</summary>
    [GameData]
    [Test]
    public void ATalentTellsTheSameOnItsWholeLine()
    {
        var r = new Rig(BoardLook.Desktop, before: Talented);
        var w = (PetSystemWindow)r.Hand.Pc;
        var talents = r.View.Info.Talents;
        Assert.That(talents, Is.Not.Empty);
        for (int i = 0; i < talents.Count; i++)
        {
            double y = w.Talents.YOf(i);
            var line = w.HitTest(PetSystemWindow.TalentX + 4, y + PetSystemWindow.TalentHigh - 4);
            Assert.That((line, w.TextOver(line)), Is.EqualTo((new PlaceHit((int)PetSpot.TalentIcon, i), talents[i].PressTip)));
            if (talents[i].Press != null) Assert.That(w.TextOver(new((int)PetSpot.Talent, i)), Is.EqualTo(talents[i].PressTip));
        }
        Assert.That(w.TextOver(new((int)PetSpot.Rename, 0)), Is.Null);
    }

    [GameData]
    [Test]
    public void APadReachesEveryPlace()
    {
        var r = new Rig(BoardLook.Desktop, before: Talented);
        // the album has more pets than the walk of a pad goes through in a test
        EveryPage(r, name => { if (name != PetCollectPage.Frame) r.Hand.PadReachesAll(); });
        r.Show(r.View.Tabs[0].Name);
        r.Sent.Clear();
        var f = PadWalk.On(r.Hand.PcHost);
        Assert.That(f.StandOn((int)PetSpot.Cell, 2), Is.True);
        f.Act(PadAct.Confirm);
        Assert.That(r.Sent.Single(), Is.EqualTo(new PetInventoryTakeRequest(BagItem, -1, 1)), "a pad's press takes the item out");
    }

    [GameData]
    [Test]
    public void ItRestsForNothing([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Rig(look, before: Talented);
        EveryPage(r, _ => r.Hand.RestsForNothing());
    }

    [GameData]
    [Test]
    public void ASmallStageShowsTheWholeWindow([Values(853, 640)] int stageW)
    {
        var r = new Rig(BoardLook.Desktop);
        var window = r.Hand.Pc;
        (double W, double H) stage = (stageW, stageW * 9 / 16);
        r.C.Layout(stage.W, stage.H);
        var (x, y) = r.C.Position();
        double fit = r.View.Fit;
        Assert.That(fit, Is.LessThan(1));
        Assert.That(x >= 0 && y >= 0 && x + window.Width * fit <= stage.W && y + window.Height * fit <= stage.H, Is.True, $"at {x} {y}, {fit} of its size");
        Assert.That((r.Hand.PcHost.Entity.scaleX, r.Hand.PcHost.Entity.scaleY), Is.EqualTo((fit, fit)), "it is drawn as small");
        r.C.Layout(1280, 720);
        Assert.That((r.View.Fit, r.Hand.PcHost.Entity.scaleX), Is.EqualTo((1.0, 1.0)), "with room again it has its size");
    }
}

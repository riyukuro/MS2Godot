using Ms2.Formats.Options;
using System.Linq;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Quest;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Pad;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The capsule machine, the Lullu box and the pet box drawn without their movies, on the desktop and on the phone.</summary>
[DataFixture]
public class OpenBoxDrawnTests
{
    static readonly BoardLook[] Looks = { BoardLook.Desktop, BoardLook.Phone };
    static readonly OpenBoxKind[] Kinds = { OpenBoxKind.Capsule, OpenBoxKind.Lullu, OpenBoxKind.Pet };

    static readonly PerDataSet<Dictionary<string, int>> found = new();
    static readonly PerDataSet<PackSet> packs = new();
    static PackSet Packs() => packs.Value ??= new PackSet(DataSets.Dir());

    /// <summary>The first item of a kind, looked for once.</summary>
    static int First(GameTables t, string kind, Func<ItemData, bool> fits)
    {
        var known = found.Value ??= new();
        if (known.TryGetValue(kind, out int id)) return id;
        return known[kind] = ItemFunctionSweepTests.ItemIds(Packs()).FirstOrDefault(i => t.Items.Get(i) is { } d && fits(d));
    }

    sealed class Rig
    {
        public readonly UiController C;
        public readonly IOpenBox Box;
        public readonly UiModel Model;
        public readonly List<string> Uses = new(), Sounds = new();
        public readonly List<MessageBoxData> Asked = new();
        public int Have = 100;
        public int Closes => C.IsClosed ? 1 : 0;
        public bool UseOk = true;
        public readonly Item InBag;
        public readonly ItemData Data;
        public OpenBoxWindowHost Pc;
        public PhoneOpenBoxHost Page;
        public PhoneHand Hand;
        public UiHost Host;
        readonly MovieSource src;
        readonly PhoneScreen? screen;
        readonly double text;

        public Rig(OpenBoxKind kind, BoardLook look, PhoneScreen? screen = null, double text = 1, bool simple = false)
        {
            (this.screen, this.text) = (screen, text);
            var packs = Packs();
            src = TestData.Movies(packs);
            Model = new UiModel(kind == OpenBoxKind.Pet ? new GameTables(packs, "en") : GameTables.Shared(packs, "en")) { HasLocalPlayer = true };
            var t = Model.Tables;
            string function = kind == OpenBoxKind.Capsule ? "OpenGachaBox" : simple ? ItemLulluBoxDialogController.SimpleFunction : ItemLulluBoxDialogController.BoxFunction;
            int id = First(t, function, d => d.FunctionName == function && (kind == OpenBoxKind.Capsule ? ItemGachaBoxDialogController.Drops(t, d.FunctionArgInt(0, 0), 10, 0).Count > 0
                : ItemTags.ByName(d.FunctionXmlString("keyItemTag")) is var k and not 0 && t.Items.TagItemId(k) != 0));
            Data = t.Items.Get(id);
            if (Data == null) Assert.Ignore($"no {function} item in this data");
            bool Use(Item item, string mode) { Uses.Add(mode); return UseOk; }
            if (kind == OpenBoxKind.Capsule)
            {
                InBag = Item.Create(t.Items, Data.Id, 1);
                var c = new ItemGachaBoxDialogController();
                (C, Box) = (c, c);
                (c.FindItemById, c.HaveCount) = (_ => Have > 0 ? InBag : null, _ => Have);
                (c.RequestUse, c.Self, c.ShowBox) = (Use, () => (10, 0), Asked.Add);
                c.PlaySound = s => { Sounds.Add(s); return 1; };
                c.SetBoxItemId(Model, Data.Id);
            }
            else if (kind == OpenBoxKind.Lullu)
            {
                InBag = Item.Create(t.Items, t.Items.TagItemId(ItemTags.ByName(Data.FunctionXmlString("keyItemTag"))), 1);
                var c = new ItemLulluBoxDialogController();
                (C, Box) = (c, c);
                (c.FindByTag, c.TagCount) = (_ => Have > 0 ? InBag : null, _ => Have);
                (c.RequestUse, c.Self, c.ShowBox, c.PlaySound) = (Use, () => (10, 0), Asked.Add, Sounds.Add);
                c.SetBoxItemId(Data.Id);
            }
            else
            {
                // no data set has such an item: a Lullu row of this rig's own table takes its shape
                string uncommon = Data.FunctionXmlString("unCommonBoxId");
                Data.FunctionParameter = $"<v itemTag=\"{Data.FunctionXmlString("keyItemTag")}\" unCommonBoxId=\"{uncommon}\"/>";
                Data.FunctionName = ItemPetBoxDialogController.Function;
                InBag = Item.Create(t.Items, t.Items.TagItemId(ItemTags.ByName(Data.FunctionXmlString("itemTag"))), 1);
                var c = new ItemPetBoxDialogController();
                (C, Box) = (c, c);
                (c.FindByTag, c.TagCount) = (_ => Have > 0 ? InBag : null, _ => Have);
                (c.RequestUse, c.Self, c.ShowBox, c.PlaySound) = (Use, () => (10, 0), Asked.Add, Sounds.Add);
                c.SetBoxItemId(Data.Id);
            }
            Load(look);
            Sounds.Clear();
        }

        public void Load(BoardLook look)
        {
            (Pc, Page, Hand, Box.Native) = (null, null, null, null);
            Player p;
            if (look == BoardLook.Desktop) p = (Pc = new OpenBoxWindowHost(C, Box)).Player;
            else if (look == BoardLook.Phone)
            {
                var w = new PhoneOpenBoxWindow(PhoneHand.KitOf(screen, text), Box.Kind, Box.Film);
                p = (Page = new PhoneOpenBoxHost(C, Box, w)).Player;
                Hand = new PhoneHand(w);
                w.Clock = Hand.Clock;
            }
            else p = src.Open(C.Movie, r => r.Budget = 20_000_000).Player;
            (p.StageW, p.StageH) = (1280, 720);
            p.Translate = k => k.TrimStart('$');
            Host = new UiHost(p, C, Model);
            Assert.That(Host.Load(), Is.True);
            for (int i = 0; i < 5; i++) p.Tick();
            Page?.Window.Settle();
        }

        public void Switch(BoardLook look)
        {
            Host.Unload();
            Pc?.Release();
            Page?.Release();
            Load(look);
        }

        public OpenBoxBoard Board => Pc?.Window.Board ?? Page.Window.Board;
        public OpenBoxFilm Film => Box.Film;
        public string ClickSound => ItemGachaBoxDialogController.ClickSound;

        public void Frames(int n)
        {
            if (Hand != null) { Hand.Run(n / 60.0); return; }
            for (int i = 0; i < n; i++) Pc.Window.Advance(1 / 60.0);
        }

        public void Press(int button)
        {
            if (Pc != null) { RewardHand.Click(Pc.Window, new(RewardPart.Button, button)); return; }
            Hand.Tap(button == OpenBoxWindow.CloseCards ? Page.Window.Popup : Page.Window.Materials, button switch
            {
                OpenBoxWindow.One => "one", OpenBoxWindow.Ten => "ten", OpenBoxWindow.Skip => "skip", OpenBoxWindow.Pays => "pays", OpenBoxWindow.CloseCards => "cards away",
                _ => "to " + OpenBoxWindow.LinkOf(button),
            });
        }

        public int Mode => Box.Kind switch { OpenBoxKind.Capsule => ItemScriptBoxResult.GachaMode, OpenBoxKind.Lullu => ItemScriptBoxResult.LulluMode, _ => ItemScriptBoxResult.PetBoxMode };

        public void Answer(int count, bool special = false, int? mode = null, int item = 0)
        {
            var r = new ItemScriptBoxResult(mode ?? Mode, Enumerable.Range(0, count).Select(i => new ItemScriptBoxItem(item != 0 ? item : Stacks, i + 2, 1, special && i == count - 1)).ToList());
            if (C is ItemGachaBoxDialogController g) g.OnResult(r);
            else if (C is ItemLulluBoxDialogController l) l.OnResult(r);
            else ((ItemPetBoxDialogController)C).OnResult(r);
            Page?.Window.Settle();
        }

        /// <summary>The server's word on the use: the item that was used, and how it went.</summary>
        public void Word(int result, int item = 0)
        {
            Box.OnItemBox(new ItemBoxResult(item != 0 ? item : InBag.ItemId, 0, result));
            Page?.Window.Settle();
        }

        /// <summary>The frames from a press to the box's use, and from the answer to the next press.</summary>
        public int ToSend => Box.Kind == OpenBoxKind.Capsule ? 71 : 47;
        public int ToReady => Box.Kind == OpenBoxKind.Capsule ? 19 : 50;
        public int Pet => First(Model.Tables, "pet", static d => d.IsPetItem);
        /// <summary>An item whose name of several words is too long for one line of the page.</summary>
        public int LongName => First(Model.Tables, "long", d => Model.Tables.ItemName(d.Id) is { Length: > 28 and < 40 } name && name.Count(c => c == ' ') >= 3 && !d.IsPetItem);
        /// <summary>An item of which two make a stack.</summary>
        public int Stacks => First(Model.Tables, "stack", static d => d.SlotMax >= 100);
    }

    /// <summary>The canvas draws a page again only when it says that something changed: each frame of the film has to.</summary>
    [GameData]
    [Test]
    public void EachFrameOfThePagesFilmIsDrawn([ValueSource(nameof(Kinds))] OpenBoxKind kind)
    {
        var r = new Rig(kind, BoardLook.Phone);
        var w = r.Page.Window;
        r.Press(OpenBoxWindow.One);
        int drawn = 0, ran = 0;
        for (int i = 0; i < 90; i++)
        {
            int before = r.Film.Ran;
            foreach (var a in w.Areas) (a.Stale, a.Dirty, a.Reframed) = (false, false, false);
            w.TakeFilm();
            r.Frames(1);
            if (r.Film.Ran == before) continue;
            ran++;
            if (w.Dirty) drawn++;
        }
        Assert.That(ran, Is.GreaterThan(30));
        Assert.That(drawn, Is.EqualTo(ran));
    }

    [GameData]
    [Test]
    public void APressOpensOneBoxAndIsSentOnceAtTheEndOfTheOpening([ValueSource(nameof(Kinds))] OpenBoxKind kind, [ValueSource(nameof(Looks))] BoardLook look, [Values] bool ten)
    {
        var r = new Rig(kind, look);
        int button = ten ? OpenBoxWindow.Ten : OpenBoxWindow.One;
        r.Press(button);
        Assert.That((r.Film.Stage, r.Uses.Count), Is.EqualTo((OpenBoxStage.Opening, 0)));
        // more presses, the other button and the keys of an impatient player
        r.Box.Open(ten); r.Box.Open(!ten);
        r.Frames(r.ToSend - 1);
        Assert.That(r.Uses, Is.Empty, "the opening is seen first");
        r.Frames(2);
        string sent = ten ? "multi" : "single";
        Assert.That(r.Uses, Is.EqualTo(new[] { sent }));
        r.Box.Open(ten); r.Box.Open(!ten);
        r.Frames(400);
        r.Box.Open(ten);
        Assert.That(r.Uses, Has.Count.EqualTo(1), "nothing more until the answer");
        if (kind == OpenBoxKind.Capsule) Assert.That(r.Sounds, Is.EqualTo(new[] { r.ClickSound }));
        r.Answer(ten ? 10 : 1);
        Assert.That((r.Film.Stage, r.Board.Result.Count), Is.EqualTo((OpenBoxStage.Shown, ten ? 10 : 1)));
        Assert.That(r.Board.Result[0].Name, Does.EndWith(" X 2"));
        r.Box.Open(ten);
        r.Frames(r.ToReady + 1);
        if (kind == OpenBoxKind.Pet) r.Box.CloseCards();
        Assert.That(r.Uses, Has.Count.EqualTo(1), "a press before the machine is ready again does nothing, then or later");
        r.Press(button);
        r.Frames(r.ToSend + 1);
        Assert.That(r.Uses, Is.EqualTo(new[] { sent, sent }));
    }

    [GameData]
    [Test]
    public void SkippedItIsSentAtOnceAndOnce([ValueSource(nameof(Kinds))] OpenBoxKind kind, [ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Rig(kind, look);
        r.Press(OpenBoxWindow.Skip);
        Assert.That(r.Board.Skip, Is.True);
        r.Press(OpenBoxWindow.One);
        r.Box.Open(false); r.Box.Open(true);
        r.Frames(300);
        Assert.That(r.Uses, Is.EqualTo(new[] { "single" }));
        r.Answer(1);
        r.Frames(r.ToReady + 1);
        if (kind == OpenBoxKind.Pet) r.Box.CloseCards();
        r.Press(OpenBoxWindow.Ten);
        Assert.That(r.Uses, Is.EqualTo(new[] { "single", "multi" }));
        Assert.That(r.Sounds, Has.None.EqualTo(r.ClickSound), "the machine is not seen to open");
    }

    [GameData]
    [Test]
    public void TheButtonsAreGreyUntilTheMachineIsReadyAgain([ValueSource(nameof(Kinds))] OpenBoxKind kind)
    {
        var r = new Rig(kind, BoardLook.Desktop);
        // the machine's own box for skipping stays, whatever it is doing
        void Grey(bool grey, string when) => Assert.That(new[] { OpenBoxWindow.One, OpenBoxWindow.Ten, OpenBoxWindow.Skip }.Select(b => r.Pc.Window.Enabled(new(RewardPart.Button, b))),
            Is.EqualTo(new[] { !grey, !grey, !grey || kind == OpenBoxKind.Capsule }), when);
        Grey(false, "at rest");
        r.Press(OpenBoxWindow.One);
        Grey(true, "while it opens");
        r.Frames(r.ToSend + 1);
        Grey(true, "until the answer");
        r.Answer(1);
        Grey(true, "while the item comes out");
        r.Frames(r.ToReady + 1);
        Grey(false, "when it has come");
    }

    [Test]
    public void AFilmThatRunsIsNotTakenOver([Values] bool sent)
    {
        var film = new OpenBoxFilm(OpenBoxFilm.Capsule);
        Assert.That((film.Start(false), film.Start(false), film.Start(true)), Is.EqualTo((true, false, false)));
        film.TakeOver(sent);
        Assert.That(film.Stage, Is.EqualTo(OpenBoxStage.Opening), "the press goes on");
        film.Answer();
        film.Advance(0.1);
        int at = film.Since;
        film.TakeOver(sent);
        Assert.That((film.Stage, film.Since), Is.EqualTo((OpenBoxStage.Shown, at)), "what came is seen from its start");
    }

    [GameData]
    [Test]
    public void TheMouseLinksOnlyTheItemItWasPressedOn()
    {
        var r = new Rig(OpenBoxKind.Capsule, BoardLook.Desktop);
        var (linked, used, dropped) = (new List<string>(), new List<string>(), 0);
        var w = r.Pc.Window;
        w.SlotLinked = linked.Add;
        w.SlotUsed = used.Add;
        w.WindowDrop = () => dropped++;
        r.Press(OpenBoxWindow.Skip);
        r.Press(OpenBoxWindow.One);
        r.Answer(1);
        r.Frames(r.ToReady + 1);
        var slot = new RewardHit(RewardPart.Slot, OpenBoxWindow.Results);
        var b = w.BoxOf(slot);
        double x = b.X + b.Width / 2, y = b.Y + b.Height / 2;
        string first = w.BindingOf(slot);
        w.MouseDown(x, y);
        w.RightDown(x, y);
        Assert.That(used, Is.Empty, "one button at a time");
        w.MouseUp(x, y, true);
        Assert.That(linked, Is.EqualTo(new[] { first }));
        w.MouseDown(x, y);
        w.Show(w.Board with { Result = [w.Board.Result[0] with { Slot = first + "x" }] });
        w.MouseUp(x, y, true);
        Assert.That(linked, Has.Count.EqualTo(1), "another item came into the slot");
        Assert.That(dropped, Is.Zero, "the window was not moved");
    }

    [GameData]
    [Test]
    public void BoxesThatWereSoldMeanwhileSendNothing([ValueSource(nameof(Kinds))] OpenBoxKind kind, [ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Rig(kind, look);
        r.Press(OpenBoxWindow.One);
        r.Frames(20);
        r.Have = 0;
        r.Frames(300);
        Assert.That((r.Uses.Count, r.Film.Stage, r.Film.Ready, r.Closes), Is.EqualTo((0, OpenBoxStage.Rest, true, 0)));
        r.Press(OpenBoxWindow.One);
        r.Frames(300);
        Assert.That(r.Uses, Is.Empty);
        if (kind != OpenBoxKind.Lullu) Assert.That(r.Asked, Has.Count.EqualTo(1), "the shop is offered");
    }

    [GameData]
    [Test]
    public void TenThatBecameNineSendNothing([ValueSource(nameof(Kinds))] OpenBoxKind kind, [ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Rig(kind, look);
        r.Press(OpenBoxWindow.Ten);
        r.Frames(20);
        r.Have = 9;
        r.Frames(300);
        Assert.That((r.Uses.Count, r.Film.Stage, r.Film.Ready), Is.EqualTo((0, OpenBoxStage.Rest, true)));
    }

    [GameData]
    [Test]
    public void NineBoxesAreNotTen([ValueSource(nameof(Kinds))] OpenBoxKind kind)
    {
        var r = new Rig(kind, BoardLook.Desktop) { Have = 9 };
        r.Press(OpenBoxWindow.Ten);
        r.Frames(300);
        Assert.That((r.Uses.Count, r.Film.Stage), Is.EqualTo((0, OpenBoxStage.Rest)));
    }

    [GameData]
    [Test]
    public void TheWindowClosesWhileTheAnswerIsOnItsWay([ValueSource(nameof(Kinds))] OpenBoxKind kind, [ValueSource(nameof(Looks))] BoardLook look, [Values] bool key)
    {
        var r = new Rig(kind, look);
        r.Press(OpenBoxWindow.One);
        r.Frames(r.ToSend + 5);
        if (key) r.C.EscapeKey();
        else if (r.Pc != null) RewardHand.Click(r.Pc.Window, new(RewardPart.Close));
        else r.Hand.Tap(r.Page.Window.Bar, "close");
        Assert.That((r.C.IsClosed, r.Closes), Is.EqualTo((true, 1)));
        r.Answer(1, special: true);
        r.Frames(300);
        Assert.That((r.Uses.Count, r.Closes), Is.EqualTo((1, 1)));
        Assert.That(r.Model.ItemSlots.Keys.Where(static k => k.StartsWith("ItemGacha_") || k.StartsWith("ItemLullu_")), Is.Empty);
    }

    [GameData]
    [Test]
    public void ClosedWhileItOpensNothingIsSent([ValueSource(nameof(Kinds))] OpenBoxKind kind)
    {
        var r = new Rig(kind, BoardLook.Desktop);
        r.Press(OpenBoxWindow.One);
        r.Frames(20);
        r.C.EscapeKey();
        r.Frames(300);
        Assert.That((r.Uses.Count, r.Closes), Is.EqualTo((0, 1)));
    }

    [GameData]
    [Test]
    public void AnAnswerOfAnotherBoxOrAnEmptyOneFreesTheButtons([ValueSource(nameof(Kinds))] OpenBoxKind kind, [ValueSource(nameof(Looks))] BoardLook look, [Values] bool empty)
    {
        var r = new Rig(kind, look);
        r.Press(OpenBoxWindow.One);
        r.Frames(r.ToSend + 5);
        r.Answer(empty ? 0 : 1, mode: empty ? null : 99);
        Assert.That((r.Film.Stage, r.Film.Ready, r.Board.Result.Count), Is.EqualTo((OpenBoxStage.Rest, true, 0)));
        r.Press(OpenBoxWindow.One);
        r.Frames(r.ToSend + 1);
        Assert.That(r.Uses, Has.Count.EqualTo(2));
    }

    [GameData]
    [Test]
    public void AUseThatDoesNotGoOutClosesTheWindow([ValueSource(nameof(Kinds))] OpenBoxKind kind, [ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Rig(kind, look) { UseOk = false };
        r.Press(OpenBoxWindow.One);
        r.Frames(300);
        Assert.That((r.Uses.Count, r.Closes), Is.EqualTo((1, 1)));
    }

    [GameData]
    [Test]
    public void AHeldButtonLeavesTheTooltipsAsTheMoviesDoes()
    {
        // the capsules' belt explains its items only natively, the pets' machine has one part that explains itself
        Rig movie = new(OpenBoxKind.Lullu, BoardLook.Movie), native = new(OpenBoxKind.Lullu, BoardLook.Desktop);
        HeldTooltips.AreTheMovies(movie.Host, native.Host, native.Pc, native.Pc.Window.Width, native.Pc.Window.Height, round: false);
    }

    [GameData]
    [Test]
    public void AnotherLookSendsNothingTwiceAndKeepsWhatCameOut([ValueSource(nameof(Kinds))] OpenBoxKind kind)
    {
        var r = new Rig(kind, BoardLook.Desktop);
        r.Press(OpenBoxWindow.Skip);
        r.Press(OpenBoxWindow.One);
        foreach (var look in new[] { BoardLook.Phone, BoardLook.Movie, BoardLook.Phone, BoardLook.Desktop })
        {
            r.Switch(look);
            if (look != BoardLook.Movie) { r.Box.Open(false); r.Frames(100); Assert.That((r.Board.Skip, r.Film.Stage), Is.EqualTo((true, OpenBoxStage.Waiting)), look.ToString()); }
        }
        Assert.That(r.Uses, Has.Count.EqualTo(1));
        r.Answer(10, special: true);
        var names = r.Board.Result.Select(static i => i.Name).ToList();
        foreach (var look in new[] { BoardLook.Movie, BoardLook.Phone, BoardLook.Desktop })
        {
            r.Switch(look);
            if (look == BoardLook.Movie) continue;
            Assert.That(r.Board.Result.Select(static i => i.Name), Is.EqualTo(names));
            Assert.That(r.Board.Result.All(i => r.Model.ItemSlots.ContainsKey(i.Slot)), Is.True);
            Assert.That(r.Board.Result.Select(static i => i.Special), Is.EqualTo(Enumerable.Range(0, 10).Select(static i => i == 9)));
        }
        Assert.That(r.Closes, Is.Zero);
    }

    [GameData]
    [Test]
    public void TheMachineRollsOnInEveryLook()
    {
        var r = new Rig(OpenBoxKind.Capsule, BoardLook.Desktop);
        var c = (ItemGachaBoxDialogController)r.C;
        var rolls = new HashSet<long>();
        long last = 1;      // the rig's first look plays as 1
        rolls.Add(last);
        c.PlaySound = s => { if (s != ItemGachaBoxDialogController.RollingSound) return 0; rolls.Add(++last); return last; };
        c.StopSound = id => rolls.Remove(id);
        foreach (var look in new[] { BoardLook.Phone, BoardLook.Movie, BoardLook.Desktop, BoardLook.Phone, BoardLook.Desktop })
        {
            r.Switch(look);
            if (look != BoardLook.Movie) Assert.That(rolls, Is.EqualTo(new[] { last }), look.ToString());
        }
        c.Unload();
        Assert.That(rolls, Is.Empty);
    }

    [GameData]
    [Test]
    public void APressThatTheMovieTookOverIsNotSentLater([ValueSource(nameof(Kinds))] OpenBoxKind kind, [ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Rig(kind, look);
        r.Press(OpenBoxWindow.One);
        r.Frames(20);
        r.Switch(BoardLook.Movie);
        r.Switch(look);
        Assert.That((r.Film.Stage, r.Film.Ready), Is.EqualTo((OpenBoxStage.Rest, true)));
        r.Frames(300);
        Assert.That(r.Uses, Is.Empty);
        r.Press(OpenBoxWindow.One);
        r.Frames(r.ToSend + 1);
        Assert.That(r.Uses, Has.Count.EqualTo(1));
    }

    [GameData]
    [Test]
    public void AMovieThatTookOverDoesNotOpenASecondBox([ValueSource(nameof(Kinds))] OpenBoxKind kind, [ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Rig(kind, look);
        r.Press(OpenBoxWindow.One);
        r.Frames(r.ToSend + 5);
        r.Switch(BoardLook.Movie);
        r.Sounds.Clear();
        r.C.OnCallback("onCanOpenBox", [false]);
        for (int i = 0; i < 200; i++) r.Host.Player.Tick();
        Assert.That(r.Sounds, Does.Not.Contain(r.ClickSound), "the movie's machine stands while the box is on its way");
        r.C.OnCallback("onSendOpenBox", [false]);
        r.C.OnCallback("onSendOpenBox", [true]);
        Assert.That(r.Uses, Has.Count.EqualTo(1));
        r.Answer(1);
        r.C.OnCallback("onSendOpenBox", [false]);
        Assert.That(r.Uses, Has.Count.EqualTo(2), "after the answer the movie opens the next");
    }

    [GameData]
    [Test]
    public void AnAnswerThatCameToTheMovieFreesTheDrawnButtons([ValueSource(nameof(Kinds))] OpenBoxKind kind, [ValueSource(nameof(Looks))] BoardLook look, [Values] bool refused)
    {
        var r = new Rig(kind, look);
        r.Press(OpenBoxWindow.One);
        r.Frames(r.ToSend + 5);
        r.Switch(BoardLook.Movie);
        if (refused) r.Word(ItemBoxResult.ResultFailed); else r.Answer(1);
        r.Switch(look);
        Assert.That((r.Film.Stage, r.Film.Ready, r.Board.Result.Count), Is.EqualTo((refused ? OpenBoxStage.Rest : OpenBoxStage.Shown, true, refused ? 0 : 1)));
        r.Press(OpenBoxWindow.One);
        r.Frames(r.ToSend + 1);
        Assert.That(r.Uses, Has.Count.EqualTo(2));
    }

    [GameData]
    [Test]
    public void ARefusalFreesTheButtonsAndSaysWhy([ValueSource(nameof(Kinds))] OpenBoxKind kind, [ValueSource(nameof(Looks))] BoardLook look,
        [Values(ItemBoxResult.ResultFailed, ItemBoxResult.ResultInventoryFull)] int result)
    {
        var r = new Rig(kind, look);
        r.Press(OpenBoxWindow.One);
        r.Frames(20);
        r.Word(result);
        Assert.That(r.Film.Stage, Is.EqualTo(OpenBoxStage.Opening), "nothing is asked for yet");
        r.Frames(r.ToSend);
        r.Word(ItemBoxResult.ResultOpened);
        r.Word(result, item: r.InBag.ItemId + 1);
        Assert.That((r.Film.Stage, r.Asked.Count), Is.EqualTo((OpenBoxStage.Waiting, 0)), "it went well, or it is about another box");
        r.Word(result);
        r.Word(result);
        Assert.That((r.Film.Stage, r.Film.Ready, r.Asked.Count, r.Uses.Count, r.Closes), Is.EqualTo((OpenBoxStage.Rest, true, 1, 1, 0)));
        Assert.That(r.Asked[0].Msg, Is.Not.Empty);
        r.Frames(300);
        r.Press(OpenBoxWindow.One);
        r.Frames(r.ToSend + 1);
        Assert.That(r.Uses, Has.Count.EqualTo(2));
    }

    [GameData]
    [Test]
    public void WithoutAnyAnswerTheButtonsComeBack([ValueSource(nameof(Kinds))] OpenBoxKind kind, [ValueSource(nameof(Looks))] BoardLook look, [Values] bool skip)
    {
        var r = new Rig(kind, look);
        if (skip) r.Press(OpenBoxWindow.Skip);
        r.Press(OpenBoxWindow.One);
        r.Frames(skip ? 1 : r.ToSend + 1);
        r.Frames(OpenBoxFilm.Patience - 20);
        Assert.That(r.Film.Ready, Is.False);
        Assert.That(r.Pc?.Window.Counting ?? r.Page.Window.Counting, Is.True, "the clock runs on");
        r.Frames(40);
        Assert.That((r.Film.Stage, r.Film.Ready, r.Uses.Count), Is.EqualTo((OpenBoxStage.Rest, true, 1)));
        r.Answer(1);
        Assert.That((r.Film.Stage, r.Board.Result.Count), Is.EqualTo((OpenBoxStage.Shown, 1)), "a late answer shows");
        Assert.That(r.Uses, Has.Count.EqualTo(1));
    }

    /// <summary>A hidden machine stands still, but a press that is under way is still sent and waited for.</summary>
    [GameData]
    [Test]
    public void AHiddenBoxOnlyGoesOnForAPress([ValueSource(nameof(Looks))] BoardLook look, [ValueSource(nameof(Kinds))] OpenBoxKind kind)
    {
        var r = new Rig(kind, look);
        NativeWindowHost host = look == BoardLook.Desktop ? r.Pc : r.Page;
        for (int i = 0; i < 20; i++) host.Advance(0.05);        // the window came up
        Assert.That((host.Running, !host.Running || host.Idles), Is.EqualTo((kind == OpenBoxKind.Capsule, true)));
        r.Press(OpenBoxWindow.One);
        r.Frames(1);
        Assert.That((host.Running, host.Idles), Is.EqualTo((true, false)), "it opens");
        r.Frames(r.ToSend);
        Assert.That((r.Uses.Count, host.Running, host.Idles), Is.EqualTo((1, true, false)), "it is waited for");
    }

    /// <summary>The lists of the Lullu and the pet dialog can stand side by side: neither takes or frees a slot of the other.</summary>
    [GameData]
    [Test]
    public void NoTwoBoxesShareASlotOfTheirLists()
    {
        var names = Kinds.SelectMany(k => new Rig(k, BoardLook.Desktop).Model.ItemSlots.Keys).ToList();
        Assert.That(names, Is.Not.Empty);
        Assert.That(names, Is.Unique);
    }

    /// <summary>The box that asks whether missing boxes are paid for buys what it named, not what the last press was for.</summary>
    [GameData]
    [Test]
    public void ThePaidBoxesAreThoseThatWereAskedFor([ValueSource(nameof(Looks))] BoardLook look, [Values] bool ten)
    {
        var r = new Rig(OpenBoxKind.Lullu, look);
        if (r.Board.Pays == null) Assert.Ignore("this box sells none");
        var c = (ItemLulluBoxDialogController)r.C;
        int key = ItemTags.ByName(r.Data.FunctionXmlString("keyItemTag"));
        c.TagCount = tag => tag == key ? 100 : 0;
        c.Mesos = () => long.MaxValue / 4;
        r.Press(ten ? OpenBoxWindow.Ten : OpenBoxWindow.One);
        r.Press(ten ? OpenBoxWindow.One : OpenBoxWindow.Ten);
        Assert.That((r.Asked.Count, r.Uses.Count), Is.EqualTo((2, 0)));
        r.Asked[0].Callback(0, null);
        r.Asked[1].Callback(0, null);
        r.Frames(r.ToSend + 1);
        Assert.That(r.Uses, Is.EqualTo(new[] { ten ? "multiautoPay" : "singleautoPay" }));
    }

    [GameData]
    [Test]
    public void ARareItemSoundsAndHasItsFireworks([ValueSource(nameof(Kinds))] OpenBoxKind kind, [Values(1, 10)] int count)
    {
        var r = new Rig(kind, BoardLook.Desktop);
        r.Press(OpenBoxWindow.Skip); r.Press(count == 1 ? OpenBoxWindow.One : OpenBoxWindow.Ten);
        r.Sounds.Clear();
        r.Answer(count, special: true);
        Assert.That(r.Board.Fireworks, Is.True);
        string[] expected = kind == OpenBoxKind.Capsule ? [ItemGachaBoxDialogController.NormalSound, ItemGachaBoxDialogController.SpecialSound]
            : count == 1 ? [ItemLulluBoxDialogController.OpenSound, ItemLulluBoxDialogController.SpecialSound]
            : [ItemLulluBoxDialogController.OpenSound, ItemLulluBoxDialogController.TenSound, ItemLulluBoxDialogController.SpecialSound];
        Assert.That(r.Sounds, Is.EqualTo(expected));
        r.Frames(200);
        if (kind == OpenBoxKind.Pet) r.Box.CloseCards();
        r.Press(OpenBoxWindow.One);
        r.Answer(1);
        Assert.That(r.Board.Fireworks, Is.False);
    }

    [GameData]
    [Test]
    public void ThePetsThatCameOutArePutAwayOnce([ValueSource(nameof(Looks))] BoardLook look, [Values(1, 10)] int count, [Values] bool key)
    {
        var r = new Rig(OpenBoxKind.Pet, look);
        r.Press(OpenBoxWindow.Skip); r.Press(OpenBoxWindow.One);
        r.Answer(count, item: r.Pet);
        Assert.That(r.Board.Cards.Select(static c => c.Avatar), Is.EqualTo(Enumerable.Range(0, count)));
        if (r.Page != null) Assert.That(r.Page.Window.Cards, Has.Count.EqualTo(count));
        r.Frames(120);
        if (key && look == BoardLook.Phone) r.C.EscapeKey(); else r.Press(OpenBoxWindow.CloseCards);
        Assert.That((r.Board.Cards.Count, r.C.IsClosed, r.Uses.Count), Is.EqualTo((0, false, 1)));
        r.Page?.Window.Settle();
        if (r.Page != null) Assert.That(r.Page.Window.Popup.Hidden, Is.True);
        r.Press(OpenBoxWindow.One);
        Assert.That(r.Uses, Has.Count.EqualTo(2));
    }

    [GameData]
    [Test]
    public void TheCapsuleMachinesRowsGoRoundWithoutAGap()
    {
        var r = new Rig(OpenBoxKind.Capsule, BoardLook.Desktop);
        Assert.That(r.Board.Items, Has.Count.EqualTo(3 * OpenBoxBoard.CapsuleBag));
        Assert.That(r.Board.Listed, Is.Unique);
        for (int f = 0; f < 900; f++)
        {
            var at = Enumerable.Range(0, 3).Select(row => OpenBoxWindow.RowAt(row, f)).Where(static x => x != null).Select(static x => (double)x).ToList();
            // the glass is always full: a slot begins every step
            double left = OpenBoxWindow.Glass.X - OpenBoxWindow.RowX, right = left + OpenBoxWindow.Glass.Width, seen = left;
            foreach (double x in at.Order()) if (x <= seen + 6) seen = Math.Max(seen, x + OpenBoxBoard.CapsuleBag * OpenBoxWindow.RowStep);
            Assert.That(seen, Is.GreaterThanOrEqualTo(right), $"frame {f}");
        }
    }

    [GameData]
    [Test]
    public void TheMouseFindsTheItemsThatRollBy()
    {
        var r = new Rig(OpenBoxKind.Capsule, BoardLook.Desktop);
        var w = r.Pc.Window;
        double x = OpenBoxWindow.Glass.X + 200, y = OpenBoxWindow.RowY + 30;
        var seen = new HashSet<string>();
        w.MouseMove(x, y);
        for (int i = 0; i < 900; i++) { w.Advance(1 / 60.0); if (w.BindingOf(w.Hover) is { } slot) seen.Add(slot); }
        Assert.That(seen, Has.Count.GreaterThanOrEqualTo(20), "under a still mouse the items change");
        Assert.That(seen.All(s => r.C.GetSlotTooltip(s) != null), Is.True);
    }

    [GameData]
    [Test]
    public void NothingTheWindowDoesCostsMemory([ValueSource(nameof(Kinds))] OpenBoxKind kind, [ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Rig(kind, look);
        void Run(int n) { for (int i = 0; i < n; i++) { if (r.Pc != null) r.Pc.Window.Advance(1 / 60.0); else r.Page.Window.Advance(1 / 60.0); } }
        Run(1000);
        Assert.That(Alloc.Least(() => Run(200)), Is.Zero, "at rest");
        r.Press(OpenBoxWindow.Skip);
        r.Press(OpenBoxWindow.Ten);
        r.Answer(10);
        r.Box.CloseCards();
        Run(100);
        Assert.That(Alloc.Least(() => Run(5)), Is.Zero, "while it moves");
        Run(300);
        Assert.That(r.Pc?.Window.Counting ?? r.Page.Window.Counting, Is.EqualTo(kind == OpenBoxKind.Capsule));
    }

    [GameData]
    [Test]
    public void ThePadAsksBeforeABoxIsOpened([ValueSource(nameof(Kinds))] OpenBoxKind kind, [Values(OpenBoxWindow.One, OpenBoxWindow.Ten)] int button)
    {
        var r = new Rig(kind, BoardLook.Desktop);
        r.Press(OpenBoxWindow.Skip);
        RewardHand.PadAsksOnce(r.Pc, button, () => r.Uses.Count);
        Assert.That(r.Uses, Is.EqualTo(new[] { button == OpenBoxWindow.Ten ? "multi" : "single" }));
    }

    [GameData]
    [Test]
    public void ASimpleBoxHasItsOwnButtons([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Rig(OpenBoxKind.Lullu, look, simple: true);
        int broken = 0, tab = -1;
        ((ItemLulluBoxDialogController)r.C).OpenDialog = _ => broken++;
        ((ItemLulluBoxDialogController)r.C).ToggleShopTab = t => tab = t;
        Assert.That((r.Board.Break, r.Board.Pays), Is.EqualTo((true, (bool?)null)));
        r.Press(OpenBoxWindow.Break);
        Assert.That(broken, Is.EqualTo(1));
        if (!r.Board.Styles) return;
        r.Press(OpenBoxWindow.Styles);
        Assert.That(tab, Is.EqualTo(ItemLulluBoxDialogController.StyleShopTab));
    }

    /// <summary>A Lullu box grows with its list after it was made: the mouse still finds what is at its foot.</summary>
    [Test]
    [GameData]
    public void AllButtonsAreOnThePanelThatTakesTheMouse([ValueSource(nameof(Kinds))] OpenBoxKind kind, [Values] bool simple)
    {
        if (simple && kind != OpenBoxKind.Lullu) return;
        var r = new Rig(kind, BoardLook.Desktop, simple: simple);
        var panel = (AsDisplayObject)r.Host.Child("m_panel");
        var w = r.Pc.Window;
        if (simple) Assert.That(w.ShownRows, Is.EqualTo(OpenBoxWindow.MostRows));
        Assert.That(panel.height, Is.EqualTo(w.Height).Within(0.1));
        for (int i = OpenBoxWindow.One; i < OpenBoxWindow.CloseCards; i++)
            if (w.Has(i) && w.BoxOf(new(RewardPart.Button, i)) is var b) Assert.That(b.Y + b.Height, Is.LessThanOrEqualTo(panel.y + panel.height), $"button {i}");
    }

    /// <summary>One item that came out: its slot shows it and has the frame, also when its name takes two lines.</summary>
    [Test]
    [GameData]
    public void OnAPhoneTheSlotOfTheOneItemThatCameHasItsPictureAndItsFrame([ValueSource(nameof(Kinds))] OpenBoxKind kind, [Values(1, 1.5, 2)] double text)
    {
        var r = new Rig(kind, BoardLook.Phone, screen: new PhoneScreen(2400, 1080, 400), text: text);
        r.Press(OpenBoxWindow.One);
        r.Answer(1, item: r.LongName);
        r.Frames(200);
        if (r.Board.Cards.Count > 0) r.Press(OpenBoxWindow.CloseCards);
        var w = r.Page.Window;
        var names = w.Item.Parts.Where(p => p.Name.StartsWith("came 0 name")).ToList();
        if (text > 1) Assert.That(names, Has.Count.EqualTo(2));
        // what came out is told about at once
        var slot = r.Hand.Part(w.Item, "came 0");
        Assert.That((slot.Binding, slot.Chosen), Is.EqualTo((r.Board.Result[0].Slot, true)));
        foreach (var p in names) Assert.That((p.Binding ?? "", p.Chosen, p.Tap == null), Is.EqualTo(("", false, true)), p.Name);
    }

    [Test]
    [GameData]
    public void ThePhonesPageFitsEveryScreen([ValueSource(nameof(Kinds))] OpenBoxKind kind, [Values(1, 1.5, 2)] double text)
    {
        foreach (var screen in BoardHand.Screens)
        {
            var r = new Rig(kind, BoardLook.Phone, screen: screen, text: text);
            var w = r.Page.Window;
            var place = w.FilmPlace;        // its canvas puts the picture there once
            foreach (int came in new[] { 0, 1, 10 })
            {
                string when = $"{kind}, {came} came out, {screen.Width} x {screen.Height}";
                if (came > 0) { if (!r.Board.Skip) r.Press(OpenBoxWindow.Skip); r.Press(came == 1 ? OpenBoxWindow.One : OpenBoxWindow.Ten); r.Answer(came, item: kind == OpenBoxKind.Pet ? r.Pet : 0); r.Frames(200); }
                if (r.Board.Cards.Count > 0)
                {
                    foreach (var p in w.Popup.Parts) Assert.That(w.Popup.Box.Has(p.Box), Is.True, $"{when}: {p.Name}");
                    for (int i = 1; i < w.Cards.Count; i++) Assert.That(w.Cards[i - 1].Box.Meets(w.Cards[i].Box), Is.False, when);
                    r.Press(OpenBoxWindow.CloseCards);
                }
                r.Hand.PartsFit(when);
                foreach (var p in w.Items.Parts) if (p.Name.StartsWith("heading")) Assert.That(p.Label, Does.Not.EndWith("\u2026"), $"{when}: the heading breaks instead");
                Assert.That(w.FilmPlace.Box is { Empty: false } film && w.Item.Box.Has(film) && film.H >= w.M.S(280), Is.True, $"{when}: {w.FilmPlace.Box}");
                Assert.That(w.FilmPlace, Is.EqualTo(place), when);
                foreach (var p in w.Item.Parts) Assert.That(p.Box.Meets(w.FilmPlace.Box), Is.False, $"{when}: {p.Name} over the machine");
            }
        }
    }

    /// <summary>The phone's page shows the machine whole: the head of each of its looks and both wings stay inside the part it cuts out, at every step of the film.</summary>
    [Test]
    [GameData]
    public void ThePhonesPageShowsTheWholeMachine()
    {
        const int leftWing = 70, rightWing = 72;
        var r = new Rig(OpenBoxKind.Capsule, BoardLook.Movie);
        var part = PhoneOpenBoxWindow.FilmPart(OpenBoxKind.Capsule);
        var machine = (AsMovieClip)r.Host.Child("m_machine");
        AsMovieClip Emblem() => (AsMovieClip)r.Host.Child("emblem", r.Host.Child("m_emblem", r.Host.Child("m_top", machine)));
        AsDisplayObject At(AsContainer of, int depth) => of.Children.Single(c => c.Depth == depth);
        void Inside(AsDisplayObject o, string what)
        {
            var b = o.GetBounds(machine.Parent);
            Assert.That(b.X >= part.X && b.Y >= part.Y && b.X + b.W <= part.X + part.Width && b.Y + b.H <= part.Y + part.Height, Is.True, $"{what}: {b} in {part}");
        }
        for (int look = 1; look <= 4; look++)
            for (int frame = 1; frame <= machine.totalFrames; frame += frame < 100 ? 1 : 20)
            {
                r.Host.Invoke(machine, "gotoAndStop", frame);
                r.Host.Invoke(Emblem(), "gotoAndStop", FormattableString.Invariant($"emblem_0{look}"));
                Inside(((AsContainer)Emblem().Children[0]).Children[0], $"head {look}, frame {frame}");
                foreach (int wing in new[] { leftWing, rightWing })
                {
                    var clip = (AsMovieClip)At(machine, wing);
                    for (int beat = 1; look == 1 && beat <= clip.totalFrames; beat++)
                    {
                        r.Host.Invoke(clip, "gotoAndStop", beat);
                        Inside(clip, $"wing {wing}, frame {frame}, beat {beat}");
                    }
                }
            }
    }

    /// <summary>The window is dragged by its title bar and keeps its place in every look.</summary>
    [GameData]
    [TestCaseSource(nameof(Kinds))]
    public void TheBarMovesTheWindow(OpenBoxKind kind)
    {
        var r = new Rig(kind, BoardLook.Desktop);
        RewardHand.BarKeepsThePlace(r.Pc.Window, () => r.Host, r.C, r.Switch);
    }

    /// <summary>At every window and interface size all that can be pressed is on the screen; nothing changes at 100 %.</summary>
    [Test]
    [GameData]
    public void AllThatCanBePressedIsOnTheScreenAtEveryInterfaceSize([ValueSource(nameof(Kinds))] OpenBoxKind kind, [Values(0, 1, 10)] int came,
        [Values(100, 130, 150, 200)] int percent)
    {
        var r = new Rig(kind, BoardLook.Desktop);
        if (came > 0)
        {
            r.Press(came == 10 ? OpenBoxWindow.Ten : OpenBoxWindow.One);
            r.Frames(200);
            r.Answer(came);
            r.Frames(200);
        }
        var w = r.Pc.Window;
        Assert.That(w.Board.Result.Count, Is.EqualTo(came));
        foreach (var (wide, high) in new[] { (1280, 720), (1366, 768), (1920, 1080), (2560, 1440), (3440, 1440), (3840, 2160) })
        {
            string at = $"{wide}x{high} at {percent} %";
            float player = 1 / GameOption.Interface.ScaledViewportFactor(wide, high, 1f, percent), own = r.C.StageScale(wide, high, player);
            if (percent == 100) Assert.That(own, Is.EqualTo(player), at);
            else Assert.That(own, Is.LessThanOrEqualTo(player), at);
            (r.Host.Player.StageW, r.Host.Player.StageH) = (Math.Floor(wide / own), Math.Floor(high / own));
            r.C.Layout(r.Host.Player.StageW, r.Host.Player.StageH);
            var (x, y) = ((float)((AsDisplayObject)r.Host.Entity).x, (float)((AsDisplayObject)r.Host.Entity).y);
            void On(RewardHit h)
            {
                var b = w.BoxOf(h);
                Assert.That(y + b.Y, Is.GreaterThanOrEqualTo(0), $"{at}: {h}");
                Assert.That(y + b.Y + b.Height, Is.LessThanOrEqualTo(r.Host.Player.StageH), $"{at}: {h}");
                Assert.That(x + b.X, Is.GreaterThanOrEqualTo(0), $"{at}: {h}");
                Assert.That(x + b.X + b.Width, Is.LessThanOrEqualTo(r.Host.Player.StageW), $"{at}: {h}");
            }
            On(new(RewardPart.Close));
            for (int i = OpenBoxWindow.One; i <= OpenBoxWindow.CloseCards; i++) if (w.Has(i)) On(new(RewardPart.Button, i));
            for (int i = 0; i < came; i++) On(new(RewardPart.Slot, OpenBoxWindow.Results + i));
            // a third row of a Lullu box moves it up and its buttons down
            if (kind == OpenBoxKind.Lullu)
                Assert.That((r.Host.Player.StageH - OpenBoxWindow.BoxHigh) / 2 - OpenBoxWindow.RaisedBy(24) + 832.65, Is.LessThanOrEqualTo(r.Host.Player.StageH), at);
        }
    }

    /// <summary>A phone's page has the scale of the screen.</summary>
    [Test]
    [GameData]
    public void ThePhonesPageKeepsItsScale([ValueSource(nameof(Kinds))] OpenBoxKind kind)
    {
        var r = new Rig(kind, BoardLook.Phone);
        Assert.That(r.C.StageScale(1280, 720, 1f), Is.EqualTo(1f));
    }
}

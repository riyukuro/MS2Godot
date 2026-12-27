using System.Linq;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Quest;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The window that opens a stack of boxes drawn without its movie, on the desktop and on the phone.</summary>
[DataFixture]
public class ItemMultiOpenBoxDrawnTests
{
    static readonly BoardLook[] Looks = { BoardLook.Desktop, BoardLook.Phone }, AllLooks = { BoardLook.Movie, BoardLook.Desktop, BoardLook.Phone };

    sealed class Rig
    {
        public readonly ItemMultiOpenBoxController C = new(3);
        public readonly UiModel Model;
        public readonly List<ItemBoxRequest> Sent = new();
        public readonly int Box;
        public long Now = 10_000;
        public int Closes, BagClosed, BagOpened;
        public Item InBag;
        public MultiOpenWindowHost Pc;
        public PhoneMultiOpenHost Page;
        readonly MovieSource src;
        public UiHost Host;
        public PhoneScreen? Screen;
        public double Text = 1, Clock;

        public Rig(BoardLook look, bool global = false, PhoneScreen? screen = null, double text = 1)
        {
            (Screen, Text) = (screen, text);
            var packs = new PackSet(DataSets.Dir());
            src = TestData.Movies(packs);
            Model = new UiModel(GameTables.Shared(packs, "en")) { HasLocalPlayer = true };
            Box = ItemSweep.All(packs, Model.Tables.Items).First(static d => d.FunctionName == "OpenItemBox").Id;
            InBag = Item.Create(Model.Tables.Items, Box, 1);
            InBag.Uid = 77;
            C.NowMs = () => Now;
            C.FindItemById = id => id == Box ? InBag : null;
            C.Send = Sent.Add;
            C.Closing += () => Closes++;
            if (global) (C.CloseBag, C.ReopenBag) = (() => { BagClosed++; return true; }, () => BagOpened++);
            C.State.Open(Box, 1, "k", 5);
            Load(look);
        }

        public void Load(BoardLook look)
        {
            (Pc, Page, C.Native) = (null, null, null);
            Player p;
            if (look == BoardLook.Desktop) p = (Pc = new MultiOpenWindowHost(C)).Player;
            else if (look == BoardLook.Phone)
            {
                p = (Page = new PhoneMultiOpenHost(C, new PhoneMultiOpenWindow(PhoneHand.KitOf(Screen, Text)))).Player;
                Page.Window.Clock = () => Clock;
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

        public MultiOpenBoard Board => Pc?.Window.Board ?? Page.Window.Board;
        public string Shown => Pc != null || Page != null ? Board.Count : (string)Host.Get(Host.Child("m_count"), "text");
        public void Later(long ms) { Now += ms; C.Tick(); }

        public void Tap(double x, double y)
        {
            Page.Window.MouseDown(x, y);
            Page.Window.MouseUp(x, y, false);
            Clock += 0.02;
            Page.Window.Settle();
        }

        public void Cancel()
        {
            if (Pc != null) { RewardHand.Click(Pc.Window, new(RewardPart.Button)); return; }
            var b = Page.Window.Popup.Find("cancel").Box;
            Tap(b.X + b.W / 2.0, b.Y + b.H / 2.0);
        }
    }

    [GameData]
    [Test]
    public void TheStackIsOpenedInPartsAndCounted([ValueSource(nameof(AllLooks))] BoardLook look)
    {
        var r = new Rig(look);
        string text = r.Model.Tables.Common("s_item_multi_open_box_count");
        Assert.That(r.Shown, Is.EqualTo(ClientFormat.Format(text, 0, 5)));
        r.Later(501); r.Later(1000);
        Assert.That(r.Sent, Is.EqualTo(new[] { new ItemBoxRequest(r.Box, 1, 3, "k") }), "one request until its answer");
        r.C.OnItemBox(new ItemBoxResult(r.Box, 3, ItemBoxResult.ResultOpened));
        Assert.That(r.Shown, Is.EqualTo(ClientFormat.Format(text, 3, 5)));
        r.Later(101);
        Assert.That(r.Sent, Has.Count.EqualTo(2));
        r.C.OnItemBox(new ItemBoxResult(r.Box, 2, ItemBoxResult.ResultOpened));
        Assert.That((r.Closes, r.C.State.Active), Is.EqualTo((1, false)));
        Assert.That(r.Model.ItemSlots, Does.Not.ContainKey(r.C.TypeName));
    }

    [GameData]
    [Test]
    public void AnotherLookWhileARequestIsOutSendsNothingTwice()
    {
        var r = new Rig(BoardLook.Desktop, global: true);
        r.Later(501);
        foreach (var look in new[] { BoardLook.Phone, BoardLook.Movie, BoardLook.Desktop, BoardLook.Phone })
        {
            r.Switch(look);
            r.Later(1000);
        }
        Assert.That((r.Sent.Count, r.Closes, r.BagClosed, r.BagOpened), Is.EqualTo((1, 0, 1, 0)));
        r.C.OnItemBox(new ItemBoxResult(r.Box, 3, ItemBoxResult.ResultOpened));
        Assert.That(r.Board.Count, Is.EqualTo(ClientFormat.Format(r.Model.Tables.Common("s_item_multi_open_box_count"), 3, 5)));
        r.Later(101);
        Assert.That(r.Sent, Has.Count.EqualTo(2));
        r.C.Close();
        Assert.That(r.BagOpened, Is.EqualTo(1), "the global client's bag comes back");
    }

    [GameData]
    [Test]
    public void ABoxThatWasSoldMeanwhileEndsTheOpening([ValueSource(nameof(AllLooks))] BoardLook look)
    {
        var r = new Rig(look);
        r.Later(501);
        r.C.OnItemBox(new ItemBoxResult(r.Box, 3, ItemBoxResult.ResultOpened));
        r.InBag = null;
        r.Later(101); r.Later(1000);
        Assert.That((r.Sent.Count, r.Closes), Is.EqualTo((1, 1)));
    }

    [GameData]
    [Test]
    public void TheButtonAndTheKeyStopIt([ValueSource(nameof(Looks))] BoardLook look, [Values] bool key)
    {
        var r = new Rig(look);
        if (key) r.C.EscapeKey(); else r.Cancel();
        r.Later(5000);
        r.C.OnItemBox(new ItemBoxResult(r.Box, 3, ItemBoxResult.ResultOpened));
        r.Later(5000);
        Assert.That((r.Sent.Count, r.Closes), Is.EqualTo((0, 1)));
    }

    [GameData]
    [Test]
    public void AFingerBesideThePanelStopsNothing()
    {
        var r = new Rig(BoardLook.Phone);
        r.Tap(200, 200); r.Tap(200, 200);
        Assert.That((r.Closes, r.Page.Window.Popup.Hidden), Is.EqualTo((0, false)));
        r.Later(501);
        Assert.That(r.Sent, Has.Count.EqualTo(1));
    }

    [GameData]
    [Test]
    public void ThePadStandsOnTheButtonThatStopsIt()
    {
        var r = new Rig(BoardLook.Desktop);
        var f = PadWalk.On(r.Pc);
        PadWalk.ReachesAll(f);
        PadWalk.CostsNothing(f);
        Assert.That(f.At.Kind, Is.EqualTo((int)RewardPart.Button));
        f.Act(Pad.PadAct.Confirm);
        Assert.That(r.Closes, Is.EqualTo(1));
        RewardHand.RestCostsNothing(r.Pc.Window);
    }

    [GameData]
    [Test]
    public void ThePhonesPanelFitsEveryScreen([Values(1, 1.5, 2)] double text)
    {
        foreach (var screen in BoardHand.Screens)
        {
            var w = new Rig(BoardLook.Phone, screen: screen, text: text).Page.Window;
            string when = $"{screen.Width} x {screen.Height}";
            Assert.That(w.Popup.Box.Y >= w.M.SafeTop && w.Popup.Box.Bottom <= w.M.SafeBottom, Is.True, when);
            foreach (var p in w.Popup.Parts) Assert.That(w.Popup.Box.Has(p.Box), Is.True, $"{when}: {p.Name}");
            foreach (var p in w.Popup.Parts.Where(static p => p.Tap != null)) Assert.That(p.Box.H, Is.GreaterThanOrEqualTo(w.M.Tap), when);
            Assert.That(w.Popup.Find(PhoneMultiOpenWindow.BoxSlot).Binding, Is.Not.Null);
        }
    }

    /// <summary>The window is dragged by its title bar and keeps its place in every look.</summary>
    [GameData]
    [Test]
    public void TheBarMovesTheWindow()
    {
        var r = new Rig(BoardLook.Desktop);
        RewardHand.BarKeepsThePlace(r.Pc.Window, () => r.Host, r.C, r.Switch);
    }
}

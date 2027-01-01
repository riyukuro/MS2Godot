using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The box of a talk's gamble as the engine draws it for a mouse and as a phone's page: the talk goes on once for each time it
/// opens, whatever form shows it and whatever is pressed (needs MS2_DATA).</summary>
[DataFixture]
public class GambleWindowTests
{
    const int Mesos = 90000001;

    sealed class Rig
    {
        public readonly GambleDialogController C;
        public readonly ProgressHand Hand;
        public readonly List<Item> Items = [];
        public readonly UiModel Model = ProgressData.Of.Model(50);
        public int Next, Line = 760;
        readonly int[] ids;

        public Rig(bool phone, PhoneScreen? screen = null, double text = 1)
        {
            var tables = Model.Tables;
            // the longest names of the data's first weapons: they have to fit as well
            ids = [.. Enumerable.Range(13000001, 4000).Where(i => tables.Items.Get(i) != null && !string.IsNullOrEmpty(tables.ItemName(i))).OrderByDescending(i => tables.ItemName(i).Length).Take(3)];
            if (ids.Length < 3 || tables.Items.Get(Mesos) == null) Assert.Ignore("no items in this data");
            C = new GambleDialogController
            {
                LowerCutGlobalY = () => Line, RewardItems = () => Items.ToArray(), ClearReward = Items.Clear, SendTalkNext = () => Next++,
            };
            Hand = new(C, Model, phone, () => { var h = new GambleWindowHost(C); return (h, h.Window); },
                kit => { var page = new PhoneGambleWindow(kit); C.Native = page.View; return (page, new PhoneProgressHost(C, page, () => { if (C.Native == page.View) C.Native = null; })); },
                screen, text);
        }

        public GambleView View => C.Native;
        public PhoneGambleWindow Page => (PhoneGambleWindow)Hand.Page;

        public void Give(int many, bool money = false)
        {
            Items.Clear();
            for (int i = 0; i < many; i++)
            {
                var item = Item.Create(Model.Tables.Items, money && i == many - 1 ? Mesos : ids[i], 1 + i);
                item.Uid = 500 + i;
                Items.Add(item);
            }
            C.OnGamble(GambleMessage.Open);
        }

        public int There => Enumerable.Range(0, GambleDialogController.MaxResults).Count(i => i < View.Results.Count && View.Film.ItemAt(i) >= 0);
    }

    [GameData, Test]
    public void TheFirstRowTakesNoPressWhenItHasJustComeOut()
    {
        var r = new Rig(true);
        r.Hand.Run(3);
        r.Give(3);
        for (int i = 0; i < 600 && r.Page.Touched.Empty; i++) r.Hand.Run(1 / 60.0);
        r.Hand.Tap("item 0");
        Assert.That(r.Page.Popup.Hidden, Is.True, "the finger was on the talk");
        r.Hand.Run(0.4);
        r.Hand.Tap("item 0");
        Assert.That(r.Page.Popup.Hidden, Is.False);
    }

    [GameData, Test]
    public void TheTalkGoesOnOnceWhenSomethingIsOut([Values] bool phone, [Values(1, 2, 3)] int many)
    {
        var r = new Rig(phone);
        r.Hand.Run(3);
        Assert.That((r.Next, r.View.Results.Count, r.There), Is.EqualTo((0, 0, 0)), "a closed box says nothing");
        r.Give(many);
        r.Hand.Run(1.5);
        Assert.That((r.Next, r.There), Is.EqualTo((0, 0)), "not before the lid is open");
        r.Hand.Run(0.3);
        Assert.That(r.Next, Is.EqualTo(1));
        r.Hand.Run(5);
        Assert.That((r.Next, r.There, r.C.ResultAnswers, r.C.IsClosed), Is.EqualTo((1, many, 1, false)));
        Assert.That(r.View.Film.Counts, Is.False, "it stands");
    }

    /// <summary>What came out tells about itself once it has come to rest, not on its way.</summary>
    [GameData, Test]
    public void AnItemTellsAboutItselfOnceItRests()
    {
        var r = new Rig(false);
        r.Give(3);
        for (int frame = 0, asked = 0; frame < 300; frame++)
        {
            r.Hand.Run(1.0 / 60);
            int rest = Enumerable.Range(0, 3).Count(i => r.View.Film.ItemAt(i) == GambleFilm.ItemFrames - 1);
            Assert.That(Enumerable.Range(0, 3).Count(i => r.Hand.Pc.PlaceOf(new PlaceHit((int)GambleSpot.Item, i)) != null), Is.EqualTo(rest), $"frame {frame}");
            if (rest > asked) asked = rest;
            if (frame == 299) Assert.That(asked, Is.EqualTo(3));
        }
    }

    /// <summary>Money says its amount in its line and has nothing more to tell.</summary>
    [GameData, Test]
    public void MoneyTellsNothingMore()
    {
        var r = new Rig(false);
        r.Give(2, money: true);
        r.Hand.Run(5);
        var window = ((GambleWindowHost)r.Hand.PcHost).Window;
        Assert.That(window.SlotOf(new PlaceHit((int)GambleSpot.Item, 0)), Is.Not.Null);
        Assert.That(window.SlotOf(new PlaceHit((int)GambleSpot.Item, 1)), Is.Null);
        r.Hand.Switch(true);
        Assert.That((r.Hand.Has("item 0"), r.Hand.Has("item 1")), Is.EqualTo((true, false)));
    }

    /// <summary>The box is heard once for each time it opens, also when it goes on in the other form.</summary>
    [GameData, Test, NonParallelizable]
    public void TheBoxIsHeardOnce([Values] bool phone)
    {
        int heard = 0;
        UiSound.Requested = (name, _) => { if (name == GambleFilm.Sound) heard++; };
        try
        {
            var r = new Rig(phone);
            r.Hand.Run(3);
            Assert.That(heard, Is.Zero, "a closed box is silent");
            r.Give(3);
            r.Hand.Run(1);
            r.Hand.Switch(!phone);
            r.Hand.Run(5);
            Assert.That(heard, Is.EqualTo(1));
            r.Give(1);
            r.Hand.Run(5);
            Assert.That((heard, r.View.Film.Times), Is.EqualTo((2, 2)));
        }
        finally { UiSound.Requested = null; }
    }

    [GameData, Test]
    public void AnAnswerThatOpensNothingChangesNothing([Values] bool phone)
    {
        var r = new Rig(phone);
        r.C.OnGamble(0);
        r.C.OnGamble(GambleMessage.Open);       // and nothing was rewarded
        r.Hand.Run(5);
        Assert.That((r.Next, r.C.Opened, r.View.Results.Count, r.View.Film.Opened), Is.EqualTo((0, 0, 0, false)));
    }

    /// <summary>Whatever the server says: other results open nothing, and no amount, missing item or fourth item breaks the box or keeps the talk waiting.</summary>
    [GameData, Test]
    public void OddAnswersBreakNothing([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Items.Add(Item.Create(r.Model.Tables.Items, Mesos, 1));
        foreach (byte result in new byte[] { 0, 2, 255 }) r.C.OnGamble(result);
        r.Hand.Run(5);
        Assert.That((r.Next, r.C.Opened, r.Items.Count), Is.EqualTo((0, 0, 1)));
        r.Give(3, money: true);
        foreach (int many in new[] { 3, 4 })
        {
            r.Give(3, money: true);
            r.C.ClearReward();
            for (int i = 0; i < many; i++)
            {
                var item = Item.Create(r.Model.Tables.Items, Mesos, 1);
                item.Count = int.MaxValue;
                r.Items.Add(i == 1 ? null : item);
            }
            int next = r.Next;
            r.C.OnGamble(GambleMessage.Open);
            r.Hand.Run(5);
            Assert.That((r.Next, r.View.Results.Count, r.Items.Count), Is.EqualTo((next + 1, 3, 0)), $"{many} items");
            if (phone) r.Hand.PartsFit($"{many} items");
            r.Hand.Switch(!phone);
            r.Hand.Run(1);
            r.Hand.Switch(phone);
            Assert.That(r.Hand.Errors, Is.Empty);
        }
    }

    [GameData, Test]
    public void TheNextGambleOpensItAgain([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Give(3);
        r.Hand.Run(5);
        r.Give(1, money: true);
        Assert.That((r.There, r.View.Results.Count, r.View.Results[0].Money), Is.EqualTo((0, 1, true)), "what was out is gone while it opens");
        r.Hand.Run(5);
        Assert.That((r.Next, r.There, r.C.Binds.Count), Is.EqualTo((2, 1, 1)));
    }

    [GameData, Test]
    public void ASecondAnswerWhileItOpensStillAnswersTheTalkOnce([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Give(1);
        r.Hand.Run(0.5);
        r.Give(2);
        r.Hand.Run(5);
        Assert.That((r.Next, r.There), Is.EqualTo((1, 2)));
    }

    [GameData, Test]
    public void TheOtherFormGoesOnWhereThisOneWas([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Give(3);
        r.Hand.Run(1);
        r.Hand.Switch(!phone);
        Assert.That((r.Next, r.View.Results.Count, r.View.Film.Opened), Is.EqualTo((0, 3, true)));
        r.Hand.Run(5);
        Assert.That((r.Next, r.There), Is.EqualTo((1, 3)));
        r.Hand.Switch(phone);
        r.Hand.Run(5);
        Assert.That((r.Next, r.There), Is.EqualTo((1, 3)), "what is out stays out and is not told again");
        Assert.That(r.Hand.Errors, Is.Empty);
    }

    [GameData, Test]
    public void ClosedBeforeItIsOpenItTellsNothing([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Give(2);
        r.Hand.Run(0.5);
        r.C.Close();
        r.Hand.Run(5);
        Assert.That((r.Next, r.C.Binds.Count), Is.EqualTo((0, 0)));
    }

    [GameData, Test]
    public void ItStandsOnTheTalksEdge([Values(760, -1)] int line)
    {
        var r = new Rig(false) { Line = line };
        r.C.Layout(1920, 1080);
        var (x, y) = r.Hand.PcHost.Entity.LocalToGlobal(0, 0);
        Assert.That((x, y), Is.EqualTo((583.0, (line < 0 ? 0 : line - GambleWindow.MovieHigh) - GambleWindow.OriginY)));
    }

    [GameData, Test]
    public void AFingerGetsAnItemAndLeavesTheRestToTheTalk()
    {
        var r = new Rig(true);
        Assert.That(r.Page.Touched.Empty, Is.True, "a closed box is not in the way of the talk");
        int told = 0;
        r.Page.TouchedChanged = () => told++;
        r.Give(3);
        r.Hand.Run(5);
        Assert.That((r.Page.Touched.Empty, told > 0), Is.EqualTo((false, true)));
        Assert.That(r.Page.Touched.Bottom, Is.LessThanOrEqualTo(r.Page.M.Screen.Height * r.View.Cut + 1), "nothing over the talk's text");
        r.Hand.Tap("item 1");
        Assert.That(r.Page.Popup.Hidden, Is.False);
        Assert.That((r.C.EscapeKey(), r.Page.Popup.Hidden, r.C.IsClosed), Is.EqualTo((true, true, false)), "Back closes the item");
        Assert.That((r.C.EscapeKey(), r.C.IsClosed), Is.EqualTo((false, false)), "then it is the talk's");
        Assert.That(r.Next, Is.EqualTo(1));
    }

    [GameData, Test]
    public void ThePageFitsEveryPhone([Values(1, 1.5)] double text)
    {
        foreach (var screen in new PhoneScreen[] { PhonePartsTests.Phone, new(2400, 1080, 400, Left: 110), new(1280, 720, 267, Left: 60), new(1280, 720, 320) })
            foreach (int many in new[] { 1, 2, 3 })
            {
                var r = new Rig(true, screen, text);
                r.Give(many, money: true);
                r.Hand.Run(5);
                string when = $"{screen} {many}";
                r.Hand.PartsFit(when + ", money too");
                r.Give(many);
                r.Hand.Run(5);
                r.Hand.PartsFit(when);
                var rows = Enumerable.Range(0, many).Select(i => r.Hand.Part("item " + i).Box).ToArray();
                Assert.That(rows.All(b => b.H >= r.Page.M.Tap && b.W >= r.Page.M.Tap), Is.True, when + ": large enough for a finger");
                Assert.That(rows.Zip(rows.Skip(1)).All(p => p.First.Bottom <= p.Second.Y), Is.True, when + ": one beside the other");
                Assert.That(r.Page.Place.Y - GambleWindow.OriginY * r.Page.Place.Scale, Is.GreaterThanOrEqualTo(r.Page.Box.Box.Y - 1), when + ": the top row is on the screen");
            }
    }
}

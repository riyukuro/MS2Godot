using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The appraise of a treasure map as the engine draws it for a mouse and as a phone's page: one press is one request, and an answer
/// that is refused, late or for another map does no harm (needs MS2_DATA).</summary>
[DataFixture]
public class ItemTreasureMapWindowTests
{
    const long First = 601;

    sealed class Rig
    {
        public readonly ItemTreasureMapDialogController C;
        public readonly ProgressHand Hand;
        public readonly List<Item> Maps = [];
        public readonly List<TreasureMapCostRequest> Asked = [];
        public readonly List<(long Uid, string Argument)> Uses = [];
        public readonly List<int> Notices = [];
        public readonly List<string> Sounds = [];
        public long Mesos = 1_000_000, Time = 1000;
        public readonly UiModel Model = ProgressData.Of.Model(50);
        public readonly int Prize;

        public Rig(bool phone, int maps = 8, PhoneScreen? screen = null, double text = 1, string argument = "")
        {
            var tables = Model.Tables;
            var ids = Enumerable.Range(30001000, 400).Where(i => tables.Items.Get(i)?.FunctionName == ItemTreasureMapDialogController.Function).ToArray();
            if (ids.Length == 0) Assert.Ignore("no treasure map in this data");
            Prize = Enumerable.Range(11300001, 2000).First(i => tables.Items.Get(i) != null && !string.IsNullOrEmpty(tables.ItemName(i)));
            for (int i = 0; i < maps; i++)
            {
                var item = Item.Create(tables.Items, ids[i % ids.Length], 1);
                item.Uid = First + i;
                Maps.Add(item);
            }
            C = new ItemTreasureMapDialogController
            {
                CategoryItems = _ => Maps, FindByUid = u => Maps.FirstOrDefault(m => m.Uid == u), Send = Asked.Add, Mesos = () => Mesos,
                RequestUse = (item, a) => { Uses.Add((item.Uid, a)); return true; }, CommonNotice = Notices.Add, PlaySound = Sounds.Add,
                Clock = () => Time, LowerCutGlobalY = static () => 760, IllustGlobalX = static () => 480,
            };
            C.SetFree(argument);
            Hand = new(C, Model, phone, () => { var h = new ItemTreasureMapWindowHost(C); return (h, h.Window); },
                kit => { var page = new PhoneTreasureMapWindow(kit); C.Native = page.View; return (page, new PhoneProgressHost(C, page, () => { if (C.Native == page.View) C.Native = null; })); },
                screen, text) { Each = C.Tick };
        }

        public ItemTreasureMapView View => C.Native;
        public void Pick(int map) { if (Hand.Page != null) Hand.Tap("map " + map); else Hand.Click(TreasureMapSpot.Item, map); }
        /// <summary>A press where the button is, lit or not.</summary>
        public void Press() { if (Hand.Page != null) Hand.Tap("submit"); else Hand.Click(TreasureMapSpot.Submit); }
        public void Cost(int map, long amount = 100) => C.OnItemScript(new ItemScriptTreasureMap.Cost(First + map, amount));
        public void Result(bool ok, int used = -1)
        {
            if (used >= 0) Maps.RemoveAll(m => m.Uid == First + used);
            C.OnItemScript(new ItemScriptTreasureMap.Result(ok, ok ? Prize : 0, ok ? 4 : 0));
        }
        public void Wait(double seconds) { Time += (long)(seconds * 1000); Hand.Run(0.5); }
    }

    [GameData, Test]
    public void APageThatHasJustComeTakesNoPress()
    {
        var r = new Rig(true);
        r.Hand.Close();
        r.Hand.Waits = 0;
        r.Hand.Reopen(true);
        int asked = r.Asked.Count;
        r.Pick(1);
        Assert.That(r.Asked.Count, Is.EqualTo(asked), "the finger was on what opened it");
        r.Hand.Run(0.4);
        r.Pick(1);
        Assert.That(r.Asked.Count, Is.EqualTo(asked + 1));
    }

    [GameData, Test]
    public void OnePressIsOneRequest([Values] bool phone)
    {
        var r = new Rig(phone);
        Assert.That((r.View.Items.Count, r.View.Ready, r.Asked.Count), Is.EqualTo((8, false, 0)));
        r.Pick(2);
        r.Pick(2);
        Assert.That(r.Asked.Select(a => a.Uid), Is.EqualTo(new[] { First + 2 }), "a double press asks one price");
        r.Press();
        Assert.That(r.Uses, Is.Empty, "no appraise before the price is there");
        r.Cost(2);
        r.Hand.Run(0.5);
        Assert.That((r.View.Ready, r.View.Shown != null, r.View.Title != "", r.View.Price != ""), Is.EqualTo((true, true, true, true)));
        r.Press();
        r.Press();
        r.Hand.Run(0.5);
        r.Press();
        Assert.That(r.Uses, Is.EqualTo(new[] { (First + 2, "") }), "one appraise until the answer comes");
        Assert.That((r.View.Waits, r.View.Ready), Is.EqualTo((true, false)));
        r.Result(true, used: 2);
        r.Hand.Run(0.5);
        Assert.That((r.View.Waits, r.View.Ready, r.View.Lit, r.View.Stamps, r.View.Items.Count), Is.EqualTo((false, true, false, 1, 7)));
        int asked = r.Asked.Count;
        r.Press();
        Assert.That((r.Uses.Count, r.C.State, r.View.Shown, r.Asked.Count), Is.EqualTo((1, 0, (ItemInfoSlot)null, asked)), "back to the maps: the used one has no price to ask");
    }

    [GameData, Test]
    public void ThePriceOfAMapThatWasLeftIsNotTheOther([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Pick(1);
        r.Hand.Run(0.5);
        r.Pick(4);
        Assert.That(r.Asked.Select(a => a.Uid), Is.EqualTo(new[] { First + 1, First + 4 }));
        r.Cost(1, 5);
        Assert.That((r.View.Ready, r.View.Shown), Is.EqualTo((false, (ItemInfoSlot)null)), "the answer for the first map says nothing about the second");
        r.Cost(4, 7);
        Assert.That((r.View.Ready, r.C.Cost, r.C.Target?.Uid), Is.EqualTo((true, 7L, (long?)(First + 4))));
        r.Hand.Run(0.5);
        r.Press();
        Assert.That(r.Uses.Select(u => u.Uid), Is.EqualTo(new[] { First + 4 }));
    }

    [GameData, Test]
    public void ARefusalAndNoAnswerGoBackToTheMaps([Values] bool phone, [Values] bool answered)
    {
        var r = new Rig(phone);
        r.Pick(0);
        r.Cost(0);
        r.Hand.Run(0.5);
        r.Press();
        Assert.That(r.Uses, Has.Count.EqualTo(1));
        if (answered) r.Result(false);
        else
        {
            r.Wait(OnceEach.Waits - 1);
            Assert.That(r.View.Waits, Is.True, "a slow answer is waited for");
            r.Wait(2);
        }
        r.Hand.Run(0.5);
        Assert.That((r.C.State, r.View.Waits, r.View.Ready, r.View.Shown), Is.EqualTo((0, false, false, (ItemInfoSlot)null)));
        Assert.That(r.Uses, Has.Count.EqualTo(1));
        if (answered) return;
        r.Result(true, used: 0);        // later than that, the item is still told about
        Assert.That((r.View.Shown != null, r.View.Lit, r.View.Items.Count), Is.EqualTo((true, false, 7)));
    }

    /// <summary>A refusal that comes when nothing is waited for any more takes nothing away: not the map that was picked since.</summary>
    [GameData, Test]
    public void ALateRefusalLeavesTheNextPick([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Pick(0);
        r.Cost(0);
        r.Hand.Run(0.5);
        r.Press();
        r.Wait(OnceEach.Waits + 1);
        r.Pick(3);
        r.Cost(3, 9);
        r.Result(false);
        r.Hand.Run(0.5);
        Assert.That((r.C.State, r.C.Target?.Uid, r.View.Picked, r.View.Ready, r.View.Shown != null), Is.EqualTo((0, (long?)(First + 3), 3, true, true)));
    }

    /// <summary>The same map appraised again because the first answer was slow: the second is refused, and what came of the first stays to see.</summary>
    [GameData, Test]
    public void ARefusalAfterTheResultLeavesTheResult([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Pick(0);
        r.Cost(0);
        r.Hand.Run(0.5);
        r.Press();
        r.Wait(OnceEach.Waits + 1);
        r.Pick(0);
        r.Cost(0);
        r.Hand.Run(0.5);
        r.Press();
        Assert.That(r.Uses, Has.Count.EqualTo(2));
        r.Result(true, used: 0);
        r.Result(false);
        r.Hand.Run(0.5);
        Assert.That((r.C.State, r.View.Shown != null, r.View.Lit, r.View.Ready), Is.EqualTo((2, true, false, true)));
    }

    /// <summary>The mark goes back when a price stays out; when it comes after all, the map it is for is the marked one again.</summary>
    [GameData, Test]
    public void ALatePriceMarksItsMap([Values] bool phone, [Values] bool first)
    {
        var r = new Rig(phone);
        if (first) { r.Pick(1); r.Cost(1); r.Hand.Run(0.5); }
        r.Pick(4);
        r.Wait(OnceEach.Waits + 1);
        Assert.That(r.View.Picked, Is.EqualTo(first ? 1 : -1));
        r.Cost(4, 7);
        Assert.That((r.C.Target?.Uid, r.View.Picked), Is.EqualTo(((long?)(First + 4), 4)));
        r.Pick(1);
        Assert.That(r.Asked[^1].Uid, Is.EqualTo(First + 1), "the other map can be picked");
    }

    [GameData, Test]
    public void AMapWhosePriceNeverCameCanBePickedAgain([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Pick(3);
        r.Wait(1);
        r.Pick(3);
        Assert.That(r.Asked, Has.Count.EqualTo(1));
        r.Wait(OnceEach.Waits);
        r.Pick(3);
        Assert.That(r.Asked, Has.Count.EqualTo(2));
    }

    [GameData, Test]
    public void TooFewMesosAppraiseNothing([Values] bool phone)
    {
        var r = new Rig(phone) { Mesos = 10 };
        r.Pick(0);
        r.Cost(0, 11);
        r.Hand.Run(0.5);
        r.Press();
        Assert.That((r.Uses.Count, r.Notices.ToArray()), Is.EqualTo((0, new[] { ItemTreasureMapDialogController.NotEnoughMesoNotice })));
        Assert.That(r.View.Waits, Is.False);
    }

    [GameData, Test]
    public void TheOtherFormGoesOnWhereThisOneWas([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Pick(5);
        r.Cost(5, 70);
        r.Hand.Switch(!phone);
        Assert.That((r.View.Picked, r.View.Ready, r.View.Shown != null, r.View.Price != ""), Is.EqualTo((5, true, true, true)), "the picked map");
        r.Hand.Run(0.5);
        r.Press();
        r.Hand.Switch(phone);
        Assert.That((r.View.Waits, r.View.Ready), Is.EqualTo((true, false)), "it waits for the same answer");
        r.Press();
        Assert.That(r.Uses, Has.Count.EqualTo(1));
        r.Result(true, used: 5);
        r.Hand.Switch(!phone);
        Assert.That((r.View.Shown != null, r.View.Lit, r.View.Ready, r.View.Waits), Is.EqualTo((true, false, true, false)), "what the map became");
        Assert.That(r.Hand.Errors, Is.Empty);
    }

    [GameData, Test]
    public void EveryMapIsReachedWithTheBar()
    {
        var r = new Rig(false, maps: 43);
        Assert.That(r.Hand.Pc.PlaceOf(new((int)TreasureMapSpot.Item, 42)), Is.Null);
        r.Hand.Pc.Lists[0].Bar.MoveTo(int.MaxValue);
        r.Hand.Pc.MarkAll();
        r.Pick(42);
        Assert.That(r.Asked.Select(a => a.Uid), Is.EqualTo(new[] { First + 42 }));
    }

    [GameData, Test]
    public void ItStandsBesideTheSpeaker()
    {
        var r = new Rig(false);
        var (x, y) = r.Hand.PcHost.Entity.LocalToGlobal(0, 0);
        Assert.That((x, y), Is.EqualTo((480 - 0x50 - ItemTreasureMapWindow.OriginX, 760 - ItemTreasureMapWindow.MovieHigh + 0x46 - ItemTreasureMapWindow.OriginY)));
    }

    [GameData, Test]
    public void ThePageFitsEveryPhone([Values(1, 1.5)] double text)
    {
        foreach (var screen in new PhoneScreen[] { PhonePartsTests.Phone, new(2400, 1080, 400, Left: 110), new(1280, 720, 267, Left: 60) })
        {
            var r = new Rig(true, maps: 30, screen: screen, text: text);
            r.Hand.PartsFit($"{screen} empty");
            r.Pick(0);
            r.Cost(0, 123456789);
            r.Hand.PartsFit($"{screen} picked");
            r.Result(true, used: 0);
            r.Hand.PartsFit($"{screen} result");
        }
    }
}

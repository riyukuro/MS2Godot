using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using Ms2.Ui.Shop;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The home's info panel as the engine draws it, over the real controller: what the owner, a visitor and a helper see of it and what
/// their presses ask for (needs MS2_DATA).</summary>
[DataFixture]
public class HomeInfoWindowTests
{
    const long Own = 42, Other = 77;

    sealed class Rig
    {
        public readonly HomeInfoDialogTests.Env Env;
        public readonly HomeInfoDialogController C;
        public readonly List<MessageBoxData> Boxes = new();
        public readonly List<string> Reports = new();
        public readonly ProgressHand Hand;
        public HomeInfoWindow Pc => (HomeInfoWindow)Hand.Pc;

        public Rig(long owner = Own, bool building = false, byte plot = 0, int helpers = 0, string message = "Welcome", Action<HomeInfoDialogTests.Env> with = null)
        {
            Env = new() { CubeMap = HomeInfoDialogTests.House(owner, message, plot), InCubeMode = building };
            for (int i = 1; i <= helpers; i++) { Env.InField[i] = "Helper" + i; Env.CubeMap.AddHelper(i); }
            with?.Invoke(Env);
            C = new HomeInfoDialogController(Env)
            {
                Str = k => k + " {0}", Common = id => id == 0x25 ? "{0}/{1}" : "c" + id.ToString("x"), ShowBox = Boxes.Add, Report = (id, name) => Reports.Add($"{id} {name}"),
            };
            Hand = new ProgressHand(C, ProgressData.Of.Model(50), false, () => { var h = new HomeInfoWindowHost(C); return (h, h.Window); }, null);
        }

        public bool Has(HomeInfoSpot spot, int index = 0) => Pc.PlaceOf(new((int)spot, index)) != null;
        public HomeInfoSpot[] There => Enum.GetValues<HomeInfoSpot>().Where(s => s >= HomeInfoSpot.Fold && Has(s)).ToArray();
        public void Click(HomeInfoSpot spot, int index = 0) => Hand.Click(spot, index);
        public string Call()
        {
            string all = string.Join(", ", Env.Calls);
            Env.Calls.Clear();
            return all;
        }
        public void Again() { C.Fill(); Hand.Run(0.05); }
    }

    [GameData]
    [Test]
    public void EachViewerHasTheirOwnParts()
    {
        HomeInfoSpot[] title = [HomeInfoSpot.Fold];
        void Sees(string who, Rig r, double height, params HomeInfoSpot[] spots)
        {
            Assert.That(r.There, Is.EquivalentTo(title.Concat(spots)), who);
            Assert.That(r.Pc.Height, Is.EqualTo(height), who);
        }
        Sees("the owner", new Rig(helpers: 2), 526, HomeInfoSpot.Edit, HomeInfoSpot.Bank, HomeInfoSpot.Doctor, HomeInfoSpot.Book, HomeInfoSpot.Leave, HomeInfoSpot.Balance, HomeInfoSpot.Remove);
        Sees("a visitor", new Rig(Other), 279, HomeInfoSpot.Report, HomeInfoSpot.Vote, HomeInfoSpot.Book, HomeInfoSpot.Leave);
        Sees("a visitor beside helpers", new Rig(Other, helpers: 2), 279, HomeInfoSpot.Report, HomeInfoSpot.Vote, HomeInfoSpot.Book, HomeInfoSpot.Leave);
        Sees("the owner who builds", new Rig(building: true, helpers: 2), 280, HomeInfoSpot.Balance, HomeInfoSpot.Remove);
        Sees("a visitor who builds", new Rig(Other, building: true, helpers: 2), 280);
        Sees("the planner", new Rig(plot: 1), 280, HomeInfoSpot.Balance);
        Sees("a design's preview", new Rig(plot: 2, with: e => e.BlueprintAvailable = true), 240, HomeInfoSpot.Leave);
        Sees("without the visitors' book", new Rig(Other, with: e => e.Features.Clear()), 279, HomeInfoSpot.Report, HomeInfoSpot.Vote, HomeInfoSpot.Leave);
    }

    [GameData]
    [Test]
    public void EachPressAsksForItsThing()
    {
        var r = new Rig(helpers: 3);
        foreach (var (spot, call) in new[]
        {
            (HomeInfoSpot.Edit, "open 4f79"), (HomeInfoSpot.Book, "toggle 4ed9"), (HomeInfoSpot.Leave, "leave"), (HomeInfoSpot.Bank, "bank"), (HomeInfoSpot.Doctor, "doctor"),
        })
        {
            r.Click(spot);
            Assert.That(r.Call(), Is.EqualTo(call), $"{spot}");
        }
        Assert.That(r.Env.Sent, Is.Empty);
        r.Click(HomeInfoSpot.Balance);
        Assert.That(r.Boxes.Single().Type, Is.EqualTo(8), "the money is asked for in a box");
        Assert.That(r.Env.Sent, Is.Empty, "and nothing is sent before its answer");
        r.Click(HomeInfoSpot.Remove, 1);
        Assert.That(r.Env.Sent.Single(), Is.TypeOf<HomeHelperRemoveRequest>());
        Assert.That(((HomeHelperRemoveRequest)r.Env.Sent[0]).ToString(), Does.Contain("Helper2"), "the helper of that row");
        Assert.That(r.Pc.Helpers.Count, Is.EqualTo(3), "the row stays until the server answers");
        r.Env.CubeMap.RemoveHelper(2);
        r.C.UpdateHelpers();
        Assert.That(r.Pc.View.Helpers, Is.EqualTo(new[] { "Helper1", "Helper3" }));
    }

    /// <summary>A helper leaves while the button is held: the row under the mouse is another helper's, who keeps the right to build.</summary>
    [GameData]
    [Test]
    public void AHeldPressTakesTheRightFromNobodyElse()
    {
        var r = new Rig(helpers: 3);
        r.Hand.HoldWhile(null, HomeInfoSpot.Remove, 1, () => { r.Env.CubeMap.RemoveHelper(1); r.C.UpdateHelpers(); r.Hand.Run(0.05); });
        Assert.That(r.Pc.View.Helpers, Is.EqualTo(new[] { "Helper2", "Helper3" }));
        Assert.That(r.Env.Sent, Is.Empty);
        r.Hand.HoldWhile(null, HomeInfoSpot.Remove, 1, () => r.Hand.Run(0.05));
        Assert.That(((HomeHelperRemoveRequest)r.Env.Sent.Single()).ToString(), Does.Contain("Helper3"));
    }

    [GameData]
    [Test]
    public void AVisitorVotesOnceADayAndReports()
    {
        var r = new Rig(Other);
        r.Click(HomeInfoSpot.Report);
        Assert.That(r.Reports, Is.EqualTo(new[] { Other + " Home" }));
        r.Click(HomeInfoSpot.Vote);
        Assert.That(r.Boxes.Single().Type, Is.EqualTo(1), "a vote is asked first");
        Assert.That(r.Env.Sent, Is.Empty);
        r.Env.VoteDoneToday = true;
        r.Hand.Redraws("the vote", r.C.UpdateRecommendButton);
        Assert.That(r.Hand.Lit(HomeInfoSpot.Vote), Is.False);
        r.Click(HomeInfoSpot.Vote);
        Assert.That(r.Boxes, Has.Count.EqualTo(1), "a button that is off asks nothing");
    }

    [GameData]
    [Test]
    public void TheWordsAreTheServersAndNewOnesShowAtOnce()
    {
        var r = new Rig(message: "");
        var v = r.Pc.View;
        Assert.That(v.Now.Notice, Is.EqualTo("c574"), "a house without a message has the common text");
        Assert.That((v.Now.Address, v.Now.Score), Is.EqualTo(("Addr", $"{r.Env.CubeMap.CurrentArchitectScore}/{r.Env.CubeMap.ArchitectScore}")));
        r.Env.CubeMap.SetMessage("Hello");
        r.Hand.Redraws("the message", r.C.UpdateNoticeText);
        Assert.That(v.Now.Notice, Is.EqualTo("Hello"));
        r.Env.AddressText = "Street 5";
        r.Hand.Redraws("the address", r.C.UpdateAddressText);
        Assert.That(v.Now.Address, Is.EqualTo("Street 5"));
        r.Env.CubeMap.SetBalance(1234567, 890);
        r.Hand.Redraws("the money", r.C.UpdateBalance);
        Assert.That((v.Now.Meso, v.Now.Merat), Is.EqualTo(("1,234,567", "890")));
        r.Env.CubeMap.SetArchitectScores(7, 99);
        r.Hand.Redraws("the score", r.C.UpdateScore);
        Assert.That(v.Now.Score, Is.EqualTo("7/99"));
        r.Pc.TakeMarks();
        r.C.UpdateScore(); r.C.UpdateBalance(); r.C.UpdateHelpers(); r.C.UpdateNoticeText();
        Assert.That(r.Pc.Dirty, Is.False, "the same again draws nothing");
    }

    [GameData]
    [Test]
    public void FoldedItIsItsTitleAndAnotherStateUnfoldsIt()
    {
        var r = new Rig(helpers: 2);
        r.Click(HomeInfoSpot.Fold);
        Assert.That((r.C.PanelMinimized, r.Pc.Height), Is.EqualTo((true, HomeInfoWindow.StripHeight)));
        Assert.That(r.There, Is.EqualTo(new[] { HomeInfoSpot.Fold }), "nothing hidden can be pressed");
        Assert.That(r.Hand.PcHost.Entity.height, Is.LessThan(60), "the field behind it is free");
        r.C.UpdateBalance(); r.C.UpdateHelpers(); r.C.UpdateNoticeText();
        Assert.That(r.Pc.Height, Is.EqualTo(HomeInfoWindow.StripHeight), "news leave it folded");
        r.Env.InCubeMode = true;
        r.Again();
        Assert.That((r.C.PanelMinimized, r.Pc.ShowsBuild), Is.EqualTo((false, true)), "the build mode shows its part");
        r.Click(HomeInfoSpot.Fold);
        Assert.That(r.C.PanelMinimized, Is.True, "one press folds it again");
    }

    [GameData]
    [Test]
    public void AnotherFormKeepsWhatWasFolded()
    {
        var r = new Rig();
        r.Click(HomeInfoSpot.Fold);
        r.C.InOtherForm(() => r.Hand.Switch(false));
        Assert.That((r.C.PanelMinimized, r.Pc.Height), Is.EqualTo((true, HomeInfoWindow.StripHeight)));
        var p = new Rig(plot: 2, with: e => e.BlueprintAvailable = true);
        p.C.SetItemInfo("Villa", "Orange");
        p.C.InOtherForm(() => p.Hand.Switch(false));
        Assert.That((p.Pc.View.Now.Preview.Name, p.Pc.View.Now.Preview.Creator), Is.EqualTo(("Villa", "Orange")));
    }

    [GameData]
    [Test]
    public void TheClocksRunAndEnd()
    {
        var r = new Rig();
        r.Env.Cooldowns.SetBank(r.Env.ServerTime);
        r.C.StartBankCooldown(3000);
        Assert.That(r.Pc.View.WaitOf(HomeInfoView.Call.Bank).Remain, Is.EqualTo(3).Within(0.01));
        Assert.That(r.Pc.View.WaitOf(HomeInfoView.Call.Doctor).Remain, Is.Zero, "each has its own");
        r.Click(HomeInfoSpot.Bank);
        Assert.That(r.Call(), Is.Empty, "a waiting bank is not called");
        r.Hand.Run(2);
        Assert.That(r.Pc.View.WaitOf(HomeInfoView.Call.Bank).Remain, Is.EqualTo(1).Within(0.1));
        Assert.That(r.Hand.PcHost.Running, Is.True);
        r.Hand.Run(1.5);
        Assert.That((r.Pc.View.Waits, r.Hand.PcHost.Running), Is.EqualTo((false, false)), "a clock that ended costs nothing");
    }

    [GameData]
    [Test]
    public void ManyHelpersScroll()
    {
        var r = new Rig(helpers: 12);
        var list = r.Pc.Helpers;
        Assert.That((list.Count, list.Bar.Last, list.Bar.ThumbHeight), Is.EqualTo((12, 7 * (int)HomeInfoWindow.RowHeight, 39.0)));
        Assert.That(r.Has(HomeInfoSpot.Remove, 9), Is.False, "only the rows in view are laid out");
        Assert.That(r.Pc.Wheel(100, list.Y + 5, -20), Is.True);
        Assert.That(list.First, Is.EqualTo(7));
        r.Env.Sent.Clear();
        r.Click(HomeInfoSpot.Remove, 11);
        Assert.That(((HomeHelperRemoveRequest)r.Env.Sent.Single()).ToString(), Does.Contain("Helper12"));
        for (int i = 6; i <= 12; i++) r.Env.CubeMap.RemoveHelper(i);
        r.C.UpdateHelpers();
        Assert.That((list.Count, list.First, list.Bar.ThumbHeight), Is.EqualTo((5, 0, 0.0)), "a short list is at its top");
    }

    [GameData]
    [Test]
    public void ALongMessageScrollsByItsHeight()
    {
        var r = new Rig();
        Assert.That(r.Pc.Notice.Bar.Last, Is.Zero, "a short one does not");
        r.Pc.SetNotice(300);
        Assert.That(r.Pc.Notice.Bar.Last, Is.EqualTo((int)(300 - HomeInfoWindow.NoticeHeight)));
        r.Pc.Wheel(60, HomeInfoWindow.PanelY + HomeInfoWindow.NoticeY + 10, -2);
        Assert.That(r.Pc.Notice.Bar.First, Is.EqualTo(36));
        r.C.UpdateBalance();
        r.C.UpdateScore();
        Assert.That(r.Pc.Notice.Bar.First, Is.EqualTo(36), "other news leave the place that is read");
        r.Env.CubeMap.SetMessage("Another");
        r.C.UpdateNoticeText();
        Assert.That(r.Pc.Notice.Bar.First, Is.Zero, "another message begins at its top");
    }

    [GameData]
    [Test]
    public void LeavingTheHouseClosesIt()
    {
        var r = new Rig();
        r.Env.InHomeField = false;
        r.C.Fill();
        r.Hand.Run(0.2);
        Assert.That(r.C.IsClosed, Is.True);
        Assert.DoesNotThrow(() => { r.C.UpdateBalance(); r.C.UpdateHelpers(); r.C.UpdateNoticeText(); r.C.StartBankCooldown(1000); }, "late answers");
        Assert.That(r.Env.Sent, Is.Empty);
    }

    [GameData]
    [Test]
    public void StreamerModeHidesTheNames()
    {
        var r = new Rig(helpers: 2);
        r.Hand.Model.StreamerMode = () => true;
        r.C.OnStreamerModeChanged();
        Assert.That(r.Pc.View.Now.Address, Is.Not.EqualTo("Addr"));
        Assert.That(r.Pc.View.Helpers, Has.None.EqualTo("Helper1"));
        r.Click(HomeInfoSpot.Remove);
        Assert.That(((HomeHelperRemoveRequest)r.Env.Sent.Single()).ToString(), Does.Contain("Helper1"), "the request has the real name");
    }
}

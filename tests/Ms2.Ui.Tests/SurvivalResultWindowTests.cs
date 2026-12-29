using Ms2.Net.Packets;
using Ms2.Ui.Skills;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The end of a survival round as the engine draws it, over the real controller (needs MS2_DATA).</summary>
[DataFixture]
public class SurvivalResultWindowTests
{
    sealed class Rig
    {
        public ProgressHand Hand;
        public SurvivalGameResultDialogController C;
        public SurvivalResultView View;
        public int Leaves, Watched;
        public bool Global, Dead, PartyLives = true;
        public long Now = 1000;
        public readonly List<bool> Shown = new();
        public void Press(SurvivalResultSpot spot)
        {
            var at = Hand.Pc.PlaceOf(new PlaceHit((int)spot, 0)).Value;
            Hand.Pc.MouseMove(at.X + at.Width / 2, at.Y + at.Height / 2);
            Hand.Pc.MouseDown(at.X + at.Width / 2, at.Y + at.Height / 2);
            Hand.Pc.MouseUp(at.X + at.Width / 2, at.Y + at.Height / 2, false);
        }
    }

    static Rig Open(bool phone = false, bool observer = true, bool global = false, int rank = 1, (int Before, int Now) levels = default)
    {
        var model = ProgressData.Of.Model(50);
        var survival = new MapleSurvivalManager();
        var values = new int[16];
        (values[SurvivalGameResultDialogController.Record4], values[SurvivalGameResultDialogController.Rank], values[SurvivalGameResultDialogController.Record15]) = (1110, rank, 1005);
        values[SurvivalGameResultDialogController.HeroLevel] = 4321;
        (values[SurvivalGameResultDialogController.LevelBefore], values[SurvivalGameResultDialogController.LevelNow]) = levels;
        survival.Apply(new SurvivalPacket(SurvivalPacket.ResultMode) { ResultValues = values, ResultFloats = new[] { 10f, 0f, 0f, 25f }, ResultItems = [] });
        var r = new Rig { Global = global };
        var c = r.C = new SurvivalGameResultDialogController(survival)
        {
            CommonByKey = model.Tables.Common, Table = () => model.Tables.MapleSurvival, FeatureEnabled = _ => observer, HasLocalPlayer = static () => true, FieldId = static () => 2000,
            Leave = () => r.Leaves++, Watch = _ => r.Watched++, Gms2 = () => r.Global, SquadField = () => r.Global, OwnDead = () => r.Dead, PartyMemberAlive = () => r.PartyLives, NowMs = () => r.Now,
            ShowWindow = r.Shown.Add,
        };
        var view = r.View = new SurvivalResultView();
        c.Native = view;
        r.Hand = new ProgressHand(c, model, phone, () => { var h = new SurvivalResultWindowHost(c, view, static () => { }); return (h, h.Window); }, kit => { var page = new PhoneSurvivalResultWindow(kit, view); return (page, new PhoneProgressHost(c, page, static () => { })); });
        c.Show();
        return r;
    }

    [Test, GameData]
    public void LeavingAsksForTheWayOutOnceAndWaitsForTheWindowsWayOut()
    {
        var r = Open();
        r.Hand.Run(3);
        r.Press(SurvivalResultSpot.Leave);
        r.Press(SurvivalResultSpot.Leave);
        r.Hand.Run(0.2);
        Assert.That((r.C.IsClosed, r.Leaves), Is.EqualTo((false, 0)), "its parts are still going");
        r.Hand.Run(1);
        Assert.That((r.C.IsClosed, r.Leaves, r.Watched), Is.EqualTo((true, 1, 0)));
    }

    [Test, GameData]
    public void WatchingKeepsThePlayerInTheField()
    {
        var r = Open();
        r.Hand.Run(3);
        r.Press(SurvivalResultSpot.Watch);
        r.Hand.Run(1);
        Assert.That((r.C.IsClosed, r.Leaves, r.Watched), Is.EqualTo((true, 0, 1)));
    }

    [Test, GameData]
    public void AVersionWithoutWatchingHasNoButtonForIt()
    {
        var r = Open(observer: false);
        r.Hand.Run(3);
        Assert.That(r.Hand.Pc.PlaceOf(new PlaceHit((int)SurvivalResultSpot.Watch, 0)), Is.Null);
        r.Hand.Close();
    }

    [Test, GameData]
    public void TheDeathEffectHoldsTheWindowBackAndItsPartsComeInAfterIt()
    {
        var r = Open(global: true, rank: 7);
        r.Hand.Run(1);
        var win = (SurvivalResultWindow)r.Hand.Pc;
        Assert.That((r.Shown.Last(), win.TopFrame), Is.EqualTo((false, 0)));
        r.Press(SurvivalResultSpot.Leave);
        Assert.That(r.View.Leaving, Is.False, "what is not seen is not pressed");
        r.Now += SurvivalGameResultDialogController.DefaultDelayMs + 1;
        r.C.Tick();
        r.Hand.Run(0.5);
        Assert.That(r.Shown.Last(), Is.True);
        Assert.That(win.TopFrame, Is.InRange(25, 35));
        r.Hand.Run(3);
        Assert.That((win.TopFrame, win.PanelFrame, win.Counting), Is.EqualTo((SurvivalResultWindow.TopOpened, SurvivalResultWindow.PanelOpened, false)), "nothing runs at rest");
        r.Hand.Close();
    }

    [Test, GameData]
    public void ASquadWithoutALivingMemberHasNobodyToWatchAndLeavesByItself()
    {
        var r = Open(global: true);
        r.Hand.Run(3);
        (r.Dead, r.PartyLives) = (true, false);
        r.C.Tick();
        r.Press(SurvivalResultSpot.Watch);
        Assert.That((r.View.NobodyLeft, r.Watched), Is.EqualTo((true, 0)));
        r.Now += SurvivalGameResultDialogController.SquadLeaveMs + 1;
        r.C.Tick();
        r.Hand.Run(1);
        Assert.That((r.C.IsClosed, r.Leaves), Is.EqualTo((true, 1)));
    }

    [Test, GameData]
    public void ThePlacesAndNumbersAreWrittenAsTheClientDoes()
    {
        var r = Open();
        Assert.That((r.View.Place, r.View.Kills, r.View.Prestige, r.View.Rating, r.View.Bonus), Is.EqualTo(("1/1110", "1005", "4,321", (string)null, true)));
        r.Hand.Close();
    }

    // the movie shows its clip of a new level when the level before the round is below the one after it
    [Test, GameData]
    public void OnlyALevelThatRoseFlashesAndItsClipPlaysOnWhenThePanelStands([Values(11, 12)] int before)
    {
        var r = Open(levels: (before, 12));
        Assert.That(r.View.Rose, Is.EqualTo(before == 11));
        r.Hand.Run(1);
        var win = (SurvivalResultWindow)r.Hand.Pc;
        Assert.That(win.PanelFrame, Is.EqualTo(SurvivalResultWindow.PanelOpened));
        Assert.That(win.PanelClock, Is.InRange(55, 62));
        r.Hand.Run(3);
        Assert.That(win.PanelClock, Is.GreaterThanOrEqualTo(SurvivalResultWindow.PanelOpened + SurvivalResultWindow.FlashRests), "the words are there to the end");
        r.Hand.Close();
    }

    [Test, GameData]
    public void OnAPhoneTheButtonLeavesAtOnce()
    {
        var r = Open(phone: true);
        r.Hand.Run(0.5);
        r.Hand.Tap("leave");
        r.Hand.Run(0.5);
        Assert.That((r.C.IsClosed, r.Leaves), Is.EqualTo((true, 1)));
    }
}

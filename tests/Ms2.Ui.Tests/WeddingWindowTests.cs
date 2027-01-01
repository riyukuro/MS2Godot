using Ms2.Net.Packets;
using Ms2.Quest;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

using QuestRecord = Ms2.Quest.QuestRecord;
using Hand = WindowHand<PhoneProgressWindow, PhoneProgressHost>;

/// <summary>The couple's window as the engine draws it for a mouse and as the page of a phone, over the real controller (needs MS2_DATA).
/// The couple's table is the test's own: the global data has none.</summary>
[DataFixture]
public class WeddingWindowTests
{
    const long Groom = 10, Bride = 20, Now = 1_798_470_000;
    const string Me = "Rosewhisper", Spouse = "Thornfield";
    static readonly PhoneScreen[] Screens = { PhonePartsTests.Phone, new(2400, 1080, 400, Left: 110), new(1280, 720, 267, Left: 60), new(1280, 720, 320) };

    static WeddingTable Table() => WeddingTable.Of([(1, 0L), (2, 500L), (3, 1400L)], [], []);

    internal sealed class Rig
    {
        /// <summary>The window is closed or on its way.</summary>
        public bool Closes => C.IsClosed || C.CloseRuns;
        public WeddingProxyState Proxy;
        public readonly WeddingDialogController C;
        public readonly List<string> Sent = new(), Notices = new();
        public readonly List<MessageBoxData> Boxes = new();
        public readonly List<QuestRecord> Records = new();
        public readonly Hand Hand;
        public int Histories, Pictures;
        public WeddingView V => C.Native;
        public bool Phone => Hand.Page != null;

        public Rig(bool phone, PhoneScreen? screen = null, double text = 1, byte state = 2, string mine = "Dinner tonight?", string theirs = "Yes!")
        {
            var data = ProgressData.Of;
            var model = data.Model(50);
            model.Player.Name = Me;
            Proxy = Couple(state, mine, theirs);
            // done and waiting, done and taken, not done
            var quests = data.Quests.Quests.Where(q => q.Type == 10).OrderBy(q => q.Id).Take(3).ToArray();
            for (int i = 0; i < quests.Length; i++) Records.Add(Record(quests[i].Id, i));
            C = new WeddingDialogController
            {
                ProxyOf = () => Proxy, Wedding = Table(), CharacterId = Groom, Quests = data.Quests, State = new WeddingDialogTests.FakeState(Records), Now = () => Now, ShowBox = Boxes.Add,
                QuestionStands = _ => true, Clock = () => (long)((Hand?.Now ?? 0) * 1000),
            };
            C.SendDivorce += () => Sent.Add("divorce");
            C.SendMessage += s => Sent.Add("note " + s);
            C.SendQuestReward += id => Sent.Add("reward " + id);
            C.SendSkillItem += id => Sent.Add("item " + id);
            C.NoticeText += (s, _) => Notices.Add(s);
            C.ToggleAffinityInfo += () => Histories++;
            C.ProfileUpload += () => Pictures++;
            Hand = new Hand(C, model, phone, () => { var h = new WeddingWindowHost(C); return (h, h.Window); },
                kit => { var p = new PhoneWeddingWindow(kit); return (p, new PhoneWeddingHost(C, p)); }, screen, text, PhoneWeddingWindow.LayoutWidth);
            Hand.Each = C.Tick;
        }

        static QuestRecord Record(int id, int i) => WeddingDialogTests.Rec(id, i == 1 ? 2 : 1, complete: i < 2);

        public static WeddingProxyState Couple(byte state, string mine, string theirs) => new(1, state, Now - 86400, Now - 3 * 86400,
            new WeddingPartner(Groom, 1, Me, true), new WeddingPartner(Bride, 2, Spouse, true), 900, mine, theirs, "", "", []);

        public void Server(byte mode, byte state = 2, string mine = "Dinner tonight?", string theirs = "Yes!")
        {
            if (mode == 0) Proxy = Couple(state, mine, theirs);
            C.OnAnswered(mode);
            Hand.Run(0.1);
        }

        public void Press(WeddingSpot spot, string name, int i = 0)
        {
            if (Phone) { if (Hand.Has(name)) Hand.Tap(name); } else if (Hand.Lit(spot, i)) Hand.Click(spot, i);
            Hand.Run(0.4);
        }
        public void Tab(int i) => Press(WeddingSpot.Tab, "tab " + i, i);
        public void Write() => Press(WeddingSpot.Write, "write");
        public void Drop() => Press(WeddingSpot.Drop, "cancel");
        public void Save() => Press(WeddingSpot.Save, "save");
        public void Divorce() => Press(WeddingSpot.Divorce, "divorce ok");
        public void Take(int i) => Press(WeddingSpot.Take, "claim " + V.Missions[i].Id, i);
        public void Answer(int box, int button) { Boxes[box].Callback(button, Boxes[box]); Hand.Run(0.1); }
    }

    [GameData, Test]
    public void ANoteIsAskedAboutOnceAndSentOnce([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Write();
        Assert.That((r.V.Writing, r.V.Words), Is.EqualTo((true, "Dinner tonight?")));
        r.V.Type("Bring the lanterns");
        r.Save(); r.Save();
        Assert.That((r.V.Writing, r.V.Mine, r.Boxes.Count, r.Sent.Count), Is.EqualTo((false, "Bring the lanterns", 1, 0)));
        r.Answer(0, 0); r.Answer(0, 0);
        Assert.That(r.Sent, Is.EqualTo(new[] { "note Bring the lanterns" }));
        r.Write();
        Assert.That(r.V.Writing, Is.False, "it waits for the server");
        r.Server(0, mine: "Bring the lanterns");
        r.Write();
        Assert.That((r.V.Writing, r.V.Mine), Is.EqualTo((true, "Bring the lanterns")));
    }

    [GameData, Test]
    public void EscapeEndsTheWritingBeforeItShutsTheWindow([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Write(); r.V.Type("One");
        Assert.That(r.C.EscapeKey(), Is.True);
        Assert.That((r.V.Writing, r.V.Mine, r.Closes, r.Boxes.Count), Is.EqualTo((false, "Dinner tonight?", false, 0)));
        Assert.That(r.C.EscapeKey(), Is.True);
        Assert.That((r.Closes, r.Sent.Count), Is.EqualTo((true, 0)));
    }

    [GameData, Test]
    public void ANoteThatIsDroppedDeniedOrRefusedIsNotSentAgain([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Write(); r.V.Type("One"); r.Drop();
        Assert.That((r.V.Mine, r.Boxes.Count), Is.EqualTo(("Dinner tonight?", 0)));
        r.Write(); r.V.Type("Two"); r.Save(); r.Answer(0, 1);
        Assert.That((r.V.Mine, r.Sent.Count), Is.EqualTo(("Two", 0)), "the original goes on showing what was typed");
        r.Write(); r.Save(); r.Answer(1, 0);
        r.Server(2);
        Assert.That((r.V.CanWrite, r.Sent.Count), Is.EqualTo((true, 1)), "refused: it can be written again");
        r.Write(); r.Save(); r.Answer(2, 0);
        r.Hand.Run(6);
        Assert.That((r.V.CanWrite, r.Sent.Count), Is.EqualTo((true, 2)), "no answer: the same");
    }

    [GameData, Test]
    public void ThePartnersNewsLeavesTheOwnWritingAlone([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Write(); r.V.Type("Half a sent");
        r.Server(0, theirs: "Hurry!");
        Assert.That((r.V.Writing, r.V.Words, r.V.Theirs), Is.EqualTo((true, "Half a sent", "Hurry!")));
    }

    [GameData, Test]
    public void ADivorceAskedAboutACoupleThatChangedIsNotSent([Values] bool phone, [Values(0, 1)] int button)
    {
        var gone = new Rig(phone, state: 4);
        gone.Divorce();
        gone.Proxy = null;
        Assert.That(() => gone.Answer(0, button), Throws.Nothing);
        Assert.That((gone.Boxes.Count, gone.Sent.Count), Is.EqualTo((1, 0)));
        var back = new Rig(phone, state: 4);
        back.Divorce();
        back.Server(0, state: 2);       // the partner took it back
        back.Answer(0, button);
        Assert.That((back.Boxes.Count, back.Sent.Count), Is.EqualTo((1, 0)));
    }

    [GameData, Test]
    public void TheDivorceQuestionGoesWithTheCoupleItWasAbout([Values] bool phone)
    {
        var r = new Rig(phone, state: 4);
        var open = new List<MessageBoxData>();
        r.C.ShowBox = b => { r.Boxes.Add(b); open.Add(b); };
        r.C.QuestionStands = open.Contains;
        r.Divorce();
        r.Server(0, state: 4, theirs: "Hurry!");
        r.Divorce();
        Assert.That(r.Boxes, Has.Count.EqualTo(1), "the same couple: the question stands");
        r.Server(0, state: 2);
        r.Server(0, state: 4);
        r.Divorce();
        Assert.That(r.Boxes, Has.Count.EqualTo(2), "asked anew, not hidden behind the old question");
        r.Answer(0, 0);
        Assert.That(r.Sent, Is.Empty);
        r.Answer(1, 0);
        Assert.That(r.Sent, Is.EqualTo(new[] { "divorce" }));
    }

    [GameData, Test]
    public void OnlyTheAskedPartnerAgreesToADivorceAndOnlyOnce([Values] bool phone)
    {
        // the groom is the player: 3 says that they asked, 4 that the bride did
        var asked = new Rig(phone, state: 3);
        asked.Divorce();
        Assert.That((asked.V.CanDivorce, asked.Boxes.Count), Is.EqualTo((false, 0)));
        var r = new Rig(phone, state: 4);
        r.Divorce(); r.Divorce();
        Assert.That((r.Boxes.Count, r.Sent.Count), Is.EqualTo((1, 0)));
        r.Answer(0, 1);
        Assert.That((r.Boxes.Count, r.Sent.Count), Is.EqualTo((2, 0)), "a no says until when there is time");
        r.Answer(1, 0);
        r.Divorce(); r.Answer(2, 0); r.Answer(2, 0);
        r.Divorce();
        Assert.That((r.Boxes.Count, r.V.CanDivorce), Is.EqualTo((3, false)));
        Assert.That(r.Sent, Is.EqualTo(new[] { "divorce" }));
        r.Server(2);
        Assert.That(r.V.CanDivorce, Is.True, "refused");
        r.Server(0);
        Assert.That(r.V.CanDivorce, Is.False, "taken back");
    }

    [GameData, Test]
    public void ARewardIsAskedForOnceAndGoesWhenTheQuestSaysSo([Values] bool phone)
    {
        var r = new Rig(phone);
        if (r.Records.Count < 3) Assert.Ignore("the data has no couple missions");
        r.Tab(1);
        Assert.That(Enumerable.Range(0, 3).Select(r.V.CanTake), Is.EqualTo(new[] { true, false, false }));
        for (int i = 0; i < 3; i++) r.Take(i);
        r.Take(0);
        Assert.That(r.Sent, Is.EqualTo(new[] { "reward " + r.V.Missions[0].Id }));
        r.Server(2);
        Assert.That(r.V.CanTake(0), Is.False, "a wedding's result is no answer to a quest");
        r.Hand.Run(6);
        Assert.That(r.V.CanTake(0), Is.True, "no answer");
    }

    [GameData, Test]
    public void TheTabsTheHistoryAndThePicture([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Write();
        r.Tab(2);
        Assert.That((r.V.Tab, r.V.Writing), Is.EqualTo((WeddingPage.Skill, false)), "another page ends the writing");
        r.Tab(0);
        r.Press(WeddingSpot.History, "history");
        r.Press(WeddingSpot.Picture, "picture");
        Assert.That((r.Histories, r.Pictures, r.V.Mine), Is.EqualTo((1, 1, "Dinner tonight?")));
    }

    [GameData, Test]
    public void TheOtherFormShowsTheSamePageAndStillWaits([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Write(); r.V.Type("Two"); r.Save(); r.Answer(0, 0);
        r.Hand.Switch(!phone, r.C.Keep);
        Assert.That((r.Phone, r.V.CanWrite), Is.EqualTo((!phone, false)));
        r.Write();
        Assert.That((r.V.Writing, r.Sent.Count), Is.EqualTo((false, 1)));
        r.C.Close();
        r.Hand.Run(1);
        r.Hand.Close();
        r.Hand.Reopen(phone);
        Assert.That(r.V.CanWrite, Is.False, "opened again it still waits");
        r.Server(0, mine: "Two");
        Assert.That(r.V.CanWrite, Is.True);
    }

    /// <summary>Shut and opened again while the server is slow, the window asks for nothing a second time.</summary>
    [GameData, Test]
    public void WhatIsOnItsWayOutlivesTheWindow([Values] bool answered, [Values] bool phone)
    {
        var r = new Rig(phone, state: 4);
        bool missions = r.Records.Count == 3;
        void Ask()
        {
            r.Divorce();
            if (r.Boxes.Count > 0) r.Answer(r.Boxes.Count - 1, 0);
            if (!missions) return;
            r.Tab(1);
            r.Take(0);
            r.Tab(0);
        }
        Ask();
        int once = r.Sent.Count;
        Assert.That(once, Is.EqualTo(missions ? 2 : 1));
        r.C.Close();
        r.Hand.Run(0.5);
        r.Hand.Close();
        if (answered) r.C.OnAnswered(2);
        r.Hand.Reopen(phone);
        r.Hand.Run(0.5);
        Ask();
        Assert.That(r.Sent, Has.Count.EqualTo(answered ? once + 1 : once), "a result answers the divorce, not the quest");
        r.Hand.Run(6);
        Ask();
        Assert.That(r.Sent, Has.Count.EqualTo(answered ? 2 * once + 1 : 2 * once), "given up");
    }

    /// <summary>The daily reset opens the window over the game: a thumb that presses there at that moment presses nothing here.</summary>
    [GameData, Test]
    public void APageThatCameByItselfTakesNoPressAtFirst()
    {
        var r = new Rig(true);
        r.Hand.Page.ComesUnasked();
        r.Hand.Tap("write");
        Assert.That(r.V.Writing, Is.False, "at once");
        r.Hand.Run(MessageBoxWindow.SecondTap / 2);
        r.Hand.Tap("write");
        Assert.That(r.V.Writing, Is.False, "a moment later");
        r.Hand.Run(MessageBoxWindow.SecondTap / 2);
        r.Hand.Tap("write");
        Assert.That(r.V.Writing, Is.True, "then it does");
    }

    [GameData, Test]
    public void AQuestionGoesWithTheWindow([Values] bool phone)
    {
        var r = new Rig(phone, state: 4);
        r.Divorce();
        r.C.Close();
        r.Hand.Run(1);
        r.Answer(0, 0);
        Assert.That((r.Closes, r.Sent.Count), Is.EqualTo((true, 0)));
    }

    [GameData, Test]
    public void APadReachesEverythingOnEveryPage([Values(0, 1, 2)] int tab)
    {
        var r = new Rig(false, state: 4);
        r.Tab(tab);
        r.Hand.PadReachesAll();
        Assert.That((r.Sent.Count, r.Boxes.Count), Is.EqualTo((0, 0)));
    }

    [GameData, Test]
    public void TheWindowStaysWholeOnASmallStage()
    {
        var r = new Rig(false);
        r.Hand.StaysWhole(r.V.Above, () => r.V.Fit, WeddingSpot.Close);
    }

    [GameData, Test]
    public void ThePhonePageFits([ValueSource(nameof(Screens))] PhoneScreen on, [Values(1, 1.5, 2)] double size)
    {
        string full = new('W', WeddingView.NoteMax);
        var r = new Rig(true, on, size, 4, full, full);
        for (int i = 0; i < 3; i++) { r.Tab(i); r.Hand.PartsFit("page " + i); }
        r.Hand.RestsForNothing();
        r.Tab(0); r.Write();
        r.Hand.PartsFit("writing");
    }
}

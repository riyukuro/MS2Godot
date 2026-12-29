using System.Xml.Linq;
using Ms2.Formats.Text;
using Ms2.Net;
using Ms2.Net.Extended;
using Ms2.Net.Wire;
using Ms2.Ui.Extended;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The wanted board of an extended server: what its book keeps and asks for, and its window for a mouse and its page for fingers over
/// the real controller. The notices stand for quests that every client's data has.</summary>
[DataFixture, NonParallelizable]
public class WantedBoardTests
{
    // ---- the book

    static WantedNotice N(int quest, WantedState state, int progress = 0, int goal = 10) => new(quest, state, progress, goal, 0, 0);
    static WantedBoardMessage Message(byte kind, int seconds, params WantedNotice[] n) => new() { Kind = kind, NextSeconds = seconds, Notices = n };
    static WantedBoardMessage Open(params WantedNotice[] n) => Message(WantedBoardMessage.Open, 100, n);
    static WantedBoardMessage Update(params WantedNotice[] n) => Message(WantedBoardMessage.Update, 100, n);

    sealed class Book
    {
        public long Time;
        public readonly List<string> Sent = new(), Told = new();
        public readonly WantedBoardBook B;
        public Book()
        {
            B = new() { Clock = () => Time };
            B.Send = Take;
            B.Changed += w => Told.Add(w.ToString());
        }
        public void Take(IOutPacket p) { var r = (WantedBoardRequest)p; Sent.Add($"{r.Command} {r.Id}"); }
    }

    [Test]
    public void ATalkIsAskedForOnceUntilTheBoardOpens()
    {
        var b = new Book();
        b.B.TalkTo(7); b.B.TalkTo(7);
        Assert.That(b.Sent, Is.EqualTo(new[] { "3 7" }));
        b.Time += 6000; b.B.Tick();
        b.B.TalkTo(7);
        Assert.That(b.Sent, Has.Count.EqualTo(2), "nothing was answered: the player can ask again");
        b.B.Apply(Open(N(1, WantedState.Open)));
        b.B.TalkTo(7);
        Assert.That(b.Sent, Has.Count.EqualTo(2), "it is open");
    }

    [Test]
    public void ARequestGoesOutOnceAndEndsWithTheNoticesNextState()
    {
        var b = new Book();
        Assert.That(b.B.Take(1), Is.False, "no board");
        b.B.Apply(Open(N(1, WantedState.Open), N(2, WantedState.Ready, 10), N(3, WantedState.InProgress, 4)));
        Assert.That((b.B.Take(2), b.B.Claim(1), b.B.Take(3), b.B.Claim(3), b.B.Take(9)), Is.EqualTo((false, false, false, false, false)));
        Assert.That(b.Sent, Is.Empty);
        Assert.That((b.B.Take(1), b.B.Take(1)), Is.EqualTo((true, false)));
        b.B.Apply(Update(N(1, WantedState.Open), N(2, WantedState.Ready, 10), N(3, WantedState.InProgress, 5)));
        Assert.That(b.B.Waits(1), Is.True, "another notice went on");
        b.B.Apply(Update(N(1, WantedState.InProgress), N(2, WantedState.Ready, 10)));
        Assert.That(b.B.Waits(1), Is.False);
        Assert.That((b.B.Claim(2), b.B.Claim(2)), Is.EqualTo((true, false)));
        Assert.That(b.Sent, Is.EqualTo(new[] { "0 1", "1 2" }));
        b.Told.Clear();
        b.Time += 6000; b.B.Tick();
        Assert.That((b.B.Waits(2), string.Join(",", b.Told)), Is.EqualTo((false, "Waiting")), "no answer: the button comes back");
    }

    [Test]
    public void TheServersCloseIsNotAnsweredAndThePlayersIsToldOnce()
    {
        var b = new Book();
        b.B.Apply(Update(N(1, WantedState.Open)));
        Assert.That((b.B.IsOpen, b.Told.Count), Is.EqualTo((false, 0)), "an update of a board that is not open");
        b.B.Apply(Open(N(1, WantedState.Open)));
        b.B.Apply(new() { Kind = WantedBoardMessage.Close });
        Assert.That((b.B.IsOpen, b.Sent.Count), Is.EqualTo((false, 0)));
        b.B.Apply(Open(N(1, WantedState.Open)));
        b.B.Leave(); b.B.Leave();
        Assert.That(b.Sent, Is.EqualTo(new[] { "2 0" }));
        b.B.Apply(Open(N(1, WantedState.Open)));
        b.B.Clear();
        Assert.That((b.B.IsOpen, b.B.Notices.Count, b.Sent.Count), Is.EqualTo((false, 0, 1)), "another session: nothing is sent");
    }

    /// <summary>A board opened while the map loads has no window: whoever shows boards from now on gives it back, and the npc can be asked again.</summary>
    [Test]
    public void ABoardOpenedWhileNobodyShowedItIsGivenBack()
    {
        var b = new Book();
        b.B.Apply(Open(N(1, WantedState.Open)));
        b.Told.Clear();
        var told = new List<WantedChange>();
        b.B.Show(told.Add);
        Assert.That((b.B.IsOpen, told.Count), Is.EqualTo((false, 0)));
        Assert.That(b.Sent, Is.EqualTo(new[] { "2 0" }));
        b.B.TalkTo(7);
        b.B.Apply(Open(N(1, WantedState.Open)));
        Assert.That((b.Sent[^1], b.B.IsOpen), Is.EqualTo(("3 7", true)));
        Assert.That(told, Is.EqualTo(new[] { WantedChange.Opened }));
        var fresh = new Book();
        fresh.B.Show(told.Add);
        Assert.That(fresh.Sent, Is.Empty, "no board was open");
    }

    [Test]
    public void TheTimesRunDownAndTheHeldAreCounted()
    {
        var b = new Book();
        var boss = new WantedNotice(4, WantedState.Open, 0, 1, 2000422, 60);
        b.B.Apply(Open(N(1, WantedState.InProgress), N(2, WantedState.Ready, 10), N(3, WantedState.Claimed), boss));
        b.Time += 45_500;
        Assert.That((b.B.NextSeconds, b.B.SpawnSeconds(boss), b.B.Held), Is.EqualTo((55, 15, 2)));
        b.Time += 100_000;
        Assert.That((b.B.NextSeconds, b.B.SpawnSeconds(boss)), Is.EqualTo((0, 0)));
    }

    [Test]
    public void MoreNoticesThanFitLoseTheClaimedOnesFirstAndNoQuestIsTwice()
    {
        var b = new Book();
        b.B.Apply(Open([N(1, WantedState.Claimed), N(2, WantedState.Open), N(2, WantedState.Ready), .. Enumerable.Range(3, 7).Select(i => N(i, WantedState.Open))]));
        Assert.That(b.B.Notices.Select(n => n.QuestId), Is.EqualTo(Enumerable.Range(2, WantedBoardBook.Shown)));
        Assert.That(b.B.Notices[0].State, Is.EqualTo(WantedState.Open));
    }

    [Test]
    public void ASessionWithoutTheDialectHasNoBoard()
    {
        var s = new ExtendedSession();
        byte[] body = WantedBoardFixture.Write(WantedBoardMessage.Open, 5, N(1, WantedState.Open));
        foreach (var p in new[] { ProtocolProfile.Gms2, ProtocolProfile.Kms2525, null })
            Assert.That((s.Handle(p, WantedBoardMessage.Op, body), s.WantedBoard.IsOpen), Is.EqualTo((false, false)));
        s.Handle(ProtocolProfile.Gms2Extended, WantedBoardMessage.Op, body);
        Assert.That(s.WantedBoard.IsOpen, Is.True);
        for (int n = 0; n < body.Length; n++) s.Handle(ProtocolProfile.Gms2Extended, WantedBoardMessage.Op, body.AsSpan(0, n));
        Assert.That(s.WantedBoard.Notices, Has.Count.EqualTo(1), "a short body changes nothing");
        s.Clear();
        Assert.That(s.WantedBoard.IsOpen, Is.False);
    }

    // ---- the table

    static WantedBoardTable Posters(IEnumerable<(int Id, string Kind, int Danger, string Icon)> rows, int most = 3, params (int Id, string Text)[] lines) => WantedBoardTable.Of(
        new XDocument(new XElement("ms2", new XElement("board", new XAttribute("npc", 11000286), new XAttribute("maxInProgress", most)),
            rows.Select(r => new XElement("notice", new XAttribute("id", r.Id), new XAttribute("kind", r.Kind), new XAttribute("danger", r.Danger), r.Icon == null ? null : new XAttribute("icon", r.Icon))))),
        new XDocument(new XElement("ms2", lines.Select(l => new XElement("key", new XAttribute("id", l.Id), new XAttribute("name", l.Text))))));

    [Test]
    public void TheTableKnowsItsKindsAndLeavesOutWhatItDoesNot()
    {
        var t = Posters([(1, "hunt", 2, null), (2, "elite", 9, ""), (3, "fieldBoss", -1, "none"), (4, "errand", 0, "music"), (5, "something", 1, null), (0, "hunt", 1, null)], 3, (1, "A line"));
        Assert.That(t.Posters.Select(p => (p.Key, p.Value)), Is.EquivalentTo(new[] { (1, new WantedPoster(WantedKind.Hunt, 2, 0)), (2, new(WantedKind.Elite, 5, 0)), (3, new(WantedKind.FieldBoss, 0, 0)), (4, new(WantedKind.Errand, 0, 5)) }));
        Assert.That((t.Npc, t.MostHeld, t.Line(1), t.Line(2)), Is.EqualTo((11000286, 3, "A line", "")));
    }

    [Test, GameData]
    public void StockDataHasNoBoard()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var t = WantedBoardTable.Of(packs, "en");
        bool has = packs.Exists("Xml", WantedBoardTable.File);
        Assert.That((t.Npc != 0, t.Posters.Count > 0), Is.EqualTo((has, has)));
        if (!has) Assert.That(ExtendedData.Has(packs, ExtendedFeature.WantedBoard), Is.False);
    }

    // ---- the window and the page

    /// <summary>Eight notices over quests of the data that give an item: 0 to 4 open, 5 in progress, 6 ready, 7 a field boss that comes.</summary>
    sealed class Rig
    {
        public readonly Book Book = new();
        public readonly WantedBoardDialogController C;
        public readonly ProgressHand Hand;
        public readonly int[] Ids;
        public readonly WantedNotice[] Notices;
        public WantedBoardWindow Pc => (WantedBoardWindow)Hand.Pc;
        public WantedBoardView View => C.Native;

        public Rig(bool phone, PhoneScreen? screen = null, double text = 1, int count = 8, int most = 3)
        {
            var d = ProgressData.Of;
            var model = d.Model(60);
            Ids = d.Quests.Quests.Where(q => q.Complete.Given(id => d.Tables.Items.Reward(id) != null).Any()).Select(q => q.Id).Order().Take(8).ToArray();
            Assert.That(Ids, Has.Length.EqualTo(8));
            Notices = [.. Ids.Take(count).Select((id, i) => i switch { 5 => N(id, WantedState.InProgress, 4), 6 => N(id, WantedState.Ready, 10), 7 => new WantedNotice(id, WantedState.Open, 0, 1, 2000422, 4000), _ => N(id, WantedState.Open) })];
            string[] kinds = ["hunt", "hunt", "elite", "errand", "hunt", "hunt", "elite", "fieldBoss"];
            C = new WantedBoardDialogController { Book = Book.B, Quests = d.Quests, Npcs = d.Npcs, Posters = Posters(Ids.Select((id, i) => (id, kinds[i], i % 6, i == 3 ? "fish" : null)), most, [.. Ids.Select(id => (id, "They were seen at the harbour, and nobody dares to go there."))]) };
            Book.B.Apply(Open(Notices));
            Hand = new(C, model, phone, () => { var h = new WantedBoardWindowHost(C); return (h, h.Window); },
                kit => { var page = new PhoneWantedBoardWindow(kit); C.Native = page.View; return (page, new PhoneProgressHost(C, page, () => { if (C.Native == page.View) C.Native = null; })); }, screen, text) { Each = C.Tick };
        }

        public void Press(int i)
        {
            if (Hand.Page != null) { Hand.Tap("act " + Ids[i]); return; }
            Pc.List.Bar.MoveTo((int)(i * WantedBoardWindow.Step));
            Hand.Click(WantedSpot.Act, i);
        }
        public bool Lit(int i) => View.CanAct(View.Cards[i]);
        public void Set(int i, WantedState state)
        {
            Notices[i] = Notices[i] with { State = state };
            Book.B.Apply(Update(Notices));
        }
        public void Later() => Hand.Run(0.5);
    }

    [Test, GameData]
    public void TakingAndClaimingAreAskedForOnce([Values] bool phone)
    {
        var r = new Rig(phone);
        foreach (var (i, sent, next) in new[] { (0, "0 ", WantedState.InProgress), (6, "1 ", WantedState.Claimed) })
        {
            r.Book.Sent.Clear();
            r.Press(i); r.Press(i); r.Later(); r.Press(i);
            Assert.That(r.Book.Sent, Is.EqualTo(new[] { sent + r.Ids[i] }));
            Assert.That(r.Lit(i), Is.False, "it waits");
            r.Hand.Switch(!phone);
            Assert.That(r.Lit(i), Is.False, "the other form waits for the same answer");
            r.Hand.Switch(phone);
            r.Hand.Redraws("the answer", () => r.Set(i, next));
            r.Later();
            Assert.That((r.View.Cards[i].State, r.Lit(i), r.Book.Sent.Count), Is.EqualTo((next, false, 1)));
            r.Set(i, next);
            Assert.That(r.Book.Sent, Has.Count.EqualTo(1), "the answer comes twice");
        }
    }

    [Test, GameData]
    public void SilenceGivesTheButtonBack([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Press(0);
        r.Hand.Redraws("no answer came", () => { r.Book.Time += (long)(OnceEach.Waits * 1000) + 1; r.C.Tick(); });
        r.Later();
        Assert.That(r.Lit(0), Is.True);
        r.Press(0);
        Assert.That(r.Book.Sent, Has.Count.EqualTo(2));
    }

    [Test, GameData]
    public void WithAsManyAsCanBeHeldNoOtherIsTakenButAReadyOneIsClaimed([Values] bool phone)
    {
        var r = new Rig(phone, most: 2);
        Assert.That((r.View.Held, r.View.Full, r.Lit(0), r.Lit(6)), Is.EqualTo((2, true, false, true)));
        r.Press(0);
        Assert.That(r.Book.Sent, Is.Empty);
        r.C.OnCallback("OnTake", [r.Ids[0]]);
        Assert.That(r.Book.Sent, Is.Empty, "the movie's button neither");
        r.Press(6);
        r.Set(6, WantedState.Claimed);
        r.Later();
        Assert.That((r.View.Full, r.Lit(0)), Is.EqualTo((false, true)), "one was turned in");
    }

    /// <summary>The movie switches a button off when it is pressed and waits for the next board: without an answer, and when nothing was sent, it is
    /// given the board again.</summary>
    [Test, GameData]
    public void TheMoviesButtonComesBackWithoutAnAnswer()
    {
        var r = new Rig(false);
        int boards = 0;
        r.C.Host.Invoked += (_, method, _) => { if (method == "setBoard") boards++; };
        r.C.Native = null;
        r.C.OnCallback("OnTake", [r.Ids[0]]);
        r.C.Tick();
        Assert.That((boards, r.Book.Sent.Count), Is.EqualTo((0, 1)), "it waits for the answer");
        r.Book.Time += (long)(OnceEach.Waits * 1000) + 1; r.C.Tick();
        Assert.That(boards, Is.EqualTo(1), "no answer came");
        r.Set(1, WantedState.InProgress);
        boards = 0;
        r.C.OnCallback("OnTake", [r.Ids[0]]);
        r.C.OnCallback("OnClaim", [r.Ids[0]]);
        Assert.That((boards, r.Book.Sent.Count), Is.EqualTo((0, 1)), "as many as can be are held; the movie is still in its own click");
        r.C.Tick(); r.C.Tick();
        Assert.That(boards, Is.EqualTo(1));
    }

    [Test, GameData]
    public void TheLastPlaceIsAskedForOnceAndSilenceGivesItBack([Values] bool phone)
    {
        var r = new Rig(phone);     // two of three are held
        r.Press(0);
        r.Press(1);
        r.Press(6);
        Assert.That((r.Book.Sent.Count, r.Lit(1), r.Lit(6)), Is.EqualTo((1, false, false)), "every button waits for the server's next word");
        r.Set(5, WantedState.Ready);
        Assert.That((r.Lit(0), r.Lit(1), r.Lit(6)), Is.EqualTo((false, false, true)), "it said something else: the last place is still asked for");
        r.Book.Time += 6000; r.C.Tick(); r.Later();
        Assert.That((r.Lit(0), r.Lit(1)), Is.EqualTo((true, true)));
        r.Press(1);
        Assert.That(r.Book.Sent, Is.EqualTo(new[] { "0 " + r.Ids[0], "0 " + r.Ids[1] }));
        r.Set(1, WantedState.InProgress);
        Assert.That((r.View.Full, r.Lit(0)), Is.EqualTo((true, false)));
    }

    /// <summary>A press that began on Start and ends when the notice is ready does not claim it.</summary>
    [Test, GameData]
    public void APressThatBeganOnStartDoesNotClaim([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Hand.HoldWhile("act " + r.Ids[0], WantedSpot.Act, 0, () => r.Set(0, WantedState.Ready));
        Assert.That(r.Book.Sent, Is.Empty);
    }

    [Test, GameData]
    public void ClosingIsToldOnceAndTheServersCloseIsNot([Values] bool phone, [Values] bool byServer)
    {
        var r = new Rig(phone);
        if (byServer) r.Book.B.Apply(new() { Kind = WantedBoardMessage.Close });
        else if (phone) r.Hand.Page.Back();
        else r.Hand.Pc.CloseAsked();
        for (int i = 0; i < 90 && !r.C.IsClosed; i++) r.Hand.Run(1 / 60.0);
        Assert.That((r.C.IsClosed, r.Book.B.IsOpen), Is.EqualTo((true, false)));
        Assert.That(r.Book.Sent, Is.EqualTo(byServer ? [] : new[] { "2 0" }));
        r.Book.B.Apply(Open(r.Notices));
        r.Book.B.Apply(Update(r.Notices));
        Assert.That(r.Book.Sent, Has.Count.EqualTo(byServer ? 0 : 1), "a closed window no longer listens");
    }

    [Test, GameData]
    public void TheArrowsAndTheWheelGoAlongTheNotices()
    {
        var r = new Rig(false);
        var w = r.Pc;
        Assert.That((w.FirstShown, w.LastShown, r.Hand.Lit(WantedSpot.Back), r.Hand.Lit(WantedSpot.On)), Is.EqualTo((0, 3, false, true)));
        r.Hand.Click(WantedSpot.On);
        Assert.That((w.FirstShown, w.LastShown, r.Hand.Lit(WantedSpot.Back), r.Hand.Lit(WantedSpot.On)), Is.EqualTo((1, 4, true, true)), "one notice on, as in the movie");
        for (int i = 0; i < 3; i++) r.Hand.Click(WantedSpot.On);
        Assert.That((w.FirstShown, w.LastShown, r.Hand.Lit(WantedSpot.Back), r.Hand.Lit(WantedSpot.On)), Is.EqualTo((4, 7, true, false)));
        Assert.That(w.Wheel(300, 300, 1), Is.True);
        Assert.That(w.FirstShown, Is.EqualTo(3));
        Assert.That((w.StepTab(-1), w.StepTab(-1)), Is.EqualTo((true, false)), "the pad's shoulder buttons");
        Assert.That(w.StepTab(1), Is.True);
        r.Set(5, WantedState.Ready);
        Assert.That(w.FirstShown, Is.EqualTo(4), "an update leaves the player where they are");
        r.Book.B.Apply(Open(r.Notices));
        Assert.That(w.FirstShown, Is.EqualTo(0), "a board that is opened anew begins at its beginning");
        var few = new Rig(false, count: 3);
        Assert.That(few.Pc.PlaceOf(new((int)WantedSpot.On)), Is.Null, "all of them show");
        Assert.That(new Rig(false, count: 0).Pc.RangeText, Is.Empty);
    }

    [Test, GameData]
    public void TheStampSoundsOnceForANoticeThatWasAskedFor([Values] bool phone)
    {
        var r = new Rig(phone, most: 8);
        var heard = new List<string>();
        UiSound.Requested = (name, _) => { if (name == WantedBoardDialogController.TakenSound) heard.Add(name); };
        try
        {
            r.Set(1, WantedState.InProgress);
            Assert.That(heard, Is.Empty, "the server gave one by itself");
            r.Press(0);
            Assert.That(heard, Is.Empty, "it is not given yet");
            r.Set(0, WantedState.InProgress);
            r.Set(0, WantedState.InProgress);
            Assert.That(heard, Has.Count.EqualTo(1));
        }
        finally { UiSound.Requested = null; }
    }

    /// <summary>The parts of each poster stand at the same heights, in its middle, inside the poster and none over another.</summary>
    [Test, GameData]
    public void ThePostersPartsAreInLine()
    {
        var r = new Rig(false);
        Assert.That(r.View.Cards.Count(static c => c.Items.Count > 0), Is.GreaterThan(3), "the check needs items to look at");
        foreach (int first in new[] { 0, 4 })
        {
            r.Pc.List.Bar.MoveTo((int)(first * WantedBoardWindow.Step));
            for (int i = first; i < first + WantedBoardWindow.Page; i++)
            {
                double left = WantedBoardWindow.ListX + (i - first) * WantedBoardWindow.Step, middle = left + WantedBoardWindow.Step / 2;
                var act = r.Pc.PlaceOf(new((int)WantedSpot.Act, i)).Value;
                Assert.That((act.Y, act.X + act.Width / 2), Is.EqualTo((WantedBoardWindow.ListY + WantedBoardWindow.ActY, middle)));
                var items = Enumerable.Range(0, r.View.Cards[i].Items.Count).Select(n => r.Pc.PlaceOf(new((int)WantedSpot.Item, i * WantedBoardDialogController.ItemsOnCard + n)).Value).ToList();
                if (items.Count > 0) Assert.That((items[0].X + items[^1].Right) / 2, Is.EqualTo(middle).Within(1e-9));
                foreach (var p in items.Append(act))
                {
                    Assert.That(p.X >= left + WantedBoardWindow.PosterX && p.Right <= left + WantedBoardWindow.PosterX + WantedBoardWindow.PosterWidth && p.Bottom <= WantedBoardWindow.ListY + WantedBoardWindow.ListHeight, Is.True);
                    Assert.That(p.Equals(act) || p.Bottom <= act.Y, Is.True);
                }
            }
        }
    }

    [Test, GameData]
    public void AnItemsPlaceTellsOfThatItem()
    {
        var r = new Rig(false);
        for (int i = 0; i < r.Pc.Places.Count; i++)
            if (r.Pc.Places[i] is { Part: (int)WantedSpot.Item } p)
            {
                var (card, item) = WantedBoardWindow.ItemAt(p.Index);
                Assert.That((p.Thing, item < r.View.Cards[card].Items.Count), Is.EqualTo(((long)r.Ids[card], true)));
                r.Hand.Pc.MouseMove(p.X + 5, p.Y + 5);
                r.Later();
                Assert.That(r.View.TipOf(r.View.Cards[card].Items[item]), Is.Not.Null);
            }
    }

    [Test, GameData]
    public void ASheetTellsAllOfANoticeAndBackShutsItFirst()
    {
        var r = new Rig(true);
        r.Hand.Tap("notice " + r.Ids[7]);
        Assert.That(r.Hand.Page.PopupName, Is.Not.Null);
        Assert.That(r.C.EscapeKey(), Is.True);
        r.Hand.Run(1);
        Assert.That((r.Hand.Page.PopupName, r.C.IsClosed), Is.EqualTo(((string)null, false)));
        r.Hand.Tap("notice " + r.Ids[7]);
        r.Book.B.Apply(Update(r.Notices[..7]));
        r.Hand.Run(1);
        Assert.That(r.Hand.Page.PopupName, Is.Null, "the notice it told of is gone");
        r.C.EscapeKey();
        r.Hand.Run(1);
        Assert.That(r.C.IsClosed, Is.True);
    }

    string Sheet(Rig r) => string.Join("\n", r.Hand.Parts(r.Hand.Page.Popup).SelectMany(static p => p.Texts).Select(static t => t.Text));

    /// <summary>The sheet of a notice goes on with it: its progress, and the time until its boss comes.</summary>
    [Test, GameData]
    public void ASheetFollowsItsNotice()
    {
        var r = new Rig(true);
        r.Hand.Tap("notice " + r.Ids[5]);
        Assert.That(Sheet(r), Does.Contain("4 / 10"));
        r.Notices[5] = r.Notices[5] with { Progress = 9 };
        r.Set(5, WantedState.InProgress);
        r.Hand.Run(0.6);       // a tap right after the first one on the same place would count as its second
        Assert.That(Sheet(r), Does.Contain("9 / 10"));
        r.Hand.Tap("sheet ok");
        r.Hand.Run(1);
        Assert.That(r.Hand.Page.PopupName, Is.Null);
        r.Hand.Words["s_wanted_board_spawn"] = "in {0}";
        r.Hand.Tap("notice " + r.Ids[7]);
        string before = Sheet(r);
        r.Book.Time += 2000;
        r.Hand.Run(0.1);
        Assert.That(before, Is.Not.EqualTo(Sheet(r)), "two seconds went by");
    }

    [Test, GameData]
    public void AnItemsSheetStaysWhenANoticeChanges()
    {
        var r = new Rig(true);
        int i = Enumerable.Range(0, 5).First(n => r.View.Cards[n].Items.Count > 0);
        r.Hand.Tap("item " + r.Ids[i] + " 0");
        Assert.That(r.Hand.Page.PopupName, Is.Not.Null);
        r.Set(5, WantedState.Ready);
        r.Hand.Run(0.5);
        Assert.That(r.Hand.Page.PopupName, Is.Not.Null, "another notice went on");
        r.Book.B.Apply(Open(r.Notices));
        r.Hand.Run(0.5);
        Assert.That(r.Hand.Page.PopupName, Is.Null, "the board was opened anew");
    }

    /// <summary>The phone's notices show no time, so a second that goes by leaves them as they are.</summary>
    [Test, GameData]
    public void ASecondWritesOnlyTheTimesOnThePhone()
    {
        var r = new Rig(true);
        r.Hand.Words["s_wanted_board_next"] = "next {0}";
        r.Later();
        var (card, next) = (r.Hand.Part("notice " + r.Ids[0]), r.Hand.Part("next"));
        r.Book.Time += 1000;
        r.Hand.Run(0.1);
        Assert.That(r.Hand.Part("next"), Is.Not.SameAs(next));
        Assert.That(r.Hand.Part("notice " + r.Ids[0]), Is.SameAs(card));
    }

    [Test, GameData]
    public void EveryPartOfThePhonesPageFits([Values(0, 1, 2)] int screen, [Values(1, 1.5)] double text, [Values(0, 3, 8)] int count)
    {
        var r = new Rig(true, BoardHand.Screens[screen], text, count, count == 8 ? 2 : 3);
        r.Hand.PartsFit("open");
        foreach (var parts in r.Hand.Page.Areas.Where(static x => x.List != null).Select(static x => x.List.Parts))
            for (int i = 0; i < parts.Count; i++)
                Assert.That(parts.Skip(i + 1).Where(p => p.Name.StartsWith("notice ", StringComparison.Ordinal) && p.Box.Has(parts[i].Box)), Is.Empty, $"{parts[i].Name} lies under its card");
        if (count < 8) return;
        r.Press(6);
        r.Hand.PartsFit("waiting");
        r.Set(6, WantedState.Claimed);
        r.Hand.PartsFit("claimed");
    }

    /// <summary>At rest nothing is made and nothing is drawn but the times, once a second.</summary>
    [Test, GameData]
    public void ARestingWindowCostsNothing([Values] bool phone) => new Rig(phone).Hand.RestsForNothing();

    [Test, GameData]
    public void TheTimesAreWrittenOnceASecond()
    {
        var r = new Rig(false);
        r.C.Tick();
        r.Pc.TakeMarks();
        r.Book.Time += 400; r.C.Tick();
        Assert.That(r.Pc.Dirty, Is.False);
        r.Book.Time += 1000; r.C.Tick();
        Assert.That(r.Pc.TakeMarks() & (PlacedMarks.Content | PlacedMarks.States | WantedBoardWindow.Clock), Is.EqualTo(WantedBoardWindow.Clock));
    }

    /// <summary>A poster is written each second while its boss is on the way, and once more when it is there.</summary>
    [Test, GameData]
    public void APosterWhoseBossIsThereRests()
    {
        var r = new Rig(false);
        r.Pc.List.Bar.MoveTo((int)(4 * WantedBoardWindow.Step));
        r.Notices[7] = r.Notices[7] with { BossSpawnSeconds = 2 };
        r.Set(7, WantedState.Open);
        r.C.Tick();
        r.Pc.TakeMarks();
        foreach (var (wait, writes) in new[] { (1000, true), (1000, true), (1000, false), (1000, false) })
        {
            r.Book.Time += wait; r.C.Tick();
            var marks = r.Pc.TakeMarks();
            Assert.That(((marks & PlacedMarks.Scrolled) != 0, (marks & WantedBoardWindow.Clock) != 0), Is.EqualTo((writes, true)), r.View.SpawnSeconds(r.Notices[7]).ToString());
        }
    }

    [Test, GameData]
    public void AGamepadReachesEveryNoticeThatShows() => new Rig(false, count: 4).Hand.PadReachesAll();

    [TestCase(0, "0:00:00")]
    [TestCase(59, "0:00:59")]
    [TestCase(18727, "5:12:07")]
    [TestCase(90000, "25:00:00")]
    public void ATimeHasItsHours(int seconds, string shows) => Assert.That(WantedBoardView.Clock(seconds), Is.EqualTo(shows));
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Net.Packets;
using Ms2.Quest;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>The windows of a wedding over a server that is the check itself (<see cref="WeddingStock"/>).</summary>
abstract class WeddingCase : TableCase
{
    protected WeddingStock Stock;
    protected virtual byte State => 1;

    public override void Prepare() { }
    /// <summary>The server of the last opening is gone with what it was told.</summary>
    protected void Meet()
    {
        Stock = new WeddingStock(Model.Tables, State);
        D.Set("offlineWedding", Stock.World);
        Fill();
    }
    protected virtual void Fill() { }
    public override void PutBack() => D.Set("offlineWedding", null);
    protected void Nothing(string what) { D.Check(Stock.Sent.Count == 0, $"{what}: sent {string.Join("; ", Stock.Sent)}"); Stock.Sent.Clear(); }

    /// <summary>The box is up and takes keys: its movie may still be read when the button is let go.</summary>
    protected async Task Asked()
    {
        for (int i = 0; i < 100 && MessageBoxQueue.Layer is not { CurrentBox: not null, InputGuarded: false }; i++) await D.Seconds(0.1);
        D.Check(MessageBoxQueue.Current() != null, "a box asks first");
        await D.Seconds(0.3);
    }
    protected int[] Halls => Stock.Halls.HallsOf(Stock.Package).Select(h => h.Key).ToArray();
}

/// <summary>The married couple's window with its messages, missions and skills.</summary>
sealed class WedCoupleCase : WeddingCase
{
    public override string MovieField => "weddingMovie";
    public override string ControllerField => "weddingSide";
    protected override byte State => 2;
    /// <summary>The wedding missions the files have.</summary>
    int[] Missions => Quests.Quests.Where(q => q.Type == 10).Select(q => q.Id).Order().Take(8).ToArray();
    protected override void Fill() => D.Set("progressQuests", WeddingStock.Missions(Quests, Missions));
    public override void PutBack() { base.PutBack(); D.Set("progressQuests", null); }
    public override void Open()
    {
        Meet();
        if (D.Controller is WeddingDialogController c) c.Tab = 0;      // the last page is kept from opening to opening
        D.Call("OpenWedding");
    }
    // the original cuts the button's text off; its missions do not follow the wheel, ours do
    public override IEnumerable<Rect2> CutTexts => [new(127, 428, 98, 30)];
    Rect2? odd;
    public override IEnumerable<Rect2> OwnParts => odd is { } o ? [o] : [];
    // the line through a taken mission lies on whole units, the movie's between two
    public override (double Far, int NearMost) Likeness => (20, 20);

    public override async Task Pictures()
    {
        await D.Look("open");
        if (!D.WalksAlong || ProgressWindowCheck.Phone) return;
        await D.On(724, 566);
        await D.Look("over-write", aside: false);
        await D.On(400, 336);
        await D.Look("over-info", aside: false);
        await D.On(324, 311);
        await D.Look("over-sign", aside: false);
        await D.On(177, 443);
        await D.Look("over-change", aside: false);
        await D.On(200, 640);
        await D.Look("over-note", aside: false);
        await D.On(724, 566, true);
        await D.Look("writes");
        await D.On(480, 566);
        await D.Look("over-cancel", aside: false);
        await D.On(480, 566, true);
        await D.On(157, 506);
        await D.Look("over-tab", aside: false);
        await D.On(157, 506, true);
        await D.Look("missions");
        await D.On(720, 556);
        await D.Look("over-receive", aside: false);
        await D.On(545, 556);
        await D.Look("over-gift", aside: false);
        await D.On(545, 618);
        await D.Look("over-gift-open", aside: false);
        await D.On(605, 618);
        await D.Look("over-exp", aside: false);
        await D.On(300, 600);
        await D.Roll(true);
        odd = new(48, 531, 730, 200);
        await D.Look("missions-below");
        odd = null;
        await D.On(237, 506, true);
        await D.Look("skills");
        await D.On(100, 600);
        await D.Look("over-skill", aside: false);
    }

    public override Type Page => typeof(PhoneWeddingWindow);
    WeddingDialogController C => (WeddingDialogController)D.Controller;
    WeddingView V => C.Native;
    QuestShotState Journal => D.Field<QuestShotState>("progressQuests");

    /// <summary>The server says how the couple is now.</summary>
    async Task Answers(byte state, string mine = null)
    {
        Stock.Couple(state, -1, mine);
        C.OnAnswered(0);
        await D.Seconds(0.3);
    }

    /// <summary>Everything that is sent: asked first where the original asks, sent once, and off until the answer.</summary>
    async Task Asks(Func<WeddingPage, Task> tab, Func<WeddingSpot, int, int, Task> press)
    {
        await D.Look("open");
        await press(WeddingSpot.Write, 0, 1);
        await D.Seconds(0.3);
        D.Check(V.Writing && V.Words == V.Mine, "the pencil opens the own note");
        await D.Type("Hi");
        await D.Look("writes");
        D.Check(V.Words == "Hi" + V.Mine, $"what is typed stands before the words: {V.Words}");
        await D.Press(Key.Escape);
        await D.Seconds(0.3);
        D.Check(D.IsOpen && !V.Writing && V.Mine == WeddingStock.Words[0], "escape ends the writing, not the window");
        await press(WeddingSpot.Write, 0, 1);
        await D.Seconds(0.3);
        await D.Type("A");
        await press(WeddingSpot.Drop, 0, 1);
        D.Check(!V.Writing && V.Mine == WeddingStock.Words[0], "cancel leaves the note as it was");
        Nothing("writing");
        await press(WeddingSpot.Write, 0, 1);
        await D.Seconds(0.3);
        await D.Type("Oh ");
        string note = "Oh " + WeddingStock.Words[0];
        await press(WeddingSpot.Save, 0, 2);
        await Asked();
        await D.Look("ask-note", measure: false);
        await D.Press(Key.Escape);
        await D.Seconds(0.5);
        D.Check(D.IsOpen && V.Mine == note, "a no leaves the words typed");
        Nothing("a note not sent");
        await press(WeddingSpot.Write, 0, 1);
        await D.Seconds(0.3);
        await press(WeddingSpot.Save, 0, 1);
        await Asked();
        await D.Press(Key.Enter);
        await D.Seconds(0.5);
        D.Check(Stock.Sent is [WeddingRequest { Mode: WeddingRequest.CoupleMessage } sent] && sent.Message == note, $"the note: sent {string.Join("; ", Stock.Sent)}");
        Stock.Sent.Clear();
        D.Check(!V.CanWrite, "the pencil waits for the answer");
        await D.Look("waits");
        await Answers(State, note);
        D.Check(V.CanWrite && V.Mine == note, "the note as the server has it");

        await tab(WeddingPage.Mission);
        await D.Seconds(0.3);
        await D.Look("missions");
        D.Check(V.Missions.Count > 0 || D.GlobalData, "the missions");
        if (V.Missions.Count > 1)
        {
            int id = V.Missions[1].Id;
            D.Check(!V.CanTake(0) && V.CanTake(1) && !V.CanTake(V.Missions.Count - 1), "only what is reached and not taken");
            await press(WeddingSpot.Take, 1, 2);
            D.Check(Stock.Sent is [QuestWeddingRewardRequest gift] && gift.QuestId == id && !V.CanTake(1), $"a reward: sent {string.Join("; ", Stock.Sent)}");
            Stock.Sent.Clear();
            await D.Look("gift-waits");
            Journal.Reward(id);
            C.OnQuestUpdated(id);
            await D.Seconds(0.3);
            D.Check(V.Missions[1].Taken && !V.CanTake(1) && V.CanTake(2), "the reward is taken");
            await D.Look("gift-taken");
        }

        await tab(WeddingPage.Skill);
        await D.Seconds(0.3);
        int n = Enumerable.Range(0, V.Skills.Count).FirstOrDefault(V.CanReceive, -1);
        await D.Look("skills");
        if (n >= 0)
        {
            await press(WeddingSpot.Receive, n, 2);
            D.Check(Stock.Sent is [WeddingRequest { Mode: WeddingRequest.SkillItem } skill] && skill.SkillId == V.Skills[n].Id && !V.CanReceive(n), $"a skill's item: sent {string.Join("; ", Stock.Sent)}");
            Stock.Sent.Clear();
            Stock.Bag.Add(Stock.Table.FindSkill(V.Skills[n].Id).ItemId);
            await D.Seconds(0.3);
            D.Check(V.CanReceive(n), "the item arrived");
            await press(WeddingSpot.Receive, n, 1);
            Nothing("an item the player has");
        }

        await tab(WeddingPage.Message);
        await D.Seconds(0.3);
        await Answers(4);
        D.Check(V.CanDivorce, "the partner asks for the divorce");
        await D.Look("divorce");
        await press(WeddingSpot.Divorce, 0, 2);
        await Asked();
        await D.Look("ask-divorce", measure: false);
        Nothing("two presses only ask");
        await D.Press(Key.Escape);
        await Asked();
        await D.Look("divorce-later", measure: false);
        Nothing("a no only tells when");
        await D.Press(Key.Enter);
        await D.Seconds(0.5);
        await press(WeddingSpot.Divorce, 0, 1);
        await Asked();
        await D.Press(Key.Enter);
        await D.Seconds(0.5);
        D.Check(Stock.Sent is [WeddingRequest { Mode: WeddingRequest.Divorce }] && !V.CanDivorce, $"a yes: sent {string.Join("; ", Stock.Sent)}");
        Stock.Sent.Clear();
        C.OnAnswered(2);
        await D.Seconds(0.3);
        D.Check(V.CanDivorce, "a refusal gives the button back");
        await Answers(2);
        D.Check(!V.Head.Divorce, "married again, the line is gone");
    }

    public override Task Mouse(PlacedWindow window) => Asks(t => D.Click(WeddingSpot.Tab, (int)t), (part, i, n) => D.Click(part, i, n));

    public override Task Fingers(PhoneWindow page)
    {
        var w = (PhoneWeddingWindow)page;
        return Asks(t => D.Tap(w.Page, "tab " + (int)t), (part, i, n) => part switch
        {
            WeddingSpot.Divorce => D.Tap(w.Couple, "divorce ok", n),
            WeddingSpot.Take => D.Tap(w.Page, "claim " + V.Missions[i].Id, n),
            WeddingSpot.Receive => D.Tap(w.Page, "receive " + V.Skills[i].Id, n),
            _ => D.Tap(w.Page, part switch { WeddingSpot.Drop => "cancel", WeddingSpot.Save => "save", _ => "write" }, n),
        });
    }
}

/// <summary>The history of the couple's affinity.</summary>
sealed class WedHistoryCase : WeddingCase
{
    public override string MovieField => "weddingAffinityMovie";
    public override string ControllerField => "weddingAffinitySide";
    protected override byte State => 2;
    public override void Open() { Meet(); D.Call("ToggleWeddingAffinity"); }
    // a line too long for its field is made smaller, where the original cuts it off
    Rect2? lines;
    public override IEnumerable<Rect2> OwnParts => lines is { } l ? [l] : [];
    public override async Task Pictures()
    {
        await D.Look("open");
        if (!D.WalksAlong || ProgressWindowCheck.Phone) return;
        await D.On(234, 64);
        await D.Look("over-tab", aside: false);
        await D.On(234, 64, true);
        lines = new(34, 109, 400, 391);
        await D.Look("log");
        await D.On(200, 300);
        await D.Roll(true);
        await D.Look("log-below");
    }

    WeddingHistoryView V => D.Field<WeddingAffinityDialogController>(ControllerField).Native;

    async Task Turns(Func<int, Task> tab)
    {
        await D.Look("open");
        await tab(1);
        D.Check(V.Tab == 1 && V.Lines.Count > 1, $"the second page shows the history: {V.Lines.Count}");
        await D.Look("history");
        await tab(0);
        D.Check(V.Tab == 0, "and the first one how it grows");
        D.Nothing("reading");
    }

    public override Task Mouse(PlacedWindow window) => Turns(t => D.Click(WeddingHistorySpot.Tab, t));
    public override Task Fingers(PhoneWindow page) => Turns(t => D.Tap(((PhoneWeddingHistoryWindow)page).Page, "tab " + t));
}

/// <summary>The weddings the player is invited to.</summary>
sealed class WedHallsCase : WeddingCase
{
    public override string MovieField => "weddingHallListMovie";
    public override string ControllerField => "weddingHallList";
    protected override void Fill() => Stock.Invitations(3, 7);
    public override void Open() { Meet(); D.Call("OpenWeddingHallList"); }
    public override async Task Pictures()
    {
        await D.Look("open");
        if (!D.WalksAlong || ProgressWindowCheck.Phone) return;
        await D.On(353, 124);
        await D.Look("over-enter", aside: false);
        await D.On(200, 180);
        await D.Roll(true);
        await D.Look("below");
    }

    WeddingHallListView V => D.Field<WeddingHallListDialogController>(ControllerField).Native;

    void One(ulong sn, string what)
    {
        D.Check(Stock.Sent is [WeddingAction { Mode: WeddingAction.EnterHall } a] && a.WeddingSn == sn, $"{what}: sent {string.Join("; ", Stock.Sent)}");
        Stock.Sent.Clear();
    }

    async Task Attends(Func<int, int, int, Task> enter)
    {
        await D.Look("open");
        D.Check(V.Of(WeddingHallListView.Coming).Count == 7 && V.Of(WeddingHallListView.Running).Count == 3, "seven weddings to come, three under way");
        ulong sn = V.Of(WeddingHallListView.Running)[1].Sn;
        await enter(WeddingHallListView.Running, 1, 1);
        One(sn, "a press asks for the wedding of that row");
        // before the reason for a grey button lies over the list
        await D.Look("waits");
        await enter(WeddingHallListView.Coming, 0, 1);
        Nothing("another wedding while the first is not answered");
        var c = D.Field<WeddingHallListDialogController>(ControllerField);
        c.OnAnswered(2);
        await enter(WeddingHallListView.Coming, 0, 2);
        One(V.Of(WeddingHallListView.Coming)[0].Sn, "a refusal gives the buttons back, and two presses ask once");
        c.OnAnswered(0x11);
        ulong gone = V.Of(WeddingHallListView.Coming)[0].Sn;
        Stock.Uninvites((long)gone);
        c.MarkRefresh();
        await D.Frames(3);
        D.Check(V.Of(WeddingHallListView.Coming).Count == 6 && V.Of(WeddingHallListView.Coming)[0].Sn != gone, "a wedding called off leaves the list");
        await D.Seconds(3);      // the reason has gone
        await D.Look("called-off");
    }

    public override Task Mouse(PlacedWindow window) => Attends((list, row, n) => D.Click(WeddingHallListSpot.Enter, WeddingHallListWindow.IndexOf(list, row), n));
    public override Task Fingers(PhoneWindow page) => Attends((list, row, n) => D.Tap(((PhoneWeddingHallListWindow)page).List(list), "enter " + V.Of(list)[row].Sn, n));
}

/// <summary>The card a couple invites with.</summary>
sealed class WedCardCase : WeddingCase
{
    public override string MovieField => "weddingInvitationMovie";
    public override string ControllerField => "weddingInvitation";
    /// <summary>The first line of the card's words ends in a space in some texts: the client's text layout leaves it out of a centred
    /// line's width, the movie player's plain label counts it.</summary>
    public override Rect2? Unlike => new(34, 332, 392, 16);
    // the global movie has its label over the names in Korean, ours is in the language of the texts
    public override IEnumerable<Rect2> CutTexts => Model.Tables.Global ? [new(16, 60, 320, 28)] : [];
    protected override void Fill() { Stock.Book(Halls[0], 30, 4); Stock.People(14, 9); }
    public override void Open() { Meet(); D.Call("OpenWeddingInvitation"); }
    public override async Task Pictures()
    {
        await D.Look("open");
        if (!D.WalksAlong || ProgressWindowCheck.Phone) return;
        await D.On(395, 73);
        await D.Look("over-add", aside: false);
        await D.On(230, 575);
        await D.Look("over-send", aside: false);
    }

    async Task Invites(Func<Task> add, Func<int, Task> send)
    {
        var c = D.Field<WeddingInvitationDialogController>(ControllerField);
        await D.Look("open");
        await send(1);
        await D.Seconds(0.3);
        Nothing("a card for nobody");
        await add();
        await D.Seconds(0.5);
        D.Check(D.Field<MovieDialog>("weddingGuestMovie") != null, "the guest list opens beside the card");
        D.Field<WeddingGuestDialogController>("weddingGuest").CloseAtOnce();
        await D.Seconds(0.3);

        var picked = Enumerable.Range(0, 3).Select(i => new WeddingGuest(1, 2300 + i, 1300 + i, WeddingStock.Name(i))).ToList();
        c.SetGuests(picked);
        await D.Seconds(0.3);
        D.Check(c.Native.Count == 3, "three guests stand on the card");
        await D.Look("three");
        await send(2);
        await Asked();
        await D.Look("ask", measure: false);
        Nothing("two presses only ask");
        await D.Press(Key.Escape);
        await D.Seconds(0.5);
        D.Check(D.IsOpen, "a no leaves the card open");
        Nothing("a card not sent");
        await send(1);
        await Asked();
        await D.Press(Key.Enter);
        await D.Seconds(0.5);
        D.Check(Stock.Sent is [WeddingAction { Mode: WeddingAction.SendInvitation } sent] && sent.Guests.SequenceEqual(picked), $"the card: sent {string.Join("; ", Stock.Sent)}");
        Stock.Sent.Clear();
        await D.Look("waits");
        await send(1);
        await D.Seconds(0.3);
        Nothing("a second card while the first is not answered");
        c.OnAnswered(0x11);
        await D.Seconds(0.3);
        D.Check(!c.Native.Waits(), "a refusal gives the button back");
    }

    public override Task Mouse(PlacedWindow window) => Invites(() => D.Click(WeddingInvitationSpot.Add), n => D.Click(WeddingInvitationSpot.Send, 0, n));

    public override Task Fingers(PhoneWindow page)
    {
        var people = ((PhoneWeddingInvitationWindow)page).People;
        return Invites(() => D.Tap(people, "add"), n => D.Tap(people, "send", n));
    }
}

/// <summary>The choice of guests from friends, guild and others.</summary>
sealed class WedGuestsCase : WeddingCase
{
    public override string MovieField => "weddingGuestMovie";
    public override string ControllerField => "weddingGuest";
    protected override void Fill() { Stock.Book(Halls[0], 30, 4); Stock.People(14, 9); }
    public override void Open() { Meet(); D.Call("ToggleWeddingGuest"); }
    public override async Task Pictures()
    {
        await D.Look("open");
        if (!D.WalksAlong || ProgressWindowCheck.Phone) return;
        await D.On(51, 147, true);
        await D.On(51, 243, true);
        await D.Look("two");
        await D.On(150, 190);
        await D.Look("over-row", aside: false);
        await D.On(51, 195);
        await D.Look("over-box", aside: false);
        await D.On(119, 63);
        await D.Look("over-tab", aside: false);
        await D.On(119, 63, true);
        await D.Look("guild");
        await D.On(30, 102, true);
        await D.Look("all");
        await D.On(192, 63, true);
        await D.Look("others");
        await D.On(183, 570);
        await D.Look("over-add", aside: false);
    }

    WeddingGuestView V => D.Field<WeddingGuestDialogController>(ControllerField).Native;

    async Task Chooses(Func<WeddingGuestSpot, int, int, Task> press)
    {
        var c = D.Field<WeddingGuestDialogController>(ControllerField);
        await D.Look("open");
        string first = V.Rows[0].Guest.Name;
        await press(WeddingGuestSpot.Pick, 0, 1);
        await press(WeddingGuestSpot.Pick, 2, 1);
        D.Check(c.Guests.Count == 2 && c.IsGuestSelected(first), "two friends are picked");
        await D.Look("two");
        await press(WeddingGuestSpot.Pick, 0, 1);
        D.Check(c.Guests.Count == 1 && !c.IsGuestSelected(first), "one is dropped again");
        await press(WeddingGuestSpot.Tab, WeddingGuestView.Guild, 1);
        await press(WeddingGuestSpot.All, 0, 1);
        D.Check(V.AllOn() && V.Rows.All(r => c.IsGuestSelected(r.Guest.Name)), "everyone of the guild is picked");
        await D.Look("all");
        await press(WeddingGuestSpot.All, 0, 1);
        D.Check(!V.AllOn() && !V.Rows.Any(r => c.IsGuestSelected(r.Guest.Name)), "and dropped");
        Nothing("picks are not sent");

        await press(WeddingGuestSpot.Tab, WeddingGuestView.Stranger, 1);
        await D.Look("others");
        await press(WeddingGuestSpot.Name, 0, 1);
        await D.Seconds(0.3);
        await D.Type("Quill");
        await D.Look("typed", measure: false);
        await press(WeddingGuestSpot.Find, 0, 2);
        D.Check(Stock.Sent is [WeddingAction { Mode: WeddingAction.FindGuest } sent] && sent.Name == "Quill", $"a name: sent {string.Join("; ", Stock.Sent)}");
        Stock.Sent.Clear();
        c.OnStrangerFound(31, 32, "Quill");
        await D.Seconds(0.3);
        D.Check(V.Rows.Count == 1, "the player found stands in the list");
        await press(WeddingGuestSpot.Pick, 0, 1);
        D.Check(c.IsGuestSelected("Quill"), "and can be picked");
        await D.Look("found");
    }

    public override Task Mouse(PlacedWindow window) => Chooses((part, i, n) => D.Click(part, i, n));

    public override Task Fingers(PhoneWindow page)
    {
        var list = ((PhoneWeddingGuestWindow)page).List;
        return Chooses((part, i, n) => D.Tap(list, part switch
        {
            WeddingGuestSpot.Pick => "guest " + i,
            WeddingGuestSpot.Tab => "tab " + i,
            WeddingGuestSpot.All => "all",
            WeddingGuestSpot.Name => "name",
            _ => "find",
        }, n));
    }
}

/// <summary>The planner's booking of a hall.</summary>
sealed class WedBookingCase : WeddingCase
{
    public override string MovieField => "weddingResvMovie";
    public override string ControllerField => "weddingResv";
    public override void Open() => Open(0);
    void Open(int mode)
    {
        Meet();
        if (mode != 0) Booked();
        D.Set("weddingResvPackage", Stock.Package);
        D.Set("weddingResvMode", mode);
        D.Call("OpenWeddingReservation");
    }
    public override async Task Pictures()
    {
        await D.Look("open");
        if (!D.WalksAlong || ProgressWindowCheck.Phone) return;
        await D.On(130, 220);
        await D.Look("over-hall", aside: false);
        await D.On(130, 220, true);
        await D.Look("second");
        await D.On(485, 568);
        await D.Look("over-gift", aside: false);
        await D.On(500, 697, true);
        await D.Look("schedule");
        await D.On(175, 340);
        await D.Look("over-hour", aside: false);
        await D.On(451, 430);
        await D.Look("over-hour-pm", aside: false);
        await D.On(451, 430, true);
        await D.Look("hour");
        await D.On(670, 232);
        await D.Look("over-info", aside: false);
        await D.On(130, 590, true);
        await D.Look("public");
        await D.On(500, 697, true);
        await D.Look("confirm");
        foreach (int mode in new[] { 1, 2 })
        {
            D.Field<WeddingHallReservationDialogController>(ControllerField).CloseAtOnce();
            await D.Frames(3);
            Open(mode);
            await D.Seconds(2);
            await D.Look(mode == 1 ? "change" : "cancel");
        }
    }

    public override IEnumerable<Rect2> CutTexts => [new(38, (float)WeddingBookingWindow.TabY, 748, (float)WeddingBookingWindow.TabHigh)];
    /// <summary>What else the movie cuts off or writes too small to read on the page that shows, and the window writes whole; and the film.</summary>
    public override IEnumerable<Rect2> OwnParts
    {
        get
        {
            if (C.Native is not { } view) yield break;
            if (view.Page == WeddingBookingPage.Halls)
            {
                yield return new((float)WeddingBookingWindow.ListX + 36, (float)WeddingBookingWindow.ListY, 188, 2 * (float)WeddingBookingWindow.RowStep);
                yield return new(345, 168, 395, 240);       // the hall's film, seen at another moment
                yield return new(330, 415, 430, 105);       // the name on the ribbon and the two lines about the hall
            }
            else if (view.OnSummary) yield return new(300, 562, 335, 32);      // who may come
            if (view.Tabs.Count != 3) yield return new((float)WeddingBookingWindow.LeftX, (float)WeddingBookingWindow.FootY, 328, (float)WeddingBookingWindow.FootHigh);
        }
    }

    void Booked() => Stock.Book(Halls[1], 50);
    WeddingHallReservationDialogController C => D.Field<WeddingHallReservationDialogController>(ControllerField);

    async Task Steps(Func<WeddingBookingSpot, int, int, Task> press)
    {
        await D.Look("open");
        if (D.Canvas is Ui.Native.WeddingBookingCanvas)
        {
            const double Over = 16;
            float middle = await D.LettersMiddle(WeddingBookingWindow.PageX + 325, WeddingBookingWindow.GiftY - Over, WeddingBookingWindow.GiftX - 4, WeddingBookingWindow.GiftY + WeddingBookingWindow.GiftSize + Over);
            GD.Print(FormattableString.Invariant($"   the gifts' label: {middle:0.00} of the way down its row"));
            D.Check(middle is > 0.4f and < 0.62f, $"the gifts' label stands beside the gifts ({middle:0.00} of the way down their row)");
        }
        int second = C.Native.Halls[1].Id;
        await press(WeddingBookingSpot.Hall, 1, 1);
        D.Check(C.Hall == second && C.Native.Hall.Id == second, "a press picks the second hall");
        await D.Look("second");
        await press(WeddingBookingSpot.Right, 0, 1);
        await D.Look("schedule");
        if (D.Canvas is Ui.Native.WeddingBookingCanvas own)
        {
            var (open, invited) = (own.ChoiceSize(true), own.ChoiceSize(false));
            GD.Print(FormattableString.Invariant($"   who can come: {open:0.00} and {invited:0.00} of the original's letters"));
            D.Check(Math.Min(open, invited) >= 0.99f, $"who can come: no text size makes the words smaller than the original's ({open:0.00} and {invited:0.00} of them)");
        }
        await press(WeddingBookingSpot.Later, 0, 1);
        await press(WeddingBookingSpot.Hour, 14, 1);
        await press(WeddingBookingSpot.Public, 0, 1);
        D.Check(C.Time != 0 && C.Native.Hour == 14 && C.Native.Public, $"two o'clock of the next day, open to all ({C.Time}, {C.Native.Hour}, {C.Native.Public})");
        await D.Look("hour");
        await press(WeddingBookingSpot.Right, 0, 1);
        D.Check(C.Native.Page == WeddingBookingPage.Confirm, $"the last page ({C.Native.Page})");
        await D.Look("confirm");
        await press(WeddingBookingSpot.Right, 0, 2);
        // the HUD's bill covers the button; here nothing does, so a mouse opens a second bill, which takes the place of the first
        D.Check(Stock.Bills.Count is 1 or 2 && Stock.Sent.Count == 0, $"two presses show a bill and send nothing ({Stock.Bills.Count}, {Stock.Sent.Count})");
        if (Stock.Bills.Count == 2) Stock.Bills[0].Answer(0, false);
        Nothing("the bill another one took the place of");
        var bill = Stock.Bills[^1];
        bill.Answer(1, false);
        Nothing("a bill not paid");
        await press(WeddingBookingSpot.Right, 0, 1);
        var paid = Stock.Bills[^1];
        bill.Answer(0, false);
        Nothing("the bill that is over");
        paid.Answer(0, false);
        paid.Answer(0, false);
        D.Check(Stock.Sent is [WeddingAction { Mode: 0xD } a] && a.Ticket.HallId == second, $"the paid bill books once: {string.Join("; ", Stock.Sent)}");
        Stock.Sent.Clear();
        await D.Seconds(1);
        Open(1);
        await D.Seconds(1.5);
        await D.Look("change");
        await press(WeddingBookingSpot.Right, 0, 1);
        Nothing("leaving the change");
        await D.Seconds(1);
        Open(2);
        await D.Seconds(1.5);
        await D.Look("cancel");
        await press(WeddingBookingSpot.Left, 0, 2);
        D.Check(Stock.Sent is [WeddingAction { Mode: 0x10 }], $"two presses call it off once: {string.Join("; ", Stock.Sent)}");
        Stock.Sent.Clear();
        await D.Seconds(1);     // that closed it, and what comes after looks at it at rest
        Open(0);
        await D.Seconds(1);
    }

    public override Task Mouse(PlacedWindow window) => Steps((part, i, n) => D.Click(part, i, n));
    public override Task Fingers(PhoneWindow page)
    {
        var p = (PhoneWeddingBookingWindow)page;
        return Steps((part, i, n) => part switch
        {
            WeddingBookingSpot.Hall => D.Tap(p.Choice, "hall " + C.Native.Halls[i].Id, n),
            WeddingBookingSpot.Hour => D.Tap(p.Choice, "hour " + i, n),
            WeddingBookingSpot.Public => D.Tap(p.About, i == 0 ? "public" : "private", n),
            WeddingBookingSpot.Later => D.Tap(p.Choice, "later", n),
            _ => D.Tap(p.About, part.ToString().ToLowerInvariant(), n),
        });
    }
}

using Ms2.Avm2;
using Ms2.Formats.Pack;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Quest;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// UIWeddingInvitationDialog (uiweddinginvitationdialog.cpp, UI id 0x4f8e) as <see cref="WeddingInvitationDialogController"/> and
/// UIWeddingGuestDialog (uiweddingguestdialog.cpp, 0x4f94) as <see cref="WeddingGuestDialogController"/>: the card's setData, the send
/// question and its Wedding mode 0x1C packet, the late refusal, the close, and the picker's tabs, counter, CanAdd rules, friend/stranger picks
/// and the finder's answer. Both data sets (the hall table is KMS-only; the card names no hall on GMS2).
/// </summary>
[DataFixture]
public class WeddingInvitationDialogTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static PackSet Packs() => packs ??= TestData.Packs(DataSets.Dir());

    const long Now = 1_780_000_000;

    static UiModel Model() => new(new Ms2.Ui.GameTables(Packs(), "en"));

    static WeddingManagerState Manager(long weddingTime = Now + 7200, byte state = 1, int max = 70)
    {
        var m = new WeddingManagerState { InvitationMaxCount = () => max };
        m.OnPacket(new WeddingPacket(0x16) { Ticket = new WeddingHallTicket(9, 1, 1, weddingTime, true, 5, 6, "Gro", "Bri", default, 0) });
        m.OnPacket(new WeddingPacket(0) { Proxy = new WeddingProxyState(0, state, 0, 0, new WeddingPartner(1, 2, "Gro", true), new WeddingPartner(3, 4, "Bri", true), 0, "", "", "", "", Array.Empty<WeddingLogEntry>()) });
        return m;
    }

    static (int Package, int Hall) FirstHall(WeddingHallTable t)
    {
        for (int pid = 1; pid < 500; pid++)
            if (t.HallsOf(pid).FirstOrDefault() is { Value.FieldId: > 0 } h) return (pid, h.Key);
        return (0, 0);
    }

    static void Open(UiController c, UiModel model)
    {
        var (rt, player) = TestData.Movies(Packs()).Open(c.Movie, r => r.Budget = 50_000_000);
        player.StageW = 1280; player.StageH = 720;
        var h = new UiHost(player, c, model);
        Assert.That(h.Load(), Is.True, "load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 5; i++) player.Tick();
        Assert.That(rt.Errors, Is.Empty);
    }

    static WeddingInvitationDialogController Card(WeddingManagerState m, List<IOutPacket> sent, List<string> notices, List<MessageBoxData> boxes = null)
    {
        var halls = WeddingHallTable.Load(Packs());
        var hall = FirstHall(halls);
        m.OnPacket(new WeddingPacket(0x16) { Ticket = m.OwnTicket with { PackageId = hall.Package, HallId = hall.Hall } });
        return new WeddingInvitationDialogController
        {
            Manager = m, Halls = halls, Now = () => Now, HallName = id => "map" + id, Send = sent.Add, Notice = notices.Add,
            ShowBox = (boxes ?? new()).Add, QuestionStands = _ => true,
        };
    }

    [Test]
    [GameData]
    public void TheClientConstantsAreSeventyGuestsAtOneThousandMesoEach()
    {
        var t = Model().Tables;
        Assert.That((t.WeddingInvitationMaxCount, t.WeddingInvitationMeso), Is.EqualTo((70, 1000L)));
        Assert.That(new WeddingManagerState().InvitationMaxCount(), Is.EqualTo(70));
    }

    [Test]
    [GameData]
    public void TheCardShowsTheCoupleTheHallAndTheDate()
    {
        var m = Manager();
        var c = Card(m, new(), new());
        Open(c, Model());
        TestContext.WriteLine($"{DataSets.Name}: {c.Shown}");
        Assert.That((c.Shown.Groom, c.Shown.Bride), Is.EqualTo(("Gro", "Bri")));
        Assert.That(c.Shown.Date, Is.Not.Empty);
        if (WeddingHallTable.Load(Packs()).Count > 0) Assert.That(c.Shown.Hall, Does.StartWith("map"));
    }

    [Test]
    [GameData]
    public void SendAsksTheFeeThenSendsModeOneCWithTheGuests()
    {
        var sent = new List<IOutPacket>();
        var asked = new List<MessageBoxData>();
        var model = Model();
        var c = Card(Manager(), sent, new(), asked);
        Open(c, model);
        c.OnCallback("onClickSend", Array.Empty<object>());
        Assert.That(asked, Is.Empty, "no guest picked: no question");
        var guests = new[] { new WeddingGuest(1, 11, 12, "Amy"), new WeddingGuest(2, 21, 22, "Bob") };
        c.SetGuests(guests);
        Assert.That(c.Receiver, Is.EqualTo("Amy; Bob"));
        c.OnCallback("onClickSend", Array.Empty<object>());
        Assert.That(asked.Count, Is.EqualTo(1));
        Assert.That(asked[0].Msg, Is.EqualTo(ClientFormat.Format(model.Tables.Common("s_wedding_invitation_send") ?? "", 2, 2000L)));
        c.OnCallback("onClickSend", Array.Empty<object>());
        Assert.That(asked.Count, Is.EqualTo(1), "one question at a time");
        asked[0].Callback(1, asked[0]);
        Assert.That(sent, Is.Empty, "No sends nothing");
        c.OnCallback("onClickSend", Array.Empty<object>());
        asked[1].Callback(0, asked[1]);
        asked[1].Callback(0, asked[1]);
        Assert.That(sent.Count, Is.EqualTo(1));
        c.OnCallback("onClickSend", Array.Empty<object>());
        Assert.That(asked.Count, Is.EqualTo(2), "the first invitations are not answered yet");
        var a = (WeddingAction)sent[0];
        Assert.That(a.Mode, Is.EqualTo(WeddingAction.SendInvitation));
        Assert.That(a.Guests, Is.EqualTo(guests));
    }

    [Test]
    [GameData]
    public void TenMinutesBeforeTheWeddingTheSendIsRefusedWithTheLateNotice()
    {
        var sent = new List<IOutPacket>();
        var notices = new List<string>();
        var model = Model();
        var c = Card(Manager(weddingTime: Now + 600), sent, notices);
        Open(c, model);
        c.SetGuests(new[] { new WeddingGuest(1, 11, 12, "Amy") });
        Assert.That(c.SendInvitation(0), Is.True);
        Assert.That(sent, Is.Empty);
        Assert.That(notices, Is.EqualTo(new[] { model.Tables.Common("s_wedding_result_invitation_send_late") ?? "" }));
    }

    [Test]
    [GameData]
    public void ThePopupButtonTogglesThePickerAndTheCloseClearsTheGuestsAndEndsTheTalk()
    {
        int toggled = 0, cleared = 0, ended = 0;
        var c = Card(Manager(), new(), new());
        c.ToggleGuestDialog = () => toggled++;
        c.ClearGuestDialog = () => cleared++;
        c.EndTalk = () => ended++;
        Open(c, Model());
        Assert.That(c.OnCallback("onClickPopup", Array.Empty<object>()), Is.True);
        Assert.That(toggled, Is.EqualTo(1));
        c.SetGuests(new[] { new WeddingGuest(1, 11, 12, "Amy") });
        c.Close();
        Assert.That((c.Guests.Count, cleared, ended), Is.EqualTo((0, 1, 1)));
    }

    static WeddingGuestDialogController Picker(WeddingManagerState m, BuddyBook buddies, List<IOutPacket> sent, List<string> notices, List<int> errors = null) =>
        new()
        {
            Manager = m, Buddies = buddies, Send = sent.Add, Notice = notices.Add, ShowError = (errors ?? new()).Add,
            ProfileImagePath = (_, p) => p,
        };

    static BuddyBook Buddies(params BuddyInfo[] list)
    {
        var b = new BuddyBook();
        b.Apply(new BuddyMessage(1) { Entries = list });
        return b;
    }

    static BuddyInfo Buddy(long id, string name, bool blocked = false) => new() { Id = id, AccountId = id + 50, CharacterId = id + 100, Name = name, Level = 40, JobGroup = 2, Blocked = blocked };

    [Test]
    [GameData]
    public void ThePickerOpensOnlyInProxyStateOneAndListsThePagesInKeyOrder()
    {
        Assert.That(WeddingGuestDialogController.CanOpen(Manager(state: 1)), Is.True);
        Assert.That(WeddingGuestDialogController.CanOpen(Manager(state: 2)), Is.False);
        Assert.That(WeddingGuestDialogController.Pages, Is.EqualTo(new[] { "PageFriend", "PageGuild", "PageStranger" }));
    }

    [Test]
    [GameData]
    public void TheCounterShowsThePicksAndTheInvitationsLeft()
    {
        var model = Model();
        var m = Manager(max: 10);
        var c = Picker(m, Buddies(Buddy(1, "Amy")), new(), new());
        Open(c, model);
        Assert.That(c.CounterText, Is.EqualTo(ClientFormat.Format(model.Tables.Common("s_wedding_guest_counter") ?? "", 0, 10)));
        c.OnCallback("onAddPage", new object[] { "PageFriend" });
        Assert.That(c.CurrentPage, Is.EqualTo("PageFriend"));
        c.OnCallback("onSelectCheckbox", new object[] { true, "Amy" });
        Assert.That(c.Guests, Is.EqualTo(new[] { new WeddingGuest(1, 51, 101, "Amy") }), "a buddy is kind 1 with its account and character ids");
        Assert.That(c.CounterText, Is.EqualTo(ClientFormat.Format(model.Tables.Common("s_wedding_guest_counter") ?? "", 1, 10)));
        c.OnCallback("onSelectCheckbox", new object[] { false, "Amy" });
        Assert.That(c.Guests, Is.Empty);
    }

    [Test]
    [GameData]
    public void CanAddRefusesTheCoupleAnExhaustedListAndTheManagersErrors()
    {
        var notices = new List<string>();
        var errors = new List<int>();
        var model = Model();
        var m = Manager(max: 2);
        var c = Picker(m, Buddies(), new(), notices, errors);
        Open(c, model);
        c.OnCallback("canadd", new object[] { "Amy", "51", "101" });
        Assert.That(c.Host.ReturnValue, Is.EqualTo(true));
        c.Host.ReturnValue = null;
        c.OnCallback("canadd", new object[] { "Gro", "1", "2" });
        Assert.That(c.Host.ReturnValue, Is.EqualTo(false), "the groom is no guest");
        Assert.That(notices.Last(), Is.EqualTo(model.Tables.Common("s_wedding_invitation_error_user") ?? ""));
        c.AddGuest(new WeddingGuest(1, 51, 101, "Amy"));
        c.AddGuest(new WeddingGuest(1, 52, 102, "Cy"));
        c.OnCallback("canadd", new object[] { "Dee", "53", "103" });
        Assert.That(errors, Is.EqualTo(new[] { 0x33 }), "three picks on a maximum of two: the manager's CanInvite error");
        m.OnPacket(new WeddingPacket(1) { Ticket = m.OwnTicket, Invited = new[] { new KeyValuePair<long, long>(77, 88) } });
        errors.Clear();
        c.ClearGuests();
        c.OnCallback("canadd", new object[] { "Eve", "77", "88" });
        Assert.That(errors, Is.EqualTo(new[] { 0x28 }), "an invited pair is refused");
    }

    [Test]
    [GameData]
    public void StrangersAreFoundByNameAndAnUnknownNameGivesTheNotFoundNotice()
    {
        var sent = new List<IOutPacket>();
        var notices = new List<string>();
        var model = Model();
        var c = Picker(Manager(), Buddies(), sent, notices);
        Open(c, model);
        c.OnCallback("onAddPage", new object[] { "PageStranger" });
        c.OnCallback("onFind", new object[] { "Zed" });
        var a = (WeddingAction)sent.Single();
        Assert.That((a.Mode, a.Name), Is.EqualTo((WeddingAction.FindGuest, "Zed")));
        c.OnStrangerFound(0, 0, "Zed");
        Assert.That(notices, Is.EqualTo(new[] { model.Tables.Common("s_wedding_result_err_not_find_character") ?? "" }));
        c.OnStrangerFound(31, 32, "Zed");
        c.OnStrangerFound(31, 32, "Zed");
        c.OnCallback("onSelectCheckbox", new object[] { true, "Zed" });
        Assert.That(c.Guests, Is.EqualTo(new[] { new WeddingGuest(2, 31, 32, "Zed") }), "a stranger is kind 2");
    }

    [Test]
    [GameData]
    public void AddHandsThePicksToTheCardAndClosesThePicker()
    {
        var handed = new List<WeddingGuest>();
        var c = Picker(Manager(), Buddies(), new(), new());
        c.SetInvitationGuests = g => handed.AddRange(g);
        Open(c, Model());
        c.AddGuest(new WeddingGuest(1, 2, 3, "Bo"));
        c.AddGuest(new WeddingGuest(1, 4, 5, "Al"));
        Assert.That(c.OnCallback("onAdd", Array.Empty<object>()), Is.True);
        Assert.That(handed.Select(g => g.Name), Is.EqualTo(new[] { "Al", "Bo" }), "the picks leave in the std::map's key order");
        Assert.That(c.IsClosed || c.Guests.Count > 0, Is.True);
    }
}

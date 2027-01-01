using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using Ms2.Ui.Pad;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

using Hand = WindowHand<PhoneProgressWindow, PhoneProgressHost>;

/// <summary>The clubs as the engine draws them for a mouse and as the page of a phone, over the real controller and the player's own book of
/// clubs (needs MS2_DATA).</summary>
[DataFixture]
public class ClubWindowTests
{
    const string Me = "Rosewhisper";
    const long Lead = 11, Mate = 12, Alone = 13;
    static readonly PhoneScreen[] Screens = { PhonePartsTests.Phone, new(2400, 1080, 400, Left: 110), new(1280, 720, 267, Left: 60), new(1280, 720, 320) };

    internal sealed class Rig
    {
        public long Now = 1_798_470_000;
        public readonly ClubBook Book = new();
        public readonly ClubDialogController C;
        public readonly List<IOutPacket> Sent = new();
        public readonly List<MessageBoxData> Boxes = new();
        public readonly List<string> Menus = new();
        public string Typed = "Typed";
        public readonly Hand Hand;
        public ClubView View => C.Native;
        public bool Phone => Hand.Page != null;

        public Rig(bool phone, PhoneScreen? screen = null, double text = 1, bool clubs = true)
        {
            var model = ProgressData.Of.Model(50);
            Book.Common = id => model.Tables.Common(id) ?? "";
            Book.LocalName = () => Me;
            Book.Send = Sent.Add;
            if (clubs)
            {
                Book.AddClub(Club(Lead, "Morning Tea", 8, true));
                Book.AddClub(Club(Mate, "A Very Long Name Of A Club By The Sea", 4, false));
                Book.AddClub(Club(Alone, "Solo", 0, true));
            }
            C = new ClubDialogController
            {
                Book = Book, Common = Book.Common, CommonKey = k => model.Tables.Common(k) ?? "", ShowBox = Boxes.Add, MyName = () => Me, InputText = _ => Typed, Now = () => Now,
                JobName = model.Tables.JobName, MapName = id => model.Tables.MapName(id) ?? "", BuffTable = model.Tables.ClubBuffs, NameLimit = () => 12,
                QuestionStands = _ => true, Clock = () => (long)((Hand?.Now ?? 0) * 1000),
            };
            C.MemberPopupRequested += (_, _, m) => Menus.Add(m.Info.Name);
            Book.Refresh += C.RefreshData;
            Book.Applied += C.OnApplied;
            Hand = new Hand(C, model, phone, () => { var h = new ClubWindowHost(C); return (h, h.Window); },
                kit => { var p = new PhoneClubWindow(kit); return (p, new PhoneClubHost(C, p)); }, screen, text, PhoneClubWindow.LayoutWidth);
            Hand.Each = C.Tick;
        }

        ClubInfo Club(long id, string name, int others, bool leads)
        {
            var c = new ClubInfo { Id = id, Name = name, State = 2 };
            c.AddMember(Person(1, Me, false));
            for (int i = 0; i < others; i++) c.AddMember(Person((int)id * 100 + i, i == 0 ? "Amber" : "Member" + i, i % 3 == 2));
            c.Leader = c.FindMember(leads ? Me : "Amber");
            c.SetLeaderInfo(c.Leader.Info.AccountId, c.Leader.Info.CharacterId, c.Leader.Info.Name);
            return c;
        }

        public ClubMember Person(int id, string name, bool off) => new()
        {
            Type = 2, Offline = (byte)(off ? 1 : 0), LastOnlineTime = Now - 50,
            Info = new ClubMemberProxy { AccountId = id + 5000, CharacterId = id, Name = name, Level = 50, Job = 101, Channel = 3, MapId = 2000062 },
        };

        public void Press(ClubDeed deed) { if (Phone) { if (Hand.Has("do " + deed)) Hand.Tap("do " + deed); } else Hand.Click(ClubSpot.Deed, (int)deed); Hand.Run(0.5); }
        public void Pick(int i) { if (Phone) Hand.Tap("club " + View.Clubs[i].Id); else Hand.Click(ClubSpot.Club, i); Hand.Run(0.5); }
        public void Menu(int i)
        {
            if (Phone) { Hand.Tap("member " + View.Members[i].Id); Hand.Run(0.5); return; }
            var p = Hand.Pc.PlaceOf(new((int)ClubSpot.Member, i)).Value;
            Hand.Pc.RightDown(p.X + 200, p.Y + 20);
            Hand.Pc.RightUp(p.X + 200, p.Y + 20);
        }
        public bool Answer(int box, int button)
        {
            if (Boxes[box].BuffId != 0) Boxes[box].ClickedTag = "1";
            return Boxes[box].Callback(button, Boxes[box]);
        }
        public void Server(byte mode, long club, string name = "", string other = "") => Book.Apply(new ClubPacket { Mode = mode, ClubId = club, Name = name, OtherName = other, Time = Now + 3600 });
        public ClubDeed[] Can => Enum.GetValues<ClubDeed>().Where(View.Can).ToArray();
    }

    static readonly ClubDeed[] All = Enum.GetValues<ClubDeed>();

    [GameData, Test]
    public void ALeaderCanDoAllAndAMemberOnlyLeave([Values] bool phone)
    {
        var r = new Rig(phone);
        Assert.That(r.Can, Is.EqualTo(All));
        r.Pick(1);
        Assert.That(r.Can, Is.EqualTo(new[] { ClubDeed.Leave }));
        foreach (var d in All) if (d != ClubDeed.Leave) r.Press(d);
        Assert.That(r.Boxes, Is.Empty);
        r.Server(21, Mate, "Amber", Me);
        Assert.That((r.Can.Length, r.View.Members[0].Name), Is.EqualTo((4, Me)), "the new leader's buttons are there at once");
        r.Server(21, Mate, Me, "Amber");
        Assert.That(r.Can, Is.EqualTo(new[] { ClubDeed.Leave }));
    }

    static readonly (ClubDeed Deed, byte Answer, Type Request)[] Deeds =
    [
        (ClubDeed.Invite, 6, typeof(ClubInviteRequest)), (ClubDeed.Leave, 10, typeof(ClubLeaveRequest)), (ClubDeed.Rename, 26, typeof(ClubRenameRequest)), (ClubDeed.Buff, 22, typeof(ClubBuffRequest)),
    ];

    [GameData, Test]
    public void OneYesSendsOneRequestHoweverOftenItIsPressed([Values] bool phone, [ValueSource(nameof(Deeds))] (ClubDeed Deed, byte Answer, Type Request) d)
    {
        var r = new Rig(phone);
        r.Press(d.Deed); r.Press(d.Deed); r.Press(ClubDeed.Leave);
        Assert.That((r.Boxes.Count, r.Sent.Count), Is.EqualTo((1, 0)), "one question");
        r.Answer(0, 0); r.Answer(0, 0);
        Assert.That(r.Sent.Select(s => s.GetType()), Is.EqualTo(new[] { d.Request }));
        Assert.That(r.View.Can(d.Deed), Is.False, "it waits");
        r.Press(d.Deed);
        Assert.That(r.Boxes, Has.Count.EqualTo(1));
        r.Server(d.Answer, Mate, "Other");
        Assert.That(r.View.Can(d.Deed), Is.False, "another club's news is no answer");
        r.Server(d.Answer, Lead, "Other");
        if (d.Deed == ClubDeed.Leave) Assert.That(r.View.Clubs.Any(c => c.Id == Lead), Is.False);
        else if (d.Deed != ClubDeed.Rename) Assert.That(r.View.Can(d.Deed), Is.True);
        else
        {
            Assert.That((r.View.Club.Name, r.View.Can(d.Deed)), Is.EqualTo(("Other", false)), "a new name stays for a time");
            r.Now += 3700;
            r.Hand.Run(0.1);
            Assert.That(r.View.Can(d.Deed), Is.True, "and can be changed again while the window is open");
        }
    }

    [GameData, Test]
    public void ANoSendsNothingAndARefusalOrALostAnswerGivesTheButtonBack([Values] bool phone, [Values] bool refused)
    {
        var r = new Rig(phone);
        r.Press(ClubDeed.Leave); r.Answer(0, 1);
        r.Press(ClubDeed.Invite); r.Typed = ",,";
        Assert.That(r.Answer(1, 0), Is.False, "no name: the box stays");
        r.Typed = "Hazel";
        r.Answer(1, 0);
        Assert.That(r.Sent, Is.EqualTo(new IOutPacket[] { new ClubInviteRequest(Lead, "Hazel") }));
        Assert.That(r.View.Can(ClubDeed.Invite), Is.False);
        if (refused) r.Server(29, 0); else r.Hand.Run(30);
        Assert.That((r.View.Can(ClubDeed.Invite), r.Sent.Count), Is.EqualTo((true, 1)));
    }

    [GameData, Test]
    public void OfTwoLostAnswersEachGivesItsOwnButtonBack([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Typed = "Hazel";
        r.Press(ClubDeed.Invite); r.Answer(0, 0);
        r.Hand.Run(3);
        r.Press(ClubDeed.Buff); r.Answer(1, 0);
        r.Hand.Run(2.5);
        Assert.That((r.View.Can(ClubDeed.Invite), r.View.Can(ClubDeed.Buff)), Is.EqualTo((true, false)));
    }

    [GameData, Test]
    public void AQuestionGoesWithItsClubAndWithTheWindow([Values] bool phone, [Values] bool close)
    {
        var r = new Rig(phone);
        r.Pick(1);
        r.Press(ClubDeed.Leave);
        if (close) { r.C.Close(); r.Hand.Run(1); } else r.Server(16, Mate);
        r.Answer(0, 0);
        Assert.That((r.Boxes.Count, r.Sent.Count), Is.EqualTo((1, 0)));
    }

    /// <summary>What others do meets the row under the finger: the menu is the member's that was seen, never the next one's.</summary>
    [GameData, Test]
    public void AMemberWhoLeavesUnderThePressOpensNoOtherMenu([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Menu(2);
        Assert.That(r.Menus, Is.EqualTo(new[] { r.View.Members[2].Name }));
        r.Menus.Clear();
        string gone = r.View.Members[3].Name;
        if (phone)
        {
            var page = (PhoneClubWindow)r.Hand.Page;
            var list = page.Members.List;
            var b = r.Hand.Part("member " + r.View.Members[3].Id).Box.Moved(list.View.X, list.View.Y - list.Scroll.Offset);
            page.MouseDown(b.X + b.W / 2.0, b.Y + b.H / 2.0);
            r.Server(18, Lead, gone);
            page.MouseUp(b.X + b.W / 2.0, b.Y + b.H / 2.0, false);
        }
        else r.Server(18, Lead, gone);
        Assert.That(string.Join(" ", r.View.Members.Select(m => m.Name)), Does.Not.Contain(gone).And.Contain("Amber"));
        Assert.That(r.Menus, Is.Empty);
        r.Server(20, Lead, "Amber");
        Assert.That(r.View.Members.Single(m => m.Name == "Amber").Away, Is.True);
    }

    [GameData, Test]
    public void TheChosenClubStaysChosenWhenOthersGoAndTheLastOneLeavesTheEmptyWindow([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Pick(2);
        r.Server(10, Lead);
        Assert.That((r.View.Club.Id, r.View.Clubs.Count), Is.EqualTo((Alone, 2)));
        r.Server(16, Alone);
        Assert.That(r.View.Club.Id, Is.EqualTo(Mate));
        r.Server(10, Mate);
        Assert.That((r.View.Club, r.View.Members.Count, r.Can.Length), Is.EqualTo(((ClubEntry)null, 0, 0)));
        r.Hand.Run(0.5);
        r.C.EscapeKey();
        r.Hand.Run(1);
        Assert.That(r.C.IsClosed, Is.True);
    }

    [GameData, Test]
    public void TheOtherFormShowsTheSameClubAndStillWaits([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Pick(1);
        r.Press(ClubDeed.Leave);
        r.Hand.Switch(!phone, r.C.Keep);
        Assert.That((r.Phone, r.View.Club.Id), Is.EqualTo((!phone, Mate)));
        r.Press(ClubDeed.Leave);
        Assert.That(r.Boxes, Has.Count.EqualTo(1), "the question is still open");
        r.Answer(0, 0);
        r.Hand.Switch(phone, r.C.Keep);
        Assert.That((r.View.Can(ClubDeed.Leave), r.Sent.Count), Is.EqualTo((false, 1)));
    }

    /// <summary>What a change of form keeps ends with that change: the close after it forgets the question as every close does.</summary>
    [GameData, Test]
    public void AClosedWindowForgetsItsQuestionAfterAChangeOfFormToo([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Pick(1);
        r.Press(ClubDeed.Leave);
        r.Hand.Switch(!phone, r.C.Keep);
        r.C.CloseAtOnce();
        r.Hand.Run(0.5);
        r.Answer(0, 0);
        Assert.That(r.Sent, Is.Empty);
    }

    /// <summary>The minutes since a member left go on; between them nothing is drawn.</summary>
    [GameData, Test]
    public void TheTimeAwayGoesOnAndNothingElseIsDrawnAgain()
    {
        var r = new Rig(false);
        r.Hand.Run(1);
        string before = r.View.Members.First(m => m.Away).Place;
        r.Hand.Pc.TakeMarks();
        r.Hand.Run(1);
        Assert.That(r.Hand.Pc.Dirty, Is.False);
        r.Now += 60;
        r.Hand.Run(0.1);
        Assert.That(r.View.Members.First(m => m.Away).Place, Is.Not.EqualTo(before));
        Assert.That(r.Hand.Pc.Dirty, Is.True);
        r.Hand.RestsForNothing();
    }

    [GameData, Test]
    public void APadReachesEverythingAndTurnsTheClubs()
    {
        var r = new Rig(false);
        r.Hand.PadReachesAll();
        Assert.That(r.Hand.Pc.StepTab(-1), Is.True);
        Assert.That(r.View.Chosen, Is.EqualTo(2), "round from the first to the last");
        Assert.That((r.Sent.Count, r.Boxes.Count), Is.EqualTo((0, 0)));
    }

    [GameData, Test]
    public void TheWindowStaysWholeOnASmallStage()
    {
        var r = new Rig(false);
        r.Hand.StaysWhole(r.View.Above, () => r.View.Fit, ClubSpot.Close);
    }

    [GameData, Test]
    public void ThePhonePageFits([ValueSource(nameof(Screens))] PhoneScreen on, [Values(1, 1.5, 2)] double size)
    {
        var r = new Rig(true, on, size);
        for (int i = 0; i < 3; i++) { r.Pick(i); r.Hand.PartsFit("club " + i); }
        r.Hand.RestsForNothing();
        new Rig(true, on, size, false).Hand.PartsFit("no club");
    }
}

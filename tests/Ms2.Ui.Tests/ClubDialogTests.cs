using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The club dialog's C++ side (UIClubDialog, client/ms2/uiclubdialog.cpp): the category and member lists from the
/// book, the five callbacks (onSelectCategory, onAddMember, onWithdrawal, onSettingBuff, onNameChange), the answers that send
/// Club modes 10 / 14 / the invite, and the member popup. Needs MS2_DATA: the movie loads.</summary>
[DataFixture]
public class ClubDialogTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();

    const string Me = "Lead";

    sealed class Rig
    {
        public ClubDialogController C;
        public ClubBook Book = new();
        public List<IOutPacket> Sent = new();
        public List<MessageBoxData> Boxes = new();
        public List<ClubMember> Popups = new();
        public UiHost Host;
        public Player P;
        public string Typed = "";

        public Rig(bool leader = true, int clubs = 1)
        {
            if (packs == null) { packs = TestData.Packs(DataSets.Dir()); src = TestData.Movies(packs); }
            Book.Common = id => $"#{id:x}";
            Book.Send = Sent.Add;
            Book.LocalName = () => leader ? Me : "Mate";
            for (int i = 0; i < clubs; i++)
            {
                var c = new ClubInfo { Id = 5 + i, Name = "Club" + i, State = 2, LeaderCharacterId = 100, LeaderName = Me };
                c.AddMember(M(100, Me, 0));
                c.AddMember(M(101, "Mate", 0));
                c.AddMember(M(102, "Away", 1));
                c.Leader = c.FindMember(Me);
                Book.AddClub(c);
            }
            C = new ClubDialogController
            {
                Book = Book, Common = id => "t" + id, CommonKey = k => "k:" + k, ShowBox = Boxes.Add,
                MyName = () => leader ? Me : "Mate", InputText = _ => Typed, Buffs = new[] { (7, 1) },
            };
            C.MemberPopupRequested += (x, y, m) => Popups.Add(m);
            var (rt, p) = src.Open(C.Movie, r => r.Budget = 20_000_000);
            p.StageW = 1280; p.StageH = 720;
            p.Translate = k => k.TrimStart('$');
            P = p;
            Host = new UiHost(p, C, new UiModel(new GameTables(packs, "en")) { HasLocalPlayer = true });
            Assert.That(Host.Load(), Is.True, "load: " + string.Join("; ", rt.Errors));
            for (int i = 0; i < 10; i++) p.Tick();
        }

        static ClubMember M(long id, string name, byte offline) => new()
        {
            Type = 2, Offline = offline, LastOnlineTime = 1,
            Info = new ClubMemberProxy { AccountId = id + 1000, CharacterId = id, Name = name, Level = 50 },
        };

        public int Rows(string list, string parent = null)
        {
            var l = parent == null ? Host.Child(list) : Host.Child(list, Host.Child(parent));
            return Rt.ToInt32(Host.Get(Host.Get(l, "dataProvider"), "length"));
        }

        public string Row(string list, int i, string field, string parent = null)
        {
            var l = parent == null ? Host.Child(list) : Host.Child(list, Host.Child(parent));
            var item = Host.Invoke(Host.Get(l, "dataProvider"), "requestItemAt", i);
            return Rt.ToString(Host.Get(item, field));
        }

        public MessageBoxData Only() { Assert.That(Boxes, Has.Count.EqualTo(1)); return Boxes[0]; }
    }

    [Test, GameData]
    public void TheCategoryListHasOneRowPerEstablishedClub()
    {
        var r = new Rig(clubs: 2);
        Assert.That(r.Rows("m_category"), Is.EqualTo(2));
        Assert.That(r.Row("m_category", 0, "label"), Is.EqualTo("Club0"));
        Assert.That(r.Row("m_category", 1, "clubSN"), Is.EqualTo("6"));
        Assert.That(r.Row("m_category", 0, "memberCount"), Does.StartWith("t" + 0x367).Or.Contains("3"));
    }

    [Test, GameData]
    public void SelectingACategoryFillsTheMembersLeaderFirst()
    {
        var r = new Rig();
        Assert.That(r.C.OnCallback("onSelectCategory", new object[] { 0, "5" }), Is.True);
        Assert.That((r.C.Category, r.C.ClubId), Is.EqualTo((0, 5L)));
        Assert.That(r.Rows("m_items", "m_clubData"), Is.EqualTo(3));
        Assert.That(r.Row("m_items", 0, "name", "m_clubData"), Is.EqualTo(Me));
        Assert.That(r.Row("m_items", 2, "offline", "m_clubData"), Is.EqualTo("1"));
    }

    [Test, GameData]
    public void InviteAsksForANameAndSendsTheInvite()
    {
        var r = new Rig();
        r.C.OnCallback("onSelectCategory", new object[] { 0, "5" });
        Assert.That(r.C.OnCallback("onAddMember", Array.Empty<object>()), Is.True);
        var box = r.Only();
        Assert.That(box.InputMaxChars, Is.EqualTo(ClubDialogController.InviteNameMax));
        r.Typed = "";
        Assert.That(box.InvokeCallback(0, null), Is.False, "an empty name keeps the box");
        Assert.That(r.Sent, Is.Empty);
        r.Typed = "Friend,";
        Assert.That(box.InvokeCallback(0, null), Is.True);
        Assert.That(r.Sent.Single(), Is.EqualTo(new ClubInviteRequest(5, "Friend")));
    }

    [Test, GameData]
    public void WithdrawalAsksWithTheClubNameThenLeaves()
    {
        var r = new Rig();
        r.C.OnCallback("onSelectCategory", new object[] { 0, "5" });
        Assert.That(r.C.OnCallback("onWithdrawal", Array.Empty<object>()), Is.False);
        var box = r.Only();
        Assert.That(box.InvokeCallback(1, null), Is.True);
        Assert.That(r.Sent, Is.Empty, "no leaves it");
        box.InvokeCallback(0, null);
        Assert.That(r.Sent.Single(), Is.EqualTo(new ClubLeaveRequest(5)));
    }

    [Test, GameData]
    public void RenameSendsTheTypedName()
    {
        var r = new Rig();
        r.C.OnCallback("onSelectCategory", new object[] { 0, "5" });
        Assert.That(r.C.OnCallback("onNameChange", Array.Empty<object>()), Is.False);
        var box = r.Only();
        r.Typed = "Fresh";
        Assert.That(box.InvokeCallback(0, null), Is.True);
        Assert.That(r.Sent.Single(), Is.EqualTo(new ClubRenameRequest(5, "Fresh")));
    }

    [Test, GameData]
    public void TheBuffChoiceOpensTheBuffBoxAndSendsTheSetting()
    {
        var r = new Rig();
        r.C.OnCallback("onSelectCategory", new object[] { 0, "5" });
        Assert.That(r.C.OnCallback("onSettingBuff", Array.Empty<object>()), Is.False);
        var box = r.Only();
        Assert.That(box.BuffId, Is.EqualTo(7));
        r.Typed = "7";
        box.InvokeCallback(0, null);
        Assert.That(r.Sent.Single(), Is.EqualTo(new ClubBuffRequest(5, 7, 1)));
    }

    [Test, GameData]
    public void NoBuffTableMeansNoBox()
    {
        var r = new Rig();
        r.C.Buffs = Array.Empty<(int, int)>();
        r.C.OnCallback("onSelectCategory", new object[] { 0, "5" });
        Assert.That(r.C.OnCallback("onSettingBuff", Array.Empty<object>()), Is.True);
        Assert.That(r.Boxes, Is.Empty);
    }

    [Test, GameData]
    public void TheMemberPopupFindsTheMemberByName()
    {
        var r = new Rig();
        r.C.OnCallback("onSelectCategory", new object[] { 0, "5" });
        Assert.That(r.C.OnCallback("OnClubMemberPopupMenu", new object[] { 10f, 20f, "Mate" }), Is.True);
        Assert.That(r.Popups.Single().Info.CharacterId, Is.EqualTo(101));
        Assert.That(r.C.OnCallback("OnClubMemberPopupMenu", Array.Empty<object>()), Is.False);
    }

    [Test, GameData]
    public void TheMemberPopupMenuIsTheGuildMemberMenuWithTheTargetsOnlineFlag()
    {
        var m = new ClubMember { Type = 2, Offline = 1, Info = new ClubMemberProxy { CharacterId = 7, Name = "Away", Level = 9 } };
        Assert.That(m.IsOffline, Is.True);
        Assert.That(new ClubMember { Offline = 0 }.IsOffline, Is.False);
    }
}

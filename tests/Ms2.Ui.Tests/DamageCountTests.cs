using Ms2.Net.Extended;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Extended;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The window beside an extended server's damage meters, with a mouse and for fingers: what it asks the server for, what it makes of
/// the answer, and how it changes the meters.</summary>
[DataFixture]
public class DamageCountTests
{
    const long Self = 8;

    sealed class Folder : ICharacterFolder
    {
        public readonly Dictionary<string, string> Files = new();
        public string Read(string file) => Files.GetValueOrDefault(file);
        public void Write(string file, string text) => Files[file] = text;
    }

    sealed class Rig
    {
        public long Now = 100_000;
        public readonly List<IOutPacket> Sent = new();
        public readonly SnapshotMeterBook Book;
        public readonly Folder Files = new();
        public readonly SnapshotMeterChoices Choices;
        public readonly PartyBook Party = new();
        public readonly DamageCountDialogController C;
        public readonly ProgressHand Hand;
        public readonly bool Phone;
        public DamageCountWindow Pc => (DamageCountWindow)Hand.Pc;
        public DamageCountView View => C.Native;

        public Rig(bool phone, MeterDialog dialog = MeterDialog.Party, long member = 0, int members = 3, PhoneScreen? screen = null, double text = 1)
        {
            Phone = phone;
            Book = new() { Clock = () => Now, Send = Sent.Add };
            Choices = new(Files);
            Members([.. Enumerable.Range(7, members).Select(static i => (long)i)]);
            C = new() { Book = Book, Choices = Choices, Party = Party, Self = static () => Self };
            C.Show(dialog, member);
            Hand = new(C, ProgressData.Of.Model(60), phone, () => { var h = new DamageCountWindowHost(C); return (h, h.Window); },
                kit => { var page = new PhoneDamageCountWindow(kit); C.Native = page.View; return (page, new PhoneProgressHost(C, page, () => { if (C.Native == page.View) C.Native = null; })); }, screen, text);
            Hand.Each = Tick;
            Tick();
        }

        public void Members(params long[] ids) => Party.Apply(new PartyInfo(false, 7, Self, ids.Select(static id => new PartyInfoMember(false,
            new PartyUser { CharacterId = id, Name = "Name" + id, Level = 20, Job = 10 })).ToArray(), false, 0), Self, true);

        public void Tick() { C.Tick(); Book.Tick(); }
        public void Later(long ms) { Now += ms; Tick(); Tick(); }

        /// <summary>What was asked for since the last time, which has to be one breakdown; another one goes out a moment later.</summary>
        public MeterQuestion Asked()
        {
            if (Sent.Count == 0) Now += SnapshotMeterBook.ChangeMs;
            Tick();
            Assert.That(Sent, Has.Count.EqualTo(1));
            var q = ((MeterBreakdownRequest)Sent[0]).Question;
            Sent.Clear();
            return q;
        }
        public void Answer(MeterQuestion q, long total = 1000, long perSecond = 100, params MeterSection[] sections)
        {
            if (sections.Length == 0) sections = MeterBreakdown.SectionsOf(q.View) == 1 ? [S(total)] : [S(total), S(0)];
            Assert.That(Book.Read(SnapshotMeterFixture.WriteAnswer(q, 65_000, total, perSecond, sections)), Is.True);
            Tick();
        }
        /// <summary>What was asked for, answered at once.</summary>
        public MeterQuestion Answered() { var q = Asked(); Answer(q); return q; }
        public void Fight(int ms)
        {
            Book.Read(SnapshotMeterFixture.Write(C.Dialog, ms, false, 0, 0));
            Sent.RemoveAll(static p => p is MeterRequest);     // no meter is open here, and the server is told so
        }

        public void Page(bool columns) => Press(columns ? "columns" : "breakdown", DamageCountSpot.Page, columns ? 1 : 0);
        public void Member(int i) => Press("member " + i, DamageCountSpot.Member, i);
        public void Topic(int i) => Press("topic " + i, DamageCountSpot.Topic, i);
        public void Figure(SnapshotFigure f) => Press("figure " + (int)f, DamageCountSpot.Figure, (int)f);
        public void Press(string part, DamageCountSpot spot, int index = 0) { if (Phone) Hand.Tap(part); else Hand.Click(spot, index); }
        public string Columns => string.Join(" ", Choices.Of(C.Dialog).Columns);
    }

    static MeterPiece P(MeterSource source, int id, long amount) => new(source, id, amount);
    /// <summary>A section as the server makes it: what none of the pieces names is the rest.</summary>
    static MeterSection S(long total, params MeterPiece[] pieces) => new(total, pieces, total - pieces.Sum(static p => p.Amount));

    // ---- what it asks for

    [Test, GameData]
    public void ItOpensAtThePlayerAndAsksOnce([Values] bool phone)
    {
        var r = new Rig(phone);
        Assert.That(r.Asked(), Is.EqualTo(new MeterQuestion(MeterDialog.Party, Self, false, MeterTopic.Damage)));
        Assert.That((r.View.Waits, r.View.Lines.Count), Is.EqualTo((true, 0)));
        r.Hand.Run(1);
        Assert.That(r.Sent, Is.Empty, "it waits for the answer");
    }

    [Test, GameData]
    public void ItOpensAtTheMemberThatWasPressed([Values] bool phone)
    {
        var r = new Rig(phone, member: 9);
        Assert.That(r.Answered().CharacterId, Is.EqualTo(9));
        r.C.Show(MeterDialog.Party, 7);
        r.Later(0);
        Assert.That(r.Answered().CharacterId, Is.EqualTo(7), "another row of the meter while it is open");
        r.C.Show(MeterDialog.Solo, Self);
        Assert.That(r.Asked(), Is.EqualTo(new MeterQuestion(MeterDialog.Solo, Self, false, MeterTopic.Damage)));
        Assert.That(r.View.Members.Select(static m => m.Id), Is.EqualTo(new[] { Self }), "the player's own meter knows nobody else");
    }

    [Test, GameData]
    public void EachChoiceIsAnotherQuestion([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Answered();
        r.Member(0);
        Assert.That(r.Answered(), Is.EqualTo(new MeterQuestion(MeterDialog.Party, 7, false, MeterTopic.Damage)));
        for (int i = 1; i < DamageCountView.Topics.Count; i++)
        {
            r.Topic(i);
            Assert.That(r.Answered().View, Is.EqualTo(DamageCountView.Topics[i]));
        }
        r.Press("boss", DamageCountSpot.BossOnly);
        Assert.That(r.Answered().BossOnly, Is.True);
        Assert.That(r.Choices.Of(MeterDialog.Party).BossOnly, Is.True, "the meter shows it too");
        r.Page(true);
        r.Later(10_000);
        Assert.That(r.Sent, Is.Empty, "the columns ask for nothing");
        r.Page(false);
        r.Tick();
        Assert.That((r.Sent.Count, r.View.Lines.Count > 0), Is.EqualTo((0, true)), "back at the breakdown its answer is still there");
    }

    [Test, GameData]
    public void ItAsksAgainOnlyWhenTheFightGoesOnAndNoMoreThanOnceInThreeSeconds()
    {
        var r = new Rig(false);
        var q = r.Asked();
        r.Answer(q);
        r.Later(10_000);
        Assert.That(r.Sent, Is.Empty, "nothing happened since");
        r.Fight(66_000);
        r.Asked();
        r.Answer(q, 2000);
        r.Fight(67_000);
        r.Later(SnapshotMeterBook.AgainMs - 1);
        Assert.That(r.Sent, Is.Empty);
        r.Later(1);
        r.Asked();
        Assert.That(r.View.Lines, Is.Not.Empty, "the old lines stay until the new ones are there");
    }

    [Test, GameData]
    public void SilenceEndsTheWait([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Asked();
        r.Hand.Redraws("no answer came", () => r.Later(SnapshotMeterBook.AnswerMs));
        Assert.That(r.View.Waits, Is.False);
        Assert.That(r.View.NoneText, Does.Contain("meter_empty"));
    }

    [Test, GameData]
    public void AnAnswerToWhatIsNoLongerAskedChangesNothing()
    {
        var r = new Rig(false);
        var old = r.Asked();
        r.Topic(3);
        r.Tick();
        Assert.That(r.Sent, Is.Empty, "one question at a time");
        r.Answer(old);
        Assert.That((r.View.Lines.Count, r.View.Waits), Is.EqualTo((0, true)));
        Assert.That(r.Asked().View, Is.EqualTo(DamageCountView.Topics[3]));
    }

    [Test, GameData]
    public void ResetIsAskedForOnce([Values] bool phone)
    {
        var r = new Rig(phone, MeterDialog.Solo);
        r.Asked();
        r.Press("reset", DamageCountSpot.Reset);
        r.Press("reset", DamageCountSpot.Reset);
        Assert.That(r.Sent, Has.Count.EqualTo(1));
        Assert.That(r.Sent[0], Is.EqualTo(new MeterRequest(MeterRequest.Reset, MeterDialog.Solo)));
    }

    [Test, GameData]
    public void ClosedItAsksForNothing([Values] bool phone)
    {
        var r = new Rig(phone);
        var q = r.Asked();
        r.Answer(q);
        r.Hand.Close();
        r.Fight(70_000);
        r.Later(10_000);
        Assert.That(r.Sent, Is.Empty);
    }

    // ---- what it shows

    [Test, GameData]
    public void TheLinesAreSortedAndNamed([Values] bool phone)
    {
        var r = new Rig(phone);
        var t = r.Hand.Model.Tables;
        int skill = SnapshotSample.Skill(t), buff = SnapshotSample.Buff(t);
        var q = r.Asked();
        r.Hand.Redraws("the answer", () => r.Answer(q, 10_000, 153, S(10_000, P(MeterSource.Buff, buff, 2000), P(MeterSource.Skill, skill, 7000), P(MeterSource.KillHeal, 0, 500)), S(2000, P(MeterSource.Buff, 2_000_000_000, 2000))));
        Assert.That(r.View.Lines.Select(static l => (l.Head, l.Name, l.AmountText, l.RateText)), Is.EqualTo(new[]
        {
            (true, "s_dps_breakdown_own", "10,000", "100.00%"), (false, t.SkillName((uint)skill), "7,000", "70.00%"), (false, t.AdditionalDescription((uint)buff, 1, "name"), "2,000", "20.00%"),
            (false, "s_dps_breakdown_onkill", "500", "5.00%"), (false, "s_dps_breakdown_other", "500", "5.00%"),
            (true, "s_dps_breakdown_received", "2,000", "20.00%"), (false, "2000000000", "2,000", "20.00%"),
        }));
        Assert.That((r.View.TotalText, r.View.TimeText), Is.EqualTo(("10,000", SnapshotMeterFeed.Clock(65_000))));
        if (phone) Assert.That(r.Hand.Part("line 1").Texts.Select(static x => x.Text), Does.Contain("7,000"));
        else Assert.That(r.Pc.List.Count, Is.EqualTo(7));
    }

    [Test]
    public void EachSectionHasItsHead()
    {
        Assert.That(DamageCountView.Topics.Select(static t => (DamageCountView.HeadKey(t, 0)[16..], DamageCountView.HeadKey(t, 1)[16..])),
            Is.EqualTo(new[] { ("own", "received"), ("own", "given"), ("own", "received"), ("heal_self", "heal_other") }));
    }

    /// <summary>The largest numbers a packet can hold, and shares of nothing.</summary>
    [Test, GameData]
    public void AbsurdNumbersAreShown([Values] bool phone)
    {
        var r = new Rig(phone, text: 1.5);
        var q = r.Asked();
        r.Answer(q, long.MaxValue, long.MaxValue, S(long.MaxValue, P(MeterSource.Skill, int.MaxValue, long.MaxValue)), S(long.MaxValue, P(MeterSource.Pet, int.MaxValue, long.MaxValue)));
        Assert.That(r.View.Lines.Select(static l => l.Rate), Is.All.InRange(0, MeterSnapshot.Whole));
        if (phone) r.Hand.PartsFit("absurd");
        r.Later(10_000); r.Fight(70_000);
        r.Answer(r.Asked(), 0, 0, S(0, P(MeterSource.Pet, 0, 0)), S(0));
        Assert.That(r.View.Lines.Select(static l => l.Rate), Is.All.Zero);
    }

    /// <summary>Numbers the data does not know, as each kind of entry: their number is their name.</summary>
    [Test, GameData]
    public void WhatTheDataDoesNotKnowIsShownByItsNumber([Values] bool phone, [Values(int.MinValue, -1, int.MaxValue)] int id)
    {
        var r = new Rig(phone);
        r.Answer(r.Asked(), 600, 60, S(600, P(MeterSource.Skill, id, 300), P(MeterSource.Buff, id, 200), P(MeterSource.Pet, id, 100)), S(0));
        string name = id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Assert.That(r.View.Lines.Skip(1).Select(static l => (l.Name, l.Icon)), Is.EqualTo(new[] { (name, ""), (name, ""), (name, "") }));
        r.Later(10_000); r.Fight(70_000);
        r.Answer(r.Asked(), 5, 1, S(5, P(MeterSource.KillHeal, id, 5)), S(0));
        Assert.That(r.View.Lines[1].Name, Is.EqualTo("s_dps_breakdown_onkill"), "healing for kills has its name whatever its number is");
    }

    /// <summary>As many entries as a packet can hold in both sections, and then none.</summary>
    [Test, GameData]
    public void TheLongestBreakdownIsListedWholeAndAnEmptyOneSaysSo([Values] bool phone)
    {
        var r = new Rig(phone);
        MeterPiece[] many = [.. Enumerable.Range(1, 255).Select(static i => P(MeterSource.Skill, -i, i))];
        long sum = many.Sum(static p => p.Amount);
        r.Answer(r.Asked(), sum, 100, S(sum, many), S(sum, many));
        Assert.That(r.View.Lines, Has.Count.EqualTo(2 * 256));
        Assert.That((r.View.Lines[1].Name, r.View.Lines[^1].Name), Is.EqualTo(("-255", "-1")));
        if (phone) r.Hand.PartsFit("many");
        r.Later(10_000); r.Fight(1000);
        r.Answer(r.Asked(), 0, 0, S(0), S(0));
        Assert.That((r.View.Lines.Count, r.View.Waits), Is.EqualTo((0, false)));
        Assert.That(r.View.NoneText, Is.EqualTo(r.View.Say(DamageCountView.EmptyLabel)));
        if (phone) r.Hand.PartsFit("none");
    }

    [Test, GameData]
    public void AMemberWhoLeavesTakesTheBreakdownAlong([Values] bool phone)
    {
        var r = new Rig(phone, member: 9);
        r.Answered();
        r.Hand.Redraws("a member left", () => { r.Members(7, 8); r.Tick(); });
        Assert.That((r.View.Members.Count, r.View.Member, r.View.Lines.Count), Is.EqualTo((2, 7L, 0)));
        r.Tick();
        Assert.That(r.Asked().CharacterId, Is.EqualTo(7));
        r.Members(7, 8, 10);
        r.Tick();
        Assert.That((r.View.Members.Count, r.View.Member), Is.EqualTo((3, 7L)), "somebody new does not take the page away");
    }

    [Test, GameData]
    public void TheNamesFollowStreamerModeWhileItIsOpen([Values] bool phone)
    {
        bool on = false;
        var r = new Rig(phone, member: 9);
        r.C.Host.Model.StreamerMode = () => on;
        r.Answered();
        int lines = r.View.Lines.Count;
        string Names() => string.Join(" ", r.View.Members.Select(static m => m.Name));
        Assert.That(Names(), Is.EqualTo("Name7 Name8 Name9"));
        on = true;
        r.Hand.Redraws("streamer mode on", r.C.OnStreamerModeChanged);
        Assert.That(Names(), Does.Not.Contain("Name"));
        Assert.That((r.View.Member, r.View.Lines.Count), Is.EqualTo((9L, lines)), "it stays at the same member's breakdown");
        on = false;
        r.Hand.Redraws("streamer mode off", r.C.OnStreamerModeChanged);
        Assert.That(Names(), Is.EqualTo("Name7 Name8 Name9"));
        r.Later(100);
        Assert.That(r.Sent, Is.Empty, "nothing is asked for again");
    }

    // ---- the columns and the colour

    [Test, GameData]
    public void TheColumnsAreSwitchedAndPutInOrder([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Page(true);
        r.Figure(SnapshotFigure.CritRate); r.Figure(SnapshotFigure.Taken); r.Figure(SnapshotFigure.Kills);
        Assert.That(r.Columns, Is.EqualTo("CritRate Taken Kills"));
        r.Tick();
        r.Press("up 2", DamageCountSpot.Left, 2);
        r.Tick();
        Assert.That(r.Columns, Is.EqualTo("CritRate Kills Taken"));
        r.Press("down 0", DamageCountSpot.Right, 0);
        r.Tick();
        Assert.That(r.Columns, Is.EqualTo("Kills CritRate Taken"));
        r.Press("up 0", DamageCountSpot.Left, 0);
        r.Press("down 2", DamageCountSpot.Right, 2);
        Assert.That(r.Columns, Is.EqualTo("Kills CritRate Taken"), "the ends go no further");
        r.Figure(SnapshotFigure.CritRate);
        r.Tick();
        r.Figure(SnapshotFigure.Healing); r.Figure(SnapshotFigure.Exp); r.Figure(SnapshotFigure.Meso);
        Assert.That(r.Columns, Is.EqualTo("Kills Taken Healing Exp"), "no more than four");
        Assert.That(new SnapshotMeterChoices(r.Files).Of(MeterDialog.Party).Columns, Is.EqualTo(r.Choices.Of(MeterDialog.Party).Columns), "kept");
        Assert.That(r.Choices.Of(MeterDialog.Solo).Columns, Is.Empty, "the other meter has its own");
    }

    [Test, GameData]
    public void TheColourIsPicked([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Page(true);
        r.Press("theme 1", DamageCountSpot.Theme, 1);
        Assert.That(new SnapshotMeterChoices(r.Files).Theme, Is.EqualTo(SnapshotTheme.Yellow));
        r.Tick();
        r.Press("theme 0", DamageCountSpot.Theme, 0);
        Assert.That(r.Choices.Theme, Is.EqualTo(SnapshotTheme.Dark));
    }

    /// <summary>The settings can be taken over from another installation while the window is open.</summary>
    [Test, GameData]
    public void SettingsReadAnewShowAtOnce([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Page(true);
        r.Figure(SnapshotFigure.Taken);
        r.Files.Files.Clear();
        r.Choices.Reload();
        r.Hand.Redraws("the choices", r.Tick);
        Assert.That(r.View.IsColumn(SnapshotFigure.Taken), Is.False);
    }

    // ---- the two forms

    [Test, GameData]
    public void TheOtherFormShowsTheSame()
    {
        var r = new Rig(false, member: 7);
        r.Answered();
        r.Hand.Switch(true);
        r.Tick();
        Assert.That(r.View.Members, Has.Count.EqualTo(3));
        Assert.That(r.View.Question, Is.Not.Null);
    }

    static readonly PhoneScreen[] screens = BoardHand.Screens;
    [Test, GameData]
    public void EveryPartOfThePhonesPageFits([Values(0, 1, 2)] int screen, [Values(1, 1.5)] double text)
    {
        var r = new Rig(true, members: DamageCountWindow.MostMembers, screen: screens[screen], text: text);
        r.Hand.PartsFit("waiting");
        r.Answer(r.Asked(), long.MaxValue / 2, 5, S(long.MaxValue / 2, [.. Enumerable.Range(1, 20).Select(static i => P(MeterSource.Skill, i, i))]), S(0));
        r.Hand.PartsFit("lines");
        r.Page(true);
        r.Hand.PartsFit("columns");
        foreach (var f in new[] { SnapshotFigure.CritRate, SnapshotFigure.Taken, SnapshotFigure.Kills, SnapshotFigure.Exp }) { r.Figure(f); r.Tick(); }
        r.Hand.PartsFit("four columns");
    }

    [Test, GameData]
    public void AGamepadReachesEverything([Values] bool columns)
    {
        var r = new Rig(false, members: 5);
        r.Answered();
        if (columns)
        {
            r.Page(true);
            r.Figure(SnapshotFigure.Taken); r.Figure(SnapshotFigure.Kills);
            r.Tick();
        }
        r.Hand.PadReachesAll();
    }

    [Test, GameData]
    public void ARestingWindowCostsNothing([Values] bool phone, [Values] bool columns)
    {
        var r = new Rig(phone);
        r.Answered();
        if (columns) r.Page(true);
        r.Hand.RestsForNothing();
        void Frames() { for (int i = 0; i < 100; i++) r.Tick(); }
        Frames();
        Assert.That(Alloc.Least(Frames), Is.Zero, "looking each frame whether anything changed");
    }
}

/// <summary>A skill and a buff the data names, for the breakdowns.</summary>
static class SnapshotSample
{
    public static int Skill(GameTables t) => Enumerable.Range(10000001, 400).Concat(Enumerable.Range(10100001, 400)).First(id => !string.IsNullOrEmpty(t.SkillName((uint)id)));
    public static int Buff(GameTables t) => Enumerable.Range(10000001, 400).Concat(Enumerable.Range(10100001, 900)).Concat(Enumerable.Range(1, 200000)).First(id => !string.IsNullOrEmpty(t.AdditionalDescription((uint)id, 1, "name")));
}

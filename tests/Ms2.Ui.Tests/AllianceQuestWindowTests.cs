using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Quest;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

using Hand = WindowHand<PhoneProgressWindow, PhoneProgressHost>;

/// <summary>The quests of an alliance as the engine draws them for a mouse and as the page of a phone, over the real controller, the game's
/// quests and its fame table (needs MS2_DATA).</summary>
[DataFixture]
public class AllianceQuestWindowTests
{
    static readonly PhoneScreen[] Screens = { PhonePartsTests.Phone, new(2400, 1080, 400, Left: 110), new(1280, 720, 267, Left: 60), new(1280, 720, 320) };
    static readonly PerDataSet<WorldMapQuestRig> rigs = new();

    internal sealed class Rig : IDisposable
    {
        public readonly WorldMapQuestRig R = WorldMapQuestRig.For(rigs, DataSets.Var);
        public readonly AllianceQuestDialogController C;
        public readonly List<IOutPacket> Sent = new();
        public readonly List<MessageBoxData> Boxes = new();
        public readonly List<string> Market = new();
        public readonly int Alliance;
        public int Shops, Tickets = 500;
        public readonly Hand Hand;
        public AllianceQuestView View => C.Native;
        public bool Phone => Hand.Page != null;

        public Rig(bool phone, PhoneScreen? screen = null, double text = 1, bool passed = true, bool fame = true)
        {
            R.Reset();
            var table = R.Names.Fame;
            // the alliance that has the most quests that are taken all at once
            Alliance = table.Defs.OrderByDescending(d => TogetherOf(d.Alliance).Count()).ThenByDescending(d => R.Table.QuestIdsByAlliance(d.Alliance).Count()).First().Alliance;
            var book = new FameBook();
            book.Apply(new UserEnvMessage.FameByAlliance(false, table.AllianceIds.ToDictionary(a => (ushort)a, a => fame ? table.GetGradePoint(a, table.GetMaxGrade(a)) : 0)));
            R.FameGradeOf = a => table.GetGradeByPoint(a, book.GetFamePoints(a));
            R.Lv = 99;
            R.DailyCountOf = R.WeeklyCountOf = _ => 1;      // else no quest that comes back can start
            if (passed && table.GetSeason(Alliance) is { RequireQuest: not 0 } s) R.Reward(s.RequireQuest);
            var model = new UiModel(R.Names) { HasLocalPlayer = true };
            model.Player.Level = 99;
            model.Features.Add(AllianceQuestDialogController.TicketFeature);
            C = new AllianceQuestDialogController
            {
                Quests = R.Table, State = R, Context = R, Rules = R.Rules, Fame = new FameTexts { Table = table, Book = book, CommonByKey = R.Names.Common },
                NpcKind = table.Defs.First(d => d.Alliance == Alliance).OfficerNpcKind, ItemCountByTag = _ => Tickets, Send = Sent.Add, ShowBox = Boxes.Add,
                Clock = () => (long)((Hand?.Now ?? 0) * 1000),
            };
            C.Question.Stands = _ => true;
            C.ToggleShop += () => Shops++;
            C.OpenMeretMarket += (_, item) => Market.Add(item);
            Hand = new Hand(C, model, phone, () => { var h = new AllianceQuestWindowHost(C); return (h, h.Window); },
                kit => { var p = new PhoneAllianceQuestWindow(kit); C.Native = p.View; return (p, new PhoneProgressHost(C, p, () => { if (C.Native == p.View) C.Native = null; })); },
                screen, text, PhoneAllianceQuestWindow.LayoutWidth);
            Hand.Each = C.Tick;
        }

        IEnumerable<QuestData> TogetherOf(int alliance) => R.Table.QuestIdsByAlliance(alliance).Select(q => R.Table.Quest((int)q)).Where(q => q is { Repeat: 2 or 3 } && q.Require.UnrequireGroup.Length == 0);

        public void Dispose() { R.Reset(); R.DailyCountOf = R.WeeklyCountOf = _ => 0; }

        public int RowOf(int id) { for (int i = 0; i < View.Rows.Count; i++) if (View.Rows[i].Id == id) return i; return -1; }
        public void Press(AllianceSpot s, int id = 0)
        {
            if (Phone)
            {
                string name = s switch { AllianceSpot.Accept => "take " + id, AllianceSpot.Ticket => "ticket " + id, AllianceSpot.TakeAll => "take all", AllianceSpot.EndAll => "end all", AllianceSpot.Shop => "shop", _ => "officer" };
                if (Hand.Has(name)) Hand.Tap(name);
            }
            else Hand.Click(s, id == 0 ? 0 : RowOf(id));
            Hand.Run(0.3);
        }
        public bool Answer(int box, int button) => Boxes[box].Callback(button, Boxes[box]);
        /// <summary>A quest at the head of the list, so that it shows without a turn.</summary>
        public int Free => View.Rows.First(static r => r.CanPress).Id;
    }

    [GameData, Test]
    public void EveryQuestIsARowAndTheHeadHasTheFame([Values] bool phone)
    {
        using var g = new Rig(phone);
        Assert.That(g.View.Rows.Select(r => r.Id), Is.EqualTo(g.C.ListQuests().Select(q => q.Id)));
        Assert.That(g.View.Rows, Is.Not.Empty);
        Assert.That(g.View.Title, Is.Not.Empty);
        Assert.That(g.View.Points, Is.Not.Empty);
        Assert.That(g.View.Rows.All(r => r.Name.Length > 0 && r.Grade is "Special" or "S" or "A" or "B" or "C" or "D"), Is.True);
        Assert.That(g.View.Lacks, Is.Empty);
    }

    /// <summary>Some missions carry colour marks in their words. The window reads them; a sign it would take for a mark and lose
    /// (a lone angle bracket or an ampersand) stands in no mission's words.</summary>
    [GameData, Test]
    public void TheWordsOfTheMissionsHoldOnlyColourMarks()
    {
        using var g = new Rig(false);
        var texts = g.R.Names.Fame.Defs.SelectMany(d => g.R.Table.QuestIdsByAlliance(d.Alliance)).Distinct().Select(q => g.R.Table.QuestDescFameUI((int)q)).ToList();
        Assert.That(texts.Count(t => t.Contains("<font")), Is.GreaterThan(0), "there are such missions");
        foreach (string t in texts)
            Assert.That(System.Text.RegularExpressions.Regex.Replace(t, "<font color=[\"'][^\"']*[\"']>|</font>|<br ?/?>", ""), Does.Not.Match("[<>&]"));
    }

    [Test]
    public void NothingBehindTheWindowTakesTheMouse()
    {
        var w = new AllianceQuestWindow(new AllianceQuestView());
        foreach (var (x, y) in new[] { (-300.0, 200.0), (200, -100), (w.Width + 300, 200), (200, w.Height + 100) })
            Assert.That(w.HitTest(x, y).Part, Is.EqualTo((int)AllianceSpot.Body), $"{x}, {y}");
    }

    [Test]
    public void TheDarkEdgesLieOnTheScreensEdges()
    {
        var v = new AllianceQuestView();
        v.SetStage(720);
        Assert.That(v.Beyond, Is.Zero);
        v.SetStage(1082);     // 1080 lines: a stage is a pixel larger on every side
        Assert.That(v.Beyond, Is.Zero, "where the original has them");
        v.SetStage(1440);
        Assert.That(v.Beyond, Is.EqualTo(180));
    }

    [GameData, Test]
    public void TheGroundAroundTheWindowIsNoPartOfItsSize()
    {
        using var g = new Rig(false);
        var e = (Ms2.Avm2.Flash.AsMovieClip)g.C.Host.Entity;
        var w = new AllianceQuestWindow(new AllianceQuestView());
        Assert.That(e.width, Is.EqualTo(w.Width * e.scaleX).Within(.06));
        Assert.That(e.height, Is.EqualTo(w.Height * e.scaleY).Within(.06));
    }

    [GameData, Test]
    public void AQuestIsAskedForOnceUntilTheServerAnswers([Values] bool phone)
    {
        using var g = new Rig(phone);
        int id = g.Free;
        g.Press(AllianceSpot.Accept, id);
        g.Press(AllianceSpot.Accept, id);
        Assert.That(g.Sent, Is.EqualTo(new[] { new NpcTalkAllianceQuestRequest(id, 0) }));
        Assert.That(g.View.Rows[g.RowOf(id)].Waits, Is.True);
        g.R.Reward(id);
        g.C.OnQuestUpdated(id);
        g.Hand.Run(0.1);
        int row = g.RowOf(id);
        if (g.R.Table.Quest(id).Repeat == 0) Assert.That(row, Is.EqualTo(-1), "a quest that comes once is gone when it was rewarded");
        else Assert.That(row < 0 || g.View.Rows[row] is { Covered: true, Waits: false }, Is.True, "another one says when it comes again");
        if (row >= 0) g.Press(AllianceSpot.Accept, id);
        Assert.That(g.Sent, Has.Count.EqualTo(1));
    }

    [GameData, Test]
    public void AnAnswerThatNeverComesFreesTheButton([Values] bool phone)
    {
        using var g = new Rig(phone);
        int id = g.Free;
        g.Press(AllianceSpot.Accept, id);
        g.Hand.Run(30);
        Assert.That(g.View.Rows[g.RowOf(id)].CanPress, Is.True);
        g.Press(AllianceSpot.Accept, id);
        Assert.That(g.Sent, Has.Count.EqualTo(2));
    }

    [GameData, Test]
    public void ARefusalFreesTheButtonAtOnce([Values] bool phone)
    {
        using var g = new Rig(phone);
        int id = g.Free;
        g.Press(AllianceSpot.Accept, id);
        Assert.That(g.View.Rows[g.RowOf(id)].Waits, Is.True);
        g.C.OnRefused();
        g.Hand.Run(0.1);
        Assert.That(g.View.Rows[g.RowOf(id)] is { Waits: false, CanPress: true }, Is.True);
        g.Press(AllianceSpot.Accept, id);
        Assert.That(g.Sent, Has.Count.EqualTo(2));
    }

    [GameData, Test]
    public void AllAskFirstAndOnlyOnce([Values] bool phone)
    {
        using var g = new Rig(phone);
        if (!g.View.CanTakeAll) Assert.Ignore("no quest here is taken with others");
        g.Press(AllianceSpot.TakeAll);
        g.Press(AllianceSpot.TakeAll);
        Assert.That(g.Boxes, Has.Count.EqualTo(1));
        Assert.That(g.Sent, Is.Empty);
        g.Answer(0, 1);
        Assert.That(g.Sent, Is.Empty, "a no");
        g.Press(AllianceSpot.TakeAll);
        g.Answer(1, 0);
        g.Answer(1, 0);
        g.Answer(0, 0);
        g.Hand.Run(0.1);
        Assert.That(g.Sent, Is.EqualTo(new IOutPacket[] { new QuestAllianceAcceptAllRequest() }));
        Assert.That(g.View.CanTakeAll, Is.False);
        g.Press(AllianceSpot.TakeAll);
        Assert.That(g.Boxes, Has.Count.EqualTo(2));
    }

    [GameData, Test]
    public void TheShopAndTheOfficerAnswer([Values] bool phone)
    {
        using var g = new Rig(phone);
        g.Press(AllianceSpot.Shop);
        Assert.That(g.Shops, Is.EqualTo(1));
        if (phone) return;      // an officer without a picture has no card there
        g.Press(AllianceSpot.Officer);
        Assert.That(g.Sent, Is.EqualTo(new IOutPacket[] { new NpcTalkAllianceRequest() }));
    }

    [GameData, Test]
    public void WhatThePlayerLacksStandsAlone([Values] bool phone)
    {
        using var g = new Rig(phone, passed: false);
        if (g.R.Names.Fame.GetSeason(g.Alliance) is not { RequireQuest: not 0 }) Assert.Ignore("this alliance asks for no quest first");
        Assert.That(g.View.Rows, Is.Empty);
        Assert.That(g.View.Lacks, Is.Not.Empty);
        Assert.That(g.View.CanTakeAll || g.View.CanEndAll, Is.False);
    }

    [GameData, Test]
    public void AClosedWindowForgetsItsQuestion()
    {
        using var g = new Rig(false);
        if (!g.View.CanTakeAll) Assert.Ignore("no quest here is taken with others");
        g.Press(AllianceSpot.TakeAll);
        g.C.CloseAtOnce();
        g.Hand.Run(0.5);
        g.Answer(0, 0);
        Assert.That(g.Sent, Has.None.InstanceOf<QuestAllianceAcceptAllRequest>());
    }

    /// <summary>What a change of form keeps ends with that change: the close after it forgets the question as every close does.</summary>
    [GameData, Test]
    public void AClosedWindowForgetsItsQuestionAfterAChangeOfFormToo([Values] bool phone)
    {
        using var g = new Rig(phone);
        if (!g.View.CanTakeAll) Assert.Ignore("no quest here is taken with others");
        g.Press(AllianceSpot.TakeAll);
        Assert.That(g.Boxes, Has.Count.EqualTo(1));
        g.Hand.Switch(!phone, g.C.Keep);
        g.C.CloseAtOnce();
        g.Hand.Run(0.5);
        g.Answer(0, 0);
        Assert.That(g.Sent, Has.None.InstanceOf<QuestAllianceAcceptAllRequest>());
    }

    [TestCase(37, 80)]
    [TestCase(40, 60)]
    public void TheWordsOfARowEndAboveItsButtonsAndKeepTheirMiddle(double y, double high)
    {
        var (top, room) = AllianceQuestWindow.TextRoom(y, high);
        Assert.That(top + room - 2, Is.LessThanOrEqualTo(AllianceQuestWindow.ButtonY - AllianceQuestWindow.AboveButton));
        Assert.That(top + room / 2, Is.EqualTo(y + high / 2).Within(1e-9));
        if (y + high - 2 <= AllianceQuestWindow.ButtonY - AllianceQuestWindow.AboveButton) Assert.That((top, room), Is.EqualTo((y, high)));
    }

    [GameData, Test]
    public void TheButtonsAtTheFootHaveLettersOfOneSize()
    {
        using var g = new Rig(true);
        int SizeOf(string name) => g.Hand.Page.Areas.SelectMany(static a => a.Parts).First(p => p.Name == name).Texts[0].Size;
        Assert.That(SizeOf("shop"), Is.EqualTo(SizeOf("take all")));
    }

    [GameData, Test]
    public void ThePageHoldsItsPartsOnEveryScreen([ValueSource(nameof(Screens))] PhoneScreen screen, [Values(1, 1.5, 2)] double text)
    {
        using var g = new Rig(true, screen, text);
        var first = g.View.Rows[0];
        Assert.That(g.Hand.Has((first.Covered ? "why " : "take ") + first.Id), Is.True);
        Assert.That(g.Hand.Has("shop") && g.Hand.Has("take all") && g.Hand.Has("end all"), Is.True);
        g.Hand.PartsFit("quests");
        g.Hand.RestsForNothing();
    }
}

using Ms2.Formats.Pack;
using Ms2.Net.Wire;
using Ms2.Net.Packets;
using Ms2.Swf;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.Skills;
using Ms2Godot.Tests;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>What holds for each of the windows of the field, team and guild battles and for the world champion's (needs MS2_DATA).</summary>
[DataFixture]
public class PvpWindowsTests
{
    public enum Shown { Ranking, Result, ResultOver, TeamScore, TeamResult, TeamResultOver, GuildResult, GuildGame, Guild, GuildWatches, Champion, ChampionDone }
    static readonly PhoneScreen[] Screens = { PhonePartsTests.Phone, new(2400, 1080, 400, Left: 110), new(1280, 720, 267, Left: 60), new(1280, 720, 320) };

    /// <summary>What a window asked for, and what it shows.</summary>
    sealed class Line
    {
        public readonly List<IOutPacket> Sent = new();
        public readonly List<MessageBoxData> Boxes = new();
        public int Toggled;
        public bool RoundFirst;
        public PvpRankingList List;
        public PvpTeamTables Teams;
        public PvpStock.Battlefield Battle;
        public UiController C;
    }

    static ProgressHand Open(Shown what, bool phone, PhoneScreen? on = null, double size = 1, Line line = null)
    {
        var hand = Made(what, phone, on, size, line ?? new());
        // in the game the scene looks for room for a card
        if (hand.Page is PhoneCardWindow { M: var m } card) card.Place(new PhoneRect(m.SafeLeft, m.SafeTop, m.SafeRight - m.SafeLeft, m.SafeBottom - m.SafeTop), [], 0);
        return hand;
    }

    static ProgressHand Made(Shown what, bool phone, PhoneScreen? on, double size, Line line)
    {
        var model = ProgressData.Of.Model(60);
        static void Let() { }
        ProgressHand Hand<TView>(UiController c, TView view, Func<(PlacedWindowHost, PlacedWindow)> pc, Func<PhoneKit, PhoneProgressWindow> page) where TView : WindowView
        {
            line.C = c;
            return new(c, model, phone, pc, kit => { var p = page(kit); return (p, new PhoneProgressHost(c, p, Let)); }, on, size);
        }
        switch (what)
        {
            case Shown.Ranking:
            {
                line.List = PvpStock.Ranking(14);
                var c = PvpStock.RankingOf(line.List);
                c.ShowResult = () => line.Toggled++;
                var view = new PvpRankingView();
                c.Native = view;
                return Hand(c, view, () => { var h = new PvpRankingWindowHost(c, view, Let); return (h, h.Window); }, kit => new PhonePvpRankingCard(kit, view));
            }
            case Shown.Result or Shown.ResultOver:
            {
                line.List = PvpStock.Ranking(14);
                var c = PvpStock.ResultOf(line.List, model, line.Sent.Add);
                var view = new PvpResultView();
                c.Native = view;
                var hand = Hand(c, view, () => { var h = new PvpResultWindowHost(c, view, Let); return (h, h.Window); }, kit => new PhonePvpResultWindow(kit, view));
                if (what == Shown.ResultOver) c.SetLastResult(line.List.RankOf(PvpStock.Me));
                return hand;
            }
            case Shown.TeamScore:
            {
                line.Teams = PvpStock.Teams(4);
                var c = PvpStock.ScoreOf(line.Teams);
                c.ToggleResult = () => line.Toggled++;
                var view = new PvpTeamScoreView();
                c.Native = view;
                return Hand(c, view, () => { var h = new PvpTeamScoreWindowHost(c, view, Let); return (h, h.Window); }, kit => new PhonePvpTeamScoreCard(kit, view));
            }
            case Shown.TeamResult or Shown.TeamResultOver:
            {
                line.Teams = PvpStock.Teams(8);
                var c = PvpStock.TeamResultOf(line.Teams, model, line.Sent.Add);
                var view = new PvpTeamResultView();
                c.Native = view;
                var hand = Hand(c, view, () => { var h = new PvpTeamResultWindowHost(c, view, Let); return (h, h.Window); }, kit => new PhonePvpTeamResultWindow(kit, view));
                if (what == Shown.TeamResultOver) c.SetResult(PvpTeamTables.RedTeam, 5);
                return hand;
            }
            case Shown.GuildResult or Shown.GuildGame:
            {
                var c = PvpStock.GuildResultOf(model, line.Sent.Add);
                if (what == Shown.GuildResult) c.SetGuildBattleResult(PvpStock.Battle(true, 5, "WWWWWWWWWWWW", "WWWWWWWWWWWW")); else c.SetVsGameResult(PvpStock.Game(120, 7));
                var view = new PvpGuildResultView();
                c.Native = view;
                return Hand(c, view, () => { var h = new PvpGuildResultWindowHost(c, view, Let); return (h, h.Window); }, kit => new PhonePvpGuildResultWindow(kit, view));
            }
            case Shown.Guild or Shown.GuildWatches:
            {
                var b = line.Battle = new() { Playing = what == Shown.Guild };
                var c = b.C;
                line.C = c;
                var view = new PvpGuildTeamView();
                if (line.RoundFirst) b.Round(2, 125, 3, 14);
                c.Native = view;
                if (!line.RoundFirst) b.Round(2, 125, 3, 14);
                return new(c, model, phone, () => { c.Native = view; var h = new PvpGuildTeamWindowHost(c, view, Let); return (h, h.Window); },
                    kit => { var p = new PhonePvpGuildTeamCard(kit, view); return (p, new PhonePvpGuildTeamHost(c, p)); }, on, size);
            }
            default:
            {
                var c = new WorldChampionRewardDialogController
                {
                    Model = model, Send = line.Sent.Add, LocalLevel = static () => 60, CurrentField = static () => 1, MapName = static id => "map" + id, ShowBox = line.Boxes.Add, QuestionStands = line.Boxes.Contains,
                };
                c.OnPacket(PvpStock.Season(model, 25, (byte)(what == Shown.Champion ? 4 : 26)));
                var view = new WorldChampionView();
                c.Native = view;
                return Hand(c, view, () => { var h = new WorldChampionWindowHost(c, view, Let); return (h, h.Window); }, kit => new PhoneWorldChampionWindow(kit, view));
            }
        }
    }

    [Test, GameData]
    public void ThePhonePageFits([Values] Shown what, [ValueSource(nameof(Screens))] PhoneScreen on, [Values(1, 1.5, 2)] double size)
    {
        var hand = Open(what, true, on, size);
        hand.Run(3);
        hand.PartsFit(what.ToString());
        Assert.That(hand.Says(), Is.Not.Empty);
        hand.Close();
    }

    /// <summary>The engine's window has none of the movie's functions: one that is asked for all the same is told as a warning each time.</summary>
    [Test, GameData]
    public void NothingOfTheMovieIsAskedFor([Values] Shown what, [Values] bool phone)
    {
        var hand = Open(what, phone);
        hand.Run(3);
        Assert.That(hand.Errors, Is.Empty);
        hand.Close();
    }

    /// <summary>The end of a battle on a phone's page: the reward's picture beside its line, and medals for the first three.</summary>
    [Test, GameData]
    public void ThePhoneShowsTheRewardAndTheMedals()
    {
        var hand = Open(Shown.ResultOver, true);
        hand.Run(1);
        Assert.That(hand.Part("reward icon").Icons, Has.Count.EqualTo(1));
        Assert.That(hand.Part("reward icon").Icons[0].Name, Is.Not.Empty);
        for (int i = 0; i < 4; i++)
            Assert.That(hand.Part("row " + i).Icons.Count(p => p.Name.Contains("m_rankMedal@")), Is.EqualTo(i < PvpResultView.Medals ? 1 : 0), "row " + i);
        hand.Close();
        var line = new Line();
        hand = Open(Shown.Result, true, line: line);
        ((PvPResultDialogController)line.C).SetLastResult(PvPResultDialogController.RewardRanks + 1);
        hand.Run(1);
        Assert.That(hand.Has("reward") || hand.Has("reward icon"), Is.False, "the eleventh gets nothing");
        Assert.That(hand.Part("row 0").Icons.Any(p => p.Name.Contains("m_rankMedal@")), Is.True, "the battle is over for the eleventh too");
        hand.Close();
        hand = Open(Shown.Result, true);
        hand.Run(1);
        Assert.That(hand.Part("row 0").Icons.Any(p => p.Name.Contains("m_rankMedal@")), Is.False, "the battle still runs");
        hand.Close();
    }

    /// <summary>The first points of a team are a dot in its bar's groove, which is there from the start.</summary>
    [Test, GameData]
    public void ATeamsPointsStandInTheirGroove()
    {
        var hand = Open(Shown.TeamScore, true);
        hand.Run(1);
        foreach (string name in new[] { "red share", "blue share" })
        {
            var p = hand.Part(name);
            Assert.That(p.Icons[0].Box, Is.EqualTo(p.Box), name);
            Assert.That(p.Icons, Has.Count.EqualTo(2), name);
            Assert.That(p.Icons[1].Box.X >= p.Box.X && p.Icons[1].Box.Right <= p.Box.Right, Is.True, name);
        }
        hand.Close();
    }

    /// <summary>Between two rounds a guild battle has no fighters: the card keeps no empty ground for them.</summary>
    [Test, GameData]
    public void TheGuildCardIsAsHighAsItsFighters([ValueSource(nameof(Screens))] PhoneScreen on, [Values(Shown.Guild, Shown.GuildWatches)] Shown what)
    {
        var line = new Line();
        var hand = Open(what, true, on, 1, line);
        hand.Run(1);
        var card = (PhonePvpGuildTeamCard)hand.Page;
        int full = card.Stands.H;
        line.Battle.Round(2, 0, 3, 14);
        hand.Run(1);
        int none = card.Stands.H;
        Assert.That(none, Is.LessThan(full));
        Assert.That(hand.Part("left guild").Box.Bottom, Is.InRange(card.Stands.Bottom - 4 * card.M.Gap, card.Stands.Bottom - card.M.Gap));
        line.Battle.Round(3, 120, 1, 1);
        hand.Run(1);
        Assert.That(card.Stands.H, Is.EqualTo(full));
        hand.Close();
    }

    /// <summary>The guild battle has nothing to press while the own character fights in it.</summary>
    [Test, GameData]
    public void APadReachesEverything([Values(Shown.Ranking, Shown.Result, Shown.ResultOver, Shown.TeamScore, Shown.TeamResult, Shown.TeamResultOver, Shown.GuildResult, Shown.GuildGame, Shown.GuildWatches, Shown.Champion, Shown.ChampionDone)] Shown what)
    {
        var hand = Open(what, false);
        hand.Run(3);
        hand.PadReachesAll();
        hand.Close();
    }

    /// <summary>The guild battle's clock and bars go on by themselves; everything else stands still until the server's word.</summary>
    [Test, GameData]
    public void ItRestsForNothing([Values(Shown.Ranking, Shown.Result, Shown.ResultOver, Shown.TeamScore, Shown.TeamResult, Shown.TeamResultOver, Shown.GuildResult, Shown.Champion, Shown.ChampionDone)] Shown what, [Values] bool phone)
    {
        var hand = Open(what, phone);
        hand.RestsForNothing();
        hand.Close();
    }

    static void Press(ProgressHand hand, Enum spot, string name)
    {
        if (hand.Page != null) hand.Tap(name); else hand.Click(spot);
        hand.Run(0.2);
    }

    // ---- the free for all

    [Test, GameData]
    public void TheRankingOpensTheWholeListOnceAPress([Values] bool phone)
    {
        var line = new Line();
        var hand = Open(Shown.Ranking, phone, line: line);
        hand.Run(1);
        Assert.That(line.Toggled, Is.Zero);
        Press(hand, PvpRankingSpot.Results, "results");
        Assert.That(line.Toggled, Is.EqualTo(1));
        hand.Close();
    }

    /// <summary>The fight's end is acknowledged once by the close; a close before it sends nothing.</summary>
    [Test, GameData]
    public void LeavingAResultTellsTheServerOnceAndOnlyAfterTheEnd([Values(Shown.Result, Shown.ResultOver, Shown.TeamResult, Shown.TeamResultOver, Shown.GuildResult)] Shown what, [Values] bool phone)
    {
        var line = new Line();
        var hand = Open(what, phone, line: line);
        hand.Run(1);
        Assert.That(line.Sent, Is.Empty);
        Enum spot = what switch { Shown.Result or Shown.ResultOver => PvpResultSpot.Leave, Shown.GuildResult => PvpGuildResultSpot.Leave, _ => PvpTeamResultSpot.Leave };
        Press(hand, spot, "leave");
        hand.Run(2);
        Assert.That(line.C.IsClosed, Is.True);
        IOutPacket[] told = what switch
        {
            Shown.ResultOver or Shown.GuildResult => [new PvpRequest(0x68)],
            Shown.TeamResultOver => [new PvpRequest(0x6e)],
            _ => [],
        };
        Assert.That(line.Sent, Is.EqualTo(told));
    }

    /// <summary>The original centres these two with parts that never show at their right, so they stand left of the middle; a small screen still holds them.</summary>
    [Test, GameData]
    public void TheTeamWindowsStandWhereTheOriginalHasThem([Values(Shown.TeamResult, Shown.Guild)] Shown what)
    {
        var hand = Open(what, false);
        double X() => hand.PcHost.Entity.x;
        int wide = what == Shown.TeamResult ? 1335 : 1196;      // as the original counts it
        foreach (int stage in new[] { 1920, 1921, 2560 })
        {
            hand.Stage(stage, 1080);
            Assert.That(X(), Is.EqualTo((stage - wide) / 2), $"a screen of {stage}");
        }
        hand.Stage(1180, 860);
        Assert.That(X(), Is.InRange(0, (1180 - hand.Pc.Width) / 2), "a small screen");
    }

    /// <summary>A result comes by itself over the buttons of the fight: the finger that still taps there neither closes it nor leaves the field.</summary>
    [Test, GameData]
    public void AFingerThatStillFightsDoesNotLeaveAResult([Values(Shown.ResultOver, Shown.TeamResultOver, Shown.GuildResult)] Shown what)
    {
        var line = new Line();
        var hand = Open(what, true, line: line);
        for (int i = 0; i < 4; i++) { hand.Tap("leave"); hand.Run(0.15); }
        Assert.That(line.C.IsClosed, Is.False, "the taps of the fight");
        Assert.That(line.Sent, Is.Empty);
        hand.Run(0.5);
        hand.Tap("leave");
        hand.Run(2);
        Assert.That(line.C.IsClosed, Is.True, "a tap on what is seen");
        Assert.That(line.Sent, Has.Count.EqualTo(1));
    }

    /// <summary>The battle ends while the finger is on "close": it does not leave the field with that, nor with a tap meant for it a moment later.</summary>
    [Test, GameData]
    public void ATapOnCloseIsNoneOnExit()
    {
        var line = new Line();
        var hand = Open(Shown.TeamResult, true, line: line);
        hand.Run(1);
        var button = hand.Page.Areas.SelectMany(a => a.Parts).First(p => p.Name == "leave").Box;
        var (x, y) = (button.X + button.W / 2.0, button.Y + button.H / 2.0);
        hand.Page.MouseDown(x, y);
        hand.Run(0.1);
        ((PvPTeamResultDialogController)line.C).SetResult(PvpTeamTables.RedTeam, 5);
        hand.Run(0.05);
        hand.Page.MouseUp(x, y, false);
        hand.Run(0.1);
        hand.Tap("leave");
        hand.Run(0.5);
        Assert.That(line.C.IsClosed, Is.False);
        Assert.That(line.Sent, Is.Empty);
        hand.Run(0.5);
        hand.Tap("leave");
        hand.Run(2);
        Assert.That(line.C.IsClosed, Is.True);
    }

    /// <summary>A hit that lifts the own row to the top is drawn at once, and no row comes or goes.</summary>
    [Test, GameData]
    public void TheListFollowsAHit()
    {
        var line = new Line();
        var hand = Open(Shown.Result, false, line: line);
        hand.Run(1);
        var rows = ((PvPResultDialogController)line.C).Native.Rows;
        int before = line.List.RankOf(PvpStock.Me);
        var (from, to) = PvpStock.Hit(line.List, PvpStock.Me, 500, 60, 3, 5_000_000);
        hand.Redraws("a hit", () => ((PvPResultDialogController)line.C).UpdateRows(from, to));
        Assert.That((before > 1, line.List.RankOf(PvpStock.Me)), Is.EqualTo((true, 1)));
        Assert.That(rows.Count, Is.EqualTo(line.List.Count));
        hand.Close();
    }

    /// <summary>Fifty fight and somebody is hit in every frame: what nobody sees change costs next to nothing, and nothing of it is kept.</summary>
    [Test, GameData]
    public void ABigFightCostsLittle([Values(Shown.Ranking, Shown.Result, Shown.TeamResult)] Shown what)
    {
        var line = new Line();
        var hand = Open(what, false, line: line);
        if (line.Teams != null) line.Teams.FieldPc = static id => ("Fighter" + id, 10, 0);
        for (int i = 0; i < 50; i++)
        {
            line.List?.SetScore(2000 + i, 1000 - i, 1, 1, 0);
            line.Teams?.AddOrUpdate(i % 2 == 0 ? PvpTeamTables.RedTeam : PvpTeamTables.BlueTeam, 2000 + i, 1, 1, 1);
        }
        void Again()
        {
            switch (line.C)
            {
                case PvPRankingDialogController c: c.Refresh(); break;
                case PvPResultDialogController c: c.UpdateRows(40, 40); break;
                case PvPTeamResultDialogController c: c.UpdateTeamMembers(); break;
            }
        }
        for (int i = 0; i < 200; i++) Again();
        hand.Run(0.5);
        long least = long.MaxValue;
        for (int run = 0; run < 5; run++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++) Again();
            least = Math.Min(least, (GC.GetAllocatedBytesForCurrentThread() - before) / 100);
        }
        int kept = line.C switch
        {
            PvPRankingDialogController c => c.MemberRows.Count,
            PvPResultDialogController c => c.SentRows.Count,
            PvPTeamResultDialogController c => c.SentRows.Count,
            _ => 0,
        };
        TestContext.Out.WriteLine($"{what}: {least} bytes a packet, {kept} rows kept");
        Assert.That(kept, Is.LessThanOrEqualTo(what == Shown.TeamResult ? line.Teams.Rows(PvpTeamTables.RedTeam).Count + line.Teams.Rows(PvpTeamTables.BlueTeam).Count : 3));
        Assert.That(least, Is.LessThanOrEqualTo(Math.Max(1, kept + 1) * 300));
        hand.Close();
    }

    /// <summary>A hit draws its row, not the window around it; a player who joins draws the whole, for the scroll bar may come.</summary>
    [Test, GameData]
    public void AHitDrawsItsRowOnly([Values(Shown.Result, Shown.TeamResult)] Shown what)
    {
        var line = new Line();
        var hand = Open(what, false, line: line);
        hand.Run(1);
        void Hit(long id, int kills)
        {
            if (what == Shown.Result)
            {
                var (from, to) = PvpStock.Hit(line.List, id, 68, kills, 3, 1_234_567);
                ((PvPResultDialogController)line.C).UpdateRows(from, to);
            }
            else
            {
                line.Teams.AddOrUpdate(PvpTeamTables.RedTeam, id, kills, 2, 1);
                ((PvPTeamResultDialogController)line.C).UpdateTeamMembers();
            }
        }
        hand.Pc.TakeMarks();
        Hit(PvpStock.Me, 77);
        var marks = hand.Pc.TakeMarks();
        Assert.That(marks, Is.Not.EqualTo(PlacedMarks.None));
        Assert.That(marks & PlacedMarks.Content, Is.EqualTo(PlacedMarks.None));
        if (line.Teams != null) line.Teams.FieldPc = static id => ("Fighter" + id, 10, 0);
        Hit(5000, 1);
        Assert.That(hand.Pc.TakeMarks() & PlacedMarks.Content, Is.EqualTo(PlacedMarks.Content));
        hand.Close();
    }

    /// <summary>A battle right behind another one: the players who fought only in the first do not stand under those of the second.</summary>
    [Test, GameData]
    public void TheNextBattleHasItsOwnPlayersOnly([Values(Shown.Result, Shown.TeamResult)] Shown what, [Values] bool phone)
    {
        var line = new Line();
        var hand = Open(what, phone, line: line);
        hand.Run(1);
        if (what == Shown.Result)
        {
            line.List.Clear();
            var (from, to) = line.List.SetScore(PvpStock.Me, 3, 1, 0, 0);
            var c = (PvPResultDialogController)line.C;
            c.UpdateRows(from, to);
            Assert.That(Enumerable.Range(0, c.Native.Rows.Count).Select(i => c.Native.Rows[i].Name), Is.EqualTo(new[] { "Player" }));
        }
        else
        {
            line.Teams.Clear();
            line.Teams.AddOrUpdate(PvpTeamTables.BlueTeam, PvpStock.Me, 3, 1, 0);
            var c = (PvPTeamResultDialogController)line.C;
            c.UpdateTeamMembers();
            Assert.That((c.Native.Rows(1).Count, c.Native.Rows(2).Count), Is.EqualTo((0, 1)));
        }
        hand.Run(0.5);
        hand.Close();
    }

    /// <summary>A leader leaves, or somebody joins in the middle: the rows that moved for it are drawn too, so nobody stands twice and nobody is missing.</summary>
    [Test, GameData]
    public void RowsThatMoveForAnotherAreDrawnToo([Values] bool phone, [Values("leaves", "leaves at the end", "joins")] string how)
    {
        var line = new Line();
        var hand = Open(Shown.Result, phone, line: line);
        hand.Run(1);
        var c = (PvPResultDialogController)line.C;
        var names = line.List.FieldPcName;
        long first = line.List.At(1).CharacterId;
        var d = new PvpFieldDialogs(new PvpManager(line.List)) { RankingDialog = static _ => null, ResultDialog = _ => c };
        if (how == "joins")
        {
            line.List.FieldPcName = id => id == 5000 ? "Newcomer" : names(id);
            var (from, to) = line.List.SetScore(5000, line.List.At(3).Score, 99, 0, 0);
            Assert.That((from, to), Is.EqualTo((0, 3)));
            d.OnRanking(new PvpRankRow(5000, 0, 99, 0, 0), from, to);
        }
        else
        {
            line.List.FieldPcName = id => id == first ? null : names(id);
            if (how == "leaves")
            {
                int last = line.List.Count;
                while (!line.List.At(last).Online) last--;
                var (from, to) = PvpStock.Hit(line.List, line.List.At(last).CharacterId, 1, 1, 9, 1);
                d.OnRanking(new PvpRankRow(0, 0, 0, 0, 0), from, to);
            }
            else
            {
                line.List.RefreshFirst();
                d.OnRanking(new PvpLastRank(3), 3, 3);
            }
        }
        string Of(string name, int score, bool offline) => name + " " + score + (offline ? " left" : "");
        Assert.That(Enumerable.Range(0, c.Native.Rows.Count).Select(i => Of(c.Native.Rows[i].Name, c.Native.Rows[i].Score, c.Native.Rows[i].Offline)),
            Is.EqualTo(Enumerable.Range(1, line.List.Count).Select(line.List.At).Select(r => Of(r.Name, r.Score, !r.Online))));
        hand.Close();
    }

    // ---- the team battle

    /// <summary>The next battle starts while the result of the last one is still open: its winner, its reward and its scores go.</summary>
    [Test, GameData]
    public void TheNextTeamBattleEndsTheLastResult([Values] bool phone)
    {
        var line = new Line();
        var hand = Open(Shown.TeamResultOver, phone, line: line);
        hand.Run(1);
        var c = (PvPTeamResultDialogController)line.C;
        Assert.That((c.Native.Over, c.Native.Reward.Length > 0), Is.EqualTo((true, true)));
        var score = PvpStock.ScoreOf(line.Teams);
        line.Teams.Clear();
        line.Teams.SetScores(0, 0);
        new PvpTeamDialogs { ResultDialog = _ => c, ScoreDialog = () => score }.OnTeam(new PvpTeamReset());
        Assert.That((c.Native.Over, c.Native.Reward, c.Native.RedScore, c.Native.BlueScore, c.Native.Rows(1).Count, c.Native.Rows(2).Count), Is.EqualTo((false, "", 0, 0, 0, 0)));
        hand.Run(0.5);
        hand.Close();
        Assert.That(line.Sent, Is.Empty);
    }

    /// <summary>Somebody whose window missed the start of the battle still reads the winner's line when the own team won.</summary>
    [Test, GameData]
    public void TheWinnersLineNeedsNoStart([Values] bool phone)
    {
        var line = new Line();
        var hand = Open(Shown.TeamResult, phone, line: line);
        var c = (PvPTeamResultDialogController)line.C;
        var heard = new List<string>();
        c.Sound = heard.Add;
        c.SetResult(PvpTeamTables.RedTeam, 5);
        Assert.That(heard, Is.EqualTo(new[] { PvPTeamResultDialogController.WinSound }));
        hand.Close();
    }

    [Test, GameData]
    public void TheTeamScoresAreDrawnAndTheirButtonTogglesTheResult([Values] bool phone)
    {
        var line = new Line();
        var hand = Open(Shown.TeamScore, phone, line: line);
        hand.Run(1);
        var c = (PvPTeamScoreDialogController)line.C;
        Assert.That((c.Native.Red, c.Native.Blue), Is.EqualTo((34, 128)));
        line.Teams.SetScores(9000, 12000);
        c.UpdateScore();
        Assert.That((c.Native.Red, c.Native.Blue), Is.EqualTo((9000, 12000)));
        Press(hand, PvpTeamScoreSpot.Result, "result");
        Assert.That(line.Toggled, Is.EqualTo(1));
        hand.Close();
    }

    [Test]
    public void ATeamsBarIsFullAtTenThousand()
        => Assert.That(new[] { -5, 0, 2500, 10_000, 99_999 }.Select(PvpTeamScoreView.ShareOf), Is.EqualTo(new[] { 0, 0, 0.25, 1, 1 }));

    (PvPTeamFlagGagueDialogController C, Func<uint, uint> Later) Gauge()
    {
        uint now = 1000;
        var c = new PvPTeamFlagGagueDialogController { NowMs = () => now };
        Host(c, NativePvpFlagGauge.NewHost);
        return (c, by => now += by);
    }
    static void Host(UiController c, Func<UiController, NativePartHost> made)
    {
        made(c);
        (c.PartHost.Player.StageW, c.PartHost.Player.StageH) = (1920, 1080);
        Assert.That(new UiHost(c.PartHost.Player, c, HudTests.Model()).Load(), Is.True);
    }

    /// <summary>The flag's gauge as the movie: a share, an arrow for the way it went, gone two seconds after the last word.</summary>
    [Test, GameData]
    public void TheFlagsGaugeShowsShareAndArrowAndGoes()
    {
        var (c, later) = Gauge();
        c.SetRedTeamGaugePercent(49);
        Assert.That((c.Shown, c.Bar.Percent, c.Bar.Arrow), Is.EqualTo((true, 50, PvPTeamFlagGagueDialogController.ArrowUp)));
        c.SetRedTeamGaugePercent(60);
        Assert.That((c.Bar.Percent, c.Bar.Arrow), Is.EqualTo((61, PvPTeamFlagGagueDialogController.ArrowUp)));
        c.SetRedTeamGaugePercent(0);
        Assert.That((c.Bar.Percent, c.Bar.Arrow), Is.EqualTo((NativePvpFlagGauge.First, PvPTeamFlagGagueDialogController.ArrowDown)));
        later(2000); c.Update();
        Assert.That(c.Shown, Is.True, "not past two seconds");
        later(1); c.Update();
        Assert.That(c.Shown, Is.False);
    }

    /// <summary>What stood in the gauge stands in its other form, and what was gone stays gone.</summary>
    [Test, GameData]
    public void TheFlagsGaugeStaysTheSameInItsOtherForm([Values] bool gone)
    {
        var (c, later) = Gauge();
        c.SetRedTeamGaugePercent(49);
        c.SetRedTeamGaugePercent(60);
        if (gone) { later(2001); c.Update(); }
        c.Keep();
        Host(c, NativePvpFlagGauge.NewHost);
        Assert.That(c.Shown, Is.EqualTo(!gone));
        if (!gone) Assert.That((c.Bar.Percent, c.Bar.Arrow), Is.EqualTo((61, PvPTeamFlagGagueDialogController.ArrowUp)));
    }

    [Test, GameData]
    public void ThePrizeBoxShowsBothSumsAndGoesWhereItIsDragged([Values] bool fixedPlace)
    {
        var c = new PrizeMoneyDialogController();
        c.SetPrizeMoney(1_234_567, 89_000);
        Host(c, NativePrizeMoney.NewHost);
        Assert.That((c.Panel.Total, c.Panel.PerWinner), Is.EqualTo(("1,234,567", "89,000")));
        Assert.That(c.IsDraggable, "its place is the player's");
        c.Panel.Fixed = fixedPlace;
        var p = c.PartHost.Player;
        double Left() => Convert.ToDouble(c.Host.Get(c.Host.Entity, "x"));
        double Top() => Convert.ToDouble(c.Host.Get(c.Host.Entity, "y"));
        p.Tick();
        double before = Left(), x = before + 100, y = Top() + 60;
        p.MouseMove(x, y); p.Tick(); p.MouseButton(true); p.Tick();
        p.MouseMove(x + 30, y + 15); p.Tick(); p.MouseMove(x + 60, y + 30); p.Tick(); p.MouseButton(false); p.Tick();
        Assert.That(Left() - before, Is.EqualTo(fixedPlace ? 0 : 60));
        p.MouseMove(x + 160, y + 30); p.Tick();
        Assert.That(Left() - before, Is.EqualTo(fixedPlace ? 0 : 60), "let go");
    }

    /// <summary>The button only closes the window while the battle runs; once it is over it leaves the field and says so.</summary>
    [Test, GameData]
    public void TheTeamResultsButtonSaysWhatItDoes([Values] bool phone)
    {
        var line = new Line();
        var hand = Open(Shown.TeamResult, phone, line: line);
        hand.Run(1);
        var c = (PvPTeamResultDialogController)line.C;
        Assert.That(c.Native.LeaveKey, Is.EqualTo("$s_common_close"));
        string Label() => string.Concat(hand.Part("leave").Texts.Select(static t => t.Text));
        string before = phone ? Label() : "";
        hand.Redraws("the end", () => c.SetResult(PvpTeamTables.BlueTeam, 3));
        Assert.That(c.Native.LeaveKey, Is.EqualTo("$s_common_exit"));
        if (phone) Assert.That(Label(), Is.Not.EqualTo(before));
        hand.Close();
    }

    // ---- the guild battle

    /// <summary>A beginner has the laurels in the guild battle already, and keeps the plain sign in the other lists.</summary>
    [Test]
    public void ABeginnersSignHasLaurelsInTheGuildBattleOnly()
    {
        Assert.That(PvpGuildJobs.Phone(10), Is.EqualTo(PvpGuildJobs.Phone(11)));
        Assert.That((PvpGuildJobs.Label(10), PvpGuildJobs.Label(100), PvpGuildJobs.Label(101)), Is.EqualTo(("_11", "_100", "_101")));
        Assert.That(PvpJobs.Phone(10), Is.Not.EqualTo(PvpJobs.Phone(11)));
    }

    [Test, GameData]
    public void AGuildResultGoesOnInItsOtherForm([Values] bool phone)
    {
        var line = new Line();
        var hand = Open(Shown.GuildResult, phone, line: line);
        hand.Run(1);
        var c = (PvPGuildTeamResultDialogController)line.C;
        var left = c.Native.Left;
        hand.Switch(!phone, c.Keep);
        hand.Run(1);
        Assert.That(line.Sent, Is.Empty, "the same open window");
        Assert.That(c.Native.Left, Is.EqualTo(left));
        hand.Close();
    }

    /// <summary>The winner's side alone has the winner's sign, a rating's words come without their markup, and a battle without a reward shows no item.</summary>
    [Test, GameData]
    public void AGuildResultTellsTheWinner()
    {
        var line = new Line();
        var hand = Open(Shown.GuildResult, true, line: line);
        var c = (PvPGuildTeamResultDialogController)line.C;
        hand.Run(1);
        Assert.That((c.Native.Left.Won, c.Native.Right.Won), Is.EqualTo((true, false)));
        Assert.That(hand.Says(), Does.Not.Contain("<").And.Not.Contain("{0}"));
        Assert.That((c.Native.HasItem, hand.Has("reward icon")), Is.EqualTo((true, true)));
        c.SetGuildBattleResult(PvpStock.Battle(false, 0));
        c.Show();
        hand.Run(1);
        Assert.That((c.Native.Left.Won, c.Native.Right.Won), Is.EqualTo((false, true)), "the own guild stands left");
        Assert.That((c.Native.Reward, hand.Has("reward icon")), Is.EqualTo(("", false)));
        hand.Close();
    }

    /// <summary>Opened before the server tells a round, the bar has the words the movie's own field has.</summary>
    [Test, GameData]
    public void ABarWithoutARoundSaysTheFirst()
    {
        using var packs = new PackSet(DataSets.Dir());
        var fields = SwfMovie.Parse(packs.Read("Resource/Gfx", packs.FindByFileName("Resource/Gfx", "uipvpguildteamdialog.gfx"))).Characters.Values.Select(c => c.Text?.InitialText).Where(t => t?.Contains("ROUND") == true).ToArray();
        Assert.That(fields, Has.Length.EqualTo(1));
        Assert.That(new PvpGuildTeamView().Round, Is.Not.Empty);
        Assert.That(fields[0], Does.Contain(new PvpGuildTeamView().Round));
    }

    static PvpGuildTeamView Hud(Line line) => ((PvPGuildTeamDialogController)line.C).Native;

    [Test, GameData]
    public void TheRoundAndTheWatchedOneStandInTheOtherForm([Values] bool phone)
    {
        var line = new Line();
        var hand = Open(Shown.GuildWatches, phone, line: line);
        hand.Run(1);
        var c = line.Battle.C;
        Hud(line).Observe(Hud(line).Fighters[1].Name);
        hand.Run(0.2);
        Assert.That(Hud(line).Fighters.Select(f => f.Watched), Is.EqualTo(new[] { false, true, false, false, false, false }));
        var was = (Hud(line).Round, Hud(line).LeftScore, Hud(line).RightScore, Names: string.Join(",", Hud(line).Fighters.Select(f => f.Shown + f.Name)));
        int said = line.Battle.Said.Count;
        hand.Switch(!phone, c.Keep);
        hand.Run(0.2);
        Assert.That((Hud(line).Round, Hud(line).LeftScore, Hud(line).RightScore, Names: string.Join(",", Hud(line).Fighters.Select(f => f.Shown + f.Name))), Is.EqualTo(was));
        Assert.That(Hud(line).Fighters[1].Watched, Is.True);
        Assert.That(line.Battle.Said, Has.Count.EqualTo(said), "a new form watches nobody anew");
        hand.Close();
    }

    /// <summary>A press on the camera watches the fighter, the next one stops it; whoever plays has no camera.</summary>
    [Test, GameData]
    public void ACameraWatchesAndStops([Values] bool phone)
    {
        var line = new Line();
        var hand = Open(Shown.GuildWatches, phone, line: line);
        hand.Run(1);
        string who = Hud(line).Fighters[0].Name;
        void Camera() { if (phone) hand.Tap("fighter 1 camera"); else hand.Click(PvpGuildTeamSpot.Camera); hand.Run(1); }      // a phone swallows the second tap of a double one
        Camera();
        Assert.That(line.Battle.Said, Is.EqualTo(new[] { "watch " + who }));
        Camera();
        Assert.That(line.Battle.Said, Is.EqualTo(new[] { "watch " + who, "stop" }));
        hand.Close();

        line = new();
        hand = Open(Shown.Guild, phone, line: line);
        hand.Run(1);
        Assert.That(Hud(line).Fighters.Any(f => f.CameraOn), Is.False);
        hand.Close();
    }

    /// <summary>A right click on a fighter's name, and a finger held on their card, open the menu of names there; one who plays has it on the PC too.</summary>
    [Test, GameData]
    public void ANameOpensItsMenu([Values] bool phone)
    {
        var line = new Line();
        var hand = Open(Shown.GuildWatches, phone, line: line);
        hand.Run(1);
        string who = Hud(line).Fighters[0].Name;
        if (phone) hand.Hold("fighter 1 camera", PvpGuildTeamSpot.Name, 1);
        else
        {
            var p = hand.Pc.PlaceOf(new((int)PvpGuildTeamSpot.Name, 0)).Value;
            var (x, y) = (p.X + p.Width / 2, p.Y + p.Height / 2);
            hand.Pc.RightDown(x, y);
            Assert.That(line.Battle.Said, Is.Empty, "opens when the button is let go");
            hand.Pc.RightUp(x, y);
        }
        hand.Run(0.2);
        Assert.That(line.Battle.Said, Has.Count.EqualTo(1), "the menu alone, nobody is watched by it");
        Assert.That(line.Battle.Said[0], Does.StartWith("menu " + who + " ").And.Not.EndWith(" 0 0"));
        hand.Close();
    }

    /// <summary>A round that comes before the window stands in it when it opens.</summary>
    [Test, GameData]
    public void ARoundBeforeTheWindowIsShown([Values] bool phone)
    {
        (string, int, int, string, string) Of(bool first)
        {
            var line = new Line { RoundFirst = first };
            var hand = Open(Shown.GuildWatches, phone, line: line);
            hand.Run(1);
            var v = Hud(line);
            var got = (v.Round, v.LeftScore, v.RightScore, v.Time, string.Join(",", v.Fighters.Select(f => f.Shown + f.Name + f.CameraOn + f.Bar.Share)));
            hand.Close();
            return got;
        }
        var after = Of(false);
        Assert.That(after.Item5, Does.Contain("True"));
        Assert.That(Of(true), Is.EqualTo(after));
    }

    [Test, GameData]
    public void TheClockIsRedInTheLastHalfMinuteOnly()
    {
        var line = new Line();
        var hand = Open(Shown.Guild, false, line: line);
        void At(int seconds, string clock, bool busy)
        {
            line.Battle.Left(seconds);
            line.Battle.C.Update();
            hand.Run(0.1);
            Assert.That((Hud(line).Time, Hud(line).Busy), Is.EqualTo((clock, busy)), seconds + " s");
        }
        At(125, "0205", false);
        At(31, "0031", false);
        At(30, "0030", true);
        At(0, "0000", true);
        At(90, "0130", false);
        hand.Close();
    }

    /// <summary>The bar goes in a tenth of a second and the one under it follows in the next; a second hit on the way starts from where it stands.</summary>
    [Test]
    public void ABarFollowsItsHits()
    {
        var bar = new GuildHpBar();
        bar.Stand(1);
        Assert.That((bar.Fill, bar.Under, bar.Moving, bar.Low), Is.EqualTo((1.0, 1.0, false, false)));
        bar.Set(0.5);
        bar.Run(GuildHpBar.FillTime / 2);
        Assert.That((bar.Fill, bar.Under, bar.Line), Is.EqualTo((0.75, 1.0, true)));
        bar.Set(0.25);
        Assert.That(bar.Fill, Is.EqualTo(0.75), "no jump");
        bar.Run(GuildHpBar.FillTime);
        Assert.That((bar.Fill, bar.Under, bar.Line, bar.Moving), Is.EqualTo((0.25, 1.0, false, true)));
        bar.Run(GuildHpBar.UnderTime + 0.01);
        Assert.That((bar.Under, bar.Moving, bar.Low), Is.EqualTo((0.25, false, true)));
        bar.Set(0.26);
        Assert.That(bar.Low, Is.False);
    }

    /// <summary>The light over a low bar comes with a change down to it, and goes with one above it or with the next fighter.</summary>
    [Test]
    public void ALowBarsLightComesWithAChange()
    {
        var bar = new GuildHpBar();
        Assert.That((bar.Share, bar.Fill, bar.Alarm), Is.EqualTo((1.0, 1.0, false)), "a bar begins full");
        bar.Come(0.2);
        Assert.That((bar.Fill, bar.Moving, bar.Low, bar.Alarm), Is.EqualTo((1.0, true, true, true)));
        bar.Set(0.2);
        Assert.That(bar.Alarm, Is.True, "the same share again changes nothing");
        bar.Settle();
        Assert.That((bar.Fill, bar.Under, bar.Moving, bar.Alarm), Is.EqualTo((0.2, 0.2, false, true)));
        bar.Come(0.2);
        Assert.That((bar.Moving, bar.Low, bar.Alarm), Is.EqualTo((false, true, false)), "the next fighter with the same share");
        bar.Set(0.1);
        Assert.That(bar.Alarm, Is.True);
        bar.Set(0.3);
        Assert.That(bar.Alarm, Is.False);
    }

    /// <summary>A place that empties keeps its bar: the next round's fighter runs from there.</summary>
    [Test, GameData]
    public void ABarKeepsItsShareWhileItsPlaceIsEmpty()
    {
        var line = new Line();
        var hand = Open(Shown.GuildWatches, false, line: line);
        hand.Run(1);
        var v = Hud(line);
        var f = v.Fighters[0];
        v.ShowHp(f, 40, 100);
        hand.Run(1);
        v.Hide(f);
        Assert.That((f.Shown, f.Bar.Share), Is.EqualTo((false, 0.4)));
        v.ShowFighter(f, "Next", 0, 100, 100);
        Assert.That((f.Bar.Fill, f.Bar.Share, f.Bar.Moving), Is.EqualTo((0.4, 1.0, true)));
        hand.Run(1);
        Assert.That((f.Bar.Fill, f.Bar.Moving), Is.EqualTo((1.0, false)));
        hand.Close();
    }

    // ---- the world champion

    [Test, GameData]
    public void TheChampionsWindowStandsInTheMiddleAndCloses()
    {
        var line = new Line();
        var hand = Open(Shown.Champion, false, line: line);
        for (int i = 0; i < 2; i++)
        {
            hand.Run(1);
            var p = hand.PcHost.Player;
            var c = line.C;
            double x = Convert.ToDouble(c.Host.Get(c.Host.Entity, "x")), y = Convert.ToDouble(c.Host.Get(c.Host.Entity, "y"));
            Assert.That(x, Is.EqualTo((p.StageW - WorldChampionWindow.Wide) / 2).Within(1.0), "open " + i);
            Assert.That(y, Is.EqualTo((p.StageH - WorldChampionWindow.High) / 2).Within(1.0), "open " + i);
            hand.Click(WorldChampionSpot.Close);
            hand.Run(2);
            Assert.That(c.IsClosed, Is.True);
            if (i == 0) hand.Reopen(false);
        }
    }

    /// <summary>The move is asked once however often the button is pressed, and again after the box was dropped by a map change.</summary>
    [Test, GameData]
    public void TheMoveIsAskedOnceAndSentOnce([Values] bool phone)
    {
        var line = new Line();
        var hand = Open(Shown.Champion, phone, line: line);
        hand.Run(1);
        void Go() { Press(hand, WorldChampionSpot.Go, "go"); hand.Run(1); }      // a phone swallows the second tap of a double one
        Go(); Go();
        Assert.That((line.Boxes.Count, line.Sent.Count), Is.EqualTo((1, 0)));
        line.Boxes.Clear();     // the map changed: the box is gone unanswered
        Go();
        Assert.That(line.Boxes, Has.Count.EqualTo(1));
        var box = line.Boxes[0];
        box.InvokeCallback(1, box);
        Assert.That(line.Sent, Is.Empty, "no");
        Go();
        box = line.Boxes[^1];
        box.InvokeCallback(0, box); box.InvokeCallback(0, box);
        Assert.That(line.Sent.Cast<WorldChampionRequest>().Select(r => r.Mode), Is.EqualTo(new[] { WorldChampionRequest.Move }));
        hand.Close();
    }

    [Test, GameData]
    public void TheChosenStepAndItsRewardStandInTheOtherForm([Values] bool phone)
    {
        var line = new Line();
        var hand = Open(Shown.Champion, phone, line: line);
        var c = (WorldChampionRewardDialogController)line.C;
        hand.Run(1);
        if (phone) hand.Tap("step 1"); else hand.Click(WorldChampionSpot.Step, 1);
        hand.Run(0.2);
        Assert.That((c.Native.Selected, c.Native.Items.Count > 0), Is.EqualTo((2, true)));
        int items = c.Native.Items.Count;
        hand.Switch(!phone, c.Keep);
        hand.Run(0.2);
        Assert.That((c.Native.Selected, c.Native.Items.Count), Is.EqualTo((2, items)));
        hand.Close();
    }

    /// <summary>A reward this data does not know leaves the place empty, not the step before's items.</summary>
    [Test, GameData]
    public void AnUnknownRewardShowsNoItems([Values] bool phone)
    {
        var line = new Line();
        var hand = Open(Shown.Champion, phone, line: line);
        var c = (WorldChampionRewardDialogController)line.C;
        hand.Run(1);
        Assert.That(c.Native.Items, Is.Not.Empty);
        c.OnPacket(new WorldChampionSeason(3, 1_700_000_000, 1_700_600_000, 3, 1, 2000062, [4_000_000_000, 4_000_000_000, 4_000_000_000]));
        hand.Run(0.2);
        Assert.That(c.Native.Items, Is.Empty);
        hand.Close();
    }

    /// <summary>A reward of more than one stack shows its whole number.</summary>
    [Test, GameData]
    public void ARewardOfManyShowsItsWholeCount()
    {
        var line = new Line();
        var hand = Open(Shown.Champion, false, line: line);
        var c = (WorldChampionRewardDialogController)line.C;
        var tables = c.Host.Model.Tables;
        var r = new Ms2.Quest.QuestRewards.RewardResult();
        bool Many(uint id) => tables.RewardContents.GetReward(id, c.LocalLevel().Value, r) && r.Items.Any(i => tables.Items.Get((int)i.ItemId) is { } d && i.Count > d.SlotMax);
        uint many = tables.RewardContents.RewardIds.OrderBy(static id => id).First(Many);
        Assert.That(Many(many), Is.True);
        c.OnPacket(new WorldChampionSeason(3, 1_700_000_000, 1_700_600_000, 1, 1, 2000062, [many]));
        hand.Run(0.2);
        foreach (var slot in c.Native.Items)
        {
            var it = r.Items.First(i => i.ItemId == slot.Item.ItemId);
            var shown = new List<(string Name, object Value)>();
            slot.Members(shown, c.Host.Model);
            if (it.Count > 1) Assert.That(shown.Last(static m => m.Name == "itemCount").Value.ToString(), Is.EqualTo(it.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }
        hand.Close();
    }

    /// <summary>On a phone each step's sign and name lie inside its own cell, and the sign keeps the shape it was drawn in.</summary>
    [Test, GameData]
    public void AStepsSignKeepsItsShape([ValueSource(nameof(Screens))] PhoneScreen on)
    {
        var hand = Open(Shown.Champion, true, on);
        hand.Run(1);
        for (int i = 0; i < 10; i++)
        {
            var part = hand.Part("step " + i);
            var sign = part.Icons.Single(p => p.Name.EndsWith(":still", StringComparison.Ordinal));
            Assert.That(sign.Box.W / (double)sign.Box.H, Is.EqualTo(26 / 55.0).Within(0.03), part.Name);
            Assert.That((sign.Box.X >= part.Box.X, sign.Box.Right <= part.Box.Right, sign.Box.Y >= part.Box.Y, sign.Box.Bottom <= part.Box.Bottom), Is.EqualTo((true, true, true, true)), part.Name);
        }
        hand.Close();
    }
}

using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>What the Pvp packet's arena (9, 10, 11, 12), field result (0x11), target guild (4) and ranking (0x67, 0x68, 0x6a) modes
/// do to the dialogs, chat lines and boxes (CSceneStateGame::OnPvp, Unk_PvpTimer::OnMessage), and the matched box's answer.
/// No data: the common strings are stubbed by id.</summary>
public class PvpFieldDialogsTests
{
    sealed class Env
    {
        public readonly PvpFieldDialogs D = new(new PvpManager(new PvpRankingList()));
        public readonly List<(string Text, int Kind)> Lines = new();
        public readonly List<string> Sounds = new();
        public readonly List<MessageBoxData> Boxes = new();
        public int ArenaAsks, GuildUpdates;
        public readonly List<(string Dialog, bool Open)> Asks = new();
        public PvPResultDialogController Result;

        public Env()
        {
            D.Common = id => "c" + id;
            D.CommonByKey = k => "k:" + k;
            D.ChatLine = (t, k) => Lines.Add((t, k));
            D.Sound = Sounds.Add;
            D.ShowBox = Boxes.Add;
            D.ArenaDialog = () => { ArenaAsks++; return null; };
            D.RankingDialog = open => { Asks.Add(("ranking", open)); return null; };
            D.ResultDialog = open => { Asks.Add(("result", open)); return Result; };
            D.GuildTargetChanged = () => GuildUpdates++;
        }
    }

    [Test]
    public void RegisteredRefreshesTheArenaDialogAddsTheSystemLineAndPlaysTheSound()
    {
        var e = new Env();
        e.D.OnArena(new PvpArenaRegistered(65000001), 0);
        Assert.That(e.ArenaAsks, Is.EqualTo(1));
        Assert.That(e.Lines, Is.EqualTo(new[] { ("c" + 0x42b, 0x14) }));
        Assert.That(PvpFieldDialogs.LineKind, Is.EqualTo(0x14));
        Assert.That(e.Sounds, Is.EqualTo(new[] { "guildBattle_Apply" }));
        Assert.That(e.Boxes, Is.Empty);
    }

    [Test]
    public void CancelledAddsTheLineOnlyWhenTheStateWasRegistered()
    {
        var e = new Env();
        e.D.OnArena(new PvpArenaCancelled(), 0);
        e.D.OnArena(new PvpArenaCancelled(), 2);
        Assert.That(e.ArenaAsks, Is.EqualTo(2), "both refresh the dialog");
        Assert.That(e.Lines, Is.Empty);
        e.D.OnArena(new PvpArenaCancelled(), 1);
        Assert.That(e.Lines, Is.EqualTo(new[] { ("c" + 0x42c, 0x14) }));
        Assert.That(e.Sounds, Is.Empty);
    }

    [Test]
    public void MatchedShowsTheJoinBoxWithItsCountdown()
    {
        var e = new Env();
        e.D.OnArena(new PvpArenaMatched(65000002), 1);
        Assert.That(e.ArenaAsks, Is.EqualTo(1));
        Assert.That(e.Boxes, Has.Count.EqualTo(1));
        var box = e.Boxes[0];
        Assert.That(box, Is.SameAs(e.D.LastMatchedBox));
        Assert.That(box.Type, Is.EqualTo(1));
        Assert.That(box.Msg, Is.EqualTo("c" + 0x42d));
        Assert.That(box.Extra, Is.EqualTo("individualArenaJoin"));
        Assert.That(box.HasTimer, Is.True);
        Assert.That(box.Timer.Sec, Is.EqualTo(25));
        Assert.That(box.Timer.ShowFormat, Is.EqualTo(1));
        Assert.That(box.Timer.Format, Is.EqualTo("c" + 0x2b8));
        Assert.That(box.NoInputBlock, Is.True);
        Assert.That(box.Modaless, Is.True);
        Assert.That(box.EnterAllowed, Is.False);
        Assert.That(e.Lines, Is.Empty);
    }

    [Test]
    public void WaitTimesOnlyAskTheArenaDialog()
    {
        var e = new Env();
        e.D.OnArena(new PvpWaitTimes([]), 0);
        Assert.That(e.ArenaAsks, Is.EqualTo(1));
        Assert.That(e.Lines, Is.Empty);
        Assert.That(e.Boxes, Is.Empty);
    }

    [Test]
    public void ArenaFieldResultZeroShowsTheErrorBoxOnly()
    {
        var e = new Env();
        e.D.OnArenaFieldResult(new PvpArenaFieldResult(1));
        Assert.That(e.Boxes, Is.Empty);
        e.D.OnArenaFieldResult(new PvpArenaFieldResult(0));
        Assert.That(e.Boxes, Has.Count.EqualTo(1));
        Assert.That(e.Boxes[0].Type, Is.EqualTo(0));
        Assert.That(e.Boxes[0].Msg, Is.EqualTo("k:s_rank_duel_ui_error_in_arena_field"));
    }

    [Test]
    public void TargetGuildShowsTheBoxThenUpdatesTheGuildDialog()
    {
        var e = new Env();
        e.D.OnTargetGuild();
        Assert.That(e.Boxes, Has.Count.EqualTo(1));
        Assert.That(e.Boxes[0].Type, Is.EqualTo(0));
        Assert.That(e.Boxes[0].Msg, Is.EqualTo("c" + 0x3c8));
        Assert.That(e.GuildUpdates, Is.EqualTo(1));
    }

    [Test]
    public void RankRowOpensTheRankingAndUpdatesAnOpenResult()
    {
        var e = new Env();
        e.D.OnRanking(new PvpRankRow(4, 10, 1, 0, 0), 3, 1);
        Assert.That(e.Asks, Is.EqualTo(new[] { ("ranking", true), ("result", false) }));

        var list = new PvpRankingList();
        e.Result = new PvPResultDialogController(list, null) { OwnPvpMode = () => PvPResultDialogController.OnePunchMode };
        e.Asks.Clear();
        e.D.OnRanking(new PvpRankRow(4, 10, 1, 0, 0), 3, 1);
        Assert.That(e.Asks, Is.EqualTo(new[] { ("ranking", true), ("result", false) }));
        Assert.That(e.Result.Mode, Is.EqualTo(PvPResultDialogController.OnePunchMode), "the open result took the own PvP info");
    }

    [Test]
    public void TheGlobalRankRowLeavesTheOwnPvpInfoOfAnOpenResultAlone()
    {
        foreach (var gms2 in new[] { false, true })
        {
            var e = new Env();
            e.D.Gms2 = gms2;
            e.Result = new PvPResultDialogController(new PvpRankingList(), null) { OwnPvpMode = () => PvPResultDialogController.OnePunchMode };
            e.D.OnRanking(new PvpRankRow(4, 10, 1, 0, 0), 3, 1);
            Assert.That(e.Result.Mode, Is.EqualTo(gms2 ? PvPResultDialogController.DefaultMode : PvPResultDialogController.OnePunchMode),
                gms2 ? "global: the own info is not read" : "Korean: the open result took the own info");
        }
    }

    [Test]
    public void LastRankOpensTheResultAndSetsTheRank()
    {
        var e = new Env();
        e.Result = new PvPResultDialogController(new PvpRankingList(), null);
        e.D.OnRanking(new PvpLastRank(7), 7, 7);
        Assert.That(e.Asks, Is.EqualTo(new[] { ("result", true) }));
        Assert.That(e.Result.LastRank, Is.EqualTo(7));
    }

    [Test]
    public void DamageOpensNeitherDialog()
    {
        var e = new Env();
        e.D.OnRanking(new PvpDamage(4, 500), 2, 2);
        Assert.That(e.Asks, Is.EqualTo(new[] { ("ranking", false), ("result", false) }));
        Assert.That(e.Boxes, Is.Empty);
    }

    [Test]
    public void TheJoinBoxSendsTheCancelRequestOnlyOnYes()
    {
        int sent = 0;
        var boxes = new MessageBoxController { SendCancelPvpRequest = () => sent++ };
        Assert.That(boxes.HandlePlainTag(1, MessageBoxController.IndividualArenaJoinTag), Is.True);
        Assert.That(sent, Is.Zero);
        Assert.That(boxes.HandlePlainTag(0, MessageBoxController.IndividualArenaJoinTag), Is.True);
        Assert.That(sent, Is.EqualTo(1));
    }
}

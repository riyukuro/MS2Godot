using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>StateMicroGameRps (state 0x3c, statemicrogame.cpp) and RpsGameData::Load (gameeventcontext.cpp:1201-1270).</summary>
public class MicroGameRpsStateTests
{
    const string Text =
        "<ms2><rps>" +
        "<play><actions rock=\"Rps_Rock\" paper=\"Rps_Paper\" scissors=\"Rps_Scissors\"/>" +
        "<messages><m value=\"s_play_a\"/><m value=\"s_play_b\"/></messages></play>" +
        "<result>" +
        "<draw><actions><a value=\"Draw_A\"/></actions><messages><m value=\"s_draw\"/></messages></draw>" +
        "<win><actions><a value=\"Win_A\"/><a value=\"Win_B\"/></actions><messages><m value=\"s_win\"/></messages></win>" +
        "<lose><actions><a value=\"Lose_A\"/></actions><messages><m value=\"s_lose_a\"/><m value=\"s_lose_b\"/></messages></lose>" +
        "</result></rps></ms2>";

    static MicroGameRpsState Round(int partner = 77)
    {
        var s = new MicroGameRpsState();
        s.Enter(partner, MicroGameRpsState.SubWaiting);
        s.ResetRound();
        return s;
    }

    [Test]
    public void Parse_ReadsPlayAndResults()
    {
        var g = RpsGameData.Parse(Text);
        Assert.That(g, Is.Not.Null);
        Assert.That(g.ActionNames, Is.EqualTo(new[] { "Rps_Rock", "Rps_Paper", "Rps_Scissors" }));
        Assert.That(g.PlayMessages, Is.EqualTo(new[] { "s_play_a", "s_play_b" }));
        Assert.That(g.Results[RpsGameData.Win].Actions, Is.EqualTo(new[] { "Win_A", "Win_B" }));
        Assert.That(g.Results[RpsGameData.Lose].Messages, Is.EqualTo(new[] { "s_lose_a", "s_lose_b" }));
        Assert.That(g.Results[RpsGameData.Draw].Actions, Is.EqualTo(new[] { "Draw_A" }));
    }

    [Test]
    public void Parse_MissingResultEntrySkipped_MissingPartFails()
    {
        var noDraw = RpsGameData.Parse(Text.Replace("<draw><actions><a value=\"Draw_A\"/></actions><messages><m value=\"s_draw\"/></messages></draw>", ""));
        Assert.That(noDraw, Is.Not.Null);
        Assert.That(noDraw.Results[RpsGameData.Draw].Actions, Is.Empty);
        Assert.That(RpsGameData.Parse(Text.Replace("<messages><m value=\"s_play_a\"/><m value=\"s_play_b\"/></messages>", "")), Is.Null);
        Assert.That(RpsGameData.Parse(Text.Replace("<messages><m value=\"s_draw\"/></messages>", "")), Is.Null);
        Assert.That(RpsGameData.Parse("<ms2><rps><play/></rps></ms2>"), Is.Null);
        Assert.That(RpsGameData.Parse("<ms2/>"), Is.Null);
        Assert.That(RpsGameData.Parse("not xml"), Is.Null);
        Assert.That(RpsGameData.Parse(""), Is.Null);
    }

    [Test]
    public void PlayCard_OnlyInRoundAndRanges_KeepsCardModeAction()
    {
        var g = RpsGameData.Parse(Text);
        var s = new MicroGameRpsState();
        s.Enter(77, MicroGameRpsState.SubWaiting);
        Assert.That(s.PlayCard(1, 0, 0, g), Is.False, "0x99: no round yet");
        s.ResetRound();
        Assert.That(s.PlayCard(4, 0, 0, g), Is.False);
        Assert.That(s.PlayCard(1, 3, 0, g), Is.False);
        Assert.That(s.PlayCard(1, 0, 3, g), Is.False);
        Assert.That(s.PlayCard(1, 2, 0, null), Is.False);
        Assert.That(s.Sub, Is.EqualTo(MicroGameRpsState.SubRound));
        Assert.That(s.PlayCard(1, 2, 1, g), Is.True);
        Assert.That((s.Card, s.Mode, s.Action, s.Sub), Is.EqualTo((2, 1, "Rps_Scissors", MicroGameRpsState.SubCard)));
        Assert.That(s.PlayedCard, Is.EqualTo(2));
        Assert.That(s.PlayCard(0, 0, 0, g), Is.False, "0x9b: one card a round");
    }

    [Test]
    public void ResetRound_ClearsTheCard()
    {
        var g = RpsGameData.Parse(Text);
        var s = Round();
        s.PlayCard(2, 1, 0, g);
        Assert.That(s.ResetRound(), Is.True);
        Assert.That((s.Card, s.Mode, s.Action, s.Sub), Is.EqualTo((-1, -1, "", MicroGameRpsState.SubRound)));
        s.Exit();
        Assert.That(s.ResetRound(), Is.False);
        Assert.That(s.PlayedCard, Is.EqualTo(-1));
    }

    [TestCase(null, true, MicroGameRpsState.SubRound, MicroGameRpsState.PartnerCheck.Leave)]
    [TestCase(1, true, MicroGameRpsState.SubRound, MicroGameRpsState.PartnerCheck.LeaveWithNotice)]
    [TestCase(1, true, MicroGameRpsState.SubWaiting, MicroGameRpsState.PartnerCheck.Leave)]
    [TestCase(0x3c, false, MicroGameRpsState.SubRound, MicroGameRpsState.PartnerCheck.Leave)]
    [TestCase(0x3c, false, MicroGameRpsState.SubCard, MicroGameRpsState.PartnerCheck.Stay)]
    [TestCase(0x3b, true, MicroGameRpsState.SubRound, MicroGameRpsState.PartnerCheck.Stay)]
    [TestCase(0x3c, true, MicroGameRpsState.SubWaiting, MicroGameRpsState.PartnerCheck.Stay)]
    public void CheckPartner(int? partnerState, bool ticket, int sub, MicroGameRpsState.PartnerCheck expect)
    {
        var s = new MicroGameRpsState();
        s.Enter(77, sub);
        Assert.That(s.CheckPartner(partnerState, ticket), Is.EqualTo(expect));
    }

    [Test]
    public void Result_PicksTheModesActionAndMessage_Notice()
    {
        var g = RpsGameData.Parse(Text);
        var s = Round();
        s.PlayCard(RpsGameData.Lose, 0, 0, g);
        var picks = new List<int>();
        var o = s.Result(g, n => { picks.Add(n); return n - 1; });
        Assert.That(o, Is.EqualTo(new RpsOutcome(0, "s_lose_a", MicroGameRpsState.NoticeLose)));
        Assert.That(s.Action, Is.EqualTo("Lose_A"));
        // the message index is drawn in the actions' count (1), as the client does: the second message is never picked
        Assert.That(picks, Is.EqualTo(new[] { 1, 1 }));

        s = Round();
        s.PlayCard(RpsGameData.Win, 1, 0, g);
        // two actions, one message: the client's index 1 reads past the messages; it wraps to the one message here
        Assert.That(s.Result(g, n => n - 1), Is.EqualTo(new RpsOutcome(1, "s_win", MicroGameRpsState.NoticeWin)));
        Assert.That(s.Action, Is.EqualTo("Win_B"));

        s = Round();
        s.PlayCard(RpsGameData.Draw, 2, 0, g);
        Assert.That(s.Result(g, _ => 0)?.NoticeId, Is.EqualTo(MicroGameRpsState.NoticeDraw));
    }

    [Test]
    public void Result_ModeThreeOrNoActions_ShowsNothing()
    {
        var g = RpsGameData.Parse(Text);
        var s = Round();
        s.PlayCard(3, 0, 0, g);
        Assert.That(s.Result(g, _ => 0), Is.Null);
        g.Results[RpsGameData.Win].Actions.Clear();
        s = Round();
        s.PlayCard(RpsGameData.Win, 0, 0, g);
        Assert.That(s.Result(g, _ => 0), Is.Null);
    }

    [Test]
    public void RandomPlayMessage_AndMovies()
    {
        var g = RpsGameData.Parse(Text);
        Assert.That(MicroGameRpsState.RandomPlayMessage(g, n => n - 1), Is.EqualTo("s_play_b"));
        Assert.That(MicroGameRpsState.RandomPlayMessage(null, _ => 0), Is.Null);
        Assert.That(new[] { 0, 1, 2, -1 }.Select(MicroGameRpsState.MovieOf),
            Is.EqualTo(new[] { "Emo_rpsgame_rock.swf", "Emo_rpsgame_paper.swf", "Emo_rpsgame_scissors.swf", "" }));
    }

    [Test]
    public void Tail_RoundTripsAndRecordDiffers()
    {
        var g = RpsGameData.Parse(Text);
        var s = Round(0x1234);
        s.PlayCard(RpsGameData.Win, 1, 0, g);
        var tail = s.Tail;
        Assert.That(RpsSyncTail.TryRead(tail.ToBytes(), out var back), Is.True);
        Assert.That(back, Is.EqualTo(new RpsSyncTail(0x1234, 1, 1, "Rps_Paper")));
        Assert.That(s.RecordDiffers(MicroGameRpsState.SubCard, back), Is.False);
        Assert.That(s.RecordDiffers(MicroGameRpsState.SubRound, back), Is.True);
        s.Result(g, _ => 0);
        Assert.That(s.RecordDiffers(MicroGameRpsState.SubCard, back), Is.True, "the action changed");
    }
}

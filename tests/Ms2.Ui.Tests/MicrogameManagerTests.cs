using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The micro game state machine (CMicroGameManagerCli::OnMicrogamePacket @0x140b73cc0 and the banner listeners
/// UIBannerEventListenerRpsGame @0x140bac2f0 / UIBannerEventListenerCoupleDance @0x140bac880): the checks, the sends and the boxes.</summary>
public class MicrogameManagerTests
{
    sealed class Env
    {
        public readonly List<MicrogameSend> Sent = new();
        public readonly List<string> Notices = new(), Closed = new();
        public readonly List<MicrogameBox> Boxes = new();
        public readonly HashSet<long> Blocked = new();
        public MicrogameManager M;

        public Env()
        {
            M = new MicrogameManager
            {
                Send = Sent.Add,
                Notice = Notices.Add,
                StringId = id => "id" + id.ToString("x"),
                StringKey = k => k,
                Format = (t, n) => t + "|" + n,
                NameOf = id => "p" + id,
                IsBlocked = Blocked.Contains,
                IsSelf = id => id == 1,
                ShowBox = Boxes.Add,
                CloseBox = Closed.Add,
                BoxSeconds = 20,
                DanceEventId = () => 77,
            };
        }
    }

    [Test]
    public void ARockPaperScissorsBannerChallengeSendsOnlyAfterTheChecks()
    {
        var e = new Env();
        e.M.OnPacket(new RpsBannerMessage());
        Assert.That(e.M.State, Is.EqualTo(MicrogameManager.StateBanner));
        Assert.That(e.M.RpsChallenge(1), Is.False, "the own banner shows the close box");
        Assert.That(e.Boxes.Single().Tag, Is.EqualTo(MicrogameManager.BannerCloseTag));
        e.Blocked.Add(5);
        Assert.That(e.M.RpsChallenge(5), Is.False);
        Assert.That(e.Notices, Is.EqualTo(new[] { "id" + 0xd08.ToString("x") }));
        Assert.That(e.Sent, Is.Empty);
        e.M.WithinDistance = () => false;
        Assert.That(e.M.RpsChallenge(6), Is.False);
        Assert.That(e.Notices.Last(), Is.EqualTo("id" + 0xd01.ToString("x")));
        e.M.WithinDistance = () => true;
        Assert.That(e.M.RpsChallenge(6), Is.True);
        Assert.That(e.Sent, Is.EqualTo(new MicrogameSend[] { new RpsChallenge(6) }));
    }

    [Test]
    public void ARequestInTheBannerStateIsAcceptedThroughItsBox()
    {
        var e = new Env();
        e.M.OnPacket(new RpsBannerMessage());
        e.M.OnPacket(new RpsRequestReceived(9));
        Assert.That(e.Sent, Is.EqualTo(new MicrogameSend[] { new RpsRequestAccepted(9) }));
        Assert.That(e.Boxes.Single(), Is.EqualTo(new MicrogameBox(MicrogameManager.RpsRequestTag, "id" + 0xd0e.ToString("x") + "|p9", "p9", 0, 9, 20, 0)));
        Assert.That(e.M.RequestBoxOpen, Is.True);
        e.M.RequestBoxResult(0);
        Assert.That(e.Sent.Last(), Is.EqualTo(new RpsAccept(9)));
        Assert.That((e.M.State, e.M.Partner, e.M.SubState), Is.EqualTo((MicrogameManager.StateRps, 9L, MicrogameManager.SubRpsWaiting)));
        Assert.That(e.M.RequestBoxOpen, Is.False);
    }

    [Test]
    public void ADeclinedRequestSendsTheDecline()
    {
        var e = new Env();
        e.M.OnPacket(new RpsBannerMessage());
        e.M.OnPacket(new RpsRequestReceived(9));
        e.M.RequestBoxResult(1);
        Assert.That(e.Sent.Last(), Is.EqualTo(new RpsDecline(9)));
        Assert.That(e.M.State, Is.EqualTo(MicrogameManager.StateBanner));
    }

    [Test]
    public void ARequestOutsideTheBannerStateIsRefused()
    {
        var e = new Env();
        e.M.OnPacket(new RpsRequestReceived(9));
        Assert.That(e.Sent, Is.EqualTo(new MicrogameSend[] { new RpsRefuse(9) }));
        Assert.That(e.Boxes, Is.Empty);
    }

    [Test]
    public void TheRequestersWaitingBoxCancelsAndGoesBackToIdle()
    {
        var e = new Env();
        e.M.OnPacket(new RpsRequestSentMessage(4));
        Assert.That(e.M.State, Is.EqualTo(MicrogameManager.StateRps));
        Assert.That(e.Boxes.Single().Tag, Is.EqualTo(MicrogameManager.RpsWaitingTag));
        e.M.WaitingBoxResult(0);
        Assert.That(e.Sent, Is.EqualTo(new MicrogameSend[] { new RpsCancelWaiting(4) }));
        Assert.That(e.M.State, Is.EqualTo(MicrogameManager.StateIdle));
    }

    [Test]
    public void ADeclineClosesTheWaitingBoxAndNamesThePlayer()
    {
        var e = new Env();
        e.M.OnPacket(new RpsRequestSentMessage(4));
        e.M.OnPacket(new RpsDeclinedMessage(4));
        Assert.That(e.Closed, Is.EqualTo(new[] { MicrogameManager.RpsWaitingTag }));
        Assert.That(e.M.State, Is.EqualTo(MicrogameManager.StateIdle));
        Assert.That(e.Notices.Single(), Does.EndWith("|p4"));
    }

    [Test]
    public void TheRoundResetRaisesItsEvent()
    {
        var e = new Env();
        int resets = 0;
        e.M.RpsRoundReset += () => resets++;
        e.M.OnPacket(new RpsResetMessage());
        Assert.That(resets, Is.EqualTo(1));
        Assert.That(e.M.SubState, Is.EqualTo(MicrogameManager.SubRpsReset));
    }

    [Test]
    public void TheCoupleDanceChallengeCarriesTheEventId()
    {
        var e = new Env();
        e.M.OnPacket(new DanceBannerMessage(0));
        Assert.That(e.M.BannerId, Is.EqualTo(MicrogameManager.BannerDance));
        e.M.DanceEventRunning = () => false;
        Assert.That(e.M.DanceChallenge(8), Is.False);
        Assert.That(e.Notices.Single(), Is.EqualTo("s_microgame_couple_dance_end_event"));
        e.M.DanceEventRunning = () => true;
        Assert.That(e.M.DanceChallenge(8), Is.True);
        Assert.That(e.Sent.Single(), Is.EqualTo(new DanceChallenge(77, 8)));
    }

    [Test]
    public void ACoupleDanceRequestNeedsTheDanceBanner()
    {
        var e = new Env();
        e.M.OnPacket(new RpsBannerMessage());
        e.M.OnPacket(new DanceRequestReceived(3, 9));
        Assert.That(e.Sent.Single(), Is.EqualTo(new DanceRefuse(3, 9)));
        e.Sent.Clear();
        e.M.OnPacket(new DanceBannerMessage(0));
        e.M.OnPacket(new DanceRequestReceived(3, 9));
        Assert.That(e.Sent.Single(), Is.EqualTo(new DanceRequestAccepted(3, 9)));
        e.M.RequestBoxResult(0);
        Assert.That(e.Sent.Last(), Is.EqualTo(new DanceAccept(3, 9)));
        Assert.That(e.M.State, Is.EqualTo(MicrogameManager.StateDance));
    }

    [Test]
    public void TheDanceStartOnlyReachesAPlayerInTheDanceState()
    {
        var e = new Env();
        int starts = 0;
        e.M.DanceStarted += _ => starts++;
        e.M.OnPacket(new DanceStartMessage(1, new ushort[] { 1, 2 }));
        Assert.That(starts, Is.EqualTo(0));
        e.M.OnPacket(new DanceRequestSentMessage(1, 4));
        e.M.OnPacket(new DanceStartMessage(1, new ushort[] { 1, 2 }));
        Assert.That(starts, Is.EqualTo(1));
        Assert.That(e.Closed, Is.EqualTo(new[] { MicrogameManager.DanceWaitingTag }));
    }
}

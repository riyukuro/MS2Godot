using Ms2.Net;
using Ms2.Net.Extended;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Extended;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The damage meters as an extended server counts them: what the book asks for and when, and what it keeps.</summary>
public class SnapshotMeterTests
{
    sealed class Book
    {
        public long Time = 100_000;
        public readonly List<string> Sent = new();
        public readonly SnapshotMeterBook B;
        public Book() => B = new() { Clock = () => Time, Send = Take };
        void Take(IOutPacket p) => Sent.Add(p switch
        {
            MeterRequest r => $"{r.Command} {r.Dialog}",
            MeterBreakdownRequest q => $"3 {q.Question.CharacterId} {q.Question.View}",
            _ => "?",
        });
        /// <summary>Time goes on in frames of 100 ms.</summary>
        public void Run(int ms, bool snapshots = false)
        {
            for (int t = 0; t < ms; t += 100)
            {
                Time += 100;
                if (snapshots && t % 1000 == 0) Snap(MeterDialog.Party, t / 1000);
                B.Tick();
            }
        }
        public bool Snap(MeterDialog d, int step = 0) => B.Read(SnapshotMeterFixture.Snapshot(d, [7, 8, 9], step));
        public int Count(string s) => Sent.Count(x => x == s);
    }

    static MeterQuestion Q(long id, MeterTopic view = MeterTopic.Damage) => new(MeterDialog.Party, id, false, view);
    static byte[] Answer(MeterQuestion q, int fight = 95_000) => SnapshotMeterFixture.Answer(q, fight, 1000, (MeterSource.Skill, 10), (MeterSource.Buff, 20));

    [Test]
    public void AMeterIsAskedForWhenItComesAndNotBefore()
    {
        var b = new Book();
        b.Run(10_000);
        Assert.That(b.Sent, Is.Empty);
        b.B.Want(MeterDialog.Solo, true);
        b.B.Tick();
        Assert.That(b.Sent, Is.EqualTo(new[] { "0 Solo" }));
    }

    [Test]
    public void ASilentServerIsAskedAgainSlowlyAndASpeakingOneNever()
    {
        var b = new Book();
        b.B.Want(MeterDialog.Party, true);
        b.B.Tick();
        b.Run(20_000);
        Assert.That(b.Sent, Has.Count.InRange(4, 5), "one request, then one for each five seconds of silence");
        b.Sent.Clear();
        b.Run(60_000, snapshots: true);
        Assert.That(b.Sent, Is.Empty);
    }

    [Test]
    public void AWindowThatComesAndGoesDoesNotFloodTheServer()
    {
        var b = new Book();
        for (int i = 0; i < 100; i++) { b.B.Want(MeterDialog.Party, i % 2 == 0); b.Run(100); }
        Assert.That(b.Count("0 Party"), Is.LessThanOrEqualTo(4), "ten seconds");
    }

    [Test]
    public void AClosedMeterIsClosedOnlyWhenSnapshotsGoOn()
    {
        var b = new Book();
        b.B.Want(MeterDialog.Party, true);
        b.Run(1000, snapshots: true);
        b.B.Want(MeterDialog.Party, false);
        b.Sent.Clear();
        b.Run(1900, snapshots: true);
        Assert.That(b.Sent, Is.Empty, "the server may stop by itself");
        b.Run(10_000, snapshots: true);
        Assert.That(b.Sent, Is.All.EqualTo("1 Party"));
        Assert.That(b.Sent, Has.Count.InRange(3, 4));
        b.Sent.Clear();
        b.Run(20_000);
        Assert.That(b.Sent, Is.Empty);
    }

    [Test]
    public void ResetIsSentOnceForAFlurryOfClicks()
    {
        var b = new Book();
        for (int i = 0; i < 5; i++) b.B.Reset(MeterDialog.Solo);
        Assert.That(b.Sent, Is.EqualTo(new[] { "2 Solo" }));
    }

    [Test]
    public void OneBreakdownIsOutAtATimeAndTheLastQuestionWins()
    {
        var b = new Book();
        b.B.Look(Q(7));
        b.B.Tick();
        b.B.Look(Q(8)); b.B.Tick();
        b.B.Look(Q(9)); b.B.Tick();
        Assert.That(b.Sent, Is.EqualTo(new[] { "3 7 Damage" }));
        Assert.That(b.B.Waits);
        Assert.That(b.B.Read(Answer(Q(7))));
        Assert.That(b.B.Answer, Is.Null, "the answer to a question nobody asks any more is not shown");
        b.Run(SnapshotMeterBook.ChangeMs);
        Assert.That(b.Sent, Is.EqualTo(new[] { "3 7 Damage", "3 9 Damage" }));
        Assert.That(b.B.Read(Answer(Q(9))));
        Assert.That(b.B.Answer?.Total, Is.EqualTo(1000));
        Assert.That(b.B.Waits, Is.False);
    }

    [Test]
    public void ABreakdownIsRenewedOnlyWhileTheFightGoesOn()
    {
        var b = new Book();
        b.B.Want(MeterDialog.Party, true);
        b.Snap(MeterDialog.Party);
        b.B.Look(Q(7)); b.B.Tick();
        b.B.Read(Answer(Q(7)));
        b.Run(20_000);
        Assert.That(b.Count("3 7 Damage"), Is.EqualTo(1), "nothing new to ask for");
        b.Snap(MeterDialog.Party, 5);
        b.Run(1000);
        Assert.That(b.Count("3 7 Damage"), Is.EqualTo(2));
        Assert.That(b.B.Answer, Is.Not.Null, "the old one stays until the new one is there");
        b.B.Read(Answer(Q(7), 100_000));
        b.Snap(MeterDialog.Party, 6);
        b.Run(1000);
        Assert.That(b.Count("3 7 Damage"), Is.EqualTo(2), "not within three seconds of the last");
        b.Run(3000);
        Assert.That(b.Count("3 7 Damage"), Is.EqualTo(3));
    }

    [Test]
    public void AResetInTheMiddleOfAFightStartsBothAnew()
    {
        var b = new Book();
        b.B.Want(MeterDialog.Party, true);
        b.Snap(MeterDialog.Party, 40);
        b.B.Look(Q(7)); b.B.Tick();
        b.B.Read(Answer(Q(7)));
        b.Run(1000);
        var (fight, damage, version) = (b.B.Of(MeterDialog.Party).FightMs, b.B.Of(MeterDialog.Party).Rows[0].All.Damage, b.B.Version(MeterDialog.Party));
        b.B.Reset(MeterDialog.Party);
        b.Snap(MeterDialog.Party, 0);
        var after = b.B.Of(MeterDialog.Party);
        Assert.That(after.FightMs, Is.LessThan(fight));
        Assert.That(after.Rows[0].All.Damage, Is.LessThan(damage), "smaller numbers are taken as they are");
        Assert.That(b.B.Version(MeterDialog.Party), Is.GreaterThan(version));
        b.Run(3000);
        Assert.That(b.Count("3 7 Damage"), Is.EqualTo(2), "a fight that went backwards is another fight");
        b.B.Read(Answer(Q(7), 1000));
        Assert.That(b.B.Answer.FightMs, Is.EqualTo(1000));
    }

    [Test]
    public void AnUnansweredBreakdownIsGivenUp()
    {
        var b = new Book();
        b.B.Look(Q(7)); b.B.Tick();
        b.Run(60_000);
        Assert.That(b.Sent, Has.Count.EqualTo(1));
        Assert.That(b.B.Waits, Is.False);
        b.B.Read(Answer(Q(7)));
        Assert.That(b.B.Answer, Is.Not.Null, "a late answer is an answer");
    }

    [Test]
    public void AnUnansweredBreakdownIsAskedForAnewWhenThePlayerComesBackToIt()
    {
        var b = new Book();
        b.B.Look(Q(7)); b.B.Tick();
        b.Run(SnapshotMeterBook.AnswerMs);
        b.B.Look(null);
        b.Run(100);
        b.B.Look(Q(7));
        b.Run(100);
        Assert.That(b.Count("3 7 Damage"), Is.EqualTo(2));
        b.B.Read(Answer(Q(7)));
        b.B.Look(null);
        b.Run(10_000);
        b.B.Look(Q(7));
        b.Run(10_000);
        Assert.That(b.Count("3 7 Damage"), Is.EqualTo(2), "an answered one is still there");
    }

    /// <summary>The player clicks through the members as fast as a server that answers at once lets it.</summary>
    [Test]
    public void AFlurryOfChoicesDoesNotFloodTheServer()
    {
        var b = new Book();
        for (int i = 0; i < 50; i++)
        {
            var q = Q(1 + i % 9);
            b.B.Look(q);
            b.Run(100);
            b.B.Read(Answer(q));
        }
        Assert.That(b.Sent, Has.Count.InRange(9, 10), "five seconds");
        b.Run(1000);
        Assert.That(b.B.Waits, Is.True);
        b.B.Read(Answer(Q(5)));
        Assert.That(b.B.Answer?.Question, Is.EqualTo(Q(5)), "the last choice wins");
    }

    [Test]
    public void AnAnswerFromTheLastFieldIsNotShown()
    {
        var b = new Book();
        b.B.Look(Q(7)); b.B.Tick();
        b.B.NewField();
        Assert.That(b.B.Read(Answer(Q(7))));
        Assert.That(b.B.Answer, Is.Null);
        b.Run(1000);
        b.B.Read(Answer(Q(7)));
        Assert.That(b.B.Answer, Is.Not.Null, "asked for again in the new one");
    }

    [Test]
    public void AMalformedPacketLeavesTheSnapshot()
    {
        var b = new Book();
        b.Snap(MeterDialog.Party);
        int version = b.B.Version(MeterDialog.Party);
        byte[] body = SnapshotMeterFixture.Snapshot(MeterDialog.Party, [7, 8]);
        Assert.That(b.B.Read(body.AsSpan(0, body.Length - 1)), Is.False);
        Assert.That(b.B.Of(MeterDialog.Party).Count, Is.EqualTo(3));
        Assert.That(b.B.Version(MeterDialog.Party), Is.EqualTo(version));
    }

    [Test]
    public void ANewFieldStartsAnewAndWaitsAWhileForTheServer()
    {
        var b = new Book();
        Assert.That(b.B.Counts(MeterDialog.Party), Is.False, "until the server speaks the client counts");
        b.B.Want(MeterDialog.Party, true);
        b.Run(5000, snapshots: true);
        b.B.NewField();
        b.Sent.Clear();
        b.Run(200);
        Assert.That(b.B.Of(MeterDialog.Party).Count, Is.Zero);
        Assert.That(b.Sent, Is.EqualTo(new[] { "0 Party" }));
        Assert.That(b.B.Counts(MeterDialog.Party));
        b.Run(10_000);
        Assert.That(b.B.Counts(MeterDialog.Party), Is.False);
    }

    [Test]
    public void AnotherConnectionKnowsNothing()
    {
        var s = new ExtendedSession();
        var sent = new List<IOutPacket>();
        s.Send = sent.Add;
        s.SnapshotMeter.Want(MeterDialog.Party, true);
        s.SnapshotMeter.Tick();
        Assert.That(sent, Has.Count.EqualTo(1));
        byte[] body = SnapshotMeterFixture.Snapshot(MeterDialog.Party, [7, 8]);
        Assert.That(s.Handle(ProtocolProfile.Gms2, DialectExtension.MeterOp, body), Is.False);
        Assert.That(s.SnapshotMeter.Has(MeterDialog.Party), Is.False);
        Assert.That(s.Handle(ProtocolProfile.Gms2Extended, DialectExtension.MeterOp, body));
        Assert.That(s.SnapshotMeter.Counts(MeterDialog.Party));
        s.Clear();
        Assert.That(s.SnapshotMeter.Counts(MeterDialog.Party), Is.False);
    }

    /// <summary>The count and the channel on the name tags share a session: each packet reaches its own book, and a bad one of a kind costs the
    /// other kind nothing.</summary>
    [Test]
    public void TheCountAndTheChannelTagsLiveSideBySide()
    {
        var log = new List<string>();
        var s = new ExtendedSession { Log = log.Add };
        byte[] body = SnapshotMeterFixture.Snapshot(MeterDialog.Party, [7, 8]), tag = [.. BitConverter.GetBytes(9), .. BitConverter.GetBytes((short)5)];
        Assert.That(s.Handle(ProtocolProfile.Gms2Extended, GhostTagMessage.Op, tag));
        Assert.That((s.Ghosts.ChannelOf(9), s.SnapshotMeter.Has(MeterDialog.Party)), Is.EqualTo((5, false)));
        Assert.That(s.Handle(ProtocolProfile.Gms2Extended, DialectExtension.MeterOp, body));
        Assert.That((s.Ghosts.ChannelOf(9), s.SnapshotMeter.Of(MeterDialog.Party).Count), Is.EqualTo((5, 2)));
        s.Handle(ProtocolProfile.Gms2Extended, DialectExtension.MeterOp, tag);
        s.Handle(ProtocolProfile.Gms2Extended, GhostTagMessage.Op, body);
        Assert.That((s.Ghosts.ChannelOf(9), s.SnapshotMeter.Of(MeterDialog.Party).Count, log.Count), Is.EqualTo((5, 2, 2)));
        s.Clear();
        Assert.That((s.Ghosts.Count, s.SnapshotMeter.Has(MeterDialog.Party)), Is.EqualTo((0, false)));
    }

    [Test]
    public void ASnapshotAllocatesNothing()
    {
        var b = new SnapshotMeterBook { Clock = static () => 5 };
        byte[] body = SnapshotMeterFixture.Snapshot(MeterDialog.Party, [7, 8, 9, 10, 11, 12, 13, 14, 15, 16]);
        b.Want(MeterDialog.Party, true);
        for (int i = 0; i < 50; i++) { b.Read(body); b.Tick(); }
        long bytes = Alloc.Least(() => { for (int i = 0; i < 1000; i++) { b.Read(body); b.Tick(); } });
        Assert.That(bytes, Is.Zero);
    }
}

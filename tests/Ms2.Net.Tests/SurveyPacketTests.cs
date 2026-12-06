using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>HomeAction kind 5, UISurveyDialog::HandlePacket (@0x140eda1b0, uisurveydialog.cpp) and SendVote (@0x140eda2b0).</summary>
public class SurveyPacketTests
{
    static ByteReader Reader(ByteWriter w) => new(w.Buffer.AsSpan(0, w.Length).ToArray());

    static HomeActionMessage Read(Action<ByteWriter> body)
    {
        var w = new ByteWriter();
        w.WriteByte(5);
        body(w);
        var r = Reader(w);
        var m = HomeActionMessage.Read(r);
        r.ExpectEnd("survey");
        return m;
    }

    [Test]
    public void TheSessionsHomeActionReaderReachesTheSurvey()
    {
        // The session reads HomeAction with HomeActionPacket.Read: kind 5 must reach the survey dialog, not Other.
        var w = new ByteWriter();
        w.WriteByte(5); w.WriteByte(5); w.WriteUnicodeString("voter");
        var r = Reader(w);
        Assert.That(HomeActionPacket.Read(r), Is.EqualTo(new HomeActionPacket.Survey(new SurveyAnswered("voter"))));
        Assert.That(r.Available, Is.EqualTo(0));
        var o = new ByteWriter();
        o.WriteByte(5); o.WriteByte(9);
        Assert.That(HomeActionPacket.Read(Reader(o)), Is.EqualTo(new HomeActionPacket.Other(5, 9)));
    }

    [Test] public void SubZeroHasNoData() => Assert.That(Read(w => w.WriteByte(0)), Is.EqualTo(new SurveyNone()));

    [Test]
    public void SubOneReadsTheNameTheFlagAndTheAnswers()
    {
        var m = (SurveyListing) Read(w => { w.WriteByte(1); w.WriteUnicodeString("Q"); w.WriteByte(1); w.WriteByte(2); w.WriteUnicodeString("a"); w.WriteUnicodeString("b"); });
        Assert.That((m.Name, m.Named, m.Answers), Is.EqualTo(("Q", true, new List<string> { "a", "b" })));
    }

    [Test]
    public void SubTwoAndThreeReadTheirNamesAndFlags()
    {
        Assert.That(Read(w => { w.WriteByte(2); w.WriteUnicodeString("Q"); w.WriteByte(0); }), Is.EqualTo(new SurveyStopped("Q", false)));
        Assert.That(Read(w => { w.WriteByte(3); w.WriteUnicodeString("A"); w.WriteByte(1); w.WriteUnicodeString("B"); w.WriteByte(0); }),
            Is.EqualTo(new SurveyChanged("A", true, "B", false)));
    }

    [Test]
    public void SubFourReadsTheSurveyToAnswer()
    {
        var m = (SurveyStarted) Read(w =>
        {
            w.WriteByte(4); w.WriteLong(0x1122334455); w.WriteLong(77); w.WriteByte(1); w.WriteUnicodeString("Which?");
            w.WriteByte(3); w.WriteUnicodeString("x"); w.WriteUnicodeString("y"); w.WriteUnicodeString("z");
        });
        Assert.That((m.Owner, m.Id, m.Named, m.Text), Is.EqualTo((0x1122334455L, 77L, true, "Which?")));
        Assert.That(m.Answers, Is.EqualTo(new[] { "x", "y", "z" }));
    }

    [Test] public void SubFiveReadsTheName() => Assert.That(Read(w => { w.WriteByte(5); w.WriteUnicodeString("N"); }), Is.EqualTo(new SurveyAnswered("N")));

    [Test]
    public void SubSixReadsTheRowsAndTheVotersOfANamedSurvey()
    {
        var m = (SurveyResult) Read(w =>
        {
            w.WriteByte(6); w.WriteLong(9); w.WriteByte(1); w.WriteUnicodeString("Q"); w.WriteByte(2);
            w.WriteUnicodeString("a"); w.WriteByte(2); w.WriteUnicodeString("v1"); w.WriteUnicodeString("v2");
            w.WriteUnicodeString("b"); w.WriteByte(0);
            w.WriteByte(1); w.WriteUnicodeString("v3");                 // the no answer row: votes, then names, and no text
        });
        Assert.That(m.Rows.Select(r => (r.Answer, r.Votes, string.Join(",", r.Voters))),
            Is.EqualTo(new (string, int, string)[] { ("a", 2, "v1,v2"), ("b", 0, ""), (null, 1, "v3") }));
    }

    [Test]
    public void SubSixOfAnAnonymousSurveyHasNoNames()
    {
        var m = (SurveyResult) Read(w => { w.WriteByte(6); w.WriteLong(9); w.WriteByte(0); w.WriteUnicodeString("Q"); w.WriteByte(1); w.WriteUnicodeString("a"); w.WriteByte(3); w.WriteByte(0); });
        Assert.That(m.Rows.Select(r => r.Votes), Is.EqualTo(new[] { 3, 0 }));
        Assert.That(m.Rows.SelectMany(r => r.Voters), Is.Empty);
    }

    [Test] public void AnotherSubTypeIsOther() => Assert.That(Read(w => w.WriteByte(7)), Is.EqualTo(new HomeActionOther(5, 7)));

    [Test]
    public void TheVoteWritesBothModesTheIdsAndTheAnswer()
    {
        var p = new SurveyVote(0x0102030405060708, 0x1112131415161718, 2);
        var w = new ByteWriter();
        p.Write(w);
        var r = Reader(w);
        Assert.That((r.ReadByte(), r.ReadByte(), r.ReadLong(), r.ReadLong(), r.ReadByte()), Is.EqualTo(((byte) 5, (byte) 5, 0x0102030405060708L, 0x1112131415161718L, (byte) 2)));
        r.ExpectEnd("vote");
        Assert.That(p.Op, Is.EqualTo(Outbound.HomeAction));
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.HomeAction), Is.EqualTo(0x91), "GMS2 sends HomeAction as 0x91, the number the upstream server reads");
    }
}

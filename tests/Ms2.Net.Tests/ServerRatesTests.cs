using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The ServerRates extension (docs/live-rates.md), byte by byte from the document.</summary>
public class ServerRatesTests {
    static readonly ExtensionSet Bit = ExtensionSet.Of(ServerExtension.ServerRates);
    static readonly ServerRateSet Lasting = new(150, 100, 200, 100), Weekend = new(300, 200, 200, 1000);

    static byte[] Body(byte kind, Action<ByteWriter> answer = null, bool may = false, ServerRateSet? always = null, RatesEvent planned = null, long now = 5000, ServerRateSet? current = null) {
        var w = new ByteWriter();
        w.WriteByte(15); w.WriteByte(kind);
        answer?.Invoke(w);
        w.WriteByte((byte) (may ? 1 : 0));
        (always ?? Lasting).Write(w);
        w.WriteByte((byte) (planned != null ? 1 : 0));
        planned?.Rates.Write(w);
        w.WriteLong(now); w.WriteLong(planned?.Start ?? 0); w.WriteLong(planned?.End ?? 0);
        (current ?? Lasting).Write(w);
        return w.ToArray();
    }
    static RatesMessage Read(byte[] body) => RatesMessage.Read(new ByteReader(body));

    [Test] public void TheBitAndTheCommandAreThoseOfTheDocs() {
        Assert.That((int) ServerExtension.ServerRates, Is.EqualTo(16));
        Assert.That((byte) ExtensionCommand.ServerRates, Is.EqualTo(15));
        Assert.That(ExtensionSet.Implemented.Has(ServerExtension.ServerRates), Is.True, "this client asks for it");
    }

    [Test] public void TheStateReads() {
        Assert.That(Read(Body(0)), Is.EqualTo(new RatesMessage(RatesKind.State, true, "", false, Lasting, null, 5000, Lasting)));
        var planned = new RatesEvent(Weekend, 6000, 9000);
        Assert.That(Read(Body(1, may: true, planned: planned)), Is.EqualTo(new RatesMessage(RatesKind.Open, true, "", true, Lasting, planned, 5000, Lasting)));
        Assert.That(Body(0), Has.Length.EqualTo(2 + 1 + 16 + 1 + 24 + 16));
    }

    [Test] public void AnAnswerReadsItsWordFirst() {
        var said = Read(Body(2, w => { w.WriteBool(false); w.WriteUnicodeString("The event's end has passed."); }, may: true));
        Assert.That((said.Kind, said.Done, said.Message, said.Always), Is.EqualTo((RatesKind.Answer, false, "The event's end has passed.", Lasting)));
        Assert.That(Read(Body(2, w => { w.WriteBool(true); w.WriteUnicodeString(""); })).Done, Is.True);
    }

    [Test] public void AKindOfALaterServerIsNotRead() => Assert.That(Read(Body(99)), Is.Null);

    [Test] public void OnlyAConnectionThatAgreedReadsIt() {
        var p = new RawPacket((ushort) 0x7E00, Body(0));
        Assert.That(RatesMessage.Accept(Bit, p), Is.Not.Null);
        Assert.That(RatesMessage.Accept(ExtensionSet.Empty, p), Is.Null);
        Assert.That(RatesMessage.Accept(Bit, new RawPacket((ushort) 0x7E00, [14, 1])), Is.Null, "another command");
    }

    [TestCase(9, 100, 100, 100)] [TestCase(100, 10001, 100, 100)] [TestCase(100, 100, -5, 100)] [TestCase(100, 100, 100, 1001)] [TestCase(0, 100, 100, 100)]
    public void RatesNoServerHasAreRefused(int kill, int quest, int meso, int drop) {
        var wrong = new ServerRateSet(kill, quest, meso, drop);
        Assert.That(() => Read(Body(0, always: wrong)), Throws.InstanceOf<InvalidDataException>());
        Assert.That(() => Read(Body(0, current: wrong)), Throws.InstanceOf<InvalidDataException>());
        Assert.That(() => Read(Body(0, planned: new RatesEvent(wrong, 1, 2))), Throws.InstanceOf<InvalidDataException>());
    }

    [Test] public void TimesAndWordsThatMakeNoSenseAreRefused() {
        Assert.That(() => Read(Body(0, now: -1)), Throws.InstanceOf<InvalidDataException>());
        Assert.That(() => Read(Body(0, now: long.MaxValue)), Throws.InstanceOf<InvalidDataException>());
        Assert.That(DateTimeOffset.FromUnixTimeSeconds(RatesMessage.LastSecond + 1), Is.EqualTo(new DateTimeOffset(9999, 1, 1, 0, 0, 0, TimeSpan.Zero)));
        Assert.That(() => Read(Body(0, now: RatesMessage.LastSecond + 1)), Throws.InstanceOf<InvalidDataException>());
        Assert.That(() => Read(Body(0, planned: new RatesEvent(Weekend, 10, 10))), Throws.InstanceOf<InvalidDataException>());
        Assert.That(() => Read(Body(2, w => { w.WriteBool(true); w.WriteUnicodeString("two\nlines"); })), Throws.InstanceOf<InvalidDataException>());
        Assert.That(() => Read(Body(2, w => { w.WriteBool(true); w.WriteUnicodeString(new string('x', 301)); })), Throws.InstanceOf<InvalidDataException>());
        Assert.That(() => Read([.. Body(0), 0]), Throws.InstanceOf<PacketLayoutException>());
        Assert.That(() => Read(Body(0)[..^1]), Throws.Exception);
    }

    [Test] public void TheRequestHasTheSizeTheServerAsksFor() {
        var w = new ByteWriter();
        new RatesRequest(RatesAction.Event, new ServerRateSet(200, 0, 0, 0), 7, 9).Write(w);
        byte[] bytes = w.ToArray();
        Assert.That(bytes, Has.Length.EqualTo(35), "the server drops every other length");
        Assert.That(bytes, Is.EqualTo((byte[]) [15, 0, 2, 200, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 7, 0, 0, 0, 0, 0, 0, 0, 9, 0, 0, 0, 0, 0, 0, 0]));
    }
}

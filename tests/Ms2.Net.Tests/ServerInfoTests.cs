using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;
using static Ms2.Net.Tests.FakeInfoServer;

namespace Ms2.Net.Tests;

/// <summary>What a server tells of itself for the list (docs/server-extensions.md, ServerInfo): what is asked, and what a stranger's answer may be.</summary>
public class ServerInfoTests {
    static Task<ServerInfoClient> Ask(FakeInfoServer s, CancellationToken stop = default) => ServerInfoClient.Ask("127.0.0.1", s.Port, stop);
    static byte[] File(int length) { var f = new byte[length]; new Random(5).NextBytes(f); return f; }

    [Test] public async Task TheInfoAndThePictureAreAskedForAndNothingElseIsSent() {
        var file = File(40_000);
        using var s = new FakeInfoServer {
            Info = new[] { Answer(Field(1, 37), Field(2, 200), Field(3, "Friendly caf\u00e9"), Field(4, "https://discord.gg/example"), Field(5, "https://example.org"), PictureField(file)) },
            Picture = Pieces(file),
        };
        using (var c = await Ask(s)) {
            Assert.That(c.Info, Is.EqualTo(new ServerInfoAnswer {
                Players = 37, Most = 200, Text = "Friendly caf\u00e9", Discord = "https://discord.gg/example", Website = "https://example.org",
                Picture = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(file)).ToLowerInvariant(), PictureSize = 40_000,
            }));
            Assert.That(await c.Picture(default), Is.EqualTo(file));
        }
        var sent = s.Sent.Single();
        Assert.That(sent.Select(p => p.Op), Is.EqualTo(new[] { (ushort) Outbound.ResponseVersion, (ushort) Outbound.Extension, (ushort) Outbound.Extension }));
        Assert.That(sent[1].Body, Is.EqualTo(new byte[] { 16, 0 }));
        Assert.That(sent[2].Body, Is.EqualTo(new byte[] { 16, 1 }));
        // the version answer asks for this one extension, though the server has another this client knows
        Assert.That(Convert.ToHexString(sent[0].Body), Does.EndWith(Block(ExtensionSet.Of(ServerExtension.ServerInfo))));
    }

    static string Block(ExtensionSet set) { var w = new Maple2.PacketLib.Tools.ByteWriter(); ExtensionBlock.Write(w, set); return Convert.ToHexString(w.Buffer, 0, w.Length); }

    [Test] public async Task AServerWithoutItGetsNotOneByte() {
        foreach (var offer in new ExtensionSet?[] { null, ExtensionSet.Implemented }) {
            using var s = new FakeInfoServer { Offer = offer };
            Assert.That(await Ask(s), Is.Null);
            Assert.That(s.Sent.SelectMany(c => c), Is.Empty);
        }
        Assert.That(ExtensionSet.Implemented.Has(ServerExtension.ServerInfo), Is.False, "a login does not ask for it");
    }

    [Test] public async Task AFieldOfALaterVersionIsSkippedAndNoneIsAnAnswerToo() {
        using var s = new FakeInfoServer { Info = new[] { new byte[] { 16, 9, 1 }, new byte[] { 3, 0 }, Answer((9, new byte[300]), Field(1, 5), (200, Array.Empty<byte>())) } };
        using (var c = await Ask(s)) Assert.That(c.Info, Is.EqualTo(new ServerInfoAnswer { Players = 5 }));
        s.Info = new[] { Answer() };
        using (var c = await Ask(s)) Assert.That(c.Info, Is.EqualTo(new ServerInfoAnswer()));
    }

    [Test] public async Task TheLiveRatesAreTheirOwnFields() {
        static byte[] Rates(params int[] percents) => percents.SelectMany(BitConverter.GetBytes).ToArray();
        using var s = new FakeInfoServer { Info = new[] { Answer(Field(1, 5), (7, Rates(300, 200, 150, 1000)), Field(8, 7200)) } };
        using (var c = await Ask(s)) Assert.That(c.Info, Is.EqualTo(new ServerInfoAnswer { Players = 5, Rates = new ServerRateSet(300, 200, 150, 1000), RatesLeft = 7200 }));
    }

    static IEnumerable<TestCaseData> Broken() {
        TestCaseData Case(string name, byte[] b) => new TestCaseData(b).SetName("BrokenAnswer: " + name);
        yield return Case("another version", AnswerOf(2, Field(1, 5)));
        yield return Case("a number of three bytes", Answer((1, new byte[3])));
        yield return Case("rates of fifteen bytes", Answer((7, new byte[15])));
        yield return Case("rates' seconds of three bytes", Answer((8, new byte[3])));
        yield return Case("a picture without its size", Answer((6, new byte[32])));
        yield return Case("bytes behind the last field", Answer(Field(1, 5)).Append((byte) 0).ToArray());
        yield return Case("a field shorter than it says", Answer(Field(3, "abc"))[..^1]);
        yield return Case("fewer fields than it says", new byte[] { 16, 0, 1, 255, 255 });
        yield return Case("cut off", new byte[] { 16, 0 });
    }

    [TestCaseSource(nameof(Broken))] public async Task ABrokenAnswerIsNone(byte[] answer) {
        using var s = new FakeInfoServer { Info = new[] { answer } };
        Exception e = null;
        try { using var c = await Ask(s); } catch (Exception x) { e = x; }
        Assert.That(e, Is.Not.Null.And.Not.InstanceOf<OperationCanceledException>(), "it ends at once, not when the time is over");
    }

    static IEnumerable<TestCaseData> BrokenPictures() {
        var file = File(3000);
        TestCaseData Case(string name, byte[][] pieces, byte[] said = null, int? size = null) => new TestCaseData(PictureField(said ?? file, size).Item2, pieces).SetName("BrokenPicture: " + name);
        yield return Case("another picture", Pieces(file), File(3001)[1..]);
        yield return Case("out of order", new[] { Piece(1000, file[1000..]), Piece(0, file[..1000]) });
        yield return Case("a piece twice", new[] { Piece(0, file[..1000]), Piece(0, file[..1000]) });
        yield return Case("an empty piece", new[] { Piece(0, Array.Empty<byte>()) });
        yield return Case("longer than said", Pieces(file), size: 2999);
        yield return Case("before its start", new[] { Piece(-1, file) });
        yield return Case("larger than any", Pieces(file), size: ServerInfoClient.MaxPicture + 1);
        yield return Case("no size", Pieces(file), size: 0);
        yield return Case("a negative size", Pieces(file), size: -1);
    }

    [TestCaseSource(nameof(BrokenPictures))] public async Task ABrokenPictureIsNone(byte[] field, byte[][] pieces) {
        using var s = new FakeInfoServer { Info = new[] { Answer((6, field)) }, Picture = pieces };
        using var c = await Ask(s);
        Assert.ThrowsAsync<InvalidDataException>(() => c.Picture(default));
    }

    [Test] public void AServerThatSendsWithoutEndIsLeft() {
        // a packet whose length is more than any info, and packets nobody asked for
        using var s = new FakeInfoServer { Info = Array.Empty<byte[]>(), Raw = new byte[6].Concat(new byte[ServerInfoClient.MaxOther]).ToArray() };
        BitConverter.GetBytes(int.MaxValue).CopyTo(s.Raw, 2);
        Assert.CatchAsync(async () => await Ask(s));
        using var many = new FakeInfoServer { Info = Enumerable.Repeat(new byte[] { 3, 0 }.Concat(new byte[1000]).ToArray(), 100).ToArray() };
        Assert.ThrowsAsync<InvalidDataException>(async () => await Ask(many));
    }

    [Test] public void ASilentServerIsLeftAfterTheTimeAndAtOnceWhenThePageGoes() {
        using var s = new FakeInfoServer { Info = Array.Empty<byte[]>() };
        var t = System.Diagnostics.Stopwatch.StartNew();
        Assert.CatchAsync<OperationCanceledException>(async () => await Ask(s));
        Assert.That(t.ElapsedMilliseconds, Is.GreaterThanOrEqualTo(ServerInfoClient.InfoMs - 100));
        using var page = new CancellationTokenSource();
        var asked = Ask(s, page.Token);
        page.Cancel();
        Assert.CatchAsync<OperationCanceledException>(async () => await asked);
    }
}

using Ms2.Net.Replay;
using Ms2.Tests.TextKeyReferences;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>
/// The one text-key crossing rule (<see cref="TextKeyPass"/>, NiActorManager's throw to PCBase::TextKeyEvent and
/// StateSkill::TextKeyEvent): a key after the last read time and not after the new one; the keys from 0 after an activation; the
/// keys after the last time and up to the new one when a looping sequence wrapped. The old per-actor copies are kept below as
/// references: the own pc's and avatar's (OldTextKeyPasses.cs: OldOwn), another pc's (OldRemote) and an npc's
/// (OldNpc).
/// </summary>
public class TextKeyPassTests
{
        struct Sink : ITextKeySink
    {
        public List<(double, string)> Got;
        public bool Key(double time, string text) { Got.Add((time, text)); return true; }
    }

    static List<(double time, string text)> Keys(params double[] times) =>
        times.Select(t => (t, "k" + t.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture))).ToList();

    static List<string> Walk(List<(double time, string text)> keys, double from, double to, bool wrap)
    {
        var got = new List<(double, string)>();
        var sink = new Sink { Got = got };
        TextKeyPass.Walk(keys, from, to, wrap, ref sink);
        return got.Select(g => g.Item2).ToList();
    }

    [Test]
    public void AKeyOnTheNewTimeIsThrownAKeyOnTheLastTimeWasThrownThen()
    {
        var keys = Keys(0.5, 1.0, 1.5);
        Assert.That(Walk(keys, 0.5, 1.0, false), Is.EqualTo(new[] { "k1" }));
        Assert.That(Walk(keys, 1.0, 1.0, false), Is.Empty, "no time passed (speed 0): nothing");
        Assert.That(Walk(keys, 0.4, 1.5, false), Is.EqualTo(new[] { "k0.5", "k1", "k1.5" }));
    }

    [Test]
    public void AnActivatedSequenceThrowsItsKeysFromZeroAKeyAtZeroToo()
    {
        var keys = Keys(0, 0.2, 0.9);
        Assert.That(Walk(keys, TextKeyPass.FromStart, 0.2, false), Is.EqualTo(new[] { "k0", "k0.2" }));
        Assert.That(Walk(keys, TextKeyPass.FromStart, 0, false), Is.EqualTo(new[] { "k0" }));
        Assert.That(Walk(keys, 0, 0.2, false), Is.EqualTo(new[] { "k0.2" }), "a mark at 0 has thrown the key at 0");
    }

    [Test]
    public void ALoopWrapThrowsTheTailThenTheHeadAndAnythingElseBackwardsNothing()
    {
        var keys = Keys(0.1, 0.5, 0.9);
        // 0.8 -> 0.2 on a looping clip: the keys after 0.8, then the keys up to 0.2 (NiControllerSequence.cpp:546-575)
        Assert.That(Walk(keys, 0.8, 0.2, true), Is.EqualTo(new[] { "k0.9", "k0.1" }));
        Assert.That(Walk(keys, 0.8, 0.2, false), Is.Empty, "a clip that does not loop moved back: no wrap");
        Assert.That(Walk(keys, 0.8, 0.8, true), Is.Empty);
    }

    [Test]
    public void AWrapThrowsTheTailBeforeTheHeadWhateverTheListOrder()
    {
        var keys = Keys(0.1, 0.9);
        var got = new List<(double, string)>();
        var sink = new Sink { Got = got };
        var r = new TextKeyReader();
        r.Advance(keys, 0.8, false, ref sink);
        got.Clear();
        r.Advance(keys, 0.2, r.Backwards(0.2), ref sink);
        Assert.That(got.Select(g => g.Item2), Is.EqualTo(new[] { "k0.9", "k0.1" }), "the key after the 0.8 mark is the tail: it goes first");
        var late = Keys(0.1, 0.5, 0.9);
        Assert.That(Walk(late, 0.4, 0.2, true), Is.EqualTo(new[] { "k0.5", "k0.9", "k0.1" }));
    }

    [Test]
    public void ANullKeyListThrowsNothing()
    {
        var sink = new Sink { Got = new() };
        Assert.That(TextKeyPass.Walk(null, 0, 1, false, ref sink), Is.True);
        Assert.That(sink.Got, Is.Empty);
    }

    [Test]
    public void TheReaderThrowsEachKeyOnceAcrossFrames()
    {
        var keys = Keys(0.1, 0.2, 0.3, 0.4);
        var r = new TextKeyReader();
        var got = new List<(double, string)>();
        var sink = new Sink { Got = got };
        foreach (double pos in new[] { 0.0, 0.15, 0.15, 0.3, 0.45 }) r.Advance(keys, pos, false, ref sink);
        Assert.That(got.Select(g => g.Item2), Is.EqualTo(new[] { "k0.1", "k0.2", "k0.3", "k0.4" }), "speed 0 (a repeated position) throws nothing");
    }

    [Test]
    public void ARestartSeekBackThrowsTheKeysFromZeroToTheNewTime()
    {
        var keys = Keys(0.1, 0.2, 0.3, 0.4);
        var r = new TextKeyReader();
        var got = new List<(double, string)>();
        var sink = new Sink { Got = got };
        r.Advance(keys, 0.35, false, ref sink);
        got.Clear();
        r.Restart();                                  // SetTargetAnimation(..., true) + SetOffset(0.25)
        r.Advance(keys, 0.25, false, ref sink);
        Assert.That(got.Select(g => g.Item2), Is.EqualTo(new[] { "k0.1", "k0.2" }));
        Assert.That(r.Mark, Is.EqualTo(0.25));
    }

    [Test]
    public void ASeekBackWithoutARestartThrowsNothingOnAClipThatDoesNotLoop()
    {
        var keys = Keys(0.1, 0.2, 0.3, 0.4);
        var r = new TextKeyReader();
        var got = new List<(double, string)>();
        var sink = new Sink { Got = got };
        r.Advance(keys, 0.35, false, ref sink);
        got.Clear();
        Assert.That(r.Backwards(0.1), Is.True);
        r.Advance(keys, 0.1, false, ref sink);        // negative dt / a pingpong's return leg
        Assert.That(got, Is.Empty);
        r.Advance(keys, 0.25, false, ref sink);
        Assert.That(got.Select(g => g.Item2), Is.EqualTo(new[] { "k0.2" }), "the forward pass goes on from where it came back to");
    }

    [Test]
    public void ASeekForwardThrowsTheKeysItSkippedOver()
    {
        var keys = Keys(0.1, 0.2, 0.3, 0.4);
        var r = new TextKeyReader();
        var got = new List<(double, string)>();
        var sink = new Sink { Got = got };
        r.Advance(keys, 0.05, false, ref sink);
        r.Advance(keys, 0.35, false, ref sink);       // a seek forward is one long frame: NiControllerSequence throws the keys between
        Assert.That(got.Select(g => g.Item2), Is.EqualTo(new[] { "k0.1", "k0.2", "k0.3" }));
    }

    [Test]
    public void AKeyThatRestartsTheReaderKeepsItsRestartAndTheLaterKeysOfTheFrameStillGo()
    {
        var keys = Keys(0.1, 0.2, 0.3);
        var r = new TextKeyReader();
        var got = new List<string>();
        var sink = new RestartSink { Reader = r, Got = got };
        r.Advance(keys, 0.5, false, ref sink);
        Assert.That(got, Is.EqualTo(new[] { "k0.1", "k0.2", "k0.3" }));
        Assert.That(r.Mark, Is.EqualTo(TextKeyPass.FromStart), "the restart the key asked for is kept");
    }

    struct RestartSink : ITextKeySink
    {
        public TextKeyReader Reader;
        public List<string> Got;
        public bool Key(double time, string text) { Got.Add(text); if (text == "k0.2") Reader.Restart(); return true; }
    }

    [Test]
    public void ASinkThatStopsTheWalkEndsIt()
    {
        var keys = Keys(0.1, 0.2, 0.3);
        var r = new TextKeyReader();
        var got = new List<string>();
        var sink = new StopSink { Got = got };
        Assert.That(r.Advance(keys, 0.5, false, ref sink), Is.False);
        Assert.That(got, Is.EqualTo(new[] { "k0.1", "k0.2" }));
    }

    struct StopSink : ITextKeySink
    {
        public List<string> Got;
        public bool Key(double time, string text) { Got.Add(text); return text != "k0.2"; }
    }

    [Test]
    public void TheLimitEndsThePassAtTheSequencesEndButTheMarkReachesThePosition()
    {
        var keys = Keys(0.5, 1.0, 1.2);
        var r = new TextKeyReader();
        var got = new List<(double, string)>();
        var sink = new Sink { Got = got };
        r.Advance(keys, 1.5, false, ref sink, 1.0);
        Assert.That(got.Select(g => g.Item2), Is.EqualTo(new[] { "k0.5", "k1" }));
        Assert.That(r.Mark, Is.EqualTo(1.5));
    }

    [Test]
    public void APassThroughTheReaderAllocatesNothing()
    {
        var keys = Keys(0.1, 0.2, 0.3, 0.4, 0.5);
        var r = new TextKeyReader();
        var got = new List<(double, string)>(1 << 16);
        var sink = new Sink { Got = got };
        double pos = 0;
        void Frames(int n) { for (int i = 0; i < n; i++) { pos += 1.0 / 60; if (pos > 0.6) pos -= 0.6; r.Advance(keys, pos, r.Backwards(pos), ref sink); } }
        Frames(2000);                                 // warm: the list grows to its size, the methods are compiled
        got.Clear();
        Assert.That(Ms2Godot.Tests.Alloc.Least(() => { Frames(1000); got.Clear(); }), Is.EqualTo(0), "bytes allocated by 1000 frames of the pass");
    }

    static List<(double time, string text)> RandomKeys(Random rng, double len, int n)
    {
        var l = new List<(double, string)>();
        for (int i = 0; i < n; i++)
        {
            // boundary keys: 0, the clip's end, frame multiples; the rest anywhere
            double t = rng.Next(4) switch { 0 => Math.Round(rng.NextDouble() * len * 60) / 60, 1 => 0, 2 => len, _ => rng.NextDouble() * len };
            l.Add((t, "k" + i));
        }
        return l.OrderBy(k => k.Item1).ToList();
    }

    [Test]
    public void TheOwnPcAndAvatarPassEqualsTheOldOnALoopingAndAPlayedOnceClip()
    {
        var rng = new Random(725);
        for (int iter = 0; iter < 300; iter++)
        {
            double len = 0.3 + rng.NextDouble() * 2;
            var keys = RandomKeys(rng, len, 1 + rng.Next(6));
            bool loop = iter % 2 == 0;
            var old = new OldOwn();
            var r = new TextKeyReader();
            double clock = 0, dt = 1.0 / (30 + rng.Next(90));
            for (int f = 0; f < 200; f++)
            {
                clock += dt;
                double pos = loop ? clock % len : Math.Min(clock, len);
                if (f % 57 == 56) { old.Restart(); r.Restart(); }   // a play again
                var want = old.Pass(keys, pos).ToList();
                var got = new List<(double, string)>();
                var sink = new Sink { Got = got };
                bool wrapped = loop && r.Backwards(pos);
                r.Advance(keys, pos, wrapped, ref sink);
                // the old pass threw a wrap's head before its tail; the shared pass throws the tail first (the order has its own
                // test), so only a wrap compares without the order; a forward pass keeps the exact order
                Assert.That(got.Select(g => g.Item2), wrapped ? Is.EquivalentTo(want) : Is.EqualTo(want), $"iter {iter} frame {f} pos {pos:0.####} len {len:0.###}");
            }
        }
    }

    [Test]
    public void AnotherPcPassEqualsTheOldAfterItsFirstFrameWhichNowThrowsTheKeysFromZero()
    {
        var rng = new Random(7250);
        for (int iter = 0; iter < 300; iter++)
        {
            double len = 0.3 + rng.NextDouble() * 2;
            var keys = RandomKeys(rng, len, 1 + rng.Next(6));
            var old = new OldRemote();
            var r = new TextKeyReader();
            double clock = 0, dt = 1.0 / (30 + rng.Next(90));
            bool first = true;
            for (int f = 0; f < 200; f++)
            {
                clock += dt;
                double pos = clock % len;
                if (f % 71 == 70) { old.PlayAction(); r.Restart(); first = true; }   // an action play: the old pass skipped its first frame
                var want = old.Pass(keys, pos).ToList();
                var got = new List<(double, string)>();
                var sink = new Sink { Got = got };
                bool wrapped = r.Backwards(pos);
                r.Advance(keys, pos, wrapped, ref sink);
                if (first)
                {
                    Assert.That(want, Is.Empty, "the old pass threw nothing on the first frame");
                    Assert.That(got.Select(g => g.Item2), Is.EqualTo(keys.Where(k => k.time <= pos).Select(k => k.text)), "the client throws keys 0..pos at the first update");
                    first = false;
                }
                else Assert.That(got.Select(g => g.Item2), wrapped ? Is.EquivalentTo(want) : Is.EqualTo(want), $"iter {iter} frame {f}");   // only a wrap's tail goes first now
            }
        }
    }

    [Test]
    public void AnNpcPassEqualsTheOldCursorWalkFromAnyStartAndAfterARoundsRestart()
    {
        var rng = new Random(72500);
        for (int iter = 0; iter < 300; iter++)
        {
            double len = 0.3 + rng.NextDouble() * 2;
            var keys = RandomKeys(rng, len, 1 + rng.Next(6));
            double begin = rng.Next(3) == 0 ? rng.NextDouble() * len : 0;
            var old = new OldNpc();
            old.Begin(keys, len, begin);
            var r = new TextKeyReader { Mark = begin > 0 ? begin : TextKeyPass.FromStart };
            double pos = begin, dt = 1.0 / (30 + rng.Next(90)) * (0.5 + rng.NextDouble());
            for (int f = 0; f < 300; f++)
            {
                pos += dt;
                if (f % 90 == 89) { pos = rng.NextDouble() * len * 0.5; old.Restart(); r.Restart(); }   // a next round
                var want = old.Pass(pos).ToList();
                var got = new List<(double, string)>();
                var sink = new Sink { Got = got };
                r.Advance(keys, pos, false, ref sink, len);
                Assert.That(got.Select(g => g.Item2), Is.EqualTo(want), $"iter {iter} frame {f} pos {pos:0.####}");
            }
        }
    }

    [Test]
    public void ASeekBetweenFramesThrewAWrapOfTheOldRemotePassAndThrowsFromZeroNow()
    {
        var keys = Keys(0.1, 0.2, 0.3);
        // SeekCast to 0.05 between two frames: the old pass cleared its seek flag as the next walk began, so that frame read
        // 0.25 -> 0.05 as a wrap and threw the key after 0.25 again
        var old = new OldRemote();
        old.PlaySkill();
        old.Pass(keys, 0.25).ToList();
        old.Seek();
        Assert.That(old.Pass(keys, 0.05).ToList(), Is.EqualTo(new[] { "k0.3" }), "the old pass's spurious wrap");
        var r = new TextKeyReader();
        var got = new List<(double, string)>();
        var sink = new Sink { Got = got };
        r.Advance(keys, 0.25, false, ref sink);
        got.Clear();
        r.Restart();                                  // SeekCast
        r.Advance(keys, 0.05, r.Backwards(0.05), ref sink);
        Assert.That(got, Is.Empty, "no key is before 0.05");
        r.Advance(keys, 0.25, false, ref sink);
        Assert.That(got.Select(g => g.Item2), Is.EqualTo(new[] { "k0.1", "k0.2" }), "the keys after the seek are thrown once more");
    }

    [Test]
    public void AnOwnPcBlendHoldThrowsTheKeyAtZeroOnceAndTheSeekToZeroDoesNotRestart()
    {
        // PlaySequence restarts the mark when the blend begins; the destination stays at 0 for the hold, and TickBlendHold's
        // Seek(0) is no new activation (NiControllerSequence.cpp:389-406 does not re-arm the first throw), so k0 goes out once
        var keys = Keys(0, 0.1, 0.9);
        var r = new TextKeyReader();
        var got = new List<(double, string)>();
        var sink = new Sink { Got = got };
        r.Restart();
        for (int i = 0; i < 5; i++) r.Advance(keys, 0, r.Backwards(0), ref sink);   // the hold: the position stays at 0
        Assert.That(got.Select(g => g.Item2), Is.EqualTo(new[] { "k0" }), "the key at 0 is thrown on the first update only");
        r.Advance(keys, 0, r.Backwards(0), ref sink);   // the hold's end: Seek(0) and the pass
        r.Advance(keys, 0.05, false, ref sink);
        Assert.That(got.Select(g => g.Item2), Is.EqualTo(new[] { "k0" }), "no restart at the hold's end: k0 is not thrown again");
        r.Advance(keys, 0.2, false, ref sink);
        Assert.That(got.Select(g => g.Item2), Is.EqualTo(new[] { "k0", "k0.1" }));
    }

    [Test]
    public void ABackwardMoveOnAClipThatDoesNotLoopThrewAWrapOfTheOldPassAndThrowsNothingNow()
    {
        // the return leg of a ping-pong clip (our mapping of kf cycle 1, not a Gamebryo sequence shape: a sequence there is
        // LOOP or CLAMP) is a clip whose LoopMode is not Linear
        var keys = Keys(0.1, 0.9);
        var old = new OldOwn();
        old.Pass(keys, 0.5).ToList();
        Assert.That(old.Pass(keys, 0.4).ToList(), Is.EqualTo(new[] { "k0.1", "k0.9" }), "the old pass read any move back as a wrap");
        var r = new TextKeyReader();
        var got = new List<(double, string)>();
        var sink = new Sink { Got = got };
        r.Advance(keys, 0.5, false, ref sink);
        got.Clear();
        r.Advance(keys, 0.4, false /* the clip's LoopMode is not Linear */, ref sink);
        Assert.That(got, Is.Empty);
    }
}

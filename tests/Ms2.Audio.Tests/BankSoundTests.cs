using System.Collections.Concurrent;
using Ms2.Audio;
using NUnit.Framework;

namespace Ms2.Audio.Tests;

/// <summary>
/// What the game reads of a bank sound the engine plays from its own bytes: its size before it is read, and its channels, which
/// a sound that was not read ahead starts without (<see cref="StereoChannels.Unmeasured"/>).
/// </summary>
[DataFixture]
public class BankSoundTests
{
    static List<SoundClip> EventClips()
    {
        var d = DataSets.Dir();
        var dir = string.IsNullOrEmpty(d) ? null : Path.Combine(d, "Sound");
        if (!Directory.Exists(dir)) Assert.Ignore($"{DataSets.Var} has no Sound folder");
        var lib = SoundLibrary.Shared(dir);
        var fev = FevProject.Load(Path.Combine(dir, "MS2Sound.fev"));
        var clips = new Dictionary<(string, string), SoundClip>();
        foreach (var e in fev.AllEvents)
            if (e.Rolloff != null)
                foreach (var c in lib.ResolveEventClips(e.FullPath) ?? [])
                    if (c is { Rolloff: not null, PayloadBytes: > 0 }) clips.TryAdd((c.BankFile, c.Name), c);
        return clips.Values.ToList();
    }

    /// <summary>The read-ahead's budget counts a sound by its size before anything reads it.</summary>
    [Test, GameData]
    public void ASoundsSizeIsKnownBeforeItIsRead()
    {
        var clips = EventClips();
        Assert.That(clips, Has.Count.GreaterThan(1000));
        foreach (var c in clips.Where((_, i) => i % 40 == 0))
        {
            long before = c.PayloadBytes;
            Assert.That(before, Is.EqualTo(c.Mp3.Length), c.Name);
            Assert.That(c.PayloadBytes, Is.EqualTo(before), c.Name);
        }
    }

    /// <summary>A sound read ahead for the disk's sake only: all its bytes pass the buffer, none stays with the clip, and one that
    /// has its bytes already is not read again.</summary>
    [Test, GameData]
    public void ASoundReadThroughIsNotKept()
    {
        var d = DataSets.Dir();
        var dir = string.IsNullOrEmpty(d) ? null : Path.Combine(d, "Sound");
        if (!Directory.Exists(dir)) Assert.Ignore($"{DataSets.Var} has no Sound folder");
        var lib = new SoundLibrary(dir);   // its own: a shared one's clips may have their bytes
        var clips = EventResolveCostTests.FootstepEvents().SelectMany(p => lib.ResolveEventClips(p) ?? []).Where(c => c is { PayloadBytes: > 0 }).Distinct().Take(20).ToList();
        Assert.That(clips, Is.Not.Empty);
        var buffer = new byte[1000];   // shorter than a sound: read in pieces
        foreach (var c in clips)
        {
            Assert.That(c.ReadThrough(buffer), Is.EqualTo(c.PayloadBytes), c.Name);
            Assert.That(c.PayloadRead, Is.False, c.Name);
            Assert.That(c.Mp3, Has.Length.EqualTo(c.PayloadBytes), c.Name);
            Assert.That(c.ReadThrough(buffer), Is.Zero, c.Name);
        }
    }

    /// <summary>A sound's measured channels are every clip's of that sound and nobody else's: another data folder may have a bank
    /// and a sound of the same names with other channels.</summary>
    [Test]
    public void MeasuredChannelsStayWithTheirBank()
    {
        var root = Directory.CreateTempSubdirectory("ms2-bank-").FullName;
        try
        {
            Fsb5 Bank(string folder)
            {
                var path = Path.Combine(Directory.CreateDirectory(Path.Combine(root, folder)).FullName, "Same.fsb");
                using (var w = new BinaryWriter(File.Create(path)))
                {
                    w.Write("FSB5"u8);
                    foreach (int v in new[] { 1, 1, 8, 9, 16, Fsb5.ModeMpeg }) w.Write(v);   // version, sounds, header, names, data, mode
                    w.Write(new byte[32]);
                    w.Write((ulong)(8 << 1 | 1 << 5) | 1152UL << 34);   // 44100 Hz, stereo
                    w.Write(4);
                    w.Write("Harp\0"u8);
                    w.Write(new byte[16]);
                }
                return new Fsb5(path);
            }
            static SoundClip Clip(Fsb5 bank) { var c = new SoundClip(); c.PayloadFrom(bank, bank.Find("Harp")); return c; }
            Fsb5 one = Bank("one"), other = Bank("other");
            var own = new StereoChannels(0.25f, 0.75f);
            Assert.That(Clip(one).MeasuredChannels, Is.Null);
            Clip(one).MeasuredChannels = own;
            Assert.That(Clip(one).MeasuredChannels, Is.EqualTo(own), "another clip of the sound");
            Assert.That(Clip(other).BankFile, Is.EqualTo(Clip(one).BankFile));
            Assert.That(Clip(other).MeasuredChannels, Is.Null, "the same names in another folder");
        }
        finally { Directory.Delete(root, true); }
    }

    /// <summary>
    /// How far a stereo sound's level and side are from their own while it plays unmeasured (after a first play that was not read
    /// ahead: until a pool thread has decoded the whole sound, 6 ms for the median one and 0.15 s for the longest, then it moves to its own): over every 3D event's stereo sound, at 300 to 3000 from the listener, ahead and to both sides.
    /// </summary>
    [Test, GameData]
    public void AnUnmeasuredStereoSoundIsCloseToItsOwnLevel()
    {
        var level = new ConcurrentBag<float>();
        var strength = new ConcurrentBag<float>();
        var channels = new ConcurrentBag<StereoChannels>();
        Parallel.ForEach(EventClips().Where(c => c.Channels == 2), new ParallelOptions { MaxDegreeOfParallelism = 4 }, c =>
        {
            if (MpegStream.Open(c.Mp3) is not { Channels: 2 } s) return;
            var own = s.Stereo();
            channels.Add(own);
            float worst = 0, pan = 0;
            foreach (float at in new[] { 300f, 1000f, 1500f, 3000f })
            {
                float l = c.Rolloff.PanLevelAt(at);
                foreach (float side in new[] { -1f, 0f, 1f })
                    worst = MathF.Max(worst, MathF.Abs(20 * MathF.Log10(
                        Player3DOutput.PanLevelGain(l, StereoChannels.Unmeasured, side) / Player3DOutput.PanLevelGain(l, own, side))));
                pan = MathF.Max(pan, MathF.Abs(Player3DOutput.PanningStrength(l, StereoChannels.Unmeasured.Correlation)
                    - Player3DOutput.PanningStrength(l, own.Correlation)));
            }
            level.Add(worst);
            strength.Add(pan);
        });
        static float At(IEnumerable<float> v, double p) { var a = v.Order().ToArray(); return a[(int)((a.Length - 1) * p)]; }
        var rho = channels.Select(c => c.Correlation).ToArray();
        TestContext.Out.WriteLine($"{DataSets.Var}: {level.Count} stereo sounds; correlation 1 % {At(rho, .01):F2}, 10 % {At(rho, .1):F2}, median {At(rho, .5):F2}, " +
            $"90 % {At(rho, .9):F2}, 99 % {At(rho, .99):F2}; left share median {At(channels.Select(c => c.LeftShare), .5):F2}; " +
            $"level off by median {At(level, .5):F2}, 90 % {At(level, .9):F2}, 99 % {At(level, .99):F2}, most {At(level, 1):F2} dB; " +
            $"panning strength off by median {At(strength, .5):F2}, 90 % {At(strength, .9):F2}, most {At(strength, 1):F2}");
        Assert.That(level, Has.Count.GreaterThan(400));
        Assert.That(At(level, .9), Is.LessThan(1.5f), "nine of ten");
    }
}

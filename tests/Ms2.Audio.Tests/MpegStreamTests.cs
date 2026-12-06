using System.Diagnostics;
using System.Runtime.InteropServices;
using Ms2.Audio;
using NUnit.Framework;

namespace Ms2.Audio.Tests;

/// <summary>
/// The field's music and ambient loops played from their compressed frames (<see cref="MpegStream"/>) against the decoded
/// PCM their streams held before: every sample the same, read in one go, from a start mid-payload, across a loop's seam and
/// through a fade-in, for every music and ambient bank sample of MS2_DATA and MS2_GMS2_DATA.
/// </summary>
[NonParallelizable]
[DataFixture]
public class MpegStreamTests
{
    const float Scale = 1f / 32768f;

    static IEnumerable<(string Name, byte[] Mpeg)> Samples(params string[] banks)
    {
        var d = DataSets.Dir();
        if (string.IsNullOrEmpty(d) || !Directory.Exists(Path.Combine(d, "Sound"))) Assert.Ignore($"{DataSets.Var} has no Sound folder");
        foreach (var name in banks)
        {
            var path = Path.Combine(d, "Sound", name);
            if (!File.Exists(path)) continue;
            var bank = new Fsb5(path);
            using var f = File.OpenRead(path);
            foreach (var s in bank.Samples)
            {
                var b = new byte[s.DataSize];
                f.Position = s.DataOffset;
                f.ReadExactly(b);
                yield return ($"{name}:{s.Name}", b);
            }
        }
    }

    static readonly string[] MusicBanks = { "MS2Sound_BGM.fsb", "MS2Sound_BGM2.fsb", "MS2Sound_BGM3.fsb", "MS2Sound_BGM4.fsb" };
    static readonly string[] AmbientBanks = { "MS2Sound_AMB.fsb" };

    static float[] Read(MpegStreamCursor c, int frames, int step)
    {
        var all = new float[frames * 2];
        var chunk = new float[step * 2];
        int at = 0;
        while (at < frames)
        {
            int n = c.Read(chunk, Math.Min(step, frames - at));
            if (n == 0) break;
            chunk.AsSpan(0, n * 2).CopyTo(all.AsSpan(at * 2));
            at += n;
        }
        return at == frames ? all : all[..(at * 2)];
    }

    /// <summary>The first frame where <paramref name="got"/> (stereo floats) is not <paramref name="pcm"/> (16-bit, its
    /// channels) from frame <paramref name="from"/> as the stream reads it; -1 when all match.</summary>
    static long FirstDiff(ReadOnlySpan<float> got, ReadOnlySpan<short> pcm, int channels, Func<long, long> frameOf, long from)
    {
        for (long i = 0; i < got.Length / 2; i++)
        {
            long f = frameOf(from + i);
            float l = pcm[(int)(f * channels)] * Scale, r = channels == 2 ? pcm[(int)(f * channels + 1)] * Scale : l;
            if (got[(int)(i * 2)] != l || got[(int)(i * 2 + 1)] != r) return i;
        }
        return -1;
    }

    /// <summary>
    /// Every music and ambient bank sample read through, then started at every 61st MPEG frame and the last two (at a frame's
    /// start and mid-frame), against <see cref="MpegFrameRun.Whole"/>: the same samples, and every frame gives the samples its
    /// header says (so positions stay on the frame grid).
    /// </summary>
    [Test, GameData]
    public void EveryMusicAndAmbientSampleReadsAsItsWholeDecode()
    {
        var problems = new List<string>();
        int samples = 0, starts = 0, kept = 0;
        long frames = 0;
        double openMs = 0, openMax = 0;
        var buf = new float[48000 * 2];
        foreach (var (name, mpeg) in Samples([.. MusicBanks, .. AmbientBanks]))
        {
            long t0 = Stopwatch.GetTimestamp();
            var s = MpegStream.Open(mpeg);
            double ms = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
            openMs += ms;
            openMax = Math.Max(openMax, ms);
            if (s == null) { kept++; continue; }
            samples++;
            var run = MpegFrameRun.Open(mpeg);
            var whole = MemoryMarshal.Cast<byte, short>(run.Whole());
            if (whole.Length != s.Frames * s.Channels) { problems.Add($"{name}: {whole.Length / s.Channels} decoded frames, the headers have {s.Frames}"); continue; }
            frames += s.Frames;
            var c = new MpegStreamCursor(s, 0, false);
            var all = Read(c, s.Frames + 10, 4096);
            if (all.Length != s.Frames * 2 || !c.Ended) problems.Add($"{name}: read {all.Length / 2} of {s.Frames}, ended {c.Ended}");
            else if (FirstDiff(all, whole, s.Channels, f => f, 0) is var d and >= 0) problems.Add($"{name}: frame {d} differs read through");
            for (int k = 0; k < s.MpegFrames; k++)
            {
                if (k % 61 != 0 && k < s.MpegFrames - 2) continue;
                foreach (int into in new[] { 0, s.FrameSamples / 2 + 7 })
                {
                    long at = (long)k * s.FrameSamples + into;
                    c.Seek(at);
                    int want = (int)Math.Min(buf.Length / 2, s.Frames - at);
                    int n = c.Read(buf, want);
                    starts++;
                    if (n != want) problems.Add($"{name}: start at {at} read {n} of {want}");
                    else if (FirstDiff(buf.AsSpan(0, n * 2), whole, s.Channels, f => f, at) is var e and >= 0) problems.Add($"{name}: start at {at}, frame {e} after differs");
                }
            }
            if (problems.Count > 60) break;
        }
        TestContext.Progress.WriteLine($"{DataSets.Var}: {samples} music and ambient samples streamed ({frames / 44100.0 / 3600:F2} h at 44.1 kHz), {starts} starts mid-payload checked, {kept} kept as PCM; open (the frame offsets) {openMs / Math.Max(1, samples + kept):F3} ms average, {openMax:F2} ms longest; {problems.Count} problems");
        Assert.That(problems, Is.Empty, string.Join("\n", problems.Take(60)));
        Assert.That(samples, Is.GreaterThan(0));
    }

    /// <summary>
    /// A loop with a fade-in read as the stream <see cref="EventLoopPcm.Decode"/> bakes and the engine plays it: the faded first
    /// pass, then its loop range over and over. Three passes of every ambient sample read in steps that do not divide its
    /// length (so reads span the seam), and starts at its <see cref="EventFadeIn.LoopPosition"/>s (a loop heard again after
    /// its silent distance), against the baked bytes; and the channels the 3D gain takes, from the stream's one pass.
    /// </summary>
    [Test, GameData]
    public void EveryAmbientLoopReadsAsItsBakedStreamAcrossTheSeam([Values(0, 20, 1000)] int fadeInMs)
    {
        var problems = new List<string>();
        int loops = 0;
        var pcmMb = new List<double>();
        foreach (var (name, mpeg) in Samples(AmbientBanks))
        {
            var s = MpegStream.Open(mpeg);
            if (s == null) continue;
            loops++;
            pcmMb.Add(s.Frames * s.Channels * 2 / 1048576.0);
            var baked = EventLoopPcm.Decode(mpeg, fadeInMs);
            try
            {
                var bytes = MemoryMarshal.Cast<byte, short>(baked.Bytes);
                int lb = baked.LoopBegin, le = baked.LoopEnd, ch = baked.Channels;
                long FrameOf(long t) => t < le ? t : lb + (t - lb) % (le - lb);
                var c = new MpegStreamCursor(s, EventFadeIn.Frames(fadeInMs, s.Rate), true);
                if ((c.LoopBegin, c.LoopEnd) != (lb, le)) { problems.Add($"{name}: loop [{c.LoopBegin}, {c.LoopEnd}) baked [{lb}, {le})"); continue; }
                var three = Read(c, le + 2 * (le - lb), 3001);
                if (FirstDiff(three, bytes, ch, FrameOf, 0) is var d and >= 0) problems.Add($"{name} fade {fadeInMs}: frame {d} of three passes differs");
                foreach (double elapsed in new[] { 0.37, s.Seconds - 0.01, s.Seconds * 1.5 + 0.2, s.Seconds * 7.3 })
                {
                    long at = (long)Math.Round(EventFadeIn.LoopPosition(elapsed, lb, le, s.Rate) * s.Rate);
                    c.Seek(at);
                    var got = Read(c, Math.Min(le - lb, 30000), 2047);
                    if (FirstDiff(got, bytes, ch, FrameOf, at) is var e and >= 0) problems.Add($"{name} fade {fadeInMs}: start at {at}, frame {e} after differs");
                }
                if (fadeInMs == 0 && s.Stereo() != baked.Stereo) problems.Add($"{name}: channels {s.Stereo()} from the stream, {baked.Stereo} from the PCM");
            }
            finally { baked.Release(); }
            if (problems.Count > 60) break;
        }
        TestContext.Progress.WriteLine($"{DataSets.Var} fade {fadeInMs} ms: {loops} ambient loops ({pcmMb.Sum():F1} MB as PCM; over 1/2/4/8 MB: "
            + $"{string.Join("/", new[] { 1, 2, 4, 8 }.Select(m => $"{pcmMb.Count(x => x > m)} ({pcmMb.Where(x => x > m).Sum():F0} MB)"))}); {problems.Count} problems");
        Assert.That(problems, Is.Empty, string.Join("\n", problems.Take(60)));
        Assert.That(loops, Is.GreaterThan(0));
    }

    /// <summary>
    /// What a voice costs: the decode time per second of sound (a music segment and the longest ambient loop, read in the
    /// voice's 2048-frame steps), and no allocation once the cursor is made.
    /// </summary>
    [Test, GameData]
    public void AStreamedVoiceDecodesFarFasterThanItPlaysAndAllocatesNothing()
    {
        var picks = Samples(MusicBanks).Take(3).Concat(Samples(AmbientBanks).OrderByDescending(x => x.Mpeg.Length).Take(1)).ToList();
        var chunk = new float[2048 * 2];
        foreach (var (name, mpeg) in picks)
        {
            var s = MpegStream.Open(mpeg);
            if (s == null) continue;
            var c = new MpegStreamCursor(s, 0, true);
            c.Read(chunk, 2048);
            int reads = (int)Math.Min(s.Frames / 2048, s.Rate * 20L / 2048);
            long alloc = AllocatedBytes.LeastOf(3, () =>
            {
                c.Seek(0);
                for (int i = 0; i < 50; i++) c.Read(chunk, 2048);
            });
            var sw = Stopwatch.StartNew();
            c.Seek(0);
            for (int i = 0; i < reads; i++) c.Read(chunk, 2048);
            sw.Stop();
            double sec = reads * 2048.0 / s.Rate, msPerSec = sw.Elapsed.TotalMilliseconds / sec;
            TestContext.Progress.WriteLine($"{DataSets.Var} {name}: {s.Rate} Hz x{s.Channels}, {s.Seconds:F1} s ({s.Mpeg.Length / 1048576.0:F2} MB payload, {s.Frames * s.Channels * 2 / 1048576.0:F2} MB as PCM): "
                + $"{msPerSec:F2} ms decode per second of sound over {sec:F1} s; {alloc} B allocated per 50 reads");
            Assert.That(alloc, Is.Zero, name);
            Assert.That(msPerSec, Is.LessThan(100), $"{name}: decoding must run far faster than the sound plays");
        }
    }
}

using NLayer;

namespace Ms2.Audio;

/// <summary>
/// A bank payload played as a stream: its compressed frames, decoded a frame at a time as the voice needs them, in place of
/// the whole sound's 16-bit PCM in a stream of its own (a field's music segment is 10-30 MB of PCM, a long ambient loop up to
/// 20 MB; the payload is a tenth of that). What a <see cref="MpegStreamCursor"/> reads is, sample for sample, the PCM
/// <see cref="MpegFrameRun.Whole"/> gives: the same frames through the same decoder, its state from the frames before.
/// Layer II (and I) frames take nothing from earlier frames' bytes; the decoder's only memory is its synthesis filter's
/// last 16 steps, and each frame runs 36 (12 for layer I), so a start at frame k clears it and decodes the <see cref="WarmUp"/>
/// frames before it first and gives frame k's samples as a run from the payload's start does (MpegStreamTests sweeps every
/// frame of every bank sample). Immutable once opened, so any number of voices can read one.
/// </summary>
public sealed class MpegStream
{
    /// <summary>Frames decoded and dropped before a start mid-payload, for the decoder's state.</summary>
    public const int WarmUp = 2;

    readonly int[] offsets;

    MpegStream(byte[] mpeg, int[] offsets, int rate, int channels, int frameSamples)
    {
        Mpeg = mpeg;
        // the first frame's header (without its CRC) and no bits after it: every subband's allocation 0, so the frame's
        // samples are all zero and its synthesis steps fill the decoder's filter with zeros, the state of a new decoder
        // (NLayer's own Reset drops the filter's arrays, made again on the next frame)
        var (length, _) = MpegDecoder.Frame(mpeg, 0);
        Silence = new byte[length];
        mpeg.AsSpan(0, 4).CopyTo(Silence);
        Silence[1] |= 1;
        this.offsets = offsets;
        Rate = rate;
        Channels = channels;
        FrameSamples = frameSamples;
    }

    public byte[] Mpeg { get; }
    /// <summary>A frame of silence in the payload's format, decoded to clear the decoder's state.</summary>
    internal byte[] Silence { get; }
    public int Rate { get; }
    public int Channels { get; }
    /// <summary>PCM frames per MPEG frame (1152 for layer II).</summary>
    public int FrameSamples { get; }
    /// <summary>The payload's MPEG frames.</summary>
    public int MpegFrames => offsets.Length;
    /// <summary>The sound's length in PCM frames (<see cref="MpegFrameRun.SampleCount"/> / channels).</summary>
    public int Frames => offsets.Length * FrameSamples;
    public double Seconds => (double)Frames / Rate;
    /// <summary>The bytes this stream keeps besides the payload (the frame offsets).</summary>
    public int IndexBytes => offsets.Length * sizeof(int);

    internal int Offset(int frame) => offsets[frame];

    /// <summary>The stream of a bank payload; null where <see cref="MpegFrameRun.Open(byte[])"/> is null (those keep their
    /// decoded PCM).</summary>
    public static MpegStream Open(byte[] mpeg)
    {
        if (mpeg == null) return null;
        var run = MpegFrameRun.Open(mpeg);
        if (run == null) return null;
        var offsets = new int[run.SampleCount / run.Channels / run.FrameSamples];
        for (int i = 0, at = 0; i < offsets.Length; i++)
        {
            offsets[i] = at;
            at += MpegDecoder.Frame(mpeg, at).Length;
        }
        return new MpegStream(mpeg, offsets, run.Rate, run.Channels, run.FrameSamples);
    }

    /// <summary>The sound's channels (<see cref="Player3DOutput.Channels(ReadOnlySpan{short}, int)"/> of its PCM): one decode
    /// pass with nothing kept, the same sums in the same order.</summary>
    public StereoChannels Stereo()
    {
        if (Channels != 2) return StereoChannels.Mono;
        var c = new MpegStreamCursor(this, 0, false);
        var sums = new StereoSums();
        while (c.NextFrame(out var pcm)) sums.Add(pcm);
        return sums.Result;
    }
}

/// <summary>
/// One voice's place in a <see cref="MpegStream"/>: reads the sound from a PCM frame on, as interleaved stereo floats (a
/// mono sound in both channels), each sample the 16-bit PCM value / 32767.0 as Godot's 16-bit stream data is read
/// (AudioStreamPlaybackWAV::_mix_internal: final / 32767.0, so a voice hears the samples the decoded stream gave). Two kinds
/// of play: once to the end, or a loop. A loop with a fade-in of n frames is the stream <see cref="EventFadeIn.BakeInPlace"/>
/// makes, its frame t the sound's frame t mod length at gain <see cref="EventFadeIn.Gain"/>(t, n): the faded first pass,
/// then the loop range [n, n + length), the sound rotated to start at n, played over and over. Positions are in that
/// stream's frames, so a loop's start or <see cref="Seek"/> takes the position its baked stream would play from. Not
/// thread safe: one reader at a time.
/// </summary>
public sealed class MpegStreamCursor
{
    readonly MpegStream source;
    readonly MpegDecoder.FrameReader frame, silence;
    readonly MpegFrameDecoder decoder = new();
    readonly float[] decoded;
    readonly short[] pcm;
    readonly bool loops;
    readonly int fadeFrames;
    /// <summary>The next MPEG frame to decode, and the PCM frames of the current one already read.</summary>
    int next, used;
    /// <summary>PCM frames in <see cref="pcm"/> (one MPEG frame's), 0 before the first decode.</summary>
    int have;
    long position;

    public MpegStreamCursor(MpegStream source, int fadeFrames, bool loops)
    {
        this.source = source;
        this.loops = loops;
        this.fadeFrames = Math.Max(0, fadeFrames);
        frame = new MpegDecoder.FrameReader(source.Mpeg);
        silence = new MpegDecoder.FrameReader(source.Silence);
        decoded = new float[source.FrameSamples * source.Channels];
        pcm = new short[source.FrameSamples * source.Channels];
    }

    public MpegStream Source => source;
    public bool Loops => loops;
    public int FadeFrames => fadeFrames;
    /// <summary>The baked stream's loop range (<see cref="EventFadeIn.BakeInPlace"/>'s); [0, length) without a fade.</summary>
    public int LoopBegin => loops ? fadeFrames : 0;
    public int LoopEnd => loops ? fadeFrames + source.Frames : source.Frames;
    /// <summary>The frame the next read starts at, in the baked stream's frames (inside the loop range once past it).</summary>
    public long Position => position;
    /// <summary>A sound played once has been read to its end.</summary>
    public bool Ended => !loops && position >= source.Frames;

    /// <summary>Moves to <paramref name="at"/> (the baked stream's frames; past the end of a sound played once: its end;
    /// a loop's position past its range wraps into it, as the baked stream's would).</summary>
    public void Seek(long at)
    {
        at = Math.Max(0, at);
        if (loops && at >= LoopEnd) at = LoopBegin + (at - LoopBegin) % source.Frames;
        else if (!loops) at = Math.Min(at, source.Frames);
        position = at;
        long t = at % source.Frames;
        int k = (int)(t / source.FrameSamples);
        // the frame's samples as a run from the payload's start gives them: the frames before it decoded and dropped
        Clear();
        next = Math.Max(0, k - MpegStream.WarmUp);
        while (next < k) DecodeNext();
        have = 0;
        used = 0;
        if (at >= source.Frames && !loops) return;
        DecodeNext();
        used = (int)(t - (long)k * source.FrameSamples);
    }

    /// <summary>Reads up to <paramref name="frames"/> PCM frames into <paramref name="stereo"/> (left, right, ...); fewer
    /// only where a sound played once ends. Returns the frames read.</summary>
    public int Read(Span<float> stereo, int frames)
    {
        frames = Math.Min(frames, stereo.Length / 2);
        int read = 0, ch = source.Channels;
        while (read < frames)
        {
            if (used >= have && !Advance()) break;
            int run = Math.Min(frames - read, have - used);
            int o = read * 2, s = used * ch;
            long t = position;
            if (t < fadeFrames)
            {
                // the fade's frames, rounded as BakeInPlace rounds them
                run = (int)Math.Min(run, fadeFrames - t);
                for (int i = 0; i < run; i++, t++, s += ch, o += 2)
                {
                    float g = EventFadeIn.Gain((int)t, fadeFrames);
                    float l = Sample((short)(int)MathF.Round(pcm[s] * g));
                    stereo[o] = l;
                    stereo[o + 1] = ch == 2 ? Sample((short)(int)MathF.Round(pcm[s + 1] * g)) : l;
                }
            }
            else if (ch == 2)
                for (int i = 0; i < run * 2; i++) stereo[o + i] = Sample(pcm[s + i]);
            else
                for (int i = 0; i < run; i++, o += 2) stereo[o] = stereo[o + 1] = Sample(pcm[s + i]);
            used += run;
            read += run;
            position += run;
            if (loops && position >= LoopEnd) position = LoopBegin;
        }
        return read;
    }

    /// <summary>A 16-bit sample as the engine reads a 16-bit stream's (AudioStreamPlaybackWAV::_mix_internal, final / 32767.0
    /// in double, stored as float): the same float, so the streamed voice and the stream it replaces mix the same.</summary>
    public static float Sample(short x) => (float)(x / 32767.0);

    /// <summary>The next MPEG frame's 16-bit PCM, for a pass over the sound played once; false at its end.</summary>
    internal bool NextFrame(out ReadOnlySpan<short> samples)
    {
        samples = default;
        if (next >= source.MpegFrames) return false;
        DecodeNext();
        samples = pcm.AsSpan(0, have * source.Channels);
        position += have;
        return true;
    }

    /// <summary>Decodes the frame after the one read out; false at the end of a sound played once. A loop's next frame
    /// after the last is the first, decoded as a run from the start decodes it.</summary>
    bool Advance()
    {
        if (next >= source.MpegFrames)
        {
            if (!loops) return false;
            Clear();
            next = 0;
        }
        DecodeNext();
        used = 0;
        return have > 0;
    }

    /// <summary>The decoder's state as a new decoder's, without NLayer's Reset (which drops its filter's arrays, made
    /// again on the next frame): a frame of silence decoded and dropped.</summary>
    void Clear()
    {
        // a layer I frame runs 12 of the filter's 16 steps: two of them
        for (int i = source.FrameSamples < 16 * 32 ? 2 : 1; i > 0; i--)
        {
            silence.At(0);
            decoder.DecodeFrame(silence, decoded, 0);
        }
    }

    void DecodeNext()
    {
        frame.At(source.Offset(next++));
        int n = decoder.DecodeFrame(frame, decoded, 0);
        // a frame giving fewer samples than its header says is padded with silence, so positions stay on the frame grid
        // (MpegStreamTests: no bank frame does)
        for (int k = 0; k < n; k++) pcm[k] = (short)Math.Clamp((int)MathF.Round(decoded[k] * 32767f), short.MinValue, short.MaxValue);
        if (n < pcm.Length) Array.Clear(pcm, n, pcm.Length - n);
        have = source.FrameSamples;
    }
}

/// <summary><see cref="Player3DOutput.Channels(ReadOnlySpan{short}, int)"/>'s sums, taken over a stereo sound a part at a
/// time in order (the same doubles added in the same order give the same result).</summary>
public struct StereoSums
{
    double lr, ll, rr;

    public void Add(ReadOnlySpan<short> x)
    {
        for (int i = 0; i + 1 < x.Length; i += 2)
        {
            double a = x[i], b = x[i + 1];
            lr += a * b; ll += a * a; rr += b * b;
        }
    }

    public readonly StereoChannels Result =>
        new(ll <= 0 || rr <= 0 ? 0f : (float)(lr / Math.Sqrt(ll * rr)), ll + rr <= 0 ? 0.5f : (float)(ll / (ll + rr)));
}

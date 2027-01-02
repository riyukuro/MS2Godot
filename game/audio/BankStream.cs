using Godot;
using Ms2.Audio;

namespace Ms2Godot;

/// <summary>
/// A bank sound the engine plays from its own bytes (the engine fork's AudioStreamMPEGFrames): the MPEG frames are decoded
/// where they are mixed, as they are heard, so a play unpacks nothing on the main thread. An engine without the class (the log says so at the start, <see cref="Fault"/>), and a
/// payload it does not take (it wants what <see cref="MpegFrameRun.Open(byte[])"/> does: whole layer I or II frames of one
/// format, then zeros), play the decoded wave as before (<see cref="FieldAudio.EventStream(Pcm16, SoundClip)"/>).
/// </summary>
static class BankStream
{
    static readonly StringName Class = "AudioStreamMPEGFrames", Data = "data", Loop = "loop", FadeIn = "fade_in_frames",
        KeepDecoded = "keep_decoded", IsValidSound = "is_valid_sound", GetFrameCount = "get_frame_count", GetMixRate = "get_mix_rate",
        IsStereo = "is_stereo";

    /// <summary>The engine has the class and hands it out as a stream. A <see cref="FieldAudio"/> takes it as it is made, on the
    /// main thread; off plays decoded waves on any engine (the comparison of the two).</summary>
    public static bool Available = Probe();

    // an engine with the class and a GodotSharp of another build gives no wrapper: asked once here, not at every play
    static bool Probe()
    {
        if (!ClassDB.ClassExists(Class)) return false;
        using var s = Make();
        return s != null;
    }

    /// <summary>What <see cref="EngineNeeds"/> says when the engine is from before the class, or its two halves do not belong together; null
    /// when all is there.</summary>
    public static string Fault { get; } = Available ? null : ClassDB.ClassExists(Class) ? $"its C# library (GodotSharp) is another build's and has no {Class}" : $"it has no {Class}";

    static AudioStream Make()
    {
        using var made = ClassDB.Instantiate(Class);
        return made.As<AudioStream>();
    }

    /// <summary><paramref name="clip"/>'s sound for the voices, looping and fading in as its event does, with no channels yet
    /// (<see cref="EventWave.Stereo"/>); null when it is to be decoded. A short sound that is <paramref name="kept"/> for later
    /// plays is decoded once for all its voices, a frame at a time as the first of them gets there; the others keep their
    /// bytes only and decode for each voice.</summary>
    public static EventWave Open(SoundClip clip, bool kept)
    {
        byte[] bytes;
        try { bytes = clip.Mp3; }
        catch (Exception e) when (e is InvalidDataException or IOException) { return null; }   // a damaged bank: the decode names it
        if (bytes is not { Length: > 0 } || Make() is not { } s) return null;
        using (var v = PackedBytes.Of(bytes)) s.Set(Data, v);
        if (!s.Call(IsValidSound).AsBool()) { s.Dispose(); return null; }
        int rate = s.Call(GetMixRate).AsInt32(), frames = (int)s.Call(GetFrameCount).AsInt64();
        bool stereo = s.Call(IsStereo).AsBool();
        int fade = EventFadeIn.Frames(clip.Event?.FadeIn ?? 0, rate);
        if (clip.Loops) s.Set(Loop, true);
        if (fade > 0) s.Set(FadeIn, fade);
        if (kept && (long)frames * (stereo ? 4 : 2) <= EventLoopPcm.StreamOverBytes) s.Set(KeepDecoded, true);
        return new EventWave
        {
            Stream = s, Loops = clip.Loops, Begin = clip.Loops ? fade : 0, End = clip.Loops ? fade + frames : frames, Rate = rate,
            Stereo = stereo ? StereoChannels.Unmeasured : StereoChannels.Mono, NeedsChannels = stereo,
        };
    }

    /// <summary>The channels of <paramref name="clip"/>'s bank sound when they have been measured: a sound is the same in every
    /// field, and measuring one is a whole decode (<see cref="SoundClip.MeasuredChannels"/>).</summary>
    public static bool Measured(SoundClip clip, out StereoChannels channels)
    {
        var known = clip.MeasuredChannels;
        channels = known ?? default;
        return known != null;
    }

    /// <summary>Any thread: <paramref name="clip"/>'s channels (<see cref="MpegStream.Stereo"/>), decoded the first time.
    /// <paramref name="stream"/> is its payload opened.</summary>
    public static StereoChannels Measure(SoundClip clip, MpegStream stream)
    {
        if (Measured(clip, out var known)) return known;
        var own = stream.Stereo();
        clip.MeasuredChannels = own;
        return own;
    }
}

/// <summary>An event's sound ready for a voice, the same object for every voice that plays it.</summary>
sealed class EventWave
{
    public AudioStream Stream { get; init; }
    public bool Loops { get; init; }
    /// <summary>The frames [<see cref="Begin"/>, <see cref="End"/>) a loop repeats, at <see cref="Rate"/>.</summary>
    public int Begin { get; init; }
    public int End { get; init; }
    public int Rate { get; init; }
    /// <summary>The sound's channels for the 3D gain (<see cref="Player3DOutput.Channels(Pcm16)"/>).</summary>
    public StereoChannels Stereo { get; set; }
    /// <summary>A stereo bank sound whose channels nobody has asked for yet (<see cref="FieldAudio.TakeChannels"/>).</summary>
    public bool NeedsChannels { get; set; }

    /// <summary>A decoded wave (<see cref="FieldAudio.EventStream(Pcm16, SoundClip)"/>), whose loop is its own.</summary>
    public static EventWave Of(AudioStreamWav wav, StereoChannels stereo) => new()
    {
        Stream = wav, Loops = wav.LoopMode == AudioStreamWav.LoopModeEnum.Forward, Begin = wav.LoopBegin, End = wav.LoopEnd,
        Rate = wav.MixRate, Stereo = stereo,
    };
}

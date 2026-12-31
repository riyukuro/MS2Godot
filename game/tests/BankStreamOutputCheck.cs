using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Ms2.Audio;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/bank_stream_output.tscn, game data) that a bank sound the engine plays from its own bytes
/// (<see cref="BankStream"/>) sounds as its decoded wave: both are mixed as the audio server mixes a voice and compared sample by
/// sample, from the very first, so a later start fails too. For every looping or fading event sound and one in eight of the others:
/// a play from the start past the end (a loop: past its return), one from the middle, one just before the end, each at another
/// rate, by voices that decode for themselves and by voices that share the sound. They may differ by one step of 16 bit, which the two
/// decoders' rounding makes, and what the resampling adds to it. MS2_BANK_STREAM_ALL=1 takes every sound.
/// An engine without the class has nothing to compare: SKIPPED, 0. Needs MS2_DATA. Quits with 0 when all hold, else 1.
/// </summary>
public partial class BankStreamOutputCheck : Node
{
    /// <summary>One step, times the most the cubic resampling makes of it (its four weights' sizes add up to 1.25 at most).</summary>
    const float Tolerance = 1.26f / 32767f;
    const int Chunk = 512;                       // the audio server's step
    const double LongSeconds = 8, PartSeconds = 1; // a longer sound is played in parts
    static readonly float[] Rates = { 1f, 0.5f, 1.37f, 2f };

    readonly List<string> fails = new();
    int sounds, loops, fades, stereos, refused, plays;
    long samples, differing;
    float worst;

    public override void _Ready()
    {
        if (!BankStream.Available)
        {
            GD.Print("bank stream output: SKIPPED, this engine has no AudioStreamMPEGFrames");
            GetTree().Quit(0);
            return;
        }
        try { Run(); }
        catch (Exception e) { fails.Add(e.ToString()); }
        GD.Print($"bank stream output: {sounds} sounds ({loops} loop, {fades} fade in, {stereos} stereo, {refused} left to the decoder), {plays} plays, " +
            $"{samples} samples, {differing} differ, worst {worst * 32767:F3} steps");
        if (loops == 0 || fades == 0 || stereos == 0) fails.Add("no looping, no fading or no stereo sound compared");
        foreach (var f in fails.Take(20)) GD.PrintErr("bank stream output: FAIL " + f);
        GD.Print(fails.Count == 0 ? "bank stream output: PASS" : $"bank stream output: FAILED ({fails.Count})");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    void Run()
    {
        var library = SoundLibrary.Shared(Path.Combine(Settings.DataDir, "Sound"));
        bool all = System.Environment.GetEnvironmentVariable("MS2_BANK_STREAM_ALL") == "1";
        var seen = new HashSet<(string, string, int, bool)>();
        int other = 0;
        foreach (var e in library.Fev.AllEvents)
            foreach (var clip in library.ResolveEventClips(e.FullPath) ?? Array.Empty<SoundClip>())
            {
                if (clip == null) continue;
                int fade = clip.Event?.FadeIn ?? 0;
                if (!seen.Add((clip.BankFile, clip.Name, fade, clip.Loops))) continue;
                if (!all && !clip.Loops && fade == 0 && other++ % 8 != 0) continue;
                Compare(clip, fade);
            }
    }

    void Compare(SoundClip clip, int fade)
    {
        if (SafeDecode.Decode(clip) is not { } pcm) return;
        using var own = FieldAudio.EventStream(pcm, clip);
        var want = EventWave.Of(own, StereoChannels.Mono);
        string name = $"{clip.BankFile} {clip.Name} fade {fade} ms{(clip.Loops ? " loop" : "")}";
        foreach (bool kept in new[] { false, true })
        {
            if (BankStream.Open(clip, kept) is not { } got)
            {
                // it takes exactly what the frame reader takes
                if (MpegFrameRun.Open(clip.Mp3) != null) fails.Add(name + ": the engine does not take it");
                else if (!kept) refused++;
                return;
            }
            using var stream = got.Stream;
            if ((got.Loops, got.Rate) != (want.Loops, want.Rate) || got.Loops && (got.Begin, got.End) != (want.Begin, want.End))
                fails.Add($"{name}: loops {got.Loops} [{got.Begin}, {got.End}) at {got.Rate}, want {want.Loops} [{want.Begin}, {want.End}) at {want.Rate}");
            double end = (double)(clip.Loops ? want.End : pcm.Frames) / want.Rate;
            float rate = Rates[sounds % Rates.Length];
            Play(name, own, stream, 0, end > LongSeconds ? PartSeconds : end + PartSeconds / 4, rate);
            Play(name, own, stream, end / 2, Math.Min(end / 2, PartSeconds), Rates[(sounds + 1) % Rates.Length]);
            Play(name, own, stream, Math.Max(0, end - PartSeconds / 4), PartSeconds / 2, Rates[(sounds + 2) % Rates.Length]);
            // a second voice from the start: what the first ones kept
            if (kept) Play(name + " shared", own, stream, 0, Math.Min(end, PartSeconds), 1f);
        }
        sounds++;
        if (clip.Loops) loops++;
        if (fade > 0) fades++;
        if (pcm.Channels == 2) stereos++;
    }

    /// <summary>Both streams from <paramref name="from"/> for <paramref name="seconds"/> of the sound at <paramref name="rate"/>.</summary>
    void Play(string name, AudioStream want, AudioStream got, double from, double seconds, float rate)
    {
        plays++;
        using var a = want.InstantiatePlayback();
        using var b = got.InstantiatePlayback();
        a.Start(from);
        b.Start(from);
        int left = (int)(seconds / rate * AudioServer.GetMixRate()), at = 0;
        string where = $"{name} from {from:F3} s at rate {rate}";
        while (left > 0)
        {
            var x = a.MixAudio(rate, Chunk);
            var y = b.MixAudio(rate, Chunk);
            if (x.Length != y.Length || a.IsPlaying() != b.IsPlaying())
            {
                fails.Add($"{where}: {y.Length} samples at {at}, playing {b.IsPlaying()}; the wave {x.Length}, {a.IsPlaying()}");
                return;
            }
            for (int i = 0; i < x.Length; i++)
            {
                float d = Math.Max(Math.Abs(x[i].X - y[i].X), Math.Abs(x[i].Y - y[i].Y));
                if (d == 0) continue;
                differing++;
                if (d > worst) worst = d;
                if (d <= Tolerance) continue;
                fails.Add($"{where}: sample {at + i} is ({y[i].X}, {y[i].Y}), the wave's ({x[i].X}, {x[i].Y})");
                return;
            }
            samples += x.Length;
            at += x.Length;
            left -= Chunk;
            if (x.Length < Chunk) return;
        }
    }
}

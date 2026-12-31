using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Audio;
using Ms2.Formats.Pack;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/long_voice.tscn, game data) that a long event sound (a boss's death cry, a trigger's voice line)
/// plays from its bank bytes (<see cref="BankStream"/>), never decoded whole at its play:
/// - monsters' long sounds with twice <see cref="FieldAudio.PredecodeBudgetBytes"/> of PCM are all read ahead, in a fraction
///   of those bytes, and each one's play decodes no wave on the main thread and makes few objects there;
/// - neither do long sounds nothing has read ahead, nor a trigger's longest voice line, which is read for its play only;
/// - a sound played once ends after its length, and follows its node no longer;
/// - a long loop stops past its curve's silent distance, keeps its voice, and plays on when the listener is back;
/// - a stereo sound a 2D event has opened first takes its own channels at a 3D event's play.
/// MS2_BANK_STREAM_OFF=1 plays decoded waves instead, as an engine without the stream does: the check then fails.
/// An engine without the stream has nothing to check: SKIPPED, 0. Needs MS2_DATA. Quits with 0 when it holds, else 1.
/// </summary>
public partial class LongVoiceCheck : Node3D
{
    const long Pcm = 2 * FieldAudio.PredecodeBudgetBytes;
    /// <summary>The most new objects of a play whose sound is there: the voice's player and its bookkeeping.</summary>
    const long PlayBytes = 128 << 10;
    const ulong WaitMs = 120_000;   // only a check that never ends stops on it
    readonly List<string> fails = new(), notes = new();
    const int Unread = 8;           // long sounds left out of the read-ahead
    readonly List<(string Path, SoundClip Clip)> cries = new(), unread = new();
    FieldAudio audio;
    Camera3D cam;
    Node3D owner;
    (string Path, SoundClip Clip) once, loop;
    (string Flat, string Placed, SoundClip Clip) shared;
    double clock, next = 0.3, began;   // the first frames of the engine are long
    ulong start;
    long pcm;
    int step, voice;

    public override void _Ready()
    {
        start = Time.GetTicksMsec();
        if (!BankStream.Available)
        {
            GD.Print("long voice check: SKIPPED, this engine has no AudioStreamMPEGFrames");
            done = true;
            GetTree().Quit(0);
            return;
        }
        if (System.Environment.GetEnvironmentVariable("MS2_BANK_STREAM_OFF") == "1") BankStream.Available = false;
        AddChild(cam = new Camera3D { Current = true });
        AddChild(owner = new Node3D());
        audio = new FieldAudio { Viewer = () => cam.GlobalPosition };
        AddChild(audio);
        if (!audio.Open(Settings.DataDir, PackSet.Shared(Settings.DataDir))) { fails.Add("no sound bank"); return; }
        shared = SharedStereo();
        var found = new List<(string Path, SoundClip Clip)>();
        foreach (var ev in audio.Library.Fev.AllEvents.Where(e => e.Is3D && e.FullPath.Contains("/Mob")).OrderBy(e => e.FullPath, StringComparer.Ordinal))
        {
            if (audio.Library.RepeatsOf(ev.FullPath) != null || audio.Library.ResolveEventClips(ev.FullPath) is not { Length: 1 } clips) continue;
            if (clips[0] is { } c && c.Name != shared.Clip?.Name && c.StartsAt(0) && PcmOf(c) > UiAudio.KeptStreamBytes) found.Add((ev.FullPath, c));
        }
        foreach (var f in found.Where(f => !f.Clip.Loops).OrderByDescending(f => PcmOf(f.Clip)))
        {
            if (unread.Count < Unread) { unread.Add(f); continue; }
            if (pcm > Pcm || cries.Count == FieldAudio.PredecodeBudgetClips) break;
            cries.Add(f);
            pcm += PcmOf(f.Clip);
        }
        once = found.Where(f => !f.Clip.Loops).OrderBy(f => f.Clip.Seconds).FirstOrDefault();
        foreach (var ev in audio.Library.Fev.AllEvents.Where(e => e.Is3D && e.Rolloff is { Silent: > 0 and < 1e6f }).OrderBy(e => e.FullPath, StringComparer.Ordinal))
        {
            if (!ev.DefLoops.FirstOrDefault() || audio.Library.RepeatsOf(ev.FullPath) != null) continue;
            if (audio.Library.ResolveEventClips(ev.FullPath) is not { Length: 1 } clips || clips[0] is not { } c || PcmOf(c) <= UiAudio.KeptStreamBytes) continue;
            loop = (ev.FullPath, c);
            break;
        }
        Expect(shared.Clip != null, "no stereo sound of a 2D and a 3D event in the data");
        Expect(cries.Count > 0, "no long sound of a monster in the data");
        Expect(loop.Clip != null, "no long loop in the data");
        foreach (var c in cries) audio.Predecode(c.Path);
    }

    static long PcmOf(SoundClip c) => (long)(c.Seconds * c.Frequency * Math.Max(1, c.Channels) * 2);

    void Expect(bool ok, string what) { if (!ok) fails.Add(what); }

    public override void _Process(double delta)
    {
        clock += GameClock.Real(delta);
        if (Time.GetTicksMsec() - start > WaitMs) fails.Add($"step {step} did not end");
        if (fails.Count > 0) { Done(); return; }
        if (done || clock < next) return;
        try { Step(); }
        catch (Exception e) { fails.Add(e.ToString()); }
    }

    /// <summary>One play: the waves decoded for it, the bytes of its new objects and its time on the main thread.</summary>
    static (int Voice, int Decodes, long Bytes, double Ms) Play(Func<int> play)
    {
        int decodes = PlayDecodes.Count;
        long before = GC.GetAllocatedBytesForCurrentThread(), t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        int v = play();
        double ms = System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        return (v, PlayDecodes.Count - decodes, GC.GetAllocatedBytesForCurrentThread() - before, ms);
    }

    void Step()
    {
        switch (step++)
        {
            case 0:
                if (audio.SoundsQueued + audio.SoundsOverBudget == 0 || audio.PredecodeBusy) { step--; break; }
                Cries();
                NotReadAhead();
                Line();
                began = clock;
                voice = audio.PlayEventVoice(once.Path, Vector3.Zero, 0, 1, owner);
                Expect(audio.VoicePlaying(voice) && audio.Following3d == 1, $"{once.Path} does not play ({audio.Following3d} following)");
                break;
            case 1:
                if (audio.VoicePlaying(voice)) { step--; break; }
                double took = clock - began;
                notes.Add($"a sound of {once.Clip.Seconds:F2} s ended after {took:F2} s");
                Expect(took > once.Clip.Seconds - 0.2 && took < once.Clip.Seconds + 1.5, $"{once.Path} of {once.Clip.Seconds:F2} s ended after {took:F2} s");
                next = clock + 0.1;
                break;
            case 2:
                Expect(audio.Following3d == 0, "a sound played out still follows its node");
                voice = audio.PlayEventVoice(loop.Path, Vector3.Zero, 0, 1, null);
                Expect(audio.VoicePlaying(voice), $"the loop {loop.Path} does not play");
                next = clock + loop.Clip.Seconds + 0.5;
                break;
            case 3:
                Expect(audio.VoicePlaying(voice), $"the loop {loop.Path} ended after its {loop.Clip.Seconds:F2} s");
                cam.Position = new Vector3(loop.Clip.Rolloff.Silent * 2, 0, 0);
                next = clock + 0.3;
                break;
            case 4:
                Expect(!audio.VoicePlaying(voice) && audio.HoldsVoice(voice), "past its silent distance the loop plays, or lost its voice");
                cam.Position = Vector3.Zero;
                next = clock + 0.3;
                break;
            case 5:
                Expect(audio.VoicePlaying(voice), "the listener is back and the loop does not play");
                audio.StopEffectSound(voice, false);
                Expect(!audio.VoicePlaying(voice), "the loop plays on after its stop");
                Expect(!audio.SoundOpened(shared.Clip), $"{shared.Clip.Name} was opened before its 2D event's play");
                int flat = audio.PlayEventVoice(shared.Flat, Vector3.Zero, 0, 1, null);
                Expect(flat != 0, $"{shared.Flat} does not play");
                audio.StopEffectSound(flat, false);
                voice = audio.PlayEventVoice(shared.Placed, Vector3.Zero, 0, 1, null);
                Expect(voice != 0, $"{shared.Placed} does not play");
                began = clock;
                break;
            case 6:
                var own = MpegStream.Open(shared.Clip.Mp3).Stereo();
                var has = audio.ChannelsOf(voice);
                if (has != own && clock - began < Math.Min(10, shared.Clip.Seconds / 2)) { step--; break; }
                notes.Add($"{shared.Clip.Name}, played by {shared.Flat} first, has the channels {has} in {shared.Placed}");
                Expect(has == own, $"{shared.Placed} plays {shared.Clip.Name} with the channels {has}, not its own {own}");
                audio.StopEffectSound(voice, false);
                voice = audio.PlayEventVoice(loop.Path, Vector3.Zero, 0, 1, owner);
                Expect(audio.VoicePlaying(voice) && audio.Following3d == 1, $"{loop.Path} does not play ({audio.Following3d} following)");
                next = clock + 0.1;
                break;
            case 7:
                // the perf gate's 3D voices: the engine plays none, a loop goes on and a one-shot ends after its length
                audio.GateHold3d();
                Expect(!audio.VoicePlaying(voice), "the engine plays the loop in a gate session");
                next = clock + 0.3;
                break;
            case 8:
                Expect(audio.Following3d == 1, "a loop that played when the gate session began was taken for one played out");
                audio.StopEffectSound(voice, false);
                voice = audio.PlayEventVoice(once.Path, Vector3.Zero, 0, 1, owner);
                Expect(!audio.VoicePlaying(voice) && audio.Following3d == 1, $"{once.Path} in a gate session: {audio.Following3d} following");
                began = clock;
                break;
            case 9:
                if (audio.Following3d == 1) { step--; break; }
                Expect(Math.Abs(clock - began - once.Clip.Seconds) < 0.3, $"{once.Path} of {once.Clip.Seconds:F2} s ended after {clock - began:F2} s in a gate session");
                Done();
                break;
        }
    }

    /// <summary>A 2D and a 3D event of one stereo sound: the field keeps one wave for both.</summary>
    (string Flat, string Placed, SoundClip Clip) SharedStereo()
    {
        var flat = new Dictionary<(string, int, bool), string>();
        var placed = new List<(string Path, SoundClip Clip)>();
        foreach (var ev in audio.Library.Fev.AllEvents.OrderBy(e => e.FullPath, StringComparer.Ordinal))
        {
            if (audio.Library.RepeatsOf(ev.FullPath) != null || audio.Library.ResolveEventClips(ev.FullPath) is not { Length: 1 } clips) continue;
            if (clips[0] is not { Channels: 2 } c) continue;
            if (c.Is2D) flat.TryAdd((c.Name, ev.FadeIn, c.Loops), ev.FullPath);
            else if (c.Rolloff != null && c.StartsAt(0)) placed.Add((ev.FullPath, c));
        }
        foreach (var p in placed)
            if (flat.TryGetValue((p.Clip.Name, p.Clip.Event.FadeIn, p.Clip.Loops), out var f)) return (f, p.Path, p.Clip);
        return default;
    }

    void Cries()
    {
        notes.Add($"{cries.Count} long sounds of {pcm >> 20} MB of PCM: {audio.PredecodedBytes >> 10} KB kept, {audio.SoundsOverBudget} over the budget");
        Expect(pcm > Pcm || cries.Count == FieldAudio.PredecodeBudgetClips, $"only {pcm >> 20} MB of long sounds in the data");
        Expect(audio.SoundsOverBudget == 0, $"{audio.SoundsOverBudget} of {cries.Count} long sounds not read ahead");
        Expect(audio.PredecodedBytes < pcm / 4, $"{audio.PredecodedBytes >> 10} KB kept for {pcm >> 10} KB of PCM");
        int late = 0, silent = 0;
        long most = 0;
        double slowest = 0;
        string mostOf = null, slowestOf = null;
        foreach (var c in cries)
        {
            var p = Play(() => audio.PlayEventVoice(c.Path, Vector3.Zero, 0, 1, null));
            late += p.Decodes;
            if (p.Voice == 0) silent++; else audio.StopEffectSound(p.Voice, false);
            if (p.Ms > slowest) (slowest, slowestOf) = (p.Ms, c.Path);
            if (p.Bytes > most) (most, mostOf) = (p.Bytes, c.Path);
        }
        notes.Add($"a play makes at most {most >> 10} KB ({mostOf}) and takes at most {slowest:F2} ms ({slowestOf})");
        Expect(silent == 0, $"{silent} of {cries.Count} long sounds did not play");
        Expect(late == 0, $"{late} of {cries.Count} long sounds decoded whole on the main thread");
        Expect(most < PlayBytes, $"the play of {mostOf} makes {most >> 10} KB on the main thread");
    }

    /// <summary>The longest cries, which nothing has read: the play reads the bytes and makes the stream, and that is all.</summary>
    void NotReadAhead()
    {
        foreach (var (path, clip) in unread)
        {
            var p = Play(() => audio.PlayEventVoice(path, Vector3.Zero, 0, 1, null));
            long payload = clip.PayloadBytes;
            notes.Add($"not read ahead: {path} of {clip.Seconds:F1} s, {p.Ms:F2} ms, {p.Bytes >> 10} KB for {payload >> 10} KB of frames, {PcmOf(clip) >> 10} KB of PCM");
            Expect(p.Voice != 0, $"{path} does not play");
            Expect(p.Decodes == 0, $"{path}, not read ahead, decoded whole on the main thread");
            Expect(p.Bytes < payload * 2 + PlayBytes, $"{path}, not read ahead, makes {p.Bytes >> 10} KB for {payload >> 10} KB of frames");
            if (p.Voice != 0) audio.StopEffectSound(p.Voice, false);
        }
    }

    /// <summary>The longest voice line of the triggers: read for its play only.</summary>
    void Line()
    {
        var table = FieldAudio.TriggerVoices(PackSet.Shared(Settings.DataDir));
        var lib = audio.Library;
        var line = (table?.Keys ?? Enumerable.Empty<string>())
            .Select(k => (Key: k, Tag: table.Find(k).Voice(0, 10)))
            .Where(l => lib.HasVoiceTag(l.Tag)).OrderByDescending(l => lib.VoiceTagLength(l.Tag)).FirstOrDefault();
        if (line.Key == null) { notes.Add("no voice line in the data"); return; }
        var clip = lib.ResolveVoiceTag(line.Tag);
        long frames = clip.Mp3.Length;
        // the Global client's bank has stubs without a sound for them
        if (PcmOf(clip) <= UiAudio.KeptStreamBytes) notes.Add("the data's voice lines are all short: their play is no test of a long one");
        var p = Play(() => audio.PlayTriggerVoice(line.Key, 0, 10));
        notes.Add($"voice line {line.Key} of {clip.Seconds:F1} s: {p.Ms:F2} ms, {p.Bytes >> 10} KB for {frames >> 10} KB of frames, {PcmOf(clip) >> 10} KB of PCM");
        Expect(p.Voice != 0, $"the voice line {line.Key} does not play");
        Expect(p.Decodes == 0, $"the voice line {line.Key} decoded whole on the main thread");
        Expect(p.Bytes < frames * 2 + PlayBytes, $"the voice line {line.Key} makes {p.Bytes >> 10} KB for {frames >> 10} KB of frames");
        audio.StopTriggerVoice(p.Voice);
    }

    bool done;
    void Done()
    {
        if (done) return;
        done = true;
        GD.Print($"long voice check: {string.Join("\n  ", notes)}");
        GD.Print($"long voice check: {(fails.Count == 0 ? "OK" : "FAIL\n  " + string.Join("\n  ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}

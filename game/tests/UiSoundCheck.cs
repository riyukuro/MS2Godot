using System;
using System.Collections.Generic;
using Godot;
using Ms2.Formats.Options;
using Ms2.Formats.Pack;
using Ms2.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/ui_sound.tscn) of the UI's system sounds (GitHub issue #25) as the game plays them: a request
/// through <see cref="UiSound"/> (the movies' playSound, the dialogs' open and close) reaches the open audio's
/// PlaySystemSound (CEffectService::PlaySystemSound @0x1411a5a60) and plays on a UI player on the UISound category's bus
/// (table/systemsound.xml's category 3), so the sound options reach it:
/// - button_click, dialog_open and dialog_close play, together on their own players (a click does not cut the dialog
///   sound it opens off);
/// - the UI volume step scales the bus as the option store gives it (SoundMix gain of category 3), step 0 and mute all
///   silence it, and the restored option brings it back;
/// - a click burst decodes nothing after the first click and keeps to the UI players made at open; its bytes per click
///   are printed beside the old path's (resolve, decode and a new stream per click).
/// The option is set in memory only and put back. Needs MS2_DATA. Quits with 0 when it holds, else 1.
/// </summary>
public partial class UiSoundCheck : Node
{
    readonly List<string> fails = new();
    int frames;
    double waited;
    ulong objectsAtBurst;
    const int Burst = 200;

    public override void _Ready()
    {
        var sound = GameOptions.Current.SoundOption;
        int ui = sound.UiSoundStep, main = sound.MainSoundStep;
        bool mute = sound.MuteAll;
        try { Run(sound); }
        catch (Exception e) { fails.Add(e.ToString()); }
        finally
        {
            sound.UiSoundStep = ui;
            sound.MainSoundStep = main;
            sound.MuteAll = mute;
            Apply(sound);
        }
    }

    static void Apply(GameOption.Sound sound) => FieldAudio.ApplyVolumes(SoundVolumes.From(sound, false, true));

    void Run(GameOption.Sound sound)
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var audio = new FieldAudio();
        AddChild(audio);
        if (!audio.Open(Settings.DataDir, packs)) { fails.Add("no sound bank"); return; }
        if (UiSound.Player == null) { fails.Add("open did not set the UI's sound player"); return; }
        var bus = SoundBuses.Of(Ms2.Audio.SoundCategories.UiSound);

        foreach (var name in new[] { "button_click", UiController.OpenSound, UiController.CloseSound })
            if (!UiSound.Play(name)) fails.Add($"{name}: nothing played");
        int playing = 0;
        for (int i = 0; i < FieldAudio.UiPlayerCount; i++)
            if (audio.UiPlayer(i) is { Playing: true } p)
            {
                playing++;
                if (p.Bus != bus) fails.Add($"ui player {i} plays on bus {p.Bus}, not {bus}");
            }
        GD.Print($"ui sound: {playing} UI players playing on {bus}");
        if (playing != 3) fails.Add($"click, open and close: {playing} players playing, not 3");
        if (UiSound.Play("")) fails.Add("an empty name played");

        sound.MuteAll = false;
        sound.MainSoundStep = 10;
        foreach (int step in new[] { 10, 5, 1, 0 })
        {
            sound.UiSoundStep = step;
            Apply(sound);
            float want = SoundMix.Shared.Gain(Ms2.Audio.SoundCategories.UiSound), got = SoundBuses.BusGain(bus);
            GD.Print($"ui sound: ui step {step}: category gain {want:F3} bus gain {got:F3}");
            if (Math.Abs(want - got) > 0.01f) fails.Add($"ui step {step}: bus gain {got:F3}, the option gives {want:F3}");
            if (step == 0 ? got > 0.001f : got <= 0.001f) fails.Add($"ui step {step}: bus gain {got:F3}");
        }
        sound.UiSoundStep = 10;
        sound.MuteAll = true;
        Apply(sound);
        GD.Print($"ui sound: mute all: bus gain {SoundBuses.BusGain(bus):F3}");
        if (SoundBuses.BusGain(bus) > 0.001f) fails.Add("mute all: the UI bus still sounds");
        sound.MuteAll = false;
        Apply(sound);
        if (SoundBuses.BusGain(bus) < 0.99f) fails.Add($"unmuted at step 10: bus gain {SoundBuses.BusGain(bus):F3}");

        int decodedBefore = audio.DecodedStreams;
        int nodesBefore = audio.GetChildCount();
        ulong objectsBefore = (ulong)Performance.GetMonitor(Performance.Monitor.ObjectCount);
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        long bytes = CheckAlloc.Least(() => { for (int i = 0; i < Burst; i++) UiSound.Play("button_click"); });
        double ms = System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        ulong objectsAfter = (ulong)Performance.GetMonitor(Performance.Monitor.ObjectCount);
        GD.Print($"ui sound: burst of {Burst} clicks (least of up to 5): {bytes} B, {bytes / Burst} B per click; " +
                 $"{ms:F1} ms for up to {5 * Burst} clicks; decoded {audio.DecodedStreams - decodedBefore}, " +
                 $"nodes {audio.GetChildCount() - nodesBefore}, engine objects {(long)objectsAfter - (long)objectsBefore}");
        if (audio.DecodedStreams != decodedBefore) fails.Add($"burst decoded {audio.DecodedStreams - decodedBefore} waves");
        if (audio.GetChildCount() != nodesBefore) fails.Add($"burst made {audio.GetChildCount() - nodesBefore} nodes");
        objectsAtBurst = objectsBefore;
        // the request keeps to the row's event path string per click (the event is resolved once, the stream decoded once)
        if (bytes / Burst > 256) fails.Add($"burst: {bytes / Burst} B per click");

        // the old path for the numbers: every click resolved, decoded and made a new stream
        var library = audio.Library;
        var path = audio.SystemSoundPath("button_click");
        long oldBytes = 0;
        if (library != null && path != null)
        {
            const int OldBurst = 20;
            long o0 = System.GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < OldBurst; i++)
            {
                var clip = library.ResolveEvent(path);
                var pcm = clip == null ? null : SafeDecode.Decode(clip);
                if (pcm != null) FieldAudio.EventStream(pcm, clip).Dispose();
            }
            oldBytes = (System.GC.GetAllocatedBytesForCurrentThread() - o0) / OldBurst;
        }
        GD.Print($"ui sound: old path (resolve, decode, new stream): {oldBytes} B per click");
    }

    public override void _Process(double delta)
    {
        // each play's engine playback (AudioStreamPlayer.play makes one) is freed by the audio server once it is replaced
        waited += delta;
        if (++frames < 3 || waited < 1.0) return;
        if (objectsAtBurst != 0)
        {
            long left = (long)Performance.GetMonitor(Performance.Monitor.ObjectCount) - (long)objectsAtBurst;
            GD.Print($"ui sound: engine objects left from the burst after {waited:F1} s: {left}");
            if (left > FieldAudio.UiPlayerCount) fails.Add($"burst left {left} engine objects");
        }
        foreach (var f in fails) GD.PrintErr("FAIL " + f);
        GD.Print(fails.Count == 0 ? "ui sound: PASS" : $"ui sound: FAIL ({fails.Count})");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}

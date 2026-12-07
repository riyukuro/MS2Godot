using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using Godot;
using Ms2.Audio;
using MidiMessage = Ms2.Audio.MidiMessage;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/instrument_audio_lifecycle.tscn) for <see cref="InstrumentAudio"/>:
/// 1. No _Process work when idle or playing (mixing runs on the off-main-thread feeder).
/// 2. Produces audible PCM (PeakHeld &gt; 0.05) from the feeder without calling _Process on the main thread.
/// 3. 20x play/stop lifecycle leaves ActiveVoices == 0, HasPendingEvents == false, TimerRunning == false,
///    zero leaked AudioStreamGeneratorPlayback wrappers in DisposablesTracker (without forcing GC),
///    and ObjectCount back at baseline.
/// Quits with 0 when every check holds, else 1.
/// </summary>
public partial class InstrumentAudioLifecycleCheck : Node
{
    readonly List<string> fails = new();
    int nowMs = 1000;
    ulong objsBefore;
    int frames;
    double waited;
    bool readyDone;

    static int CountPlaybackWrappers()
    {
        var tracker = typeof(GodotObject).Assembly.GetType("Godot.DisposablesTracker");
        if (tracker == null) return -1;
        const BindingFlags F = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        if (tracker.GetProperty("GodotObjectInstances", F)?.GetValue(null) is not IDictionary dict) return -1;
        int count = 0;
        var args = new object[1];
        foreach (DictionaryEntry e in dict)
        {
            var wr = e.Key;
            var m = wr.GetType().GetMethod("TryGetTarget");
            if (m != null && (bool)m.Invoke(wr, args) && args[0] is AudioStreamGeneratorPlayback)
                count++;
        }
        return count;
    }

    public override void _Ready()
    {
        try { Run(); }
        catch (Exception ex) { fails.Add(ex.ToString()); }
        readyDone = true;
    }

    public override void _Process(double delta)
    {
        if (!readyDone) return;
        waited += delta;
        if (++frames < 5 || waited < 0.25) return;
        ulong objsAfter = (ulong)Performance.GetMonitor(Performance.Monitor.ObjectCount);
        long objDelta = (long)objsAfter - (long)objsBefore;
        GD.Print($"instrument audio: ObjectCount after {frames} frames ({waited:F2} s): {objsBefore}->{objsAfter} (delta={objDelta})");
        if (objDelta > 2)
            fails.Add($"ObjectCount grew after 20x play/stop: delta={objDelta}");
        foreach (var f in fails) GD.PrintErr("FAIL " + f);
        GD.Print(fails.Count == 0 ? "instrument audio lifecycle: PASS" : $"instrument audio lifecycle: FAIL ({fails.Count})");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    void Run()
    {
        var audio = new InstrumentAudio { Name = "InstrumentAudio" };
        audio.BindClock(() => Volatile.Read(ref nowMs));
        AddChild(audio);

        bool processing = audio.IsProcessing();
        GD.Print($"instrument audio: IsProcessing={processing}");
        if (processing) fails.Add("InstrumentAudio must not run _Process on the main thread");

        // Measure main-thread _Process cost while idle (120 ticks)
        audio._Process(1.0 / 60.0);
        long idleAlloc0 = GC.GetAllocatedBytesForCurrentThread();
        long idleT0 = Stopwatch.GetTimestamp();
        for (int i = 0; i < 120; i++) audio._Process(1.0 / 60.0);
        double idleMs = (Stopwatch.GetElapsedTime(idleT0).TotalMilliseconds) / 120.0;
        double idleBytes = (GC.GetAllocatedBytesForCurrentThread() - idleAlloc0) / 120.0;

        // Play a 3-voice chord and verify feeder produces PCM off-thread without main-thread _Process
        audio.ResetPeak();
        audio.ProgramChange(0, 0);
        audio.SetVolume(0, 127);
        audio.NoteMessage(0, (int)MidiMessage.NoteOn(0, 60, 100));
        audio.NoteMessage(0, (int)MidiMessage.NoteOn(0, 64, 100));
        audio.NoteMessage(0, (int)MidiMessage.NoteOn(0, 67, 100));

        // Measure main-thread _Process cost while playing (120 ticks)
        long playAlloc0 = GC.GetAllocatedBytesForCurrentThread();
        long playT0 = Stopwatch.GetTimestamp();
        for (int i = 0; i < 120; i++)
        {
            Volatile.Write(ref nowMs, 1000 + i * 16);
            audio._Process(1.0 / 60.0);
        }
        double playMs = (Stopwatch.GetElapsedTime(playT0).TotalMilliseconds) / 120.0;
        double playBytes = (GC.GetAllocatedBytesForCurrentThread() - playAlloc0) / 120.0;
        GD.Print($"instrument audio: main-thread _Process idle={idleMs:F4} ms/frame {idleBytes:F2} B/frame, playing={playMs:F4} ms/frame {playBytes:F2} B/frame");

        // Verify off-thread feeder produces audio with zero _Process calls after ResetPeak
        audio.StopPlayback();
        audio.ResetPeak();
        audio.ProgramChange(0, 0);
        audio.SetVolume(0, 127);
        audio.SetChannelTrack(0, new[]
        {
            ((uint)2000, MidiMessage.NoteOn(0, 60, 100)),
            ((uint)2000, MidiMessage.NoteOn(0, 64, 100)),
            ((uint)2000, MidiMessage.NoteOn(0, 67, 100)),
        });
        Volatile.Write(ref nowMs, 2000);
        audio.StartTimer();
        var wait = Stopwatch.StartNew();
        while (audio.PeakHeld <= 0.05f && wait.ElapsedMilliseconds < 500) Thread.Sleep(10);
        GD.Print($"instrument audio: off-thread feeder PeakHeld={audio.PeakHeld:F3} after {wait.ElapsedMilliseconds} ms (voices={audio.ActiveVoices})");
        if (audio.PeakHeld <= 0.05f) fails.Add($"off-thread feeder did not produce audio without _Process (PeakHeld={audio.PeakHeld:F3})");

        // Warm-up stop and settle baseline
        audio.StopPlayback();
        Thread.Sleep(50);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        int wrappersBefore = CountPlaybackWrappers();
        objsBefore = (ulong)Performance.GetMonitor(Performance.Monitor.ObjectCount);

        // 20x play/stop lifecycle
        for (int cycle = 0; cycle < 20; cycle++)
        {
            Volatile.Write(ref nowMs, 3000 + cycle * 100);
            audio.ProgramChange(0, cycle % 16);
            audio.SetVolume(0, 127);
            audio.SetChannelTrack(0, new[]
            {
                ((uint)(3000 + cycle * 100), MidiMessage.NoteOn(0, 60 + (cycle % 12), 100)),
                ((uint)(3050 + cycle * 100), MidiMessage.NoteOff(0, 60 + (cycle % 12), 0)),
            });
            audio.StartTimer();
            Thread.Sleep(25);
            audio.StopPlayback();
        }

        Thread.Sleep(50);
        int wrappersAfterNoGc = CountPlaybackWrappers();
        GD.Print($"instrument audio: 20x lifecycle voices={audio.ActiveVoices} pending={audio.Output.HasPendingEvents} timer={audio.Output.TimerRunning} " +
                 $"playbackWrappers={wrappersBefore}->{wrappersAfterNoGc}");

        if (audio.ActiveVoices != 0) fails.Add($"ActiveVoices after 20x stop: {audio.ActiveVoices}");
        if (audio.Output.HasPendingEvents) fails.Add("HasPendingEvents still true after 20x stop");
        if (audio.Output.TimerRunning) fails.Add("TimerRunning still true after 20x stop");
        if (wrappersBefore >= 0 && wrappersAfterNoGc > wrappersBefore)
            fails.Add($"AudioStreamGeneratorPlayback wrappers leaked: {wrappersBefore} -> {wrappersAfterNoGc}");

        RemoveChild(audio);
        audio.Free();
    }
}

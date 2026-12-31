using System;
using System.Collections.Generic;
using Godot;
using Ms2.Audio;
using Ms2.Formats.Pack;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/own_event_voice.tscn, game data) that every event voice of the own PC (eventsound.xml: a boss's
/// death, another PC beaten, the own death, the revival, a skill's shout) is decoded ahead by the field
/// (<see cref="FieldAudio.PredecodeOwnSounds"/>): for each gender and job group the table has a voice for, each of its voices is
/// played until its event's waves had their turn, and none is decoded on the main thread. Needs MS2_DATA. Quits with 0 when it
/// holds, else 1.
/// </summary>
public partial class OwnEventVoiceCheck : Node
{
    static readonly int[] Jobs = { 0, 1, 10, 20, 30, 40, 50, 60, 70, 80, 90, 100, 110 };
    const int Plays = 48;
    const ulong WaitMs = 120_000;   // only a check that never ends stops on it
    readonly List<string> fails = new();
    readonly Queue<(int Gender, int Job)> pcs = new();
    readonly HashSet<string> banks = new(StringComparer.OrdinalIgnoreCase);
    PackSet packs;
    EffectPreload preload;
    FieldAudio audio;
    (int Gender, int Job) pc;
    ulong began;
    int voices, spoken, late, most;
    long mostBytes;

    public override void _Ready()
    {
        began = Time.GetTicksMsec();
        packs = PackSet.Shared(Settings.DataDir);
        AddChild(preload = new EffectPreload(packs, new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs), new NifCache.Lease()));
        foreach (int gender in new[] { 0, 1 })
            foreach (int job in Jobs) pcs.Enqueue((gender, job));
        Next();
    }

    /// <summary>The next PC's field: its own audio, with the own sounds listed as the field's load does.</summary>
    void Next()
    {
        if (audio != null) { RemoveChild(audio); audio.QueueFree(); audio = null; }
        if (!pcs.TryDequeue(out pc)) return;
        AddChild(audio = new FieldAudio());
        if (!audio.Open(Settings.DataDir, packs)) { fails.Add("no sound bank"); return; }
        audio.PredecodeOwnSounds(preload, pc.Job, pc.Gender);
    }

    void PlayAll()
    {
        for (int type = EventSoundTable.BossKill; type <= EventSoundTable.SkillAction; type++)
        {
            int before = PlayDecodes.Count, heard = 0;
            string path = null;
            for (int i = 0; i < Plays; i++)
            {
                // the session's one voice pool runs on the UI audio's clock: a long step there ends the play before
                UiAudio.Instance._Process(100);
                audio._Process(100);
                audio.LastPitchScale = -1;
                path = audio.PlayEventVoice(type, pc.Gender, pc.Job, true, SoundMusicEffectState.CasterMyPc, Vector3.Zero, Vector3.Zero);
                if (path == null) break;
                if (audio.LastPitchScale >= 0) heard++;
            }
            if (path == null) continue;
            voices++;
            spoken += heard;
            if (heard == 0) fails.Add($"gender {pc.Gender} job {pc.Job} type {type}: {path} does not sound");
            foreach (var clip in audio.Library.ResolveEventClips(path) ?? Array.Empty<SoundClip>())
                if (clip?.BankFile != null) banks.Add(clip.BankFile);
            if (PlayDecodes.Count == before) continue;
            late += PlayDecodes.Count - before;
            fails.Add($"gender {pc.Gender} job {pc.Job} type {type}: {PlayDecodes.Count - before} waves of {path} decoded on the main thread");
        }
        most = Math.Max(most, audio.SoundsQueued);
        mostBytes = Math.Max(mostBytes, audio.PredecodedBytes);
    }

    public override void _Process(double delta)
    {
        if (audio != null && Time.GetTicksMsec() - began <= WaitMs)
        {
            if (audio.PredecodeBusy) return;
            PlayAll();
            Next();
            return;
        }
        if (audio != null) fails.Add("the decodes did not end");
        if (voices == 0) fails.Add("no event voice in the data");
        SetProcess(false);
        foreach (var f in fails) GD.PrintErr("own event voice: FAIL " + f);
        GD.Print($"own event voice: {voices} voices of {banks.Count} banks, {spoken} plays, {late} decoded for a play; read ahead for one PC at most {most} waves, {mostBytes >> 10} KB");
        GD.Print(fails.Count == 0 ? "own event voice: PASS" : $"own event voice: FAIL ({fails.Count})");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}

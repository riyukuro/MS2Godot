using System;
using System.Collections.Generic;
using Godot;
using Ms2.Formats.Pack;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/object_hit_sound.tscn, game data) that the hit sounds of the own attacks on the field's objects
/// are decoded ahead (FieldAudio.PredecodeObjectHitSounds): once the queue is through, every sound an attack with the worn
/// weapon can make on the objects, and material 1 on the breakables, plays without a decode on the main thread. The weapon
/// is changed after the objects came too. A phone reads ahead for the worn weapon only. Needs MS2_DATA. Quits with 0 when all hold, else 1.
/// </summary>
public partial class ObjectHitSoundCheck : Node
{
    static readonly int[] Objects = { 11, 12, 13, 15, 16 }, Breakables = { 4 };
    const int Bow = 9, Sword = 4, Picks = 64;
    const ulong WaitMs = 60_000;   // only a check that never ends stops on it
    readonly List<string> fails = new();
    FieldAudio audio;
    ulong began;
    int step, queued;

    public override void _Ready()
    {
        audio = new FieldAudio();
        AddChild(audio);
        began = Time.GetTicksMsec();
        if (!audio.Open(Settings.DataDir, PackSet.Shared(Settings.DataDir))) { fails.Add("no sound bank"); return; }
        FieldAudio.OwnWeaponMaterial(Bow);
        audio.PredecodeObjectHitSounds(Objects, Breakables);
    }

    bool Through => audio.SoundsQueued > 0 && !audio.PredecodeBusy;

    /// <summary>Plays each sound of the pairs; those decoded for their play are a failure.</summary>
    void PlayAll(string what, int attack, int[] defences)
    {
        int played = audio.HitSoundsPlayed, decodes = PlayDecodes.Count;
        foreach (int d in defences)
            for (uint i = 0; i < Picks; i++) { uint pick = i; audio.PlayHitSound(attack, d, 1, Vector3.Zero, 1f, null, () => pick); }
        GD.Print($"object hit sound: {what}: {audio.HitSoundsPlayed - played} plays, {PlayDecodes.Count - decodes} decoded for a play, {audio.SoundsQueued} decoded ahead, {audio.PredecodedBytes >> 10} KB");
        if (audio.HitSoundsPlayed == played) fails.Add($"{what}: nothing played");
        if (PlayDecodes.Count != decodes) fails.Add($"{what}: {PlayDecodes.Count - decodes} sounds decoded on the main thread");
    }

    public override void _Process(double delta)
    {
        if (fails.Count == 0 && Time.GetTicksMsec() - began > WaitMs) fails.Add($"the decodes did not end: {audio.DecodedStreams} of {audio.SoundsQueued}");
        if (fails.Count == 0)
        {
            if (!Through) return;
            if (step == 0)
            {
                step = 1;
                PlayAll("bow on objects", Bow, Objects);
                PlayAll("breakables", 1, Breakables);
                FieldAudio.OwnWeaponMaterial(Sword);   // another weapon worn on the same field
                return;
            }
            if (step == 1)
            {
                step = 2;
                PlayAll("sword on objects", Sword, Objects);
                // a phone: the attack materials of the skills add nothing for the objects, a worn weapon's does
                queued = audio.SoundsQueued;
                FieldAudio.ObjectSoundsOfWeaponOnly = true;
                audio.HitSoundInputs(new[] { 2, 3, 5 }, Array.Empty<int>(), Array.Empty<int>());
                return;
            }
            bool phone = FieldAudio.ObjectSoundsOfWeaponOnly;
            if (phone)
            {
                if (audio.SoundsQueued != queued) fails.Add($"a phone reads {audio.SoundsQueued - queued} sounds of the skills' materials ahead");
                FieldAudio.ObjectSoundsOfWeaponOnly = false;
                audio.HitSoundInputs(new[] { 6, 7, 8 }, Array.Empty<int>(), Array.Empty<int>());
                if (fails.Count == 0) return;
            }
            else
            {
                GD.Print($"object hit sound: three more attack materials: {audio.SoundsQueued - queued} more sounds, {audio.PredecodedBytes >> 10} KB in all");
                if (audio.SoundsQueued == queued) fails.Add("the skills' attack materials are not read ahead");
            }
        }
        SetProcess(false);
        foreach (var f in fails) GD.PrintErr("object hit sound: FAIL " + f);
        GD.Print(fails.Count == 0 ? "object hit sound: PASS" : $"object hit sound: FAIL ({fails.Count})");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}

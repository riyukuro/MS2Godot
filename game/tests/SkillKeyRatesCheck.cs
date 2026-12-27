using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Net.Replay;
using Ms2Godot.Movement;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/skill_key_rates.tscn) that the frame rate changes nothing about which attack points a cast gets:
/// every sequence of the own body with an attack point ("p0", "p1", ...) is cast at 30, 60 and 240 (every sixth) frames a second, with
/// frames of 200 ms, and with uneven ones at another speed. The cast's handler (<see cref="Player.SkillKey"/>) must get all of the
/// file's keys up to its first "end", each as often as the client tells it (<see cref="KeyTexts.Told"/>), and each in the frame its time lies in.
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class SkillKeyRatesCheck : Node3D
{
    readonly NxController.FaceGrids faceGrids = new();
    readonly List<string> fails = new();
    readonly Random random = new(20261227);
    Player pc;
    Action<double> step;
    PackSet packs;
    int frames, casts, told, several;

    public override void _Ready()
    {
        packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        builder.TextureArchives = builder.TextureArchives.Prepend(ModelBuilder.ModelArchive).ToArray();
        var sb = new StaticBody3D { Position = new Vector3(0, -50, 0) };
        sb.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(4000, 100, 4000) } });
        AddChild(sb);
        var (visual, anim, md, bodyDir) = Ms2Godot.Look.PlayerLook.Build(builder, packs);
        pc = Player.Create(visual, anim, faceGrids);
        pc.Anims = ActionAnims.Load(packs, builder, md, anim, bodyDir);
        AddChild(pc);
        pc.SetProcess(false);
        pc.SetPhysicsProcess(false);
        pc.ScriptDriven = true;
        pc.BoundsMin = new Vector3(-2000, -2000, -1000);
        pc.BoundsMax = new Vector3(2000, 2000, 1000);
        pc.GlobalPosition = new Vector3(0, 5, 0);
        step = typeof(Player).GetMethod("Step", BindingFlags.Instance | BindingFlags.NonPublic).CreateDelegate<Action<double>>(pc);
    }

    static bool Point(string key) => key.Length > 1 && key[0] == 'p' && key.AsSpan(1).IndexOfAnyExceptInRange('0', '9') < 0;

    void Cast(string sequence, KeyTexts texts, float speed, string rate, Func<double> frame)
    {
        var got = new List<(string Key, double Time)>();
        double before = 0, after = 0;
        string wrong = null;
        int inFrame = 0, place = -1;
        pc.SkillKey = (key, time) =>
        {
            got.Add((key, time));
            if (Point(key)) inFrame++;
            int next = Array.FindIndex(texts.Told, place + 1, k => k.text == key && Math.Abs(k.time - time) < 1e-4);
            if (next < 0) wrong ??= $"{key} at {time:0.####} came out of the file's order";
            else place = next;
            if (time > after + 1e-5 || time < before - 1e-5) wrong ??= $"{key} at {time:0.####} came in the frame {before:0.####} to {after:0.####}";
        };
        if (!pc.PlaySkillSequence(sequence, speed, default, 0)) { fails.Add($"{sequence} did not play"); return; }
        casts++;
        for (int i = 0; i < 6000 && after < texts.Duration - 1e-6; i++)
        {
            double dt = frame();
            before = pc.SkillSequencePosition;
            pc.Anim.Advance(dt);
            after = pc.SkillSequencePosition;
            if (after < 0) break;
            inFrame = 0; place = -1;
            step(dt);
            if (inFrame > 1) several++;
        }
        pc.SkillKey = null;
        pc.CancelSkillSequence();
        told += got.Count;
        // the cast ends with its first "end": a sequence whose companion file has another one later goes no further
        double ends = texts.Told.Where(k => k.text == SequenceKeys.EndText).Min(k => k.time);
        var left = got.Select(k => k.Key).ToList();
        string missing = null;
        foreach (var (time, text) in texts.Told.OrderBy(k => k.time > ends))   // what must come first: a list may hold a second, later "end"
            if (!left.Remove(text) && time <= ends) missing ??= text;
        if (missing != null || left.Count > 0) fails.Add($"{sequence} at {rate}: \"{string.Join(' ', got.Select(k => k.Key))}\", want \"{string.Join(' ', texts.Told.Select(k => $"{k.text}@{k.time:0.###}"))}\"");
        else if (wrong != null) fails.Add($"{sequence} at {rate}: {wrong}");
    }

    void Run()
    {
        for (int i = 0; i < 30; i++) { step(1 / 60.0); pc.Anim.Advance(1 / 60.0); }   // land
        var kfm = (Ms2.Formats.Model.KfmFile)typeof(ActionAnims).GetField("kfm", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(pc.Anims);
        int n = 0;
        foreach (var name in kfm.Sequences.Select(s => s.Name).Where(s => !string.IsNullOrEmpty(s)).Distinct())
        {
            if (pc.Anims.KfOf(name) is not { Cycle: not 0 } kf || kf.TextKeys == null || !kf.TextKeys.Any(k => Point(k.Item2))) continue;
            var texts = new KeyTexts(kf.TextKeys, kf.Duration, false);
            Cast(name, texts, 1, "30 fps", () => 1 / 30.0);
            Cast(name, texts, 1, "60 fps", () => 1 / 60.0);
            if (n++ % 6 == 0) Cast(name, texts, 1, "240 fps", () => 1 / 240.0);
            Cast(name, texts, 1, "200 ms", () => 0.2);
            Cast(name, texts, 1.37f, "uneven", () => random.Next(8) == 0 ? 0.2 : 0.004 + random.NextDouble() * 0.03);
        }
        Replaced();
        GD.Print($"skill key rates: {n} sequences, {casts} casts, {told} keys, {several} frames with several attack points");
        if (n < 50 || several < 20) fails.Add("too few casts to show anything");
    }

    /// <summary>A cast played over another whose attack point still waits: the point is never the new cast's. Told first
    /// (<see cref="Player.TellWaitingKeys"/>, at an input) it is the old one's, once. What ended then is still this step's end.</summary>
    void Replaced()
    {
        const string first = "Wizard_FlameWave_A", second = "Wizard_Teleport_A";
        foreach (bool asked in new[] { false, true })
        {
            var got = new List<string>();
            pc.SkillKey = (key, _) => got.Add(key);
            if (!pc.PlaySkillSequence(first, 1, default, 0)) { fails.Add($"{first} did not play"); return; }
            float point = pc.SkillSequenceKeyTime(pc.SkillSequence, "p0");
            To(point);
            if (asked) { pc.TellWaitingKeys(); pc.TellWaitingKeys(); }
            string before = string.Join(' ', got);
            got.Clear();
            pc.PlaySkillSequence(second, 1, default, 0);
            step(0.001);
            if (before.Split(' ').Count(k => k == "p0") != (asked ? 1 : 0)) fails.Add($"{first} replaced{(asked ? ", its keys asked for" : "")}: told \"{before}\"");
            if (got.Count > 0) fails.Add($"{second} was given the keys of the cast before: \"{string.Join(' ', got)}\"");
            pc.SkillKey = null;
            pc.CancelSkillSequence();
            step(0.001);
        }
        var walk = typeof(Player).GetMethod("BodyTextKeys", BindingFlags.Instance | BindingFlags.NonPublic).CreateDelegate<Action<double>>(pc);
        var keys = (SequenceKeys)typeof(Player).GetField("bodyKeys", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(pc);
        pc.PlaySkillSequence(first, 1, default, 0);
        To(0.1); walk(0); pc.Anim.Advance(20);
        pc.TellWaitingKeys();
        bool told = keys.EndedNow; walk(0.01);
        bool still = keys.EndedNow; walk(0.01);
        if (!told || !still || keys.EndedNow) fails.Add($"an end told at an input: {told}, in the step {still}, in the next {keys.EndedNow}");
        pc.CancelSkillSequence();
    }

    /// <summary>Frames up to the one that passes <paramref name="time"/> of the cast's sequence; its keys still wait.</summary>
    void To(double time)
    {
        for (int i = 0; i < 600; i++)
        {
            pc.Anim.Advance(1 / 60.0);
            if (pc.SkillSequencePosition < 0 || pc.SkillSequencePosition >= time) return;
            step(1 / 60.0);
        }
    }

    public override void _Process(double delta)
    {
        if (++frames != 5) return;
        SetProcess(false);
        try { Run(); }
        catch (Exception e) { fails.Add($"{e}"); }
        foreach (var f in fails.Take(40)) GD.Print($"skill key rates: FAIL {f}");
        GD.Print($"skill key rates: {(fails.Count == 0 ? "OK" : $"FAIL ({fails.Count})")}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}

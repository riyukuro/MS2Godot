using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Pack;

namespace Ms2Godot.Tests;

/// <summary>
/// The text keys the engine tells of (<see cref="NativeEvents"/>) against the rule written out here key by key
/// (res://tests/native_events.tscn; headless does). For the sequences of every MS2_NEVENTS_STEP-th npc model (default 1: all)
/// and of the player's bodies: a run of uneven frames, some longer than the sequence, with changes of speed and a pause, once by an
/// AnimationPlayer and once by a clock; fades into the next sequence; activations further in; small cases by hand; and random
/// calls in any order (plays with and without a blend, repeated plays, seeks, new starts, pauses, speeds)
/// on two players that share their clips.
/// Checked of each key: that it comes, once, in its order, in the frame its time lies in, and how long ago it says it was.
/// </summary>
public partial class NativeEventsCheck : Node
{
    readonly List<string> fails = new();
    readonly Random random = new(20261226);
    int runs, told, close, fadeTold;
    AnimationPlayer player;
    AnimationLibrary library;

    sealed record Clip(string At, KeyTexts Texts, ClipKeys Keys, Animation Animation);
    /// <summary>A key expected: at which clip time from the activation on, of which list.</summary>
    readonly record struct Want(KeyTexts Of, int Index, double Time, bool Target);

    static string Env(string name, string or) => System.Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : or;

    public override async void _Ready()
    {
        try
        {
            Run();
            await GivenBack();
        }
        catch (Exception e) { fails.Add(e.ToString()); }
        foreach (var f in fails.Take(40)) GD.PrintErr("FAIL " + f);
        GD.Print(fails.Count == 0 ? "native events: ALL OK" : $"native events: {fails.Count} failed");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    void Run()
    {
        if (NativeEvents.Fault != null) { fails.Add(NativeEvents.Fault); return; }
        AddChild(player = new AnimationPlayer { CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual });
        player.AddAnimationLibrary("", library = new AnimationLibrary());
        ByHand();
        Listening();
        Kept();
        Walked();
        StandsAtItsEnd();
        PlayedBeforeTheWalk();
        Is("a key just past the clip's end", string.Join(" ", new KeyTexts([(0, "start"), (1.00001, "end"), (1.1, "past")], 1, false).Told.Select(k => k.time <= 1)), "True True False");
        for (int i = 0; i < 40; i++) Storm();
        GD.Print($"native events: random calls told {stormTold} keys, {stormFaded} of them while fading out");
        if (stormTold < 5000 || stormFaded < 300) fails.Add("the random calls told too few keys to show anything");
        var packs = PackSet.Shared(Settings.DataDir);
        var clock = Stopwatch.StartNew();
        Bodies(packs, "Resource/Model/Character", 1);
        Bodies(packs, "Resource/Model/Npc", int.Parse(Env("MS2_NEVENTS_STEP", "1"), CultureInfo.InvariantCulture));
        GD.Print($"native events: {runs} sequences, {told} keys, {fadeTold} of them while fading out, {close} left out (a key within 1e-6 s of a frame's end), {clock.Elapsed.TotalSeconds:F0} s");
        if (told < 1000 || fadeTold < 20) fails.Add("too few keys to show anything");
    }

    void Bodies(PackSet packs, string archive, int step)
    {
        var spec = ModelBuilder.SharedSpec(Settings.NifXml);
        var kfms = packs.List(archive).Where(e => e.EndsWith(".kfm", StringComparison.OrdinalIgnoreCase)).Where((_, i) => i % step == 0).ToArray();
        foreach (var part in kfms.Chunk(24))
        {
            var read = new ConcurrentBag<(string, KeyTexts)>();
            Parallel.ForEach(part, new ParallelOptions { MaxDegreeOfParallelism = 6 }, e =>
            {
                KfmFile kfm;
                try { kfm = KfmFile.LoadEntry(packs, archive, e); }
                catch (Exception) { return; }   // a file no body can be made of
                var xml = KfCompanionKeys.Load(packs, archive, KfCompanionKeys.XmlEntry(e));
                foreach (var s in kfm.Sequences)
                {
                    string entry = KfmFile.Resolve(e, s.KfPath);
                    if (!packs.Exists(archive, entry)) continue;
                    var kf = KfAnimation.Read(spec, packs.Read(archive, entry), s.Name);
                    read.Add(($"{e}:{s.Id}_{s.Name}", new KeyTexts(KfCompanionKeys.Join(kf.TextKeys, s.KfPath, xml), kf.Duration, KfCycle.Of(kf.Cycle) == KfCycle.Run.Loop)));
                }
            });
            Clip last = null;
            foreach (var (at, texts) in read.OrderBy(r => r.Item1, StringComparer.Ordinal))
            {
                if (texts.Duration < 0.002) continue;
                var c = Make(at, texts);
                Whole(c);
                if (last != null) Fade(last, c);
                player.Stop();   // it keeps a clip it fades out by address
                if (last != null) library.RemoveAnimation(last.At);
                last = c;
            }
            if (last != null) library.RemoveAnimation(last.At);
        }
    }

    Clip Make(string at, KeyTexts texts)
    {
        at = at.Replace('/', '_').Replace(':', '_').Replace(',', '_').Replace('[', '_');
        var a = new Animation { Length = (float)texts.Duration, LoopMode = texts.Loops ? Animation.LoopModeEnum.Linear : Animation.LoopModeEnum.None };
        var k = new ClipKeys(texts);
        k.Bind(a);
        library.AddAnimation(at, a);
        return new(at, texts, k, a);
    }

    /// <summary>The rule: the keys in (from, to], with from itself at an activation, of a sequence whose time runs on: round by round,
    /// each in the list's order.</summary>
    static void Expect(List<Want> into, KeyTexts of, double from, bool with, double to, bool target)
    {
        double d = of.Duration;
        int rounds = of.Loops ? (int)(to / d) : 0;
        for (int r = Math.Max(0, (int)(from / d) - 1); r <= rounds || r == 0; r++)
            for (int i = 0; i < of.Told.Length; i++)
            {
                double t = of.Told[i].time, at = r * d + t;
                if (t <= d && at <= to && (at > from || with && at == from)) into.Add(new(of, i, at, target));
            }
    }

    static bool Near(KeyTexts of, double time)
    {
        double at = of.Loops ? time % of.Duration : time;
        foreach (var (t, _) in of.Told) if (Math.Abs(t - at) < 1e-6 || of.Loops && Math.Abs(Math.Abs(t - at) - of.Duration) < 1e-6) return true;
        return of.Loops && Math.Min(at, of.Duration - at) < 1e-6;
    }

    /// <summary>Where an AnimationPlayer stands for that time: a clip without a loop is at its end from 1e-5 before it on.</summary>
    static double Held(KeyTexts of, double time) => !of.Loops && Mathf.IsEqualApprox(time, of.Duration, 1e-5 * Math.Max(1, of.Duration)) ? of.Duration : time;

    void Same(string what, List<Want> want, ReadOnlySpan<KeyEvent> got, Func<Want, double> ago)
    {
        told += got.Length;
        bool same = want.Count == got.Length;
        for (int i = 0; same && i < got.Length; i++)
            same = got[i].Keys == want[i].Of && got[i].Index == want[i].Index && got[i].Target == want[i].Target && Math.Abs(got[i].Ago - ago(want[i])) < 1e-5;
        if (same) return;
        var g = new List<string>();
        foreach (var e in got) g.Add($"{e.Text}@{e.Time:F4}-{e.Ago:F4}{(e.Target ? "" : "~")}");
        fails.Add($"{what}: want [{string.Join(", ", want.Select(w => $"{w.Of.Told[w.Index].text}@{w.Time:F4}-{ago(w):F4}{(w.Target ? "" : "~")}"))}], got [{string.Join(", ", g)}]");
    }

    void Whole(Clip c)
    {
        runs++;
        using var byPlayer = new KeyTrack(player);
        using var clocks = new KeyClocks();
        using var byClock = new KeyTrack(clocks);
        double d = c.Texts.Duration, now = 100 + random.NextDouble() * 1000, speed = 0.5 + random.NextDouble() * 1.5, time = 0;
        if (player.IsPlaying()) player.Stop();
        player.SpeedScale = (float)speed; speed = player.SpeedScale;
        player.Play(c.At);
        byClock.Play(c.Keys, now, speed);
        var want = new List<Want>();
        var wantPlayer = new List<Want>();
        bool first = true;
        double end = d * (c.Texts.Loops ? 2.5 : 1.2);
        for (int f = 0; time < end && f < 90; f++)
        {
            double dt = f == 5 ? d * (0.3 + random.NextDouble() * 3) : Math.Max(end / 40, 0.004) * (0.2 + random.NextDouble());
            if (f % 9 == 7)
            {
                speed = f % 2 == 0 ? 0 : 0.5 + random.NextDouble();
                player.SpeedScale = (float)speed; speed = player.SpeedScale;
                byClock.Clock(now, speed);
            }
            want.Clear();
            double to = time + dt * speed;
            now += dt;
            wantPlayer.Clear();
            if (speed > 0)
            {
                Expect(want, c.Texts, time, first, to, true);
                Expect(wantPlayer, c.Texts, Held(c.Texts, time), first, Held(c.Texts, to), true);
            }
            player.Advance(dt);
            clocks.Step(now);
            if (speed == 0) { byPlayer.Clear(); continue; }
            bool near = Near(c.Texts, to) || Near(c.Texts, time) && !first;
            if (near && (c.Texts.Loops || to < d)) { close++; byPlayer.Clear(); byClock.Clear(); }
            else
            {
                double Ago(Want w) => (to - w.Time) / speed;
                Same($"{c.At} player frame {f} {time:F4}..{to:F4} of {d:F4}", wantPlayer, byPlayer.Take(), w => Math.Max(0, Ago(w)));
                Same($"{c.At} clock frame {f} {time:F4}..{to:F4} of {d:F4}", want, byClock.Take(), Ago);
            }
            time = to; first = false;
            if (fails.Count > 60) throw new InvalidOperationException("too many failures");
        }
    }

    void Fade(Clip a, Clip b)
    {
        using var byPlayer = new KeyTrack(player);
        using var clocks = new KeyClocks();
        using var byClock = new KeyTrack(clocks);
        const double Blend = 0.12;
        double now = 50, start = a.Texts.Duration * random.NextDouble() * 0.9;
        if (player.IsPlaying()) player.Stop();
        player.SpeedScale = 1;
        player.Play(a.At);
        player.Advance(start);
        byClock.Play(a.Keys, now);
        clocks.Step(now += start);
        byPlayer.Clear(); byClock.Clear();
        player.Play(b.At, Blend);
        byClock.Play(b.Keys, now, 1, 0, Blend);
        var want = new List<Want>();
        var wantPlayer = new List<Want>();
        // The player drops what is left of a fade below 1e-5 of it, and all of it when the new clip has ended.
        double Faded(double at) => at > Blend * (1 - 1e-5) ? Blend : at;
        bool ended = false;
        double t = 0;
        for (int f = 0; f < 12; f++)
        {
            double dt = 0.005 + random.NextDouble() * 0.02;
            want.Clear();
            Expect(want, a.Texts, start + Math.Min(t, Blend), false, start + Math.Min(t + dt, Blend), false);
            int fading = want.Count;
            double to = t + dt;
            player.Advance(dt);
            clocks.Step(now += dt);
            Expect(want, b.Texts, t, f == 0, to, true);
            wantPlayer.Clear();
            if (!ended) Expect(wantPlayer, a.Texts, start + Faded(t), false, start + Faded(to), false);
            Expect(wantPlayer, b.Texts, Held(b.Texts, t), f == 0, Held(b.Texts, to), true);
            ended |= !b.Texts.Loops && Held(b.Texts, to) >= b.Texts.Duration;
            if (Near(a.Texts, start + Math.Min(t, Blend)) || Near(a.Texts, start + Math.Min(to, Blend)) || Near(b.Texts, to) || f > 0 && Near(b.Texts, t))
            { close++; byPlayer.Clear(); byClock.Clear(); }
            else
            {
                fadeTold += fading;
                double Ago(Want w) => Math.Min(dt, w.Target ? to - w.Time : start + to - w.Time);
                Same($"{a.At} into {b.At} player frame {f}", wantPlayer, byPlayer.Take(), w => Math.Max(0, Ago(w)));
                Same($"{a.At} into {b.At} clock frame {f}", want, byClock.Take(), Ago);
            }
            t = to;
        }
    }

    string Told(KeyTrack t)
    {
        var l = new List<string>();
        foreach (var e in t.Take()) l.Add(e.Target ? e.Text : "~" + e.Text);
        return string.Join(" ", l);
    }

    void Is(string what, string got, string want) { if (got != want) fails.Add($"{what}: \"{got}\", want \"{want}\""); }

    void ByHand()
    {
        var once = Make("once", new([(0, "start"), (0.5, "b"), (0.25, "a"), (1, "end"), (1.2, "never")], 1, false));
        var loop = Make("loop", new([(0, "start"), (0.5, "b"), (0.25, "a"), (1, "end"), (1.2, "never")], 1, true));
        var plain = Make("plain", new([], 1, false));
        // three "a", one of them past the end: a listener each, so the two that come are told three times each; "A" is another text
        var twice = Make("twice", new([(0, "start"), (0, "start"), (0.5, "a"), (0.5, "b"), (0.25, "a"), (0.25, "A"), (1, "end"), (1, "end"), (1.2, "a")], 1, false));
        using var t = new KeyTrack(player);
        player.Play("once"); Is("Play", Told(t), "");
        player.Advance(0.5); Is("the list's order", Told(t), "start b a");
        player.Advance(0.625); Is("held at the end", Told(t), "end");
        player.Advance(0.5); Is("after the end", Told(t), "");
        player.Play("once"); player.Advance(0); Is("the first frame", Told(t), "start");
        player.Advance(0); Is("no time", Told(t), "");
        player.Advance(0.25); Is("played again after its end", Told(t), "a");
        player.Play("once"); player.Advance(0.125); Is("played while it plays", Told(t), "");
        player.Seek(0, true); Is("a seek", Told(t), "");
        player.Advance(0.25); Is("sought back in a clip that holds", Told(t), "a");
        player.Seek(0, true); t.Restart(); player.Advance(0.25); Is("taken back to its start", Told(t), "start a");
        player.Play("loop"); player.Advance(0.75); Is("a loop's first pass", Told(t), "start b a");
        player.Advance(2.5); Is("whole passes in a frame", Told(t), "end start b a end start b a end start a");
        player.Play("plain", 0.5); player.Advance(0.25); Is("fading out", Told(t), "~b");
        player.Advance(0.75); Is("faded out, up to the fade's end", Told(t), "");
        player.Play("loop"); player.Advance(0.875); t.Clear(); player.Play("plain", 0.5); player.Advance(2); Is("a long frame over a fade", Told(t), "~end ~start ~a");
        player.Play("once"); player.Seek(0.4, true); player.Advance(0.2); Is("begun further in", Told(t), "start b a");
        var s = t.State;
        if (!s.Playing || Math.Abs(s.Position - 0.6) > 1e-5 || s.Length != 1 || s.Loops || s.Speed != 1 || s.Animation != once.Animation.GetInstanceId()) fails.Add($"state: {s.Playing} {s.Position} {s.Length} {s.Loops} {s.Speed}");
        // a copy of the clip put in its place while it plays (a posed player's clips without bone tracks): the same pass goes on
        using (var copies = new AnimationLibrary())
        {
            copies.AddAnimation("once", (Animation)once.Animation.Duplicate());
            void Put(AnimationLibrary l) { player.RemoveAnimationLibrary(""); player.AddAnimationLibrary("", l); }
            player.Stop(); t.Clear();
            player.Play("once"); player.Seek(0, true); Put(copies); player.Advance(0.3); Is("a copy before the first step", Told(t), "start a");
            Put(library); player.Advance(0.3); Is("the clip itself again", Told(t), "b");
            player.Stop();
        }
        player.Play("loop"); player.Advance(0.3); player.Pause(); t.Clear(); player.Play(); player.Advance(0.3); Is("played on after a pause", Told(t), "b");
        player.Pause(); player.Stop(); player.Play("loop"); player.Advance(0.1); Is("stopped, then played", Told(t), "start");
        player.Play("once", 0, 0f); player.Advance(0.1); player.Advance(0.5); Is("held at its first frame", Told(t), "start");
        player.Play("once", 0, 1f); player.Seek(0, true); player.Advance(0.3); Is("let go", Told(t), "a");
        player.Play("twice"); player.Advance(0.3); Is("equal texts", Told(t), "start start a a a A");
        player.Advance(1); Is("equal texts, the rest", Told(t), "a a a b end end");
        t.Follow(null);
        player.Advance(1); Is("without a player", Told(t), "");

        using var clocks = new KeyClocks();
        using var c = new KeyTrack(clocks);
        c.Play(loop.Keys, 10, 1, 0.3);
        clocks.Step(10); Is("a clock's activation", Told(c), "");
        clocks.Step(10.1); Is("a clock begun further in", Told(c), "start a");
        c.Clock(10.1, 0); clocks.Step(20); Is("a clock that stands still", Told(c), "");
        c.Clock(20, 2); clocks.Step(20.1); Is("twice as fast", Told(c), "b");
        c.Clock(20.1, 1, 0.1); clocks.Step(20.2); Is("a loop taken back ends its pass", Told(c), "end start");
        c.Play(null, 21); clocks.Step(30); Is("no sequence", Told(c), "");
        c.Play(loop.Keys, 40); clocks.Step(40.3); c.Clear();
        c.Play(once.Keys, 40.3, 1, 0, 0.72); clocks.Step(40.35); Is("a fade begins", Told(c), "start");
        c.Clock(40.4, 0); clocks.Step(45); Is("a pause in a fade", Told(c), "");
        c.Clock(45, 1); clocks.Step(45.2); Is("both go on after the pause", Told(c), "~b a");
        clocks.Step(46); Is("the rest of the fade", Told(c), "~end ~start b end");
        c.Play(loop.Keys, 50); clocks.Step(50.1); c.Clear();
        c.Clock(50.1, 0); c.Play(once.Keys, 50.2, 0, 0, 0.5); clocks.Step(51); Is("played in a pause", Told(c), "");
        c.Clock(51, 1); clocks.Step(51.3); Is("its fade after the pause", Told(c), "~a start a");
        c.Play(loop.Keys, 60); clocks.Step(60.1); c.Clear();
        c.Clock(60.1, 0); c.Play(once.Keys, 61, 1, 0, 0.5); clocks.Step(61.3); Is("a play that ends the pause", Told(c), "~a start a");

        player.Stop();
        foreach (var x in new[] { once, loop, plain, twice }) library.RemoveAnimation(x.At);
    }

    /// <summary>A track made after the play and its seek, as a body's first one is.</summary>
    void Listening()
    {
        var a = Make("listen a", new([(0, "a0"), (0.5, "a5"), (1, "end")], 1, true));
        var b = Make("listen b", new([(0, "b0"), (0.5, "b5"), (1, "end")], 1, false));
        player.Play(a.At); player.Seek(0, true);
        using (var t = new KeyTrack(player)) { t.Restart(); player.Advance(0.1); Is("heard after its first step", Told(t), "a0"); }
        using (var t = new KeyTrack(player)) { player.Advance(0.5); Is("heard while it plays", Told(t), "a5"); }
        using (var t = new KeyTrack(player))
        {
            player.Play(b.At, 0.3); player.Seek(0.6, true); t.Restart(); player.Advance(0.1); Is("another begun further in", Told(t), "b0 b5");
            player.Play(a.At); player.Play(b.At, 0.3); player.Advance(0.1); Is("replaced before its first step", Told(t), "~a0 b0");
            player.Play(a.At); player.Seek(0, true); t.Restart(); player.Play(b.At, 0.3); player.Seek(0, true); t.Restart();
            player.Advance(0.1); Is("replaced before its first step, both sought", Told(t), "~a0 b0");
            player.Advance(0.1); Is("told once", Told(t), "");
            player.Play(a.At); player.Seek(0.45, true); player.Advance(0); t.Clear();
            player.Play(b.At, 0.3); player.Advance(0.01); player.Play(a.At, 0.3); player.Advance(0.01); player.Play(b.At, 0.3); t.Clear();
            player.Advance(0.1); Is("played again in its own fade", Told(t), "b0");
            // backwards nothing is told, and forwards again what lies ahead of the turn
            player.Play(a.At); player.Advance(0.6); t.Clear();
            player.SpeedScale = -1; player.Advance(0.2); Is("backwards", Told(t), "");
            player.SpeedScale = 1; player.Advance(0.2); Is("forwards again", Told(t), "a5");
        }
        player.Stop();
        foreach (var x in new[] { a, b }) library.RemoveAnimation(x.At);
    }

    /// <summary>Keys that wait keep their texts, also when the clip and its list are gone.</summary>
    void Kept()
    {
        var next = Make("kept next", new([], 1, true));
        using var t = new KeyTrack(player);
        var gone = new WeakReference(null);
        PlayLost(gone);
        for (int i = 0; i < 3; i++) { player.Play(i % 2 == 0 ? next.At : "kept other"); player.Advance(0.1); }
        for (int i = 0; i < 20; i++)
        {
            GC.Collect(); GC.WaitForPendingFinalizers();
            _ = new ClipKeys(new KeyTexts([(0, "wrong")], 1, false));
        }
        string got;
        try { got = Told(t); } catch (Exception e) { got = e.GetType().Name; }
        Is("a waiting key of a clip that is gone", got, "waits still");
        player.Advance(0.1);
        player.Stop();
        library.RemoveAnimation(next.At); library.RemoveAnimation("kept other");
    }

    /// <summary>The keys being walked keep their texts when a handler drops the track and the clip, and new lists are made.</summary>
    void Walked()
    {
        var gone = new WeakReference(null);
        var t = new KeyTrack(player);
        PlayLost(gone);
        var got = new List<string>();
        try
        {
            foreach (var e in t.Take())
            {
                got.Add(e.Text);
                t.Dispose();
                for (int i = 0; i < 5; i++)
                {
                    GC.Collect(); GC.WaitForPendingFinalizers();
                    _ = new ClipKeys(new KeyTexts([(0, "wrong"), (0, "wrong")], 1, false));
                }
            }
        }
        catch (Exception e) { got.Add(e.GetType().Name); }
        Is("the keys of a walk whose clip goes", string.Join(" ", got), "waits still");
        player.Stop();
        library.RemoveAnimation("kept other");
    }

    /// <summary>A body that left the tree and comes back holds its clip's last frame: the end it has told stays told.</summary>
    void StandsAtItsEnd()
    {
        var c = Make("stands", new([(0, "start"), (1, "end")], 1, false));
        var keys = new SequenceKeys();
        void Walk()
        {
            var told = keys.Take();
            for (int i = 0; i < told.Length; i++) { keys.Of(i, told[i]); keys.Told(i, told[i]); }
            keys.Taken();
        }
        player.Play(c.At); keys.Begun(player, c.At);
        player.Advance(1.5); Walk();
        Is("a sequence that has ended", keys.Ended.ToString(), "True");
        keys.Dispose();
        keys.Begun(player, c.At, goesOn: true);
        player.Advance(0.5); if (keys.Any) Walk();
        Is("it stands at its end when the body comes back", keys.Ended.ToString(), "True");
        player.Play(c.At); keys.Begun(player, c.At);
        Is("it is played again", keys.Ended.ToString(), "False");
        player.Advance(0.5); Walk();
        keys.Begun(player, c.At, goesOn: true);
        player.Advance(1); Walk();
        Is("it plays on and ends", keys.Ended.ToString(), "True");
        // it leaves with keys of an earlier play waiting: they are not counted for the new track
        player.Play(c.At); keys.Begun(player, c.At); player.Advance(1.5);
        player.Play(c.At); player.Seek(0, true); keys.Restarted();
        keys.Dispose();
        keys.Begun(player, c.At, goesOn: true);
        player.Advance(0.5); player.Advance(1); Walk();
        Is("it leaves with keys waiting, comes back and ends", keys.Ended.ToString(), "True");
        keys.Dispose();
        player.Stop();
        library.RemoveAnimation(c.At);
    }

    /// <summary>A play while keys of the one before wait, or from the handler of one of them: those stay the old sequence's, and its
    /// "end" does not end the new one.</summary>
    void PlayedBeforeTheWalk()
    {
        var a = Make("walk a", new([(0.1, "x"), (0.2, "end")], 1, false));
        var b = Make("walk b", new([(0, "b0"), (0.5, "end")], 1, false));
        foreach (bool inWalk in new[] { false, true })
        {
            var keys = new SequenceKeys();
            void Play(string at) { player.Play(at); player.Seek(0, true); keys.Begun(player, at); }
            string Walk(Action first)
            {
                var got = new List<string>();
                var told = keys.Take();
                for (int i = 0; i < told.Length; i++)
                {
                    got.Add($"{keys.Of(i, told[i])}:{told[i].Text}");
                    if (i == 0) first?.Invoke();
                    keys.Told(i, told[i]);
                }
                keys.Taken();
                return $"{string.Join(" ", got)} {keys.Ended}";
            }
            string how = inWalk ? "played by the handler of a key" : "played while keys wait";
            Play(a.At); player.Advance(0.3);
            if (!inWalk) Play(b.At);
            Is(how, Walk(inWalk ? () => Play(b.At) : null), $"{a.At}:x {a.At}:end False");
            player.Advance(0.6);
            Is($"{how}, the new one", Walk(null), $"{b.At}:b0 {b.At}:end True");
            keys.Dispose();
            player.Stop();
        }
        library.RemoveAnimation(a.At); library.RemoveAnimation(b.At);
    }

    /// <summary>Lists are given back when nothing plays them.</summary>
    async Task GivenBack()
    {
        var gone = new WeakReference(null);
        Lose(gone);
        for (int i = 0; i < 20 && gone.IsAlive; i++)
        {
            GC.Collect(); GC.WaitForPendingFinalizers();
            _ = new ClipKeys(new KeyTexts([], 1, false));
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        if (gone.IsAlive) fails.Add("a list nothing uses is kept");
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    void PlayLost(WeakReference gone)
    {
        var c = Make("kept", new([(0, "waits"), (0, "still")], 1, true));
        _ = Make("kept other", new([], 1, true));
        gone.Target = c.Texts;
        player.Play(c.At); player.Advance(0.1);
        player.Play("kept other"); player.Advance(0.1);
        library.RemoveAnimation(c.At);
        c.Animation.Dispose();
    }

    int stormTold, stormFaded;

    /// <summary>One clip of a player as the rule sees it.</summary>
    sealed class Heard
    {
        public Clip Of;
        public double At, Mark, Speed = 1;      // where it stands; up to where its keys were told
        public bool First = true;               // the key at the mark itself is still to come
        public double Left, Blend;              // fading out: the share left, and the seconds of the whole fade
        public bool Told = true;                // not when the same clip was played anew since
        public double Round => Of.Texts.Duration;
        public bool Loops => Of.Texts.Loops;
    }

    /// <summary>An AnimationPlayer and what it should tell.</summary>
    sealed class Actor
    {
        public AnimationPlayer Player;
        public KeyTrack Track;
        public Heard Now;
        public readonly List<Heard> Fades = new();
        public double Scale = 1;
        public bool Playing;
        bool playsOn;                           // played again after a pause, and not stepped since

        /// <summary>A paused clip that is played again goes on when it still stands where it was told up to; sought elsewhere while it
        /// was paused, or paused at its very start, it begins anew.</summary>
        public void Settle()
        {
            if (playsOn && (Math.Abs(Now.At - Now.Mark) > 1e-9 || Now.Mark <= 0)) Now = new Heard { Of = Now.Of, At = Now.At, Speed = Now.Speed };
            playsOn = false;
        }

        public void Play(Clip c, double blend, double speed)
        {
            if (Now != null)
            {
                if (Now.Of != c) Settle();
                double all = Math.Max(0, 1 - Fades.Sum(f => f.Left));
                if (blend > 0) Fades.Add(new Heard { Of = Now.Of, At = Now.At, Mark = Now.Mark, First = Now.First, Speed = Now.Speed, Left = all, Blend = blend });
                else Fades.Clear();
            }
            foreach (var f in Fades) if (f.Of == c) f.Told = false;
            if (Now?.Of != c || !c.Texts.Loops && Now.At >= Now.Round) { Now = new Heard { Of = c }; playsOn = false; }
            else if (!Playing) playsOn = true;
            Now.Speed = speed;
            Playing = true;
            Player.Play(c.At, blend, (float)speed);
        }

        public void Seek(double to, bool restarts)
        {
            Settle();   // the player makes the first step of a play before it seeks
            Player.Seek(to, true);
            if (restarts) { Track.Restart(); Now = new Heard { Of = Now.Of, At = to, Speed = Now.Speed }; playsOn = false; return; }
            Now.At = to;
        }
    }

    void Storm()
    {
        var clips = new List<Clip>();
        for (int n = random.Next(3, 7), i = 0; i < n; i++)
        {
            double d = 0.05 + random.NextDouble() * (i % 3 == 0 ? 0.1 : 1.5);
            var keys = new List<(double, string)> { (0, "start") };
            for (int k = random.Next(7); k > 0; k--) keys.Add((random.Next(9) == 0 ? 0 : random.NextDouble() * d * 1.1, "k" + random.Next(5)));
            keys.Add((d, "end"));
            clips.Add(Make($"storm {i}", new(keys, (float)d, random.Next(2) == 0)));
        }
        var actors = new Actor[2];
        for (int i = 0; i < 2; i++)
        {
            var p = new AnimationPlayer { CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual };
            AddChild(p);
            p.AddAnimationLibrary("", library);
            actors[i] = new Actor { Player = p, Track = new KeyTrack(p) };
        }
        for (int f = 0; f < 400 && fails.Count < 20; f++)
        foreach (var a in actors)
        {
            var did = new List<string>();
            for (int calls = a.Now == null ? 1 : random.Next(5) switch { 0 => 1, 1 => random.Next(1, 4), _ => 0 }; calls > 0; calls--)
            {
                int what = a.Now == null ? 0 : random.Next(8);
                if (what <= 2 || !a.Playing && what != 7)
                {
                    var c = random.Next(4) == 0 && a.Now != null ? a.Now.Of : clips[random.Next(clips.Count)];
                    double blend = random.Next(3) == 0 ? 0 : 0.02 + random.NextDouble() * 0.2, speed = (float)(random.Next(6) == 0 ? 0 : 0.5 + random.NextDouble());
                    did.Add($"play {c.At} {blend:F3} x{speed:F3}");
                    a.Play(c, blend, speed);
                }
                else if (what <= 4)
                {
                    double to = random.Next(3) == 0 ? 0 : random.NextDouble() * a.Now.Round * 0.98;
                    bool restarts = random.Next(3) != 0;
                    did.Add($"seek {to:F4}{(restarts ? " anew" : "")}");
                    a.Seek(to, restarts);
                }
                else if (what == 5) { did.Add("pause"); a.Player.Pause(); a.Playing = false; }
                else { a.Player.SpeedScale = (float)(random.Next(9) == 0 ? 20 : 0.3 + random.NextDouble() * 1.5); a.Scale = a.Player.SpeedScale; did.Add($"scale {a.Scale:F3}"); }
            }
            if (!a.Playing) { Same("storm: a player that stands", new(), a.Track.Take(), _ => 0); continue; }
            Frame(a, random.Next(20) == 0 ? random.NextDouble() * 3 : 0.002 + random.NextDouble() * 0.04, $"storm frame {f} [{string.Join(", ", did)}]");
        }
        foreach (var a in actors) { a.Track.Dispose(); a.Player.Stop(); a.Player.RemoveAnimationLibrary(""); a.Player.Free(); }
        foreach (var c in clips) library.RemoveAnimation(c.At);
    }

    void Frame(Actor a, double dt, string what)
    {
        var want = new List<Want>();
        var ago = new Dictionary<Want, double>();
        bool near = false;
        void Tell(Heard r, double to, double seen, bool target)
        {
            double speed = r.Speed * a.Scale;
            int was = want.Count;
            if (r.At < r.Mark) r.Mark = r.Loops ? r.Mark - r.Round : r.At;   // sought back: a loop's pass ends
            double shift = r.Mark < 0 ? r.Round : 0;
            double end = Held(r.Of.Texts, seen);
            Expect(want, r.Of.Texts, Held(r.Of.Texts, r.Mark + shift), r.First, end + shift, target);
            for (int i = was; i < want.Count; i++) ago[want[i]] = speed <= 0 ? 0 : Math.Clamp((to + shift - want[i].Time) / speed, 0, dt);
            near |= Near(r.Of.Texts, end) && (r.Loops || end < r.Round) || Near(r.Of.Texts, Math.Abs(r.Mark)) && !r.First && r.Mark > 0 && r.Mark < r.Round;
        }
        foreach (var f in a.Fades)
        {
            double speed = f.Speed * a.Scale, share = a.Scale * dt / f.Blend;
            bool last = f.Left - share <= 1e-5;
            double seen = last ? dt * f.Left / share : dt;
            if (f.Told && seen > 0) { Tell(f, f.At + speed * dt, f.At + speed * seen, false); f.First = false; f.Mark = f.At + speed * dt; }
            f.At += speed * dt;
            f.Left = last ? 0 : f.Left - share;
        }
        a.Fades.RemoveAll(f => f.Left <= 0);
        a.Settle();
        var n = a.Now;
        double at = n.At + n.Speed * a.Scale * dt;
        Tell(n, at, at, true);
        n.First = false; n.At = n.Mark = n.Loops ? at % n.Round : Held(n.Of.Texts, at);
        if (!n.Loops && n.At >= n.Round) { n.At = n.Mark = n.Round; a.Playing = false; a.Fades.Clear(); }
        a.Player.Advance(dt);
        if (near) { close++; a.Track.Clear(); return; }
        stormTold += want.Count; stormFaded += want.Count(w => !w.Target);
        Same(what, want, a.Track.Take(), w => ago[w]);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static void Lose(WeakReference gone)
    {
        var texts = new KeyTexts([(0, "x")], 1, false);
        gone.Target = texts;
        using var a = new Animation();
        new ClipKeys(texts).Bind(a);
    }
}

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
/// AnimationPlayer and once by a clock; fades into the next sequence; activations further in; and small cases by hand.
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

    public override void _Ready()
    {
        try { Run(); }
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

        // lists are given back when nothing plays them
        var gone = new WeakReference(null);
        Lose(gone);
        for (int i = 0; i < 20 && gone.IsAlive; i++)
        {
            GC.Collect(); GC.WaitForPendingFinalizers();
            _ = new ClipKeys(plain.Texts);
        }
        if (gone.IsAlive) fails.Add("a list nothing uses is kept");
        player.Stop();
        foreach (var x in new[] { once, loop, plain, twice }) library.RemoveAnimation(x.At);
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

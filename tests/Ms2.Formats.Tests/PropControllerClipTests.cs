using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// A model's own transform controllers play as one clip (KfAnimation.FromControllers) while each controller keeps its own
/// time, as the effect runtime and Gamebryo do (NiTimeController::ComputeScaledTime): a looping controller shorter than the
/// merged span cycles on its own span. The clip took the merged span and held every shorter controller on its last key
/// after one cycle (the flying birds' 0.6 s wings under their 28.6 s tail beat once a loop), and with the path controllers
/// (PathInterpolatorTests) the ks_npc butterflies' wings would have beaten once per 10 s flight.
/// </summary>
[DataFixture]
public class PropControllerClipTests
{
    /// <summary>
    /// Whole list: every model placed in a field whose controllers clip loops and holds a looping controller shorter than the
    /// merged span. Every such controller's channel is back where it was one of its own periods later, and ends the clip
    /// where it starts (or jumps no further than the controller does at its own loop). Its speed is fitted to whole cycles
    /// within <see cref="KfAnimation.ClipFit"/> where a clip up to the length cap allows it; the rest are printed with their
    /// speed change.
    /// </summary>
    [GameData]
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    public void EveryLoopingPropControllerRunsWholeCyclesInItsClip(string env)
    {
        var dir = DataSets.DirOf(env);
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) Assert.Ignore($"{env} not set");
        using var packs = new PackSet(dir);
        var spec = new NifSpec(NifEnv.NifXml());
        var models = PathInterpolatorTests.FieldModels(packs);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int files = 0, entities = 0, loops = 0, longer = 0;
        long keysSpan = 0, keysClip = 0, keysMax = 0;   // keys the clip samples at 30 a second over every channel: over one merged span / as built
        var maps = new SortedSet<string>(StringComparer.Ordinal);
        var off = new List<(double err, string at)>();
        var bad = new List<string>();
        foreach (var (_, m) in models.OrderBy(kv => kv.Value.entry, StringComparer.Ordinal))
        {
            if (m.archive == null || !m.entry.EndsWith(".nif", StringComparison.OrdinalIgnoreCase) || !seen.Add(m.archive + "/" + m.entry)) continue;
            NifFile nif;
            try { nif = NifFile.Load(spec, packs.Read(m.archive, m.entry)); }
            catch (Exception) { continue; }
            var anim = KfAnimation.FromControllers(nif, loopWhenAnyLoops: true);
            if (anim == null || anim.Cycle != 0) continue;
            // the controllers FromControllers plays, the last one per target (the channel it keeps)
            var B = nif.Blocks;
            var byTarget = new Dictionary<string, TimeCtl>(StringComparer.Ordinal);
            var own = new Dictionary<string, KfChannel>(StringComparer.Ordinal);
            foreach (var c in B)
            {
                if (c.Type != "NiTransformController" || !c.Has("Target")) continue;
                long ti = c.Int("Target"), ii = c.IntOr("Interpolator", -1);
                if (ti < 0 || ii < 0) continue;
                var ip = B[(int)ii];
                if (!(ip.Type == "NiPathInterpolator" || (ip.Type == "NiTransformInterpolator" && ip.IntOr("Data", -1) >= 0))) continue;
                var name = nif.NodeName((int)ti);
                if (string.IsNullOrEmpty(name)) continue;
                var tc = TimeCtl.Of(c);
                if (tc.Freq <= 0) tc.Freq = 1;
                byTarget[name] = tc;
                own[name] = ip.Type == "NiPathInterpolator" ? null! : KfAnimation.ChannelOf(nif, ip);
            }
            double start = byTarget.Values.Min(t => t.Start), stop = byTarget.Values.Max(t => t.Stop), span = stop - start;
            bool Short(TimeCtl t) => t.Cycle != 2 && t.Stop - t.Start < span - 1e-4;
            if (!byTarget.Values.Any(Short)) continue;
            files++;
            entities += m.entities;
            maps.UnionWith(m.maps);
            int k = (int)Math.Round(anim.Duration / span);
            if (k > 1) longer++;
            int nch = anim.Channels.Values.Sum(c => (c.T != null ? 1 : 0) + (c.R != null ? 1 : 0) + (c.S != null ? 1 : 0));
            long ks = nch * ((long)Math.Round(span * 30) + 1), kc = nch * ((long)Math.Round(anim.Duration * 30) + 1);
            keysSpan += ks; keysClip += kc; keysMax = Math.Max(keysMax, kc);
            foreach (var (name, tc) in byTarget)
            {
                if (!(Short(tc) || (k > 1 && tc.Cycle != 2)) || !anim.Channels.TryGetValue(name, out var ch)) continue;
                loops++;
                string at = $"{m.entry} {name} ({tc.Stop - tc.Start:0.###} s in a {anim.Duration:0.###} s clip)";
                double err = Math.Abs(KfAnimation.ClipFitOf(tc, anim.Duration) - 1);
                if (err > KfAnimation.ClipFit) off.Add((err, at));
                // it keeps cycling: one of its periods later (in clip time) it is where it was, for every whole period the clip holds
                double per = (tc.Stop - tc.Start) * (tc.Cycle == 1 ? 2 : 1) / tc.Freq / KfAnimation.ClipFitOf(tc, anim.Duration);
                for (int j = 0; (j + 1.37) * per < anim.Duration - 1e-6 && j < 4; j++)
                {
                    double u = (j + 0.37) * per, v = u + per;
                    if ((ch.T != null && Distance(ch.T(u), ch.T(v)) > 1e-3) || (ch.R != null && 1 - Math.Abs(ch.R(u).Dot(ch.R(v))) > 1e-6) ||
                        (ch.S != null && Math.Abs(ch.S(u) - ch.S(v)) > 1e-4))
                    { bad.Add($"{at}: not where it was one period ({per:0.###} s) earlier at {v:0.###} s"); break; }
                }
                // the clip may jump at its loop only as far as the controller itself does at its own (its keys at Stop and Start)
                double d = anim.Duration;
                var o = own[name];
                double a = tc.Start, b = tc.Cycle == 1 ? tc.Start : tc.Stop;
                if (ch.T != null && Distance(ch.T(0), ch.T(d)) > (o?.T != null ? Distance(o.T(a), o.T(b)) : 0) + 1e-3)
                    bad.Add($"{at}: position jumps at the loop");
                if (ch.R != null && 1 - Math.Abs(ch.R(0).Dot(ch.R(d))) > (o?.R != null ? 1 - Math.Abs(o.R(a).Dot(o.R(b))) : 0) + 1e-6)
                    bad.Add($"{at}: rotation jumps at the loop");
                if (ch.S != null && Math.Abs(ch.S(0) - ch.S(d)) > (o?.S != null ? Math.Abs(o.S(a) - o.S(b)) : 0) + 1e-4)
                    bad.Add($"{at}: scale jumps at the loop");
            }
        }
        off.Sort((a, b) => b.err.CompareTo(a.err));
        TestContext.Out.WriteLine($"{env}: {files} models ({entities} entities on {maps.Count} maps) loop {loops} controllers shorter than " +
                                  $"their clip; {longer} clips run more than one merged span; {off.Count} controllers off their speed by more " +
                                  $"than {KfAnimation.ClipFit:P0}; their clips sample {keysSpan} keys over one merged span, {keysClip} as built (largest " +
                                  $"{keysMax}):\n" + string.Join("\n", off.Take(25).Select(x => $"  {x.err:P1} {x.at}")));
        Assert.That(files, Is.GreaterThan(50), "the field's looping prop controllers were found");
        Assert.That(bad, Is.Empty, $"{bad.Count} controllers:\n" + string.Join("\n", bad.Take(40)));
    }

    /// <summary>
    /// A clip whose first controller clamps still loops when another controller loops: the barn's first controller plays
    /// once, and the clip took its cycle, so the pig's looping points, bones and ears stopped after one pass of the clip.
    /// Gamebryo has no clip-wide cycle (NiTimeController::ComputeScaledTime wraps each controller by its own type).
    /// Past the clip's end the pig still moves, and each looping channel is back where it was one of its periods later.
    /// </summary>
    [GameData]
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    public void BarnPigKeepsMovingAfterItsClampedSiblingEnds(string env)
    {
        var dir = DataSets.DirOf(env);
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) Assert.Ignore($"{env} not set");
        using var packs = new PackSet(dir);
        var spec = new NifSpec(NifEnv.NifXml());
        var m = PathInterpolatorTests.FieldModels(packs).Values
            .FirstOrDefault(x => x.archive != null && x.entry.EndsWith("he_fi_struc_barn_a01_ani.nif", StringComparison.OrdinalIgnoreCase));
        Assert.That(m.archive, Is.Not.Null, "the barn is placed in a field");
        var nif = NifFile.Load(spec, packs.Read(m.archive, m.entry));
        var anim = KfAnimation.FromControllers(nif, loopWhenAnyLoops: true);
        Assert.That(anim, Is.Not.Null);
        var B = nif.Blocks;
        Assert.That(anim.Cycle, Is.EqualTo(0), "the clip loops");
        // the clip as a player runs it: a looping clip wraps, a clamped one holds its end
        double d = anim.Duration;
        double Play(double t) => anim.Cycle == 0 ? t % d : Math.Min(t, d);
        var byTarget = new Dictionary<string, TimeCtl>(StringComparer.Ordinal);
        foreach (var c in B)
        {
            if (c.Type != "NiTransformController" || !c.Has("Target")) continue;
            var name = nif.NodeName((int)c.Int("Target"));
            if (!string.IsNullOrEmpty(name)) byTarget[name] = TimeCtl.Of(c);
        }
        var moved = new List<string>();
        int loops = 0;
        foreach (var (name, tc0) in byTarget)
        {
            var tc = tc0;
            if (tc.Cycle != 0 || !anim.Channels.TryGetValue(name, out var ch)) continue;
            if (tc.Freq <= 0) tc.Freq = 1;
            loops++;
            double per = (tc.Stop - tc.Start) / tc.Freq / KfAnimation.ClipFitOf(tc, d);
            double a = Play(d + 0.3), b = Play(d + 1.3), c2 = Play(d + 1.3 + per);
            double Gap(double x, double y) => Math.Max(ch.T != null ? Distance(ch.T(x), ch.T(y)) : 0, ch.R != null ? (1 - Math.Abs(ch.R(x).Dot(ch.R(y)))) * 1e3 : 0);
            if (Gap(a, b) > 1e-3) moved.Add(name);
            Assert.That(Gap(b, c2), Is.LessThan(1e-3), $"{name}: back where it was one period ({per:0.###} s) later");
        }
        TestContext.Out.WriteLine($"{env}: {m.entry} clip {d:0.###} s, {loops} looping channels, {moved.Count} move past the clip's end: " + string.Join(", ", moved.Take(20)));
        Assert.That(moved.Count(x => x.Contains("pig", StringComparison.OrdinalIgnoreCase)), Is.GreaterThan(0), "the pig moves after the clip's first pass");
    }

    /// <summary>
    /// The rule above is for field props only. An effect clip (EffectNif.Build: an item's idle effect, the select screen's
    /// pose effect) keeps its first controller's cycle: one that starts with a clamp controller plays once and holds, so its
    /// bursts and flares do not replay every pass while a looping sibling runs on. Named case: the r firecracker flare of
    /// ride 50600290, whose Sphere01 clamps, moves within the clip and holds its end past it. Whole list: every nif the
    /// model-only effect routes name whose first controller clamps while another loops keeps the clamp.
    /// </summary>
    [GameData]
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    public void EffectClipsStartingWithAClampDoNotReplay(string env)
    {
        var dir = DataSets.DirOf(env);
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) Assert.Ignore($"{env} not set");
        using var packs = new PackSet(dir);
        var spec = new NifSpec(NifEnv.NifXml());
        const string Archive = "Resource/Model/Effect";

        var flare = packs.List(Archive).FirstOrDefault(e => e.EndsWith("eff_item_ride_50600290_r_firecracker_bflare.nif", StringComparison.OrdinalIgnoreCase));
        Assert.That(flare, Is.Not.Null, "the firecracker flare nif");
        var nif = NifFile.Load(spec, packs.Read(Archive, flare));
        var (first, anyLoops) = FirstAndLooping(nif);
        Assert.That(first == 2 && anyLoops, Is.True, $"{flare}: the first controller clamps and another one loops");
        var anim = KfAnimation.FromControllers(nif);
        Assert.That(anim.Cycle, Is.EqualTo(2), $"{flare}: the effect clip clamps");
        double d = anim.Duration;
        double Play(double t) => anim.Cycle == 0 ? t % d : Math.Min(t, d);
        Assert.That(anim.Channels.TryGetValue("Sphere01", out var ch), Is.True, "Sphere01 has a channel");
        double Gap(double x, double y) => Math.Max(Math.Max(ch.T != null ? Distance(ch.T(x), ch.T(y)) : 0,
            ch.R != null ? (1 - Math.Abs(ch.R(x).Dot(ch.R(y)))) * 1e3 : 0), ch.S != null ? Math.Abs(ch.S(x) - ch.S(y)) : 0);
        double moves = Enumerable.Range(0, 31).Max(i => Gap(0, d * i / 30));
        Assert.That(moves, Is.GreaterThan(1e-3), "Sphere01 moves within the clip, so a replay would show");
        Assert.That(Gap(Play(d + 0.2), d), Is.LessThan(1e-6), "Sphere01 holds its end 0.2 s past the clip");

        var table = new EffectTable(packs);
        var names = EffectLodTests.ModelOnlyEffectXmls(packs, out _, out _);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var mixed = new List<string>(); var replay = new List<string>();
        foreach (var (name, from) in names)
            foreach (var p in table.Get(name) ?? new List<EffectPart>())
            {
                if (p.Type != "nif" || string.IsNullOrEmpty(p.FilePath)) continue;
                var entry = p.FilePath.Replace('\\', '/').ToLowerInvariant();
                if (!seen.Add(entry) || !packs.Exists(Archive, entry)) continue;
                NifFile n;
                try { n = NifFile.Load(spec, packs.Read(Archive, entry)); } catch (Exception) { continue; }
                var (f, loops) = FirstAndLooping(n);
                if (f != 2 || !loops) continue;
                mixed.Add($"{entry} ({from})");
                if (KfAnimation.FromControllers(n)?.Cycle != 2) replay.Add(entry);
            }
        TestContext.Out.WriteLine($"{env}: {names.Count} model-only effect xmls, {seen.Count} nifs, {mixed.Count} start with a clamp beside a looping controller: " + string.Join(", ", mixed));
        Assert.That(replay, Is.Empty, "effect clips that would replay their clamped parts");
    }

    /// <summary>The cycle of the first transform controller FromControllers keeps (keyed data or a path) and whether any of them
    /// loops or reverses: the test's own scan, so it does not lean on the code it checks.</summary>
    static (int first, bool anyLoops) FirstAndLooping(NifFile nif)
    {
        var B = nif.Blocks;
        int first = -1; bool loops = false;
        foreach (var c in B)
        {
            if (c.Type != "NiTransformController" || !c.Has("Target")) continue;
            long ti = c.Int("Target"), ii = c.IntOr("Interpolator", -1);
            if (ti < 0 || ii < 0 || string.IsNullOrEmpty(nif.NodeName((int)ti))) continue;
            var it = B[(int)ii].Type;
            if (it == "NiTransformInterpolator" ? B[(int)ii].IntOr("Data", -1) < 0 : it != "NiPathInterpolator") continue;
            int cy = TimeCtl.Of(c).Cycle;
            if (first < 0) first = cy;
            if (cy != 2) loops = true;
        }
        return (first, loops);
    }

    static double Distance(Vec3 a, Vec3 b) { var d = a - b; return Math.Sqrt(d.X * d.X + d.Y * d.Y + d.Z * d.Z); }
}

using System.Text;
using System.Xml.Linq;
using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Audio.Tests;

/// <summary>
/// Every ground's every action row (Xml.m2d groundeffect/*.xml) through GroundEffectTable.PickFiles against
/// CGroundEffectDataManager::GetEffectFiles (@0x1413771f0, groundeffectdata.cpp:249-270): one file per &lt;effects&gt; block,
/// from that block, a block of one file always (100, groundeffectdata.cpp:226-229), an empty path none. A ground with no file
/// plays nothing (Load returns null, groundeffectdata.cpp:176-180; PlayEffects returns, :275-305). The swim keys of the body
/// (SwimRun_A run0..run5, SwimDash rundash0..rundash2, SwimIdle_A walk) and StateLand's land each have a water row.
/// </summary>
[DataFixture]
public class GroundEffectSweepTests
{
    static PackSet Packs(string env)
    {
        var d = DataSets.DirOf(env);
        if (string.IsNullOrEmpty(d) || !Directory.Exists(d)) Assert.Ignore(env + " is not set");
        return AudioData.Packs(d);
    }

    static GroundEffectTable Table(PackSet packs) =>
        new(p => packs.Exists("Xml", p) ? Encoding.UTF8.GetString(packs.Read("Xml", p)) : null);

    static List<string> Grounds(PackSet packs) =>
        packs.List("Xml").Where(e => e.StartsWith("groundeffect/", StringComparison.Ordinal) && e.EndsWith(".xml", StringComparison.Ordinal))
            .Select(e => e["groundeffect/".Length..^4]).OrderBy(e => e, StringComparer.Ordinal).ToList();

    // the effect file has a nif part (a visual), read the way EffectTable does: the part's type attribute
    static bool HasNif(PackSet packs, string file, Dictionary<string, bool> cache)
    {
        if (cache.TryGetValue(file, out bool v)) return v;
        string entry = "effect/" + file.ToLowerInvariant().Replace('\\', '/');
        v = packs.Exists("Xml", entry) && XDocument.Parse(Encoding.UTF8.GetString(packs.Read("Xml", entry)).TrimStart('﻿'))
            .Descendants().Any(e => string.Equals((string)e.Attribute("type"), "nif", StringComparison.OrdinalIgnoreCase));
        return cache[file] = v;
    }

    [GameData]
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    public void EveryGroundRowPicksOneFilePerBlock(string env)
    {
        var packs = Packs(env);
        var table = Table(packs);
        var grounds = Grounds(packs);
        Assert.That(grounds, Is.Not.Empty);
        var files = new List<string>();
        var nif = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        int rows = 0, visual = 0, soundOnly = 0, none = 0;
        var missing = new List<string>();
        var empty = new List<string>();
        foreach (var g in grounds)
            foreach (var (action, blocks) in table.Actions(g))
            {
                rows++;
                bool anyNif = false, anyFile = false;
                for (int seed = 0; seed < 32; seed++)
                {
                    table.PickFiles(g, action, new Random(seed), files);
                    int expected = 0, at = 0;
                    foreach (var b in blocks)
                    {
                        // a block of one empty path adds nothing; a block of more picks one by percent (one may be empty)
                        if (b.Count == 0) continue;
                        if (b.Count == 1 && string.IsNullOrEmpty(b[0])) continue;
                        if (b.Count == 1) { expected++; Assert.That(files[at++], Is.EqualTo(b[0]), $"{g}/{action}"); continue; }
                        if (at < files.Count && b.Contains(files[at])) { expected++; at++; }
                    }
                    Assert.That(files.Count, Is.EqualTo(at), $"{g}/{action} seed {seed}: {string.Join(", ", files)}");
                    foreach (var f in files)
                    {
                        anyFile = true;
                        if (HasNif(packs, f, nif)) anyNif = true;
                    }
                }
                if (!anyFile) { none++; empty.Add($"{g}/{action}"); }
                else if (anyNif) visual++;
                else soundOnly++;
            }
        foreach (var (f, _) in nif)
            if (!packs.Exists("Xml", "effect/" + f.ToLowerInvariant().Replace('\\', '/'))) missing.Add(f);
        TestContext.WriteLine($"{env}: {grounds.Count} grounds, {rows} rows: {visual} with a visual, {soundOnly} sound only, {none} none; {nif.Count} files, {missing.Count} not in the pack");
        TestContext.WriteLine($"  rows with no file: {string.Join(" ", empty)}");
        TestContext.WriteLine($"  files not in the pack: {string.Join(" ", missing)}");
        Assert.That(visual, Is.GreaterThan(0));
    }

    // the effect file has a part of the given type (nif, soundEvent)
    static bool HasPart(PackSet packs, string file, string type)
    {
        string entry = "effect/" + file.ToLowerInvariant().Replace('\\', '/');
        return packs.Exists("Xml", entry) && XDocument.Parse(Encoding.UTF8.GetString(packs.Read("Xml", entry)).TrimStart('\uFEFF'))
            .Descendants().Any(e => string.Equals((string)e.Attribute("type"), type, StringComparison.OrdinalIgnoreCase));
    }

    [GameData]
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    public void EverySwimKeyHasAWaterEffect(string env)
    {
        var packs = Packs(env);
        var table = Table(packs);
        var nif = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        var files = new List<string>();
        // the swim sequences' keys (SwimRun_A, SwimDash, SwimIdle_A in the PC kf) and StateLand's land: the first key of a swim
        // stroke or dash (run0, rundash0) is the splash sound (Eff_Swim, a soundEvent part), the others a wave visual
        foreach (var action in new[] { "run0", "run1", "run2", "run3", "run4", "run5", "rundash0", "rundash1", "rundash2", "walk", "land" })
        {
            table.PickFiles("water", action, new Random(1), files);
            bool first = action is "run0" or "rundash0";
            if (first) Assert.That(files.Any(f => HasPart(packs, f, "soundEvent")), Is.True, $"water/{action}: {string.Join(", ", files)}");
            else Assert.That(files.Any(f => HasNif(packs, f, nif)), Is.True, $"water/{action}: {string.Join(", ", files)}");
        }
    }

    /// <summary>
    /// The sounds the field's sound reader decodes ahead for a field's grounds (GroundEffectTable.SoundsOfGrounds): every
    /// sound any step on them can pick, each once, read on a pool thread while steps read the same table.
    /// </summary>
    [GameData]
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    public void TheGroundsSoundsAreEveryStepsPickOnce(string env)
    {
        var packs = Packs(env);
        var grounds = Grounds(packs);
        var table = Table(packs);
        var listed = new List<string>();
        using (var stop = new System.Threading.CancellationTokenSource())
        {
            // steps on the main thread while the pool lists: the caches are filled by both
            var steps = System.Threading.Tasks.Task.Run(() =>
            {
                var rng = new Random(5);
                var into = new List<string>();
                while (!stop.IsCancellationRequested)
                    foreach (var g in grounds)
                    {
                        table.PickFiles(g, "run0", rng, into);
                        foreach (var f in into) _ = table.SoundsOf(f);
                    }
            });
            table.SoundsOfGrounds(grounds, listed, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
            stop.Cancel();
            steps.Wait();
        }
        Assert.That(listed, Is.Unique);
        Assert.That(listed, Is.Not.Empty);
        var fresh = Table(packs);
        var rng = new Random(9);
        foreach (var g in grounds)
            foreach (var (action, _) in fresh.Actions(g))
                for (int i = 0; i < 20; i++)
                    foreach (var ev in fresh.Pick(g, action, rng))
                        Assert.That(listed, Does.Contain(ev).IgnoreCase, $"{g}/{action}");
        var one = new List<string>();
        fresh.SoundsOfGrounds(new[] { "default", "default", "nosuchground" }, one, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
        Assert.That(one, Is.Unique.And.Not.Empty);
        TestContext.Out.WriteLine($"{env}: {grounds.Count} grounds, {listed.Count} sound events; default {one.Count}");
    }

    // a ground row with one empty and one visual block, and a two-file pool
    static GroundEffectTable Fake() => new(p => p switch
    {
        "groundeffect/default.xml" => "<ms2><action type=\"run0\"><effects><effect filePath=\"d_e_run.xml\"/></effects></action></ms2>",
        "groundeffect/water.xml" => "<ms2><action type=\"walk\"><effects><effect filePath=\"\"/></effects><effects><effect filePath=\"wave.xml\"/></effects></action>"
            + "<action type=\"run1\"><effects><effect filePath=\"a.xml\" percent=\"30\"/><effect filePath=\"b.xml\" percent=\"70\"/></effects></action></ms2>",
        _ => null,
    });

    [Test]
    public void AGroundWithNoFilePlaysNothing()
    {
        // Load returns null for a missing groundeffect xml (groundeffectdata.cpp:176-180): no fallback to default
        var t = Fake();
        Assert.That(t.PickFiles("nosuchground", "run0"), Is.Empty);
        Assert.That(t.PickFiles("", "run0"), Is.Empty);
        Assert.That(t.PickFiles("default", "run0"), Is.EqualTo(new[] { "d_e_run.xml" }));
        Assert.That(t.PickFiles("water", "walk"), Is.EqualTo(new[] { "wave.xml" }));
        Assert.That(t.PickFiles("water", "nosuchaction"), Is.Empty);
    }

    [Test]
    public void APoolPicksByPercent()
    {
        var t = Fake();
        var rng = new Random(7);
        int a = 0, n = 10000;
        for (int i = 0; i < n; i++)
        {
            var f = t.PickFiles("water", "run1", rng);
            Assert.That(f, Has.Count.EqualTo(1));
            if (f[0] == "a.xml") a++;
        }
        Assert.That(a / (double)n, Is.EqualTo(0.3).Within(0.03));
    }

    [Test]
    public void AStepAllocatesNothing()
    {
        var t = Fake();
        var into = new List<string>(4);
        var rng = new Random(3);
        t.PickFiles("water", "walk", rng, into);   // reads the ground once
        t.PickFiles("water", "run1", rng, into);
        long bytes = AllocatedBytes.LeastOf(5, () =>
        {
            for (int i = 0; i < 1000; i++)
            {
                t.PickFiles("water", "walk", rng, into);
                t.PickFiles("water", "run1", rng, into);
                t.PickFiles("nosuchground", "run1", rng, into);
                foreach (var f in into) _ = t.SoundsOf(f);
            }
        });
        Assert.That(bytes, Is.EqualTo(0));
    }
}

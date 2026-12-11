using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// Nodes moved by an NiPathInterpolator (KfAnimation.ChannelOf, Gamebryo NiPathInterpolator.cpp). The Ellinel Magic Academy
/// butterflies (eff_he_butterfly_A01_, he_obj_butterfly_a01_ani.nif) fly along such paths while their wings flap by keyed
/// controllers; the path was dropped, so they flapped on the spot.
/// </summary>
[DataFixture]
public class PathInterpolatorTests
{
    const string Butterfly = "bg/henesys/he_obj_butterfly_a01_ani.nif";

    /// <summary>Every NiTransformController in the nif whose interpolator is an NiPathInterpolator: its target block,
    /// its timing and the interpolator.</summary>
    static IEnumerable<(int target, TimeCtl ctl, NifStruct ip)> PathControllers(NifFile nif)
    {
        var B = nif.Blocks;
        foreach (var c in B)
        {
            if (c.Type != "NiTransformController") continue;
            long ip = c.IntOr("Interpolator", -1), target = c.IntOr("Target", -1);
            if (ip >= 0 && target >= 0 && B[(int)ip].Type == "NiPathInterpolator") yield return ((int)target, TimeCtl.Of(c), B[(int)ip]);
        }
    }

    static double Dist(Vec3 a, Vec3 b) { var d = a - b; return Math.Sqrt(d.X * d.X + d.Y * d.Y + d.Z * d.Z); }

    /// <summary>Every model placed in a field (an xblock entity's NifAsset) by its asset id: where it resolves, how many
    /// entities place it and on which maps.</summary>
    internal static Dictionary<string, (string archive, string entry, int entities, SortedSet<string> maps)> FieldModels(PackSet packs)
    {
        var flats = new FlatLibrary(packs);
        var assets = new AssetIndex(packs);
        var models = new Dictionary<string, (string archive, string entry, int entities, SortedSet<string> maps)>(StringComparer.OrdinalIgnoreCase);
        foreach (var x in packs.List(XBlock.Archive))
        {
            if (!x.StartsWith("xblock/", StringComparison.OrdinalIgnoreCase) || !x.EndsWith(".xblock", StringComparison.OrdinalIgnoreCase)) continue;
            string map = Path.GetFileNameWithoutExtension(x);
            foreach (var e in FieldMap.Load(packs, flats, map).Entities)
            {
                var llid = e.Get("NifAsset");
                if (string.IsNullOrEmpty(llid)) continue;
                if (!models.TryGetValue(llid, out var m))
                {
                    var (archive, entry) = assets.Resolve(llid);
                    m = (archive, entry, 0, new SortedSet<string>(StringComparer.Ordinal));
                }
                m.maps.Add(map);
                models[llid] = (m.archive, m.entry, m.entities + 1, m.maps);
            }
        }
        return models;
    }

    [GameData]
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    public void AcademyButterfliesFlyAlongTheirPathsAtOneSpeedFacingTheWayTheyGo(string env)
    {
        var dir = DataSets.DirOf(env);
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) Assert.Ignore($"{env} not set");
        using var packs = new PackSet(dir);
        var spec = new NifSpec(NifEnv.NifXml());
        var nif = NifFile.Load(spec, packs.Read(FieldEntity.EffectArchive, Butterfly));
        var paths = PathControllers(nif).ToList();
        Assert.That(paths, Has.Count.EqualTo(3), "three butterflies, each on its own path");

        // the route a field EffectMesh plays by (EffectScene node channels) and the prop route (FromControllers) both have them
        var scene = EffectScene.Load(nif);
        var props = KfAnimation.FromControllers(nif, loopWhenAnyLoops: true);
        foreach (var (target, ctl, ip) in paths)
        {
            string name = nif.NodeName(target);
            var ch = KfAnimation.ChannelOf(nif, ip);
            Assert.That(ch, Is.Not.Null, $"{name}: the path gives the node a channel");
            Assert.That(ch.T, Is.Not.Null, name);
            Assert.That(ch.R, Is.Not.Null, $"{name}: FOLLOW (flags 0x70) turns the node along the path");
            Assert.That(scene.Nodes[scene.NodeOfBlock[target]].Anim?.T, Is.Not.Null, $"{name}: effect runtime");
            Assert.That(props.Channels.ContainsKey(name), $"{name}: prop route");

            // percent 0 is the first path key (GetPercentLoc :385-391)
            var keys = nif.Blocks[(int)ip.Int("Path Data")].Struct("Data").Structs("Keys");
            var k0 = keys[0].Struct("Value");
            Assert.That(Dist(ch.T(ctl.Start), new Vec3(k0.Float("x"), k0.Float("y"), k0.Float("z"))), Is.LessThan(1e-3), name);

            // CONSTVELOCITY: equal time steps cover equal arc lengths over the whole loop (the percent keys are linear)
            int n = (int)Math.Round((ctl.Stop - ctl.Start) * 30);
            var steps = new List<double>();
            double travelled = 0;
            for (int i = 0; i < n; i++)
            {
                double t0 = ctl.Start + (ctl.Stop - ctl.Start) * i / n, t1 = ctl.Start + (ctl.Stop - ctl.Start) * (i + 1) / n;
                double s = 0;   // arc length over the step (16 chords), not the one chord that cuts the bends
                for (int j = 0; j < 16; j++) s += Dist(ch.T(t0 + (t1 - t0) * j / 16), ch.T(t0 + (t1 - t0) * (j + 1) / 16));
                steps.Add(s);
                travelled += s;
                // FOLLOW with FLIP and follow axis 1 (CalcRefFrame :650-690): the node's +Y points back along the path
                double tm = (t0 + t1) / 2;
                var m = ch.R(tm).ToMatrix();
                var d = ch.T(tm + 1e-3) - ch.T(tm - 1e-3);
                double dl = Math.Sqrt(d.X * d.X + d.Y * d.Y + d.Z * d.Z);
                double dot = (m[1] * d.X + m[4] * d.Y + m[7] * d.Z) / dl;
                Assert.That(dot, Is.LessThan(-0.99), $"{name} at {tm:0.000}: +Y along the path");
            }
            Assert.That(travelled, Is.GreaterThan(100), $"{name}: the butterfly travels");
            // the span lengths are Gamebryo's 5-point Gauss-Legendre sums (PathLength :728-760), which miss the true arc by up
            // to ~3.5% inside the sharpest bend of Point01's last span (an exact integral gives 1.0001 on all three paths)
            Assert.That(steps.Max() / steps.Min(), Is.LessThan(1.05), $"{name}: one speed along the path");
        }
    }

    /// <summary>
    /// The prop route (FieldProps bakes KfAnimation.FromControllers into one clip over the longest controller): the
    /// ks_npc butterflies and dragonfly beat their wings on 0.33-0.4 s controllers under a 10-10.4 s flight path. Each
    /// looping controller cycles on its own span, so the wings still beat at any point of the flight.
    /// </summary>
    [GameData]
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    public void PropWingsKeepBeatingThroughTheFlight(string env)
    {
        var dir = DataSets.DirOf(env);
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) Assert.Ignore($"{env} not set");
        using var packs = new PackSet(dir);
        var spec = new NifSpec(NifEnv.NifXml());
        foreach (var entry in new[] { "common/etc/ks_npc_butterfly_a01.nif", "common/etc/ks_npc_butterfly_b01.nif", "common/etc/ks_npc_dragonfly_a02.nif" })
        {
            var nif = NifFile.Load(spec, packs.Read("Resource/Model/Map", entry));
            var anim = KfAnimation.FromControllers(nif, loopWhenAnyLoops: true);
            Assert.That(anim, Is.Not.Null, entry);
            Assert.That(anim.Duration, Is.GreaterThan(9.9), $"{entry}: one clip over the flight path");
            int wings = 0;
            foreach (var c in nif.Blocks)
            {
                if (c.Type != "NiTransformController") continue;
                var tc = TimeCtl.Of(c);
                if (tc.Cycle != 0 || tc.Stop - tc.Start > 1) continue;
                string name = nif.NodeName((int)c.Int("Target"));
                if (!anim.Channels.TryGetValue(name, out var ch)) continue;
                tc.Freq = tc.Freq <= 0 ? 1 : tc.Freq;
                // one beat in the clip: the controller's span at the speed that fits whole beats in the clip
                double span = (tc.Stop - tc.Start) / tc.Freq / KfAnimation.ClipFitOf(tc, anim.Duration);
                // how far the node gets from its pose at time a within one beat after a
                double Beat(double a)
                {
                    double far = 0;
                    for (int k = 1; k < 8; k++)
                    {
                        double b = a + span * k / 8;
                        if (ch.T != null) far = Math.Max(far, Dist(ch.T(a), ch.T(b)));
                        if (ch.R != null) far = Math.Max(far, 1 - Math.Abs(ch.R(a).Dot(ch.R(b))));
                    }
                    return far;
                }
                double first = Beat(0);
                if (first < 1e-3) continue;   // a helper node held still
                wings++;
                // late in the flight the wing still moves through the beat, and a beat later it is where it was
                Assert.That(Beat(5), Is.GreaterThan(first * 0.1), $"{entry} {name}: beats at 5 s");
                if (ch.R != null) Assert.That(1 - Math.Abs(ch.R(5.1).Dot(ch.R(5.1 + span))), Is.LessThan(1e-6), $"{entry} {name}: one beat per {span:0.###} s");
                if (ch.T != null) Assert.That(Dist(ch.T(5.1), ch.T(5.1 + span)), Is.LessThan(1e-3), $"{entry} {name}: one beat per {span:0.###} s");
            }
            Assert.That(wings, Is.GreaterThan(0), entry);
        }
    }

    /// <summary>
    /// Whole list: every model placed in a field (an xblock entity's NifAsset) with a node on an NiPathInterpolator, every
    /// such path sampled at 30 Hz over its controller's loop: finite, and the node moves.
    /// </summary>
    [GameData]
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    public void EveryFieldModelPathMovesItsNode(string env)
    {
        var dir = DataSets.DirOf(env);
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) Assert.Ignore($"{env} not set");
        using var packs = new PackSet(dir);
        var spec = new NifSpec(NifEnv.NifXml());
        var models = FieldModels(packs);

        int files = 0, paths = 0, entities = 0, follow = 0;
        var maps = new SortedSet<string>(StringComparer.Ordinal);
        var bad = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var lines = new List<string>();
        foreach (var (llid, m) in models.OrderBy(kv => kv.Value.entry, StringComparer.Ordinal))
        {
            if (m.archive == null || !m.entry.EndsWith(".nif", StringComparison.OrdinalIgnoreCase) || !seen.Add(m.archive + "/" + m.entry)) continue;
            NifFile nif;
            try { nif = NifFile.Load(spec, packs.Read(m.archive, m.entry)); }
            catch (Exception) { continue; }
            var list = PathControllers(nif).ToList();
            if (list.Count == 0) continue;
            files++;
            entities += m.entities;
            maps.UnionWith(m.maps);
            var spans = nif.Blocks.Where(c => c.Type == "NiTransformController").Select(c => TimeCtl.Of(c)).Select(c => $"{c.Start:0.###}-{c.Stop:0.###}/c{c.Cycle}/f{c.Freq:0.###}");
            lines.Add($"{m.archive}/{m.entry}: {list.Count} paths, {m.entities} entities on {m.maps.Count} maps; controllers {string.Join(" ", spans)}, merged {KfAnimation.FromControllers(nif, loopWhenAnyLoops: true)?.Duration:0.###}");
            foreach (var (target, ctl, ip) in list)
            {
                paths++;
                string at = $"{m.entry} {nif.NodeName(target)}";
                var ch = KfAnimation.ChannelOf(nif, ip);
                if (ch?.T == null) { bad.Add(at + ": no channel"); continue; }
                if (ch.R != null) follow++;
                double moved = 0;
                var first = ch.T(ctl.Start);
                for (double t = ctl.Start; t <= ctl.Stop + 1e-9; t += 1.0 / 30)
                {
                    var p = ch.T(t);
                    bool finite = double.IsFinite(p.X + p.Y + p.Z);
                    if (finite && ch.R != null) { var q = ch.R(t); finite = double.IsFinite(q.W + q.X + q.Y + q.Z); }
                    if (!finite) { bad.Add($"{at}: not finite at {t:0.000}"); break; }
                    moved = Math.Max(moved, Dist(p, first));
                }
                if (moved < 1) bad.Add($"{at}: moves {moved:0.00}");
            }
        }
        TestContext.Progress.WriteLine($"{env}: {files} field models with paths, {paths} paths ({follow} follow), {entities} entities on {maps.Count} maps");
        foreach (var l in lines) TestContext.Progress.WriteLine("  " + l);
        Assert.That(bad, Is.Empty);
        Assert.That(files, Is.GreaterThan(0));
        Assert.That(models.Values.Any(v => v.entry?.EndsWith(Butterfly, StringComparison.OrdinalIgnoreCase) == true), "the academy butterflies are in the list");
    }
}

using System.Text;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// The texture flipbooks that kf sequences drive (an NiFlipController evaluator on an NiTexturingProperty). Playing a
/// sequence binds the evaluator to the named object's flip controller whose affected map number is the evaluator's
/// Controller ID and makes that controller manager controlled (NiMultiTargetPoseHandler::AddInterpControllerInfos,
/// NiMultiTargetPoseHandler.cpp:1056; FillInfo, :1176-1183); NiFlipController::Update returns while manager-controlled
/// (NiFlipController.cpp:143-148), and NiFlipController::UpdateValue sets the map to source (int)(value + 0.01)
/// (NiFlipController.cpp:167-210). Multi-sequence kf files pick the NiSequenceData named by the kfm sequence
/// (NiActorManager::AddSequenceData, NiActorManager.cpp:293-329).
/// </summary>
[DataFixture]
public class KfTextureFlipSweepTests
{
    const string MapArchive = "Resource/Model/Map";
    const string Firepot = "common/functobj/ca_functobj_firepot_a01";
    const string Candle = "common/functobj/fa_functobj_candle_a01";

    static KfAnimation Kf(PackSet packs, NifSpec spec, string archive, string entry, string sequenceName = null) =>
        KfAnimation.Load(NifFile.Load(spec, packs.Read(archive, entry)), sequenceName);

    [GameData]
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    public void TheFirepotFireStepsThroughItsTenFrames(string env)
    {
        var dir = DataSets.DirOf(env);
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) Assert.Ignore($"{env} not set");
        using var packs = new PackSet(dir);
        var spec = new NifSpec(NifEnv.NifXml());
        var md = ModelData.Load(NifFile.Load(spec, packs.Read(MapArchive, $"{Firepot}/ca_functobj_firepot_a01.nif")));
        var fire = md.Meshes.Where(m => m.Name == "iobj_fire:0").ToList();
        Assert.That(fire, Is.Not.Empty);
        foreach (var m in fire)
        {
            // the controllers the sequence drives: base (0) and glow (4), ten sources each, none empty;
            // manager-controlled (0x20), so NiFlipController::Update returns and never free-runs
            Assert.That(m.FlipMaps, Is.Not.Null);
            Assert.That(m.FlipMaps.Keys.Order(), Is.EqualTo(new[] { 0, 4 }));
            Assert.That(m.FlipMaps[0], Has.Length.EqualTo(10).And.All.Not.Empty);
            Assert.That(m.FlipMaps[4], Has.Length.EqualTo(10).And.All.Not.Empty);
            Assert.That(m.FlipSlot, Is.Null);
            Assert.That(m.FlipFrames, Is.Null);
        }

        var on = Kf(packs, spec, MapArchive, $"{Firepot}/ca_functobj_firepot_a01_on.kf");
        Assert.That(on, Is.Not.Null);
        foreach (var node in new[] { "iobj_fire:0", "iobj_fire:1", "iobj_fire:2", "iobj_fire03" })
            foreach (var map in new[] { 0, 4 })
                Assert.That(on.TextureFlip.ContainsKey((node, map)), $"{node} map {map}");
        // step keys 0..9, 1/21 s apart, holding 9 to the end (0.467 s)
        var idx = on.TextureFlip[("iobj_fire:0", 0)];
        for (int k = 0; k < 10; k++) Assert.That(idx(k / 21.0 + 0.01), Is.EqualTo(k).Within(1e-6), $"key {k}");
        Assert.That(idx(on.Duration), Is.EqualTo(9).Within(1e-6));
        // iobj_fire03 runs 0..7 over the same length
        Assert.That(on.TextureFlip[("iobj_fire03", 4)](on.Duration), Is.EqualTo(7).Within(1e-6));
        // the transform and alpha channels are still read
        Assert.That(on.Channels, Is.Not.Empty);
        Assert.That(on.MaterialAlpha.ContainsKey("iobj_fire:0"));
    }

    /// <summary>
    /// Multi-sequence kf regression: fa_functobj_candle_a01/idle_a.kf holds two NiSequenceData blocks — Seq[0] is
    /// fa_functobj_candle_A01_Off (0.033 s, static frame 0) and Seq[1] is Idle_A (0.733 s, step keys 0..10). Passing the
    /// KFM sequence name loads Idle_A (NiActorManager::AddSequenceData, NiActorManager.cpp:293-329).
    /// </summary>
    [GameData]
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    public void CandleIdleALoadsTheNamedSequence(string env)
    {
        var dir = DataSets.DirOf(env);
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) Assert.Ignore($"{env} not set");
        using var packs = new PackSet(dir);
        var spec = new NifSpec(NifEnv.NifXml());
        var kfm = KfmFile.Load(packs.Read(MapArchive, $"{Candle}/fa_functobj_candle_a01.kfm"));
        var seq = kfm.ByName("Idle_A");
        Assert.That(seq, Is.Not.Null);
        string kfEntry = $"{Candle}/{Path.GetFileName(seq.KfPath.Replace('\\', '/')).ToLowerInvariant()}";
        var kf = Kf(packs, spec, MapArchive, kfEntry, seq.Name);
        Assert.That(kf, Is.Not.Null);
        Assert.That(kf.Name, Is.EqualTo("Idle_A"));
        Assert.That(kf.Duration, Is.GreaterThan(0.7));
        foreach (var node in new[] { "Plane", "Plane@#0", "Plane@#1" })
            foreach (var map in new[] { 0, 4 })
                Assert.That(kf.TextureFlip.ContainsKey((node, map)), $"{node} map {map}");
        // step keys 0..10, 1/15 s apart, holding 10 to the end (0.733 s)
        var idx = kf.TextureFlip[("Plane", 0)];
        for (int k = 0; k <= 10; k++) Assert.That(idx(k / 15.0 + 0.01), Is.EqualTo(k).Within(1e-6), $"key {k}");
        Assert.That(idx(kf.Duration), Is.EqualTo(10).Within(1e-6));
    }

    static readonly string[] Archives = { "Resource/Model/Character", "Resource/Model/Effect", "Resource/Model/Item", "Resource/Model/Map", "Resource/Model/Npc" };

    /// <summary>
    /// Every kf of every model archive: one with an NiFlipController evaluator on an NiTexturingProperty has each read into
    /// <see cref="KfAnimation.TextureFlip"/>; one without has none, and its channels and material alphas are the same
    /// whether or not flips are read (no other kf changes). Through each kfm the flips are counted per (model, sequence,
    /// mesh, map): drawn (a base or glow map with all its sources) or skipped, by reason.
    /// </summary>
    [GameData]
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    public void EveryTextureFlipEvaluatorIsReadAndBinds(string env)
    {
        var dir = DataSets.DirOf(env);
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) Assert.Ignore($"{env} not set");
        using var packs = new PackSet(dir);
        var spec = new NifSpec(NifEnv.NifXml());
        var marker = Encoding.ASCII.GetBytes("NiFlipController");
        var bad = new List<string>();
        var maps = new SortedDictionary<int, int>();
        int kfs = 0, withFlip = 0, evaluators = 0, without = 0, withoutChannels = 0;
        var flipKfs = new HashSet<string>(StringComparer.Ordinal);
        foreach (var archive in Archives)
            foreach (var entry in packs.List(archive).Where(e => e.EndsWith(".kf", StringComparison.Ordinal)))
            {
                kfs++;
                var bytes = packs.Read(archive, entry);
                if (bytes.AsSpan().IndexOf(marker) < 0)
                {
                    // no flip evaluator: nothing read into TextureFlip, so its sequence builds as before
                    var plain = KfAnimation.Load(NifFile.Load(spec, bytes));
                    without++;
                    if (plain == null) continue;
                    withoutChannels += plain.Channels.Count;
                    if (plain.TextureFlip.Count != 0) bad.Add($"{archive}/{entry}: flips read from a kf without a flip evaluator");
                    continue;
                }
                var nif = NifFile.Load(spec, bytes);
                int n = 0;
                foreach (var sb in nif.Blocks.Where(b => b.Type == "NiSequenceData"))
                {
                    var seqName = nif.StrField(sb, "Name");
                    var kf = KfAnimation.Load(nif, seqName);
                    if (kf == null || !string.Equals(kf.Name, seqName, StringComparison.Ordinal))
                    {
                        bad.Add($"{archive}/{entry} seq '{seqName}': loaded '{kf?.Name}'");
                        continue;
                    }
                    foreach (var ei in sb.Ints("Evaluators"))
                    {
                        if (ei < 0) continue;
                        var e = nif.Blocks[(int)ei];
                        if (nif.StrField(e, "Controller Type") != "NiFlipController" || nif.StrField(e, "Property Type") != "NiTexturingProperty") continue;
                        n++;
                        var name = nif.StrField(e, "Node Name");
                        if (KfAnimation.TextureFlipOf(nif, e) is not { } flip) { bad.Add($"{archive}/{entry} {seqName} {name}: an {e.Type} that is not read"); continue; }
                        maps[flip.Map] = maps.GetValueOrDefault(flip.Map) + 1;
                        if (!kf.TextureFlip.ContainsKey((name, flip.Map))) bad.Add($"{archive}/{entry} {seqName} {name} map {flip.Map}: read but not kept");
                    }
                }
                if (n == 0) continue;
                withFlip++; evaluators += n;
                flipKfs.Add($"{archive}/{entry}");
            }

        // through the kfms: the model mesh and map each sequence's flip lands on
        int pairs = 0, drawn = 0, detail = 0, noMesh = 0, noController = 0, noMap = 0, emptySource = 0;
        var drawnModels = new SortedSet<string>(StringComparer.Ordinal);
        var skipped = new SortedSet<string>(StringComparer.Ordinal);
        var boundKfs = new HashSet<string>(StringComparer.Ordinal);
        foreach (var archive in Archives)
            foreach (var kfmEntry in packs.List(archive).Where(e => e.EndsWith(".kfm", StringComparison.Ordinal)).OrderBy(e => e, StringComparer.Ordinal))
            {
                string folder = kfmEntry[..kfmEntry.LastIndexOf('/')];
                KfmFile kfm;
                try { kfm = KfmFile.Load(packs.Read(archive, kfmEntry)); } catch (Exception) { continue; }
                var seqs = kfm.Sequences
                    .Select(s => (Entry: $"{folder}/{Path.GetFileName(s.KfPath.Replace('\\', '/')).ToLowerInvariant()}", s.Name))
                    .Where(p => flipKfs.Contains($"{archive}/{p.Entry}")).Distinct().ToList();
                if (seqs.Count == 0) continue;
                string nifEntry = $"{folder}/{Path.GetFileName(kfm.Nif.Replace('\\', '/')).ToLowerInvariant()}";
                if (!packs.Exists(archive, nifEntry)) { bad.Add($"{archive}/{kfmEntry}: no model {nifEntry}"); continue; }
                var md = ModelData.Load(NifFile.Load(spec, packs.Read(archive, nifEntry)));
                foreach (var m in md.Meshes)
                    if (m.FlipMaps != null && m.FlipSlot != null)
                        bad.Add($"{archive}/{nifEntry} {m.Name}: manager-controlled flip also set FlipSlot '{m.FlipSlot}'");
                foreach (var (k, seqName) in seqs)
                {
                    boundKfs.Add($"{archive}/{k}");
                    var kf = Kf(packs, spec, archive, k, seqName);
                    foreach (var (node, map) in kf.TextureFlip.Keys)
                    {
                        pairs++;
                        var meshes = md.Meshes.Where(m => m.Name == node).ToList();
                        if (meshes.Count == 0) { noMesh++; skipped.Add($"no mesh {archive}/{k} {node}"); continue; }
                        foreach (var m in meshes)
                        {
                            string slot = map switch { 0 => "base", 4 => "glow", _ => null };
                            if (slot == null) { detail++; skipped.Add($"map {map} {archive}/{k} {node}"); }
                            else if (m.FlipMaps == null || !m.FlipMaps.TryGetValue(map, out var src)) { noController++; skipped.Add($"no controller {archive}/{k} {node} map {map}"); }
                            else if (!m.Textures.ContainsKey(slot)) { noMap++; skipped.Add($"no {slot} map {archive}/{k} {node}"); }
                            else if (src.Any(string.IsNullOrEmpty)) { emptySource++; skipped.Add($"empty source {archive}/{k} {node} map {map}"); }
                            else { drawn++; drawnModels.Add($"{archive}/{nifEntry}"); }
                        }
                    }
                }
            }

        TestContext.Progress.WriteLine($"{env}: {kfs} kf, {withFlip} with texture flip evaluators ({evaluators}: "
            + string.Join(", ", maps.Select(t => $"{t.Value} on map {t.Key}")) + $"); {without} without, {withoutChannels} channels, no flips read");
        TestContext.Progress.WriteLine($"{env}: through the kfms {boundKfs.Count} of {flipKfs.Count} kf, {pairs} sequence/node flips: {drawn} mesh maps"
            + $" drawn now; skipped {detail} detail map (not sampled), {noController} no manager-controlled controller for the map,"
            + $" {noMap} no such map on the mesh, {emptySource} with an empty source, {noMesh} with no mesh of that name");
        TestContext.Progress.WriteLine($"{env}: {drawnModels.Count} models animate now");
        foreach (var m in drawnModels) TestContext.Progress.WriteLine("  drawn " + m);
        foreach (var s in skipped.Take(60)) TestContext.Progress.WriteLine("  skipped " + s);
        Assert.That(bad, Is.Empty, string.Join("\n", bad.Take(40)));
        Assert.That(drawn, Is.GreaterThan(0));
    }
}

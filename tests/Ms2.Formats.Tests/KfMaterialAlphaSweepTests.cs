using System.Text;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// The material alpha that kf sequences drive (an NiAlphaController evaluator on an NiMaterialProperty). Playing a sequence
/// binds the evaluator to the named object's material controller (NiMultiTargetPoseHandler::FillInfo) and
/// NiAlphaController::Update writes the value over the nif's stored alpha. Before, KfAnimation kept only the transform
/// evaluators, so these meshes drew with the stored alpha: the trap master stairs (stored alpha 0, the Opened sequence
/// 1) were not seen while their separate collision meshes still stood.
/// </summary>
[DataFixture]
public class KfMaterialAlphaSweepTests
{
    const string EffectArchive = "Resource/Model/Effect";
    const string Stairs = "bg/common/massiveevent";

    static KfAnimation Kf(PackSet packs, NifSpec spec, string archive, string entry) => KfAnimation.Load(NifFile.Load(spec, packs.Read(archive, entry)));

    [GameData]
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    public void TheTrapMasterStairsTakeTheirAlphaFromTheSequence(string env)
    {
        var dir = DataSets.DirOf(env);
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) Assert.Ignore($"{env} not set");
        using var packs = new PackSet(dir);
        var spec = new NifSpec(NifEnv.NifXml());
        // the stored alpha the sequences replace: 0, so without them the stairs are not drawn (alpha test GREATER 0)
        var md = ModelData.Load(NifFile.Load(spec, packs.Read(EffectArchive, $"{Stairs}/eff_massiveevent_stair.nif")));
        var stair = md.Meshes.Single(m => m.Name == "Stair01");
        Assert.That(stair.MaterialAlpha, Is.EqualTo(0f));

        var opened = Kf(packs, spec, EffectArchive, $"{Stairs}/eff_massiveevent_stair_opened.kf");
        var closed = Kf(packs, spec, EffectArchive, $"{Stairs}/eff_massiveevent_stair_closed.kf");
        var opening = Kf(packs, spec, EffectArchive, $"{Stairs}/eff_massiveevent_stair_opening.kf");
        var closing = Kf(packs, spec, EffectArchive, $"{Stairs}/eff_massiveevent_stair_closing.kf");
        Assert.That(opened.MaterialAlpha.Keys, Is.EqualTo(new[] { "Stair01" }));
        for (double t = 0; t <= opened.Duration; t += opened.Duration / 8) Assert.That(opened.MaterialAlpha["Stair01"](t), Is.EqualTo(1.0).Within(1e-6));
        Assert.That(closed.MaterialAlpha["Stair01"](0), Is.EqualTo(0.0));
        // the fades: 0 to 1 over 0.833 s, and from about 0.99 to 0 over 0.633 s
        Assert.That(opening.MaterialAlpha["Stair01"](0), Is.EqualTo(0.0).Within(1e-6));
        Assert.That(opening.MaterialAlpha["Stair01"](opening.Duration), Is.EqualTo(1.0).Within(1e-6));
        Assert.That(closing.MaterialAlpha["Stair01"](0), Is.EqualTo(0.99).Within(0.005));
        Assert.That(closing.MaterialAlpha["Stair01"](closing.Duration), Is.EqualTo(0.0).Within(1e-6));
        // the transform channels are still there
        Assert.That(opened.Channels, Is.Not.Empty);
    }

    static readonly string[] Archives = { "Resource/Model/Character", "Resource/Model/Effect", "Resource/Model/Item", "Resource/Model/Map", "Resource/Model/Npc" };

    /// <summary>
    /// Every kf of every model archive that carries an NiAlphaController evaluator is read into
    /// <see cref="KfAnimation.MaterialAlpha"/>, and through each kfm every one binds to a mesh of the kfm's model.
    /// Counted per (model, sequence, mesh): those whose value differs from the stored alpha (drawn differently now) and
    /// those whose value stays the stored alpha (already drawn right).
    /// </summary>
    [GameData]
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    public void EveryMaterialAlphaEvaluatorIsReadAndBinds(string env)
    {
        var dir = DataSets.DirOf(env);
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) Assert.Ignore($"{env} not set");
        using var packs = new PackSet(dir);
        var spec = new NifSpec(NifEnv.NifXml());
        var marker = Encoding.ASCII.GetBytes("NiAlphaController");
        var bad = new List<string>();
        var types = new SortedDictionary<string, int>(StringComparer.Ordinal);
        int kfs = 0, withAlpha = 0, evaluators = 0, invalid = 0;
        var alphaKfs = new HashSet<string>(StringComparer.Ordinal);
        foreach (var archive in Archives)
            foreach (var entry in packs.List(archive).Where(e => e.EndsWith(".kf", StringComparison.Ordinal)))
            {
                kfs++;
                var bytes = packs.Read(archive, entry);
                if (bytes.AsSpan().IndexOf(marker) < 0) continue;
                var nif = NifFile.Load(spec, bytes);
                var kf = KfAnimation.Load(nif);
                int n = 0;
                foreach (var e in nif.Blocks)
                {
                    if (nif.StrField(e, "Controller Type") != "NiAlphaController" || nif.StrField(e, "Property Type") != "NiMaterialProperty") continue;
                    n++;
                    types[e.Type] = types.GetValueOrDefault(e.Type) + 1;
                    var name = nif.StrField(e, "Node Name");
                    if (KfAnimation.MaterialAlphaOf(nif, e) == null)
                    {
                        // an evaluator with no keys and the invalid value does not update the controller (NiFloatEvaluator /
                        // NiConstFloatEvaluator GetChannelPosedValue with an invalid value); any other is a shape not read
                        bool none = e.Type == "NiConstFloatEvaluator" ? Math.Abs(e.Float("Value")) >= 3.0e38
                            : e.Type == "NiFloatEvaluator" && (e.IntOr("Data", -1) < 0 || nif.Blocks[(int)e.Int("Data")].Struct("Data").IntOr("Num Keys", 0) == 0);
                        if (none) invalid++;
                        else bad.Add($"{archive}/{entry} {name}: an {e.Type} that is not read");
                    }
                    else if (!kf.MaterialAlpha.ContainsKey(name)) bad.Add($"{archive}/{entry} {name}: read but not kept");
                }
                if (n == 0) continue;
                withAlpha++; evaluators += n;
                if (kf.MaterialAlpha.Count > 0) alphaKfs.Add($"{archive}/{entry}");
            }

        // through the kfms: the model mesh each sequence's alpha lands on
        int pairs = 0, changed = 0, same = 0, hiddenBefore = 0, unbound = 0;
        var changedModels = new SortedSet<string>(StringComparer.Ordinal);
        var unboundList = new SortedSet<string>(StringComparer.Ordinal);
        var boundKfs = new HashSet<string>(StringComparer.Ordinal);
        foreach (var archive in Archives)
            foreach (var kfmEntry in packs.List(archive).Where(e => e.EndsWith(".kfm", StringComparison.Ordinal)).OrderBy(e => e, StringComparer.Ordinal))
            {
                string folder = kfmEntry[..kfmEntry.LastIndexOf('/')];
                KfmFile kfm;
                try { kfm = KfmFile.Load(packs.Read(archive, kfmEntry)); } catch (Exception) { continue; }
                var seqs = kfm.Sequences.Select(s => $"{folder}/{Path.GetFileName(s.KfPath.Replace('\\', '/')).ToLowerInvariant()}")
                    .Where(k => alphaKfs.Contains($"{archive}/{k}")).Distinct().ToList();
                if (seqs.Count == 0) continue;
                string nifEntry = $"{folder}/{Path.GetFileName(kfm.Nif.Replace('\\', '/')).ToLowerInvariant()}";
                if (!packs.Exists(archive, nifEntry)) { bad.Add($"{archive}/{kfmEntry}: no model {nifEntry}"); continue; }
                var md = ModelData.Load(NifFile.Load(spec, packs.Read(archive, nifEntry)));
                foreach (var k in seqs)
                {
                    boundKfs.Add($"{archive}/{k}");
                    var kf = Kf(packs, spec, archive, k);
                    foreach (var (node, alpha) in kf.MaterialAlpha)
                    {
                        pairs++;
                        var meshes = md.Meshes.Where(m => m.Name == node).ToList();
                        if (meshes.Count == 0) { unbound++; unboundList.Add($"{archive}/{k} {node}"); continue; }
                        foreach (var m in meshes)
                        {
                            bool differs = false, seen = false;
                            for (int i = 0; i <= 16; i++)
                            {
                                double v = alpha(kf.Duration * i / 16);
                                differs |= Math.Abs(v - m.MaterialAlpha) > 0.002;
                                seen |= v > 0.002;
                            }
                            if (!differs) { same++; continue; }
                            changed++;
                            changedModels.Add($"{archive}/{nifEntry}");
                            if (m.MaterialAlpha <= 0.002 && seen) hiddenBefore++;
                        }
                    }
                }
            }

        TestContext.Progress.WriteLine($"{env}: {kfs} kf, {withAlpha} with material alpha evaluators ({evaluators}: "
            + string.Join(", ", types.Select(t => $"{t.Value} {t.Key}")) + $"; {invalid} with no value)");
        TestContext.Progress.WriteLine($"{env}: through the kfms {boundKfs.Count} of {alphaKfs.Count} kf, {pairs} sequence/mesh alphas: {changed} drawn"
            + $" differently now ({hiddenBefore} on a mesh stored at alpha 0, not seen before), {same} already right (the stored alpha), {unbound} with no mesh of that name");
        TestContext.Progress.WriteLine($"{env}: {changedModels.Count} models drawn differently now");
        foreach (var m in changedModels) TestContext.Progress.WriteLine("  changed " + m);
        foreach (var u in unboundList.Take(40)) TestContext.Progress.WriteLine("  unbound " + u);
        Assert.That(bad, Is.Empty, string.Join("\n", bad.Take(40)));
        Assert.That(changed, Is.GreaterThan(0));
    }
}

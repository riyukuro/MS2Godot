using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// <see cref="KfmFile.ModelEntry"/>: a model path that names a KFM reads the KFM's nif. An interact mesh's reactable model
/// may be a KFM (52020001_qd's MS2InteractMesh0 swaps to the 23000056_b_robothyperboosterblue.kfm robot); the field build read
/// it as a nif and the load threw an out-of-range, so the robot was not drawn. Every KFM a field entity names and every KFM
/// of the npc archive load through it.
/// </summary>
[DataFixture]
public class KfmModelEntryTests
{
    const string NpcArchive = "Resource/Model/Npc";

    [Test, GameData]
    public void TheRobotKfmReadsItsNif()
    {
        using var packs = new PackSet(DataSets.Dir());
        const string kfm = "23/23000056/23000056_b_robothyperboosterblue.kfm";
        if (!packs.Exists(NpcArchive, kfm)) Assert.Ignore("the data set has no 23000056 robot");
        string nif = KfmFile.ModelEntry(packs, NpcArchive, kfm);
        Assert.That(nif, Does.EndWith(".nif"));
        Assert.That(packs.Exists(NpcArchive, nif), nif);
        var md = ModelData.Load(NifFile.Load(new NifSpec(NifEnv.NifXml()), packs.Read(NpcArchive, nif)));
        Assert.That(md.Meshes, Is.Not.Empty);
        Assert.That(KfmFile.ModelEntry(packs, NpcArchive, nif), Is.EqualTo(nif), "a nif is itself");
    }

    /// <summary>Every KFM of the npc archive parses and names a nif of the archive that loads as a model.</summary>
    [Test, GameData]
    public void EveryNpcKfmLoadsWithItsNif()
    {
        using var packs = new PackSet(DataSets.Dir());
        var spec = new NifSpec(NifEnv.NifXml());
        var kfms = packs.List(NpcArchive).Where(e => e.EndsWith(".kfm", StringComparison.OrdinalIgnoreCase)).ToList();
        var bad = new List<string>();
        var noNif = new List<string>();
        foreach (var e in kfms)
        {
            try
            {
                KfmFile.Load(packs, NpcArchive, e);
                string nif = KfmFile.ModelEntry(packs, NpcArchive, e);
                if (!packs.Exists(NpcArchive, nif)) { noNif.Add($"{e} -> {nif}"); continue; }
                ModelData.Load(NifFile.Load(spec, packs.Read(NpcArchive, nif)));
            }
            catch (Exception x) { bad.Add($"{e}: {x.GetType().Name}: {x.Message}"); }
        }
        TestContext.Out.WriteLine($"{DataSets.Var}: {kfms.Count} npc kfms, {bad.Count} throw, {noNif.Count} name a nif the archive lacks: " + string.Join(", ", noNif));
        Assert.That(kfms.Count, Is.GreaterThan(1000), "the npc archive holds few KFMs: the data changed");
        Assert.That(bad, Is.Empty, string.Join("\n", bad.Take(30)));
    }

    /// <summary>Every KFM a field entity's asset property names (NifAsset, an interact mesh's reactable asset and the like)
    /// gets a nif that loads (one load per model path).</summary>
    [Test, GameData]
    public void EveryFieldKfmModelLoadsItsNif()
    {
        using var packs = new PackSet(DataSets.Dir());
        var flats = new FlatLibrary(packs);
        var assets = AssetIndex.For(packs);
        var spec = new NifSpec(NifEnv.NifXml());
        var seen = new Dictionary<string, string>(StringComparer.Ordinal);     // model path -> null (loads) or why not
        int fields = 0, entities = 0;
        foreach (var x in packs.List(XBlock.Archive).Where(n => n.StartsWith("xblock/") && n.EndsWith(".xblock")))
        {
            FieldMap map;
            try { map = FieldMap.Load(packs, flats, x["xblock/".Length..^".xblock".Length]); } catch (Exception) { continue; }
            fields++;
            foreach (var e in map.Entities)
            {
                bool any = false;
                foreach (var llid in e.Raw.Props.Values)
                {
                    if (!llid.StartsWith("urn:llid:", StringComparison.Ordinal)) continue;
                    var (archive, entry) = assets.Resolve(llid);
                    if (archive == null || entry == null || !entry.EndsWith(".kfm") || !packs.Exists(archive, entry)) continue;
                    any = true;
                    string key = archive + "/" + entry;
                    if (seen.ContainsKey(key)) continue;
                    try
                    {
                        string nif = KfmFile.ModelEntry(packs, archive, entry);
                        seen[key] = !packs.Exists(archive, nif) ? $"names {nif}, not in the archive"
                                  : ModelData.Load(NifFile.Load(spec, packs.Read(archive, nif))).Meshes.Count == 0 ? $"{nif} has no mesh" : null;
                    }
                    catch (Exception ex) { seen[key] = $"{ex.GetType().Name}: {ex.Message}"; }
                }
                if (any) entities++;
            }
        }
        var bad = seen.Where(kv => kv.Value != null).Select(kv => $"{kv.Key}: {kv.Value}").ToList();
        TestContext.Out.WriteLine($"{DataSets.Var}: {fields} fields, {entities} entities naming a KFM, {seen.Count} KFMs: " + string.Join(", ", seen.Keys.Order()));
        Assert.That(fields, Is.GreaterThan(500));
        Assert.That(bad, Is.Empty, string.Join("\n", bad.Take(30)));
    }
}

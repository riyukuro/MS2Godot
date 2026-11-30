using System.Text;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// Every skinned mesh (NiSkinningMeshModifier) of every effect nif (Resource/Model/Effect), in both data sets: the effect scene
/// keeps each one's bones as scene nodes (EffectMesh.SkinNodes, SkinBinds, SkinRoot), so EffectInstance draws the mesh on its
/// bones where one of them or the skeleton root moves (an NiTransformController or a billboard on it or above it), as the
/// client rebuilds the bone matrices every update (NiSkinningMeshModifier.cpp:853-912). A skin whose bones all keep the file's
/// pose draws at its held place where every bone gives it there (root^-1 x bone x bind is the identity at the file's pose), else
/// on its bones too (EffectMesh.SkinPosed: the held positions take the skin's first bone's pose for every vertex).
/// A master particle's skin is drawn only through its clones (EffectMesh.Master), which do not follow their bones.
/// </summary>
[DataFixture]
public class EffectSkinSweepTests
{
    const string Archive = "Resource/Model/Effect";

    [GameData]
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    public void EverySkinnedEffectMeshKeepsItsBones(string env)
    {
        var dir = DataSets.DirOf(env);
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) Assert.Ignore($"{env} not set");
        using var packs = new PackSet(dir);
        var spec = new NifSpec(NifEnv.NifXml());
        var marker = Encoding.ASCII.GetBytes("NiSkinningMeshModifier");
        int nifs = 0, withSkin = 0, skins = 0, follow = 0, still = 0, posedSkins = 0, masters = 0, movingMasters = 0;
        var followNifs = new SortedSet<string>();
        var movingMasterNifs = new SortedSet<string>();
        var noScene = new SortedSet<string>();
        var posedNifs = new SortedSet<string>();
        var zeroNifs = new SortedSet<string>();
        var bad = new List<string>();
        foreach (var entry in packs.List(Archive).Where(e => e.EndsWith(".nif", StringComparison.Ordinal)).OrderBy(e => e, StringComparer.Ordinal))
        {
            nifs++;
            var bytes = packs.Read(Archive, entry);
            if (bytes.AsSpan().IndexOf(marker) < 0) continue;
            withSkin++;
            EffectScene sc;
            try { sc = EffectScene.Load(NifFile.Load(spec, bytes)); }
            catch (NotSupportedException ex) { noScene.Add($"{entry}: {ex.Message}"); continue; }
            var dyn = new bool?[sc.Nodes.Count];
            bool Dyn(int i) => i >= 0 && (dyn[i] ??= sc.Nodes[i].Anim != null || sc.Nodes[i].Billboard || Dyn(sc.Nodes[i].Parent));
            foreach (var em in sc.Meshes)
            {
                if (!em.Mesh.Skinned) continue;
                skins++;
                string at = $"{entry} {em.Mesh.Name}";
                if (em.SkinNodes == null) { bad.Add($"{at}: a skin without its bones as scene nodes"); continue; }
                bool moves = Dyn(em.SkinRoot) || Array.Exists(em.SkinNodes, Dyn);
                if (em.Master)
                {
                    masters++;
                    if (moves) { movingMasters++; movingMasterNifs.Add(entry); }
                    continue;
                }
                if (moves) { follow++; followNifs.Add(entry); continue; }
                still++;
                // a still skin draws at its held place where each bone at the file's pose gives it, else on its bones
                // (EffectMesh.SkinPosed); a zero-scale bone keeps the held place
                var rootInv = File(sc, em.SkinRoot).Inverse();
                bool posed = false, zero = false;
                for (int k = 0; k < em.SkinNodes.Length; k++)
                {
                    var bw = File(sc, em.SkinNodes[k]);
                    if (bw.S == 0) { zero = true; continue; }
                    var p = new Vec3(100, -50, 30);
                    var d = rootInv.Compose(bw).Compose(em.SkinBinds[k]).Apply(p) - p;
                    posed |= Math.Sqrt(d.X * d.X + d.Y * d.Y + d.Z * d.Z) > 0.05;
                }
                if (posed != em.SkinPosed) bad.Add($"{at}: SkinPosed {em.SkinPosed}, its bones say {posed}");
                if (posed) { posedSkins++; posedNifs.Add(entry); }
                if (zero) zeroNifs.Add($"{entry} {em.Mesh.Name}");
            }
        }
        TestContext.Out.WriteLine($"{env}: {nifs} effect nifs, {withSkin} with a skin modifier, {skins} skinned meshes: {follow} drawn on moving bones "
            + $"in {followNifs.Count} nifs, {still} on still bones ({posedSkins} of them in {posedNifs.Count} nifs posed away from the held place, drawn on their bones), {masters} in master particles ({movingMasters} with moving bones, "
            + $"in {movingMasterNifs.Count} nifs, drawn as clones that do not follow them)");
        foreach (var o in followNifs) TestContext.Out.WriteLine($"  follows its bones: {o}");
        foreach (var o in movingMasterNifs) TestContext.Out.WriteLine($"  master particle skin on moving bones: {o}");
        foreach (var o in posedNifs) TestContext.Out.WriteLine($"  still bones posed away from the held place: {o}");
        foreach (var o in zeroNifs) TestContext.Out.WriteLine($"  still skin with a zero-scale bone (held place): {o}");
        foreach (var o in noScene) TestContext.Out.WriteLine($"  no effect scene: {o}");
        foreach (var x in bad) TestContext.Out.WriteLine("  " + x);
        Assert.That(bad, Is.Empty);
        Assert.That(followNifs, Does.Contain("etc/helicopter/eff_co_obj_helicopter_a01.nif"));
        Assert.That(followNifs, Does.Contain("etc/helicopter/eff_co_obj_helicopter_a02.nif"));
    }

    static Xform File(EffectScene sc, int i) => i < 0 ? Xform.Identity : File(sc, sc.Nodes[i].Parent).Compose(sc.Nodes[i].Local);
}

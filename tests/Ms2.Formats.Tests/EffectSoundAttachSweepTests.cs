using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// Every soundEvent part of every effect xml with attachToNode, and the node it follows on a PC
/// (<see cref="EffectAttachRule.WhereSound"/>: CSoundEventEffect::vfunc_3 @0x141776760, soundeventmgr.cpp:514-534,
/// GetObjectByName(parentNode) over the owner, the owner's own node when there is none), against the nodes of the male and
/// female body nifs and the PC effect dummies: a bone of both bodies, a dummy, or the owner's root.
/// </summary>
[DataFixture]
public class EffectSoundAttachSweepTests
{
    [Test, GameData]
    public void EveryAttachedSoundFollowsItsNamedNode()
    {
        var dir = DataSets.Dir();
        using var packs = new PackSet(dir);
        var spec = new NifSpec(NifEnv.NifXml());
        HashSet<string> Bones(string nif) =>
            ModelData.Load(NifFile.Load(spec, packs.Read("Resource/Model/Character", nif))).Bones.Select(b => b.FileName ?? b.Name).ToHashSet(StringComparer.Ordinal);
        var male = Bones("male/m_body.nif");
        var female = Bones("female/f_body.nif");
        Assert.That(male, Does.Contain("Bip01 R Hand"));
        var bones = male.Intersect(female).ToHashSet(StringComparer.Ordinal);
        var table = EffectDummyTable.Load(packs);
        var dummyNames = table.Pc(0).Select(d => d.Name).Intersect(table.Pc(1).Select(d => d.Name)).ToHashSet(StringComparer.Ordinal);
        Assert.That(dummyNames, Does.Contain("Eff_Body_World"));

        int soundParts = 0, attached = 0, withNodeTransform = 0, rootNodeTransform = 0, unread = 0;
        var on = new Dictionary<EffectHang, int>();
        var named = new Dictionary<string, int>(StringComparer.Ordinal);
        var elsewhere = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var entry in packs.List("Xml").Where(e => e.StartsWith("effect/", StringComparison.Ordinal) && e.EndsWith(".xml", StringComparison.Ordinal)).OrderBy(e => e, StringComparer.Ordinal))
        {
            List<EffectPart> list;
            try { list = EffectTable.Parse(PackXml.Parse(packs.Read("Xml", entry))); } catch { unread++; continue; }
            foreach (var p in list)
            {
                if (p.TypeId != EffectSkipTable.TypeSoundEvent) continue;
                soundParts++;
                if (!p.AttachToNode) continue;
                attached++;
                string name = p.ParentNode ?? "";
                bool bone = name.Length > 0 && bones.Contains(name);
                bool dummy = !bone && dummyNames.Contains(name);
                var follows = EffectAttachRule.WhereSound(bone, dummy);
                on[follows] = on.GetValueOrDefault(follows) + 1;
                if (follows == EffectHang.ModelRoot && !name.Replace(" ", "").Equals("SceneRoot", StringComparison.OrdinalIgnoreCase))
                    elsewhere[name] = elsewhere.GetValueOrDefault(name) + 1;
                if (follows != EffectHang.ModelRoot)
                {
                    named[$"{follows} [{name}]"] = named.GetValueOrDefault($"{follows} [{name}]") + 1;
                    if (p.ApplyNodeTransform) withNodeTransform++;
                }
                else if (p.ApplyNodeTransform) rootNodeTransform++;
            }
        }
        TestContext.Out.WriteLine($"{DataSets.Var}: {soundParts} sound parts, {attached} attachToNode; they follow: "
            + string.Join(", ", on.OrderBy(kv => kv.Key).Select(kv => $"{kv.Key} {kv.Value}"))
            + $"; unread xmls {unread}; root followers with applyNodeTransform {rootNodeTransform}; named nodes ({withNodeTransform} with applyNodeTransform): " + string.Join(", ", named.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => $"{kv.Key} {kv.Value}")));

        TestContext.Out.WriteLine($"{DataSets.Var}: attached sound parts that name no node of a PC and no scene root: " + string.Join(", ", elsewhere.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => $"[{kv.Key}] {kv.Value}")));
        Assert.That(attached, Is.GreaterThan(8000), "attachToNode sound parts");
        Assert.That(on.Keys, Is.SubsetOf(new[] { EffectHang.Bone, EffectHang.Dummy, EffectHang.ModelRoot }));
        Assert.That(on.GetValueOrDefault(EffectHang.ModelRoot), Is.GreaterThan(8000), "sound parts that follow the owner's root");
        Assert.That(on.GetValueOrDefault(EffectHang.Bone) + on.GetValueOrDefault(EffectHang.Dummy), Is.GreaterThan(0), "sound parts that name a node");
        // the rule itself
        Assert.That(EffectAttachRule.WhereSound(true, true), Is.EqualTo(EffectHang.Bone), "a bone is found before a dummy");
        Assert.That(EffectAttachRule.WhereSound(false, true), Is.EqualTo(EffectHang.Dummy));
        Assert.That(EffectAttachRule.WhereSound(false, false), Is.EqualTo(EffectHang.ModelRoot), "no node of that name: the owner's own");
    }
}

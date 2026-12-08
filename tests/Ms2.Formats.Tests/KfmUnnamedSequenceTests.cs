using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// A KFM row may leave its sequence name empty: the pc bodies do for their basic sequences (Idle_A, Walk_A, Run_A), and
/// many npc, mount, effect and item models do for some or all of theirs (02020141_m_bluemushroom names none of its idle, walk
/// and run). The actor plays the kf's sequence under the id, so its name is the kf's: its top object 0's, an NiSequenceData
/// (NiActorManager::AddSequenceData, NiActorManager.cpp:293-329), which is often not the kf's file name (11001880_WholeRide_Poclain01_Idle_A.kf holds Idle_A). A by-name lookup (an npc's spawn
/// idle, ByName("Idle_A")) missed every such row, and the id's name was empty. <see cref="KfmFile.Load(PackSet, string, string)"/>
/// names them from their kfs.
/// </summary>
[DataFixture]
public class KfmUnnamedSequenceTests
{
    static readonly string[] Archives = { "Resource/Model/Npc", "Resource/Model/Effect", "Resource/Model/Item", "Resource/Model/Character" };

    /// <summary>Every row of every KFM loaded from the packs has a name when its kf is there, the name of that kf's top object
    /// 0 (the whole file read), and a row the KFM names keeps its name.</summary>
    [Test, GameData]
    public void EveryRowWithAKfIsNamedByItsKf()
    {
        using var packs = new PackSet(DataSets.Dir());
        var spec = new NifSpec(NifEnv.NifXml());
        int named = 0, kfms = 0;
        var bad = new List<string>();
        foreach (var archive in Archives)
            foreach (var e in packs.List(archive).Where(x => x.EndsWith(".kfm", StringComparison.OrdinalIgnoreCase)).ToList())
            {
                KfmFile raw;
                try { raw = KfmFile.Load(packs.Read(archive, e)); } catch (InvalidDataException) { continue; }
                kfms++;
                var k = KfmFile.Load(packs, archive, e);
                string folder = e[..(e.LastIndexOf('/') + 1)];
                for (int i = 0; i < raw.Sequences.Count; i++)
                {
                    var (before, after) = (raw.Sequences[i], k.Sequences[i]);
                    if (before.Name.Length > 0)
                    {
                        if (after.Name != before.Name) bad.Add($"{archive}/{e} id {before.Id}: renamed {before.Name} -> {after.Name}");
                        continue;
                    }
                    string kf = folder + Path.GetFileName(before.KfPath.Replace('\\', '/')).ToLowerInvariant();
                    if (!packs.Exists(archive, kf))
                    {
                        if (after.Name.Length > 0) bad.Add($"{archive}/{e} id {before.Id}: no kf, named {after.Name}");
                        continue;
                    }
                    var nif = NifFile.Load(spec, packs.Read(archive, kf));
                    string root = nif.Roots.Count > 0 && nif.Blocks[nif.Roots[0]].Type == "NiSequenceData" ? nif.Name(nif.Roots[0]) : null;
                    if (root == null || after.Name != root) bad.Add($"{archive}/{e} id {before.Id}: named '{after.Name}', kf's root sequence '{root}'");
                    else named++;
                }
            }
        TestContext.WriteLine($"{DataSets.Var}: {kfms} kfms, {named} unnamed rows named from their kfs");
        Assert.That(bad, Is.Empty, string.Join("\n", bad.Take(30)));
        Assert.That(named, Is.GreaterThan(0), "no KFM row was unnamed: the data changed");
    }

    /// <summary>The models whose basic sequences the KFM leaves unnamed: a by-name lookup of the idle finds it only once the
    /// rows are named from the kfs (it found none before), and a mount's idle is its kf's Idle_A, not the kf's file name.</summary>
    [TestCase("Resource/Model/Npc", "02020141_m_bluemushroom.kfm", "Idle_A")]
    [TestCase("Resource/Model/Npc", "02020141_m_bluemushroom.kfm", "Walk_A")]
    [TestCase("Resource/Model/Npc", "11001880_wholeride_poclain01.kfm", "Idle_A")]
    [TestCase("Resource/Model/Item", "11850021_f_angelwing.kfm", "Idle_A")]
    [TestCase("Resource/Model/Character", "female.kfm", "Walk_A")]
    [GameData]
    public void UnnamedSequenceIsFoundByItsKfsName(string archive, string file, string name)
    {
        using var packs = new PackSet(DataSets.Dir());
        var e = packs.FindByFileName(archive, file);
        if (e == null) Assert.Ignore($"{file} is not in {DataSets.Var}");
        Assert.That(KfmFile.Load(packs.Read(archive, e)).ByName(name), Is.Null, $"{file} names {name} in the KFM itself now");
        var seq = KfmFile.Load(packs, archive, e).ByName(name);
        Assert.That(seq, Is.Not.Null, $"{file}: no {name} once named from the kfs");
        TestContext.WriteLine($"{file}: {name} = id {seq.Id} ({seq.KfPath})");
    }

    /// <summary>An unnamed row takes the kf's top object 0, not its first NiSequenceData block: a kf holding several sequences
    /// with its root list pointed at the second names the row after the second, and a root 0 that is not an NiSequenceData
    /// leaves the row unnamed, as GetObjectAt(0)'s NiDynamicCast fails it in the client.</summary>
    [Test, GameData]
    public void UnnamedRowTakesTheKfsRootZero()
    {
        using var packs = new PackSet(DataSets.Dir());
        var spec = new NifSpec(NifEnv.NifXml());
        const string archive = "Resource/Model/Npc";
        byte[] kf = null;
        NifFile nif = null;
        // 02040003, a chick: its run_a.kf holds Run_A, Walk_A and Bore_A
        foreach (var e in packs.List(archive).Where(x => x.EndsWith("/02040003/run_a.kf", StringComparison.OrdinalIgnoreCase)))
        {
            var b = packs.Read(archive, e);
            var n = NifFile.Load(spec, b);
            if (n.Blocks.Count(x => x.Type == "NiSequenceData") >= 2) { (kf, nif) = (b, n); TestContext.WriteLine($"{e}: roots [{string.Join(",", n.Roots)}]"); break; }
        }
        if (kf == null) Assert.Ignore($"the chick's run_a.kf with two sequences is not in {DataSets.Var}");
        var seqBlocks = Enumerable.Range(0, nif.Blocks.Count).Where(i => nif.Blocks[i].Type == "NiSequenceData").ToList();
        Assert.That(NifFile.RootSequenceName(kf), Is.EqualTo(nif.Name(nif.Roots[0])));
        // the root list follows the last block: a count, then the block indices
        int rootAt = nif.BlockSpan[^1].start + nif.BlockSpan[^1].len + 4;
        var second = (byte[])kf.Clone();
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(second.AsSpan(rootAt), seqBlocks[1]);
        Assert.That(NifFile.RootSequenceName(second), Is.EqualTo(nif.Name(seqBlocks[1])),
            $"root 0 set to block {seqBlocks[1]} ({nif.Name(seqBlocks[1])}); the first sequence block is {nif.Name(seqBlocks[0])}");
        int other = Enumerable.Range(0, nif.Blocks.Count).First(i => nif.Blocks[i].Type != "NiSequenceData");
        var notSeq = (byte[])kf.Clone();
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(notSeq.AsSpan(rootAt), other);
        Assert.That(NifFile.RootSequenceName(notSeq), Is.Null, $"root 0 set to block {other} ({nif.Blocks[other].Type})");
    }

    /// <summary>The pc bodies are loaded without reading their kfs (ActionAnims, 185+ rows): the name an unnamed row's kf gives
    /// is its file name there, which ActionAnims.SequenceName returns. Every unnamed body row with a kf is named as its kf's
    /// file name (case aside).</summary>
    [Test, GameData]
    public void PcBodyUnnamedRowsAreNamedAsTheirKfs()
    {
        using var packs = new PackSet(DataSets.Dir());
        const string archive = "Resource/Model/Character";
        int rows = 0;
        var bad = new List<string>();
        foreach (var file in new[] { "female.kfm", "male.kfm" })
        {
            var e = packs.FindByFileName(archive, file);
            Assert.That(e, Is.Not.Null, $"{file} is not in {DataSets.Var}");
            var raw = KfmFile.Load(packs.Read(archive, e));
            var k = KfmFile.Load(packs, archive, e);
            for (int i = 0; i < raw.Sequences.Count; i++)
            {
                if (raw.Sequences[i].Name.Length > 0 || k.Sequences[i].Name.Length == 0) continue;
                rows++;
                string stem = Path.GetFileNameWithoutExtension(raw.Sequences[i].KfPath.Replace('\\', '/'));
                if (!string.Equals(stem, k.Sequences[i].Name, StringComparison.OrdinalIgnoreCase))
                    bad.Add($"{file} id {raw.Sequences[i].Id}: kf {stem} holds {k.Sequences[i].Name}");
            }
        }
        TestContext.WriteLine($"{DataSets.Var}: {rows} unnamed pc body rows with a kf");
        Assert.That(bad, Is.Empty, string.Join("\n", bad.Take(30)));
        Assert.That(rows, DataSets.Name == "kms" ? Is.GreaterThanOrEqualTo(185) : Is.GreaterThan(0), "fewer unnamed pc body rows: the data changed");
    }
}

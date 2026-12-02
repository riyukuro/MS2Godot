using System.Text;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// A worn kfm model follows its wearer's body sequences: CAnimationManager::PlayAnimation (animationmanager.cpp:238-291) hands
/// the asked name to PC::vfunc_136 (pc.cpp:2561), CEquipment::FUN_1411e8b60 (equipment.cpp:1831-1844) to every shown item,
/// CEquipItem::PlayAnimation (equipitem.cpp:561-570) to every kfm model, and CKfmModel::PlayAnimationWithFallback
/// (kfmmodel.cpp:852-880) picks the sequence (<see cref="SequenceResolve.Follow"/>).
/// </summary>
[DataFixture]
public class KfmFollowTests
{
    static Func<string, bool> Has(params string[] names)
    {
        var set = new HashSet<string>(names, StringComparer.Ordinal);
        return set.Contains;
    }

    [Test]
    public void TheWeaponSequenceNameComesFirst()
    {
        var has = Has("Attack_01_A", "Cannon_Attack_01_A", "Idle_A");
        Assert.That(SequenceResolve.Follow("Attack_01_A", "Cannon_", "Attack_01_A", has), Is.EqualTo("Attack_01_A"));
        Assert.That(SequenceResolve.Follow("Missing", "Cannon_", "Attack_01_A", has), Is.EqualTo("Cannon_Attack_01_A"));
    }

    [Test]
    public void ThePrefixedNameThenTheNameThenIdle()
    {
        var has = Has("Cannon_Attack_01_A", "Attack_Idle_A", "Idle_A");
        Assert.That(SequenceResolve.Follow("", "Cannon_", "Attack_01_A", has), Is.EqualTo("Cannon_Attack_01_A"));
        Assert.That(SequenceResolve.Follow("", "Cannon_", "Attack_Idle_A", has), Is.EqualTo("Attack_Idle_A"), "no Cannon_Attack_Idle_A: the bare name");
        Assert.That(SequenceResolve.Follow("", "", "Run_A", has), Is.EqualTo("Idle_A"), "none of them: Idle_A");
        Assert.That(SequenceResolve.Follow("", "Cannon_", "Run_A", Has("Run_B")), Is.Null, "no Idle_A either: the model keeps its sequence");
    }

    [Test]
    public void NamesAreCaseSensitive()
    {
        // GetAnimationIdFromName is an exact map lookup (AnimationService.inl:229-240)
        var has = Has("cannon_attack_01_a", "Idle_A");
        Assert.That(SequenceResolve.Follow("", "Cannon_", "Attack_01_A", has), Is.EqualTo("Idle_A"));
    }

    [Test]
    public void TheAskedNameIsTheBodyNameWithoutThePrefix()
    {
        var body = Has("Attack_01_A", "Cannon_Attack_01_A", "Cannon_Only_A");
        Assert.That(SequenceResolve.Request("Cannon_Attack_01_A", "Cannon_", body), Is.EqualTo("Attack_01_A"));
        Assert.That(SequenceResolve.Request("Attack_01_A", "Cannon_", body), Is.EqualTo("Attack_01_A"));
        // the body must have the asked name (PlayAnimation returns before the follow otherwise): a prefixed sequence with no
        // bare one was asked by its full name
        Assert.That(SequenceResolve.Request("Cannon_Only_A", "Cannon_", body), Is.EqualTo("Cannon_Only_A"));
        Assert.That(SequenceResolve.Request("Cannon_Attack_01_A", "", body), Is.EqualTo("Cannon_Attack_01_A"));
    }

    static string Nif()
    {
        var nx = Environment.GetEnvironmentVariable("MS2_NIFXML");
        if (string.IsNullOrEmpty(nx) || !File.Exists(nx)) Assert.Ignore("MS2_NIFXML is not set");
        return nx;
    }

    const string Items = "Resource/Model/Item";

    /// <summary>
    /// Every item kfm of a data set, named as its actor manager names it (EquipApplier.KfmFollow): a kfm row's own name, a
    /// row without one its kf's first sequence's name (NiActorManager.cpp:290-322). Checks:
    /// <list type="bullet">
    /// <item>a named row's kf has its first NiSequenceData of that name (KfAnimation.Load takes the first), or none of that
    /// name at all (a GMS2 row names Ilde_A): the actor manager adds no sequence for it and the follow drops it on load;</item>
    /// <item>a cannon (a kfm with Cannon_Attack_01_A) plays it when the body plays Attack_01_A with the Cannon_ prefix, the
    /// normal attack in battle stance;</item>
    /// <item>a kfm with Attack_Idle_A plays it for the battle stance body's Attack_Idle_A under any weapon prefix it lacks;</item>
    /// <item>every skill motion's weaponSequenceName (in the data, Attack_01_A of the HeavyGunner skills) is a sequence of no
    /// item kfm, so the first step of the client's fallback never plays here: the step stays for the names to come.</item>
    /// </list>
    /// </summary>
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    [GameData]
    public void EveryItemKfmFollowsTheBody(string env)
    {
        using var packs = new PackSet(DataSets.DirOf(env));
        var spec = new NifSpec(Nif());
        var kfms = packs.List(Items).Where(n => n.EndsWith(".kfm", StringComparison.OrdinalIgnoreCase)).OrderBy(n => n, StringComparer.Ordinal).ToList();
        var named = new Dictionary<string, HashSet<string>>();
        var notFirst = new List<string>();
        var noSuch = new List<string>();
        int rows = 0, unnamed = 0, kfMissing = 0;
        foreach (var entry in kfms)
        {
            KfmFile kfm;
            try { kfm = KfmFile.Load(packs.Read(Items, entry)); }
            catch (InvalidDataException) { continue; }
            string dir = entry[..(entry.LastIndexOf('/') + 1)];
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var s in kfm.Sequences)
            {
                rows++;
                string kfEntry = dir + Path.GetFileName(s.KfPath.Replace('\\', '/')).ToLowerInvariant();
                if (!packs.Exists(Items, kfEntry)) { kfMissing++; continue; }
                var kf = NifFile.Load(spec, packs.Read(Items, kfEntry));
                var seqNames = kf.Blocks.Where(b => b.Type == "NiSequenceData").Select(b => kf.StrField(b, "Name")).ToList();
                string first = seqNames.FirstOrDefault();
                if (string.IsNullOrEmpty(s.Name)) { unnamed++; if (!string.IsNullOrEmpty(first)) names.Add(first); continue; }
                if (first == s.Name) { names.Add(s.Name); continue; }
                // the actor manager finds no sequence of that name in the kf and adds none; the follow drops the row on load
                if (seqNames.Contains(s.Name)) notFirst.Add($"{entry}:{s.Name}={first}");
                else noSuch.Add($"{entry}:{s.Name}, the kf has {string.Join("/", seqNames)}");
            }
            named[entry] = names;
        }

        var weaponSeqs = WeaponSequenceNames(packs);
        bool Plays(string entry, string weaponSeq, string prefix, string name, string expect) =>
            SequenceResolve.Follow(weaponSeq, prefix, name, named[entry].Contains) == expect;
        var cannons = named.Where(k => k.Value.Contains("Cannon_Attack_01_A")).Select(k => k.Key).ToList();
        var battle = named.Where(k => k.Value.Contains("Attack_Idle_A")).Select(k => k.Key).ToList();
        var weaponSeqHits = named.Where(k => weaponSeqs.Any(k.Value.Contains)).Select(k => k.Key).ToList();

        var sb = new StringBuilder();
        sb.AppendLine($"{env}: item kfms {named.Count}, rows {rows} (no name {unnamed}, kf missing {kfMissing}), named rows whose kf's first sequence differs {notFirst.Count}, whose kf lacks it {noSuch.Count}");
        foreach (var n in notFirst.Concat(noSuch)) sb.AppendLine("  " + n);
        sb.AppendLine($"cannons {cannons.Count}, Attack_Idle_A {battle.Count}, weaponSequenceName [{string.Join(", ", weaponSeqs)}] in {weaponSeqHits.Count}");
        TestContext.Progress.WriteLine(sb.ToString());

        Assert.That(named.Count, Is.GreaterThan(480), "item kfms");
        Assert.That(notFirst, Is.Empty, "a named row's kf starts with its sequence");
        Assert.That(noSuch.Count, Is.LessThanOrEqualTo(2), "rows naming a sequence their kf lacks (a GMS2 Ilde_A)");
        Assert.That(cannons.Count, Is.GreaterThanOrEqualTo(17), "cannon kfms");
        Assert.That(cannons.Where(e => !Plays(e, "", "Cannon_", "Attack_01_A", "Cannon_Attack_01_A")), Is.Empty, "the cannon attack");
        Assert.That(battle.Count, Is.GreaterThanOrEqualTo(130), "kfms with a battle stance");
        Assert.That(battle.Where(e => !Plays(e, "", "Sword_", "Attack_Idle_A", "Attack_Idle_A")), Is.Empty, "the battle stance");
        Assert.That(named.Where(k => k.Value.Contains("Idle_A")).Select(k => k.Key).Where(e => !Plays(e, "", "", "Run_A_Unknown", "Idle_A")),
            Is.Empty, "a name the model lacks falls back to Idle_A");
        Assert.That(weaponSeqs, Is.Not.Empty, "motions with a weaponSequenceName");
        Assert.That(weaponSeqHits, Is.Empty, "a kfm with a weaponSequenceName");
    }

    /// <summary>Every skill motion's weaponSequenceName (SkillMotionData, skillleveldata.cpp:1178) in the data's skill XML.</summary>
    static SortedSet<string> WeaponSequenceNames(PackSet packs)
    {
        var entries = packs.List("Xml").Where(n => n.StartsWith("skilldata/", StringComparison.OrdinalIgnoreCase) && n.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)).ToList();
        if (entries.Count == 0) entries = packs.List("Xml").Where(n => SkillTable.PerSkillId(n) != null).ToList();
        var seqs = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            System.Xml.Linq.XDocument x;
            try
            {
                if (SkillTable.PerSkillId(entry) != null) { x = System.Xml.Linq.XDocument.Parse(PackXml.Text(packs.Read("Xml", entry))); SkillTable.ToSkillRows(x); }
                else x = PackXml.Parse(packs.Read("Xml", entry));
            }
            catch (System.Xml.XmlException) { continue; }
            foreach (var m in x.Descendants("motion"))
                if ((string)m.Attribute("weaponSequenceName") is { Length: > 0 } s) seqs.Add(s);
        }
        return seqs;
    }
}

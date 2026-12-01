using System.Numerics;
using System.Xml.Linq;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2.Ui.Hud;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// Every npc skill attack with a magicPathID or an arrow effect (the skills an npc row names, &lt;skill ids&gt;) through the
/// path an npc's SkillDamage mode 0 takes (CSceneStateGame::FUN_14171c1d0, scenestategame.cpp:5511: the owner an npc, the
/// packet a server one with one root and one bounce link, as the server sends at the attack point): whether its magics are
/// made (<see cref="RemoteTagMagics.OnDamage"/>), and why not, by cause:
/// - a magicPathID without a magicpath row (CMagicModel::Init fails, magicdata.cpp:2614);
/// - an arrow record with magicControl (only a magicControl 0 arrow is flown for another owner);
/// - any other record with magicControl 2 (CMagic::Init makes none).
/// Any other record (attackMethodType 0 / 3 ...) is made as well: it flies and ends for another owner, its end effects played,
/// while its fill and registration are the local owner's only.
/// An attack without a magicPathID takes the table's built-in type 0 row (<see cref="MagicPathTable"/>), so a packet would
/// make its magics; its causes carry a "magicPathID 0" note, as the server sends no mode 0 for it.
/// Then, for each npc that has a skill whose magics are made (magicPathID not 0), whether its model has the motion's
/// sequence and the sequence's keys (the kf's and its kfm's companion xml's, <see cref="KfCompanionKeys"/>) the attack's
/// point key (<see cref="Ms2.Ui.Skills.NpcCastLoop"/>: the attack fires there, else at the skill state's exit). Prints the counts per
/// cause; fails when a made / not made result disagrees with its cause.
/// </summary>
[DataFixture]
public class NpcMagicSweepTests
{
    const string NpcArchive = "Resource/Model/Npc";
    const int Owner = 7;

    sealed class Tally
    {
        public readonly SortedDictionary<string, (int n, HashSet<uint> skills, List<string> some)> Causes = new();
        public void Add(string cause, uint skill, string what)
        {
            var t = Causes.GetValueOrDefault(cause, (n: 0, skills: new HashSet<uint>(), some: new List<string>()));
            t.n++;
            t.skills.Add(skill);
            if (t.some.Count < 12) t.some.Add(what);
            Causes[cause] = t;
        }
        public int N(string cause) => Causes.TryGetValue(cause, out var t) ? t.n : 0;
        public void Print(string set)
        {
            foreach (var (k, (n, skills, some)) in Causes)
                TestContext.WriteLine($"{set} {k}: {n} attacks of {skills.Count} skills [{string.Join(", ", some)}{(n > some.Count ? ", ..." : "")}]");
        }
    }

    /// <summary>The skill ids each npc row names (&lt;skill ids&gt; under its environment): KMS npcdata/*.xml, GMS2 npc/ per file.</summary>
    static Dictionary<int, (string Kfm, List<uint> Skills)> NpcSkills(PackSet packs)
    {
        var npcs = new Dictionary<int, (string, List<uint>)>();
        void Row(XElement n)
        {
            if (!int.TryParse((string)n.Attribute("id"), out int id)) return;
            var ids = new List<uint>();
            foreach (var s in n.Descendants("skill"))
                foreach (var part in ((string)s.Attribute("ids") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    if (uint.TryParse(part, out uint sid) && sid != 0) ids.Add(sid);
            string kfm = (string)n.Descendants("model").FirstOrDefault()?.Attribute("kfm");
            if (ids.Count > 0) npcs[id] = (kfm, ids);
        }
        var files = packs.List("Xml").Where(e => e.StartsWith("npcdata/", StringComparison.OrdinalIgnoreCase) && e.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)).ToList();
        if (files.Count == 0 && PerFileTable.Rows(packs, "npc/", "npc") is { } perFile)
            foreach (var n in perFile.Root!.Elements("npc")) Row(n);
        foreach (var f in files)
            foreach (var n in PackXml.Parse(packs.Read("Xml", f)).Descendants("npc")) Row(n);
        return npcs;
    }

    static string Cause(SkillData skill, SkillAttackData a, MagicPathTable paths)
    {
        // magicPathID 0 takes the magic path table's built-in type 0 row (MagicPathTable), so a packet would fly it; the
        // server sends no mode 0 for an attack without a magicPathID
        string zero = a.MagicPathId == 0 ? " (magicPathID 0: built-in row, no mode 0 is sent)" : "";
        if (paths.Get(a.MagicPathId, 0) == null) return "no chain: magicPathID without a magicpath row";
        int control = skill.MagicControlEnable;
        if (a.ArrowRecord) return control == 0 ? "chain: arrow" + zero : "no chain: arrow record with magicControl" + zero;
        if (a.RaySegments) return control != 2 ? "chain: path segments" + zero : "no chain: path segments with magicControl 2" + zero;
        return control != 2 ? "chain: region" + zero : "no chain: region with magicControl 2" + zero;
    }

    static readonly HitCandidate[] Objects =
    {
        new() { Id = Owner, Position = Vector3.Zero, Body = SkillHit.PlayerBody(Vector3.Zero, 0), IsOwner = true, Kind = HitKind.Npc, Hp = 1 },
    };

    static int Made(SkillData skill, int level, byte motion, byte attack, SkillAttackData a, MagicPathTable paths)
    {
        var r = new RemoteTagMagics();
        r.BeginCast(Owner, 0x55, motion);
        r.SkillEntered(Owner);
        var d = new SkillDamage
        {
            Mode = 0, OwnerId = Owner, SkillId = (int)skill.Id, Level = (short)level, CastUid = 0x55, Motion = motion, AttackPoint = attack,
            Position = new Vector3S(0, 0, 0), MagicDirection = new Vector3(0, -1, 0), FromServer = true,
            Projectiles = new List<SkillDamageTarget> { new(0x101, 0, 0, new[] { new SkillDamageLink(0x102, 0, 1, 0) }) },
        };
        return r.OnDamage(d, skill, a, paths, 1000, null, Objects);
    }

    static string Nif()
    {
        var nx = Environment.GetEnvironmentVariable("MS2_NIFXML");
        if (string.IsNullOrEmpty(nx) || !File.Exists(nx)) Assert.Ignore("MS2_NIFXML is not set");
        return nx;
    }

    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    [GameData]
    public void EveryNpcProjectileSkillBuildsItsChainOrHasACause(string env)
    {
        var spec = new NifSpec(Nif());
        using var packs = new PackSet(DataSets.DirOf(env));
        var tables = GameTables.Shared(packs, "en");
        var skills = tables.Skills.Skills;
        var paths = tables.MagicPaths;
        var npcs = NpcSkills(packs);
        var t = new Tally();
        var chainSkills = new HashSet<uint>();
        var seen = new HashSet<uint>();
        var wrong = new List<string>();
        foreach (var (_, (_, ids)) in npcs)
            foreach (uint sid in ids)
            {
                if (!seen.Add(sid) || skills.GetSkillData(sid) is not { } skill) continue;
                foreach (var lv in skill.Levels)
                    for (int m = 0; m < lv.Motions.Count; m++)
                        for (int k = 0; k < lv.Motions[m].Attacks.Count; k++)
                        {
                            var a = lv.Motions[m].Attacks[k];
                            if (a.MagicPathId == 0 && a.Arrow.Effect.Length == 0 && a.Arrow.BounceType == 0) continue;
                            string cause = Cause(skill, a, paths);
                            int made = Made(skill, lv.Level, (byte)m, (byte)k, a, paths);
                            string what = $"{sid}/{lv.Level}/{m}/{k}";
                            t.Add(cause, sid, what);
                            if (cause.StartsWith("chain") != made > 0) wrong.Add($"{what} {cause} made {made}");
                            if (made > 0 && a.MagicPathId != 0) chainSkills.Add(sid);
                        }
            }

        // the npcs that cast them: the motion's sequence in the npc's kfm and the attack's point key in its kf
        var kfmEntries = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in packs.List(NpcArchive))
            if (e.EndsWith(".kfm", StringComparison.OrdinalIgnoreCase)) kfmEntries.TryAdd(Path.GetFileNameWithoutExtension(e), e);
        var kfms = new Dictionary<string, (string Folder, KfmFile Kfm, Dictionary<string, List<(double time, string text)>> Xml)>(StringComparer.OrdinalIgnoreCase);
        var kfKeys = new Dictionary<string, List<(double time, string text)>>(StringComparer.OrdinalIgnoreCase);
        var pairs = new HashSet<(string, string, string)>();
        foreach (var (npcId, (kfmName, ids)) in npcs)
            foreach (uint sid in ids.Where(chainSkills.Contains).Distinct())
            {
                var skill = skills.GetSkillData(sid)!;
                if (kfmName == null || !kfmEntries.TryGetValue(kfmName, out var entry))
                {
                    t.Add("npc: no model kfm", sid, $"{npcId}:{sid}");
                    continue;
                }
                if (!kfms.TryGetValue(entry, out var km))
                {
                    string x = KfCompanionKeys.XmlEntry(entry);
                    kfms[entry] = km = (entry[..entry.LastIndexOf('/')], KfmFile.Load(packs.Read(NpcArchive, entry)),
                        packs.Exists(NpcArchive, x) ? KfCompanionKeys.Parse(PackXml.Parse(packs.Read(NpcArchive, x))) : null);
                }
                foreach (var lv in skill.Levels)
                    foreach (var mo in lv.Motions)
                    {
                        string point = mo.Attacks.FirstOrDefault(a => a.MagicPathId != 0 && Cause(skill, a, paths).StartsWith("chain"))?.Point;
                        if (point == null || !pairs.Add((entry, mo.SequenceName, point))) continue;
                        var seq = km.Kfm.ByName(mo.SequenceName);
                        if (seq == null) { t.Add("npc: model lacks the motion's sequence (the attack waits for the state's exit)", sid, $"{npcId}:{mo.SequenceName}"); continue; }
                        string kf = $"{km.Folder}/{Path.GetFileName(seq.KfPath.Replace('\\', '/')).ToLowerInvariant()}";
                        if (!kfKeys.TryGetValue(entry + "|" + kf, out var keys))
                        {
                            keys = null;
                            try { if (packs.Exists(NpcArchive, kf)) keys = KfCompanionKeys.Join(KfAnimation.Load(NifFile.Load(spec, packs.Read(NpcArchive, kf))).TextKeys, seq.KfPath, km.Xml); }
                            catch (Exception) { keys = null; }
                            kfKeys[entry + "|" + kf] = keys;
                        }
                        if (keys == null) t.Add("npc: sequence kf not loaded", sid, $"{npcId}:{kf}");
                        else if (keys.Any(k => k.text == point)) t.Add("npc: attack fires at its point key", sid, $"{npcId}:{mo.SequenceName}:{point}");
                        else t.Add("npc: no key of the attack's point (the attack waits for the state's exit)", sid, $"{npcId}:{mo.SequenceName}:{point}");
                    }
            }

        TestContext.WriteLine($"{env}: {npcs.Count} npc rows with skills, {seen.Count} skill ids named, {chainSkills.Count} skills make magics");
        t.Print(env);
        Assert.That(wrong, Is.Empty, "made / not made against the cause");
        Assert.That(t.N("chain: arrow"), Is.GreaterThan(0), "npc arrow attacks");
        Assert.That(t.N("npc: attack fires at its point key"), Is.GreaterThan(t.N("npc: no key of the attack's point (the attack waits for the state's exit)")),
            "most npc cast sequences have their attack's point key (the kfm's companion xml)");
    }
}

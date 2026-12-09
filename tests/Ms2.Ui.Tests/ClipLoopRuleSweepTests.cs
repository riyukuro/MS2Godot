using System.Xml.Linq;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Net.Replay;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The whole list of clips whose loop mode the one rule (<see cref="KfCycle"/>: a clip runs by its kf's own cycle type,
/// animationmanager.cpp:238-290, :365) changes from the rules it replaces: every npc model's sequence (the Npc pack's kfms,
/// which NpcLayer and the npc bake loaded by name: Idle/Walk/Run and a non-Bore "Idle" looping, a talk or stun phase sequence
/// by its cycle, the rest once) and every pc action sequence of table/pcactiondata.xml on both bodies (ActionAnims: the
/// Looping actions loop, STUN by its cycle, the rest once). Writes every change with its kf cycle to MS2_LOOP_SWEEP_OUT when
/// set. The old rules are written out here, as they stood before the rule replaced them.
/// </summary>
[DataFixture]
public class ClipLoopRuleSweepTests
{
    const string Npc = "Resource/Model/Npc";
    static readonly string[] Bodies = { "male", "female" };

    /// <summary>The old rules' and the new rule's mode: L loop, P back and forth, O once (hold).</summary>
    static char Mode(KfCycle.Run r) => r switch { KfCycle.Run.Loop => 'L', KfCycle.Run.BackAndForth => 'P', _ => 'O' };

    /// <summary>NpcLayer.ReadClip / AnimBake.LoopOf before the rule.</summary>
    static char OldNpc(string n, int cycle)
    {
        if (NpcTalkFacing.IsTalkSequence(n) || StunState.IsSetSequence(n))
            return NpcTalkFacing.TalkRun(cycle) switch { NpcTalkFacing.Run.Loop => 'L', NpcTalkFacing.Run.BackAndForth => 'P', _ => 'O' };
        bool loops = n.StartsWith("Idle", StringComparison.OrdinalIgnoreCase) || n.StartsWith("Walk", StringComparison.OrdinalIgnoreCase)
            || n.StartsWith("Run", StringComparison.OrdinalIgnoreCase)
            || !n.StartsWith("Bore", StringComparison.OrdinalIgnoreCase) && n.Contains("Idle", StringComparison.OrdinalIgnoreCase);
        return loops ? 'L' : 'O';
    }

    /// <summary>ActionAnims.Looping before the rule, by pcactiondata type.</summary>
    static readonly HashSet<string> PcLooping = new(StringComparer.OrdinalIgnoreCase)
    {
        "IDLE", "BATTLE_IDLE", "RUN", "WALK", "JUMP_FALL", "WATER_IDLE", "WATER_SWIM", "WATER_DASH", "LADDER_IDLE", "CLIMB_IDLE",
        "POLE_IDLE", "HOLD_IDLE", "UGC_CRAFT_IDLE", "CRAFT_IDLE", "CRAFT_RUN", "CRAFT_WALK", "TALK_IDLE", "LISTEN_IDLE",
    };

    /// <summary>The pcactiondata types ActionAnims.Act loads (the rest have no Act: no old mode of the table's).</summary>
    static readonly HashSet<string> PcLoaded = new(StringComparer.OrdinalIgnoreCase)
    {
        "IDLE", "BATTLE_IDLE", "JUMP_DOWN", "JUMP_LAND", "JUMP_UP", "JUMP_FALL", "JUMP_DASH_DOWN", "JUMP_DASH_LAND",
        "LADDER_L_DOWN", "LADDER_R_DOWN", "LADDER_DOWN_LAND", "LADDER_DOWN_TAKE", "LADDER_IDLE", "LADDER_L_UP", "LADDER_R_UP",
        "LADDER_UP_LAND", "LADDER_UP_TAKE", "CLIMB_IDLE", "CLIMB_L_UP", "CLIMB_L_CENTER", "CLIMB_L_DOWN", "CLIMB_R_UP",
        "CLIMB_R_CENTER", "CLIMB_R_DOWN", "CLIMB_UP_LAND", "CLIMB_UP_TAKE", "CLIMB_DOWN_LAND", "CLIMB_DOWN_TAKE", "RUN", "WALK",
        "POLE_UP", "POLE_DOWN", "POLE_IDLE", "POLE_TURN", "POLE_TAKE", "STUN", "SPECIAL_JUMP_UP", "SPECIAL_JUMP_DOWN", "TALK_UP",
        "TALK_IDLE", "LISTEN_IDLE", "WATER_IDLE", "WATER_SWIM", "WATER_DASH", "REVIVAL", "DEAD", "HIT", "UGC_CRAFT_IDLE",
        "CRAFT_IDLE", "CRAFT_RUN", "CRAFT_WALK", "CRAFT_JUMP_UP", "CRAFT_JUMP_DOWN", "CRAFT_JUMP_LAND", "HOLD_IDLE",
        "FALL_DAMAGE", "MODEPVP_DEAD", "MODEPVP_WIN",
    };

    [Test, GameData]
    public void EveryNpcSequenceAndPcActionRunsByItsKfCycle()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var spec = new NifSpec(NifXml());
        var lines = new List<string>();
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        void Count(string k) => counts[k] = counts.GetValueOrDefault(k) + 1;

        // pc: every name of every type of every group, on both bodies
        var x = PackXml.Parse(packs.Read("Xml", "table/pcactiondata.xml"));
        var pcRows = new SortedSet<string>(StringComparer.Ordinal);
        int pcSeqs = 0;
        foreach (var body in Bodies)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var g in x.Root?.Elements("group") ?? Enumerable.Empty<XElement>())
                foreach (var v in g.Elements("v"))
                {
                    string type = (string)v.Attribute("type") ?? "";
                    foreach (var raw in ((string)v.Attribute("names") ?? "").Split(','))
                    {
                        string n = raw.Trim();
                        if (n.Length == 0 || !seen.Add($"{(string)g.Attribute("groupID")}/{type}/{n}")) continue;
                        if (!BodySequences.Exists(packs, body, n)) continue;
                        var kf = KfAnimation.Load(NifFile.Load(spec, packs.Read(BodySequences.Archive, BodySequences.Entry(body, n))));
                        pcSeqs++;
                        char now = Mode(KfCycle.Of(kf.Cycle));
                        char old = !PcLoaded.Contains(type) ? '-'
                            : type.Equals("STUN", StringComparison.OrdinalIgnoreCase) ? now
                            : PcLooping.Contains(type) ? 'L' : 'O';
                        Count($"pc {old}->{now}");
                        if (old != now && old != '-') pcRows.Add($"pc {old}->{now} cycle {kf.Cycle} {body} group {(string)g.Attribute("groupID")} {type} {n}");
                    }
                }
        }
        lines.AddRange(pcRows);

        // npc: every sequence of every kfm, its kf read once per model folder
        int kfms = 0, npcSeqs = 0;
        var kfCycle = new Dictionary<string, int>(StringComparer.Ordinal);
        string cacheFolder = null;
        var byName = new SortedDictionary<string, (int n, string example)>(StringComparer.Ordinal);
        foreach (var e in packs.List(Npc).Where(e => e.EndsWith(".kfm", StringComparison.OrdinalIgnoreCase)))
        {
            KfmFile kfm;
            try { kfm = KfmFile.Load(packs.Read(Npc, e)); } catch (InvalidDataException) { continue; }
            kfms++;
            string folder = e[..e.LastIndexOf('/')];
            if (folder != cacheFolder) { kfCycle.Clear(); cacheFolder = folder; }
            foreach (var q in kfm.Sequences)
            {
                string entry = $"{folder}/{Path.GetFileName(q.KfPath.Replace('\\', '/')).ToLowerInvariant()}";
                if (!kfCycle.TryGetValue(entry, out int cycle))
                {
                    if (!packs.Exists(Npc, entry)) continue;
                    try { cycle = KfAnimation.Load(NifFile.Load(spec, packs.Read(Npc, entry)), q.Name).Cycle; }
                    catch (Exception) { continue; }
                    kfCycle[entry] = cycle;
                }
                npcSeqs++;
                char old = OldNpc(q.Name, cycle), now = Mode(KfCycle.Of(cycle));
                string kind = NpcTalkFacing.IsTalkSequence(q.Name) ? "talk" : StunState.IsSetSequence(q.Name) ? "stun" : "other";
                Count($"npc {kind} {old}->{now}");
                if (old == now) continue;
                // the change by sequence name (the list is long: one row per name and change, with a count and a model)
                string key = $"npc {old}->{now} cycle {cycle} {kind} {q.Name}";
                byName[key] = byName.TryGetValue(key, out var r) ? (r.n + 1, r.example) : (1, e);
            }
        }
        foreach (var (k, (n, ex)) in byName) lines.Add($"{k} x{n} (e.g. {ex})");

        TestContext.WriteLine($"{DataSets.Var}: pc sequences {pcSeqs}; npc kfms {kfms}, npc sequences {npcSeqs}; changed rows {lines.Count}");
        foreach (var (k, n) in counts) TestContext.WriteLine($"  {k}: {n}");
        string outFile = Environment.GetEnvironmentVariable("MS2_LOOP_SWEEP_OUT");
        if (!string.IsNullOrEmpty(outFile)) File.WriteAllLines($"{outFile}.{DataSets.Var}.txt", lines);
        Assert.That(pcSeqs, Is.GreaterThan(100), "pc action sequences read");
        Assert.That(npcSeqs, Is.GreaterThan(10000), "npc sequences read");
        // the talk and stun phase sequences already ran by their cycle: the rule changes none of them
        Assert.That(counts.Where(c => c.Key.StartsWith("npc talk ") || c.Key.StartsWith("npc stun ")).Where(c => c.Key[^4] != c.Key[^1]), Is.Empty);
    }

    /// <summary>MS2_NIFXML, else the tree's external/nifxml.</summary>
    static string NifXml()
    {
        var nx = Environment.GetEnvironmentVariable("MS2_NIFXML");
        if (string.IsNullOrEmpty(nx))
            for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
                if (File.Exists(Path.Combine(d.FullName, "MS2Godot.sln"))) { nx = Path.Combine(d.FullName, "external", "nifxml", "nif.xml"); break; }
        if (string.IsNullOrEmpty(nx) || !File.Exists(nx)) Assert.Ignore("MS2_NIFXML is not set and external/nifxml is not checked out");
        return nx;
    }
}

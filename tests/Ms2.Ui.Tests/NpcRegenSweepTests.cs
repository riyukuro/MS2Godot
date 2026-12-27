using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Text;
using Ms2.Formats.World;
using Ms2.Net.Replay;
using Ms2.Quest;
using Ms2.Ui.Skills;
using NUnit.Framework;
using Ms2.Tests;

namespace Ms2.Ui.Tests;

/// <summary>
/// Every npc row with a body, through StateRegen (0x17, statemanager.cpp:949-1056) as a block of the regen state enters it:
/// a body without Regen_A goes to idle at once; one with it is hidden for its object id's delay (100 to 399 ms), then Regen_A
/// plays at 1 with the row's regenEffect and the popup state 2 line, and the sequence's "end" key (a REGEN name of
/// pcactiondata group 0) sends it to idle. The rows' regen effects, lines, Regen_B bodies and dead revival rows are counted.
/// Runs alone: the per-file npc rows of the GMS2 layout are one shared tree, which the first parse of a row writes into
/// (NpcTable.ParseRow copies the &lt;basic&gt; attributes onto &lt;environment&gt;), so a parse beside another fixture's could
/// break that tree's lists.
/// </summary>
[DataFixture, NonParallelizable]
public class NpcRegenSweepTests
{
    const string Npc = "Resource/Model/Npc";
    const double Dt = 1.0 / 60;

    [Test, GameData]
    public void EveryNpcBodyRunsTheRegenState()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var npcs = NpcTable.For(packs);
        var scripts = new NpcScriptTable(packs, new GameStrings(packs, "en"), e => FeatureElements.IsAvailable(packs, e));
        // FUN_14166de90(0x2c): the REGEN names of group 0
        string[] regenNames = null;
        var x = PackXml.Parse(packs.Read("Xml", "table/pcactiondata.xml"));
        foreach (var g in x.Root.Elements("group"))
        {
            if ((string)g.Attribute("groupID") != "0") continue;
            foreach (var v in g.Elements("v"))
                if ((string)v.Attribute("type") == "REGEN") regenNames = ((string)v.Attribute("names")).Split(',', StringSplitOptions.TrimEntries);
            break;
        }
        Assert.That(regenNames, Is.EquivalentTo(new[] { "Regen_A", "Regen_B" }), "pcactiondata group 0 REGEN");
        var spec = new NifSpec(NifXml());
        var kfms = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in packs.List(Npc))
            if (e.EndsWith(".kfm", StringComparison.OrdinalIgnoreCase)) kfms.TryAdd(Path.GetFileNameWithoutExtension(e), e);
        var kfmCache = new Dictionary<string, KfmFile>(StringComparer.OrdinalIgnoreCase);
        var endCache = new Dictionary<string, double>(StringComparer.Ordinal);
        int rows = 0, bodies = 0, regenA = 0, regenB = 0, noKf = 0, noEnd = 0, effect = 0, effectWithA = 0, lines = 0, linesWithA = 0, revival = 0, bad = 0;
        double minHold = double.MaxValue, maxHold = 0;
        var bads = new List<string>();
        var revivalRows = RevivalRows(packs);
        int objectId = 1000;
        foreach (var row in npcs.Rows)
        {
            rows++;
            if (revivalRows.Contains(row.Id)) revival++;
            bool hasLine = scripts.Monologues(row.Id)?.Any(s => s.PopupState == NpcRegenState.LineKind && s.PopupProp > 0) == true;
            if (hasLine) lines++;
            if (!string.IsNullOrEmpty(row.RegenEffect)) effect++;
            if (string.IsNullOrEmpty(row.Kfm) || !kfms.TryGetValue(row.Kfm, out var kfmEntry)) continue;
            if (!kfmCache.TryGetValue(kfmEntry, out var kfm))
            {
                try { kfm = KfmFile.Load(packs.Read(Npc, kfmEntry)); } catch (InvalidDataException) { kfm = null; }
                kfmCache[kfmEntry] = kfm;
            }
            if (kfm == null) continue;
            bodies++;
            objectId++;
            var seq = kfm.ByName(NpcRegenState.Sequence);
            if (kfm.ByName("Regen_B") != null) regenB++;
            var s = new NpcRegenState();
            var entry = s.Enter(objectId, seq != null, 0);
            if (seq == null)
            {
                if (entry != NpcRegenState.Entry.Idle || s.Active) { bad++; bads.Add($"npc {row.Id} {row.Kfm}: no Regen_A but {entry}"); }
                continue;
            }
            regenA++;
            if (!string.IsNullOrEmpty(row.RegenEffect)) effectWithA++;
            if (hasLine) linesWithA++;
            string kfEntry = $"{kfmEntry[..kfmEntry.LastIndexOf('/')]}/{Path.GetFileName(seq.KfPath.Replace('\\', '/')).ToLowerInvariant()}";
            if (!packs.Exists(Npc, kfEntry)) { noKf++; continue; }
            if (!endCache.TryGetValue(kfEntry, out double endKey))
            {
                var kf = KfAnimation.Load(NifFile.Load(spec, packs.Read(Npc, kfEntry)));
                endKey = SequenceEndClock.EndKey(kf.TextKeys);
                if (endKey > kf.Duration + 1e-4) endKey = -1;
                endCache[kfEntry] = endKey;
            }
            if (endKey < 0) { noEnd++; continue; }    // no "end" key: the state holds until a block of another state
            // the frames: the show at the delay's end, Regen_A from there, the idle at its "end" key
            double shown = -1, idle = -1;
            var clock = SequenceEndClock.None;
            for (double now = Dt; now < 30 && idle < 0; now += Dt)
            {
                if (s.Update(now * 1000.0) == NpcRegenState.Step.Show)
                {
                    shown = now;
                    clock = SequenceEndClock.Start(now, endKey, endKey, false);
                    continue;
                }
                if (clock.Thrown(now - Dt, now) && NpcRegenState.EndsState(seq.Name, regenNames)) idle = now;
            }
            double hold = idle;
            minHold = Math.Min(minHold, hold); maxHold = Math.Max(maxHold, hold);
            if (shown < s.Delay / 1000.0 || shown > s.Delay / 1000.0 + Dt + 1e-9 || idle < shown + endKey - 1e-6 || idle > shown + endKey + Dt + 1e-6)
            { bad++; bads.Add($"npc {row.Id} {row.Kfm}: delay {s.Delay} ms, shown {shown:0.###}, idle {idle:0.###}, end key {endKey:0.###}"); }
        }
        TestContext.WriteLine($"{DataSets.Var}: npc rows {rows}, bodies {bodies}: Regen_A {regenA} (no kf {noKf}, no end key {noEnd}), Regen_B {regenB}; " +
            $"regenEffect {effect} (with Regen_A {effectWithA}), popup state 2 lines {lines} (with Regen_A {linesWithA}), dead revival {revival}; " +
            $"hold {minHold:0.###} to {maxHold:0.###} s; failing {bad}");
        foreach (var b in bads.Take(30)) TestContext.WriteLine("  BAD " + b);
        Assert.That(regenA, Is.GreaterThan(100), "Regen_A bodies");
        Assert.That(bad, Is.Zero);
    }

    /// <summary>The npc rows whose &lt;dead&gt; has revival set (npcdata files, or the per-file npc rows).</summary>
    static HashSet<int> RevivalRows(Ms2.Formats.Pack.PackSet packs)
    {
        var set = new HashSet<int>();
        var files = packs.List("Xml").Where(n => n.StartsWith("npcdata/", StringComparison.OrdinalIgnoreCase) && n.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)).ToList();
        var docs = files.Count > 0 ? files.Select(f => PackXml.Parse(packs.Read("Xml", f))).ToList() : new List<System.Xml.Linq.XDocument> { PerFileTable.Rows(packs, "npc/", "npc") };
        foreach (var doc in docs)
            foreach (var n in doc.Descendants("npc"))
            {
                var r = (string)n.Element("environment")?.Element("dead")?.Attribute("revival");
                if (!string.IsNullOrEmpty(r) && r != "0" && int.TryParse((string)n.Attribute("id"), out int id)) set.Add(id);
            }
        return set;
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

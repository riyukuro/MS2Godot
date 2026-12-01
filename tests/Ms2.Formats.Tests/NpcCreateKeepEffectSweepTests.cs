using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// Every npc row's environment createEffect and keepEffect (NpcDataCli::LoadXml, npcdatacli.cpp:178-179), which CNpc::vfunc_10
/// (unit_14108e1e0_npcactorandvibrate.cpp:545-560) plays on a living npc as it comes in: the oracle is the raw
/// &lt;environment&gt; attributes of the npc xmls (npcdata/*.xml, or GMS2's npc/&lt;aa&gt;/&lt;bb&gt;/&lt;id&gt;.xml, whose
/// environment keeps them in its child &lt;basic&gt;); each row's
/// <see cref="NpcRow.CreateEffect"/> / <see cref="NpcRow.KeepEffect"/> is one of its own raw values, and a row whose xml has
/// one has it. The effect xmls are counted as found in the Xml pack (a missing one plays nothing, as in the client).
/// Proof row: Venom Spirit 21421514 keeps Eff_Venom_BodyEffect.xml.
/// </summary>
[DataFixture]
public class NpcCreateKeepEffectSweepTests
{
    const int ProofNpc = 21421514;

    [Test, GameData]
    public void EveryNpcRowsCreateAndKeepEffectIsItsEnvironmentsValue()
    {
        using var packs = new PackSet(DataSets.Dir());
        var table = new NpcTable(packs);
        var effects = new EffectTable(packs);
        // the oracle: per npc id, the raw createEffect / keepEffect values of its environment elements
        var rawCreate = new Dictionary<int, HashSet<string>>();
        var rawKeep = new Dictionary<int, HashSet<string>>();
        int files = 0;
        foreach (var entry in packs.List("Xml").Where(e => (e.StartsWith("npcdata/", StringComparison.OrdinalIgnoreCase) || e.StartsWith("npc/", StringComparison.OrdinalIgnoreCase))
                     && e.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)))
        {
            XDocument x;
            try { x = PackXml.Parse(packs.Read("Xml", entry)); } catch { continue; }
            files++;
            int fileId = int.TryParse(Path.GetFileNameWithoutExtension(entry), out int f) ? f : 0;
            foreach (var env in x.Descendants("environment"))
            {
                int id = env.Ancestors("npc").Select(n => (string)n.Attribute("id")).Where(s => s != null).Select(s => int.TryParse(s, out int v) ? v : 0).FirstOrDefault();
                if (id == 0) id = fileId;
                if (id == 0) continue;
                // the recorded GMS2 files keep the npc's basic attributes in a child <basic> (the environment's own win)
                var basic = env.Element("basic");
                Add(rawCreate, id, (string)env.Attribute("createEffect") ?? (string)basic?.Attribute("createEffect"));
                Add(rawKeep, id, (string)env.Attribute("keepEffect") ?? (string)basic?.Attribute("keepEffect"));
            }
        }
        int rows = 0, create = 0, keep = 0, bossKeep = 0, createFound = 0, keepFound = 0;
        var bad = new List<string>();
        var missing = new List<string>();
        string proof = null;
        foreach (var row in table.Rows.OrderBy(r => r.Id))
        {
            rows++;
            Check(row, "createEffect", row.CreateEffect, rawCreate, ref create, ref createFound);
            Check(row, "keepEffect", row.KeepEffect, rawKeep, ref keep, ref keepFound);
            if (!string.IsNullOrEmpty(row.KeepEffect) && row.IsBoss) bossKeep++;
            if (row.Id == ProofNpc) proof = $"npc {row.Id}: keepEffect {row.KeepEffect ?? "-"}, createEffect {row.CreateEffect ?? "-"}, boss {row.IsBoss}";
        }
        TestContext.WriteLine($"{DataSets.Var}: npc xmls {files}; rows {rows}; with createEffect {create} (effect xml found {createFound}), " +
            $"with keepEffect {keep} (found {keepFound}, on a boss {bossKeep}); effect xml not in the pack {missing.Count}; failing {bad.Count}");
        if (proof != null) TestContext.WriteLine("  PROOF " + proof);
        foreach (var m in missing.Take(20)) TestContext.WriteLine("  NO XML " + m);
        foreach (var b in bad.Take(40)) TestContext.WriteLine("  BAD " + b);
        Assert.That(rows, Is.GreaterThan(1000), "npc rows read");
        Assert.That(keep, Is.GreaterThan(0), "rows with a keep effect");
        Assert.That(keepFound, Is.GreaterThan(0), "keep effects found in the pack");
        if (proof != null) Assert.That(table.Find(ProofNpc).KeepEffect, Does.EndWith("Eff_Venom_BodyEffect.xml").IgnoreCase, proof);
        Assert.That(bad, Is.Empty);

        void Check(NpcRow row, string what, string got, Dictionary<int, HashSet<string>> raw, ref int count, ref int found)
        {
            raw.TryGetValue(row.Id, out var want);
            if (string.IsNullOrEmpty(got))
            {
                if (want != null) bad.Add($"npc {row.Id}: no {what}, the xml has {string.Join("|", want)}");
                return;
            }
            count++;
            if (want == null || !want.Contains(got)) bad.Add($"npc {row.Id}: {what} {got}, the xml has {(want == null ? "none" : string.Join("|", want))}");
            if (effects.Get(got) != null) found++; else missing.Add($"npc {row.Id} {what} {got}");
        }
    }

    static void Add(Dictionary<int, HashSet<string>> to, int id, string v)
    {
        if (string.IsNullOrEmpty(v)) return;
        if (!to.TryGetValue(id, out var s)) to[id] = s = new HashSet<string>(StringComparer.Ordinal);
        s.Add(v);
    }
}

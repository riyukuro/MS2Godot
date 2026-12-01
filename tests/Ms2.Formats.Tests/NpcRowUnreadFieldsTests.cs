using System.Globalization;
using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// The npc attributes CNpcData::LoadXml reads (npcdata.cpp:1462 rankIcon, :1468-1469 checkCameraDistance and extraCameraDistance,
/// :1491 bossNotify, :1523 the model's offset) against every npc's raw xml: each row holds what its environment says, 0 / false / empty
/// when the attribute is absent. The raw rows are the oracle (npcdata/*.xml, or GMS2's npc/&lt;aa&gt;/&lt;bb&gt;/&lt;id&gt;.xml with the
/// attributes in &lt;basic&gt; or on the environment).
/// </summary>
[DataFixture]
public class NpcRowUnreadFieldsTests
{
    static string Attr(XElement env, string name) => (string)env.Attribute(name) ?? (string)env.Element("basic")?.Attribute(name);

    [Test, GameData]
    public void EveryRowHoldsTheRankIconCameraDistancesBossNotifyAndModelOffsetOfItsEnvironment()
    {
        using var packs = new PackSet(DataSets.Dir());
        var table = new NpcTable(packs);
        var want = new Dictionary<int, XElement>();
        foreach (var entry in packs.List("Xml").Where(e => (e.StartsWith("npcdata/", StringComparison.OrdinalIgnoreCase) || e.StartsWith("npc/", StringComparison.OrdinalIgnoreCase))
                     && e.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)))
        {
            XDocument x;
            try { x = PackXml.Parse(packs.Read("Xml", entry)); } catch { continue; }
            if (entry.StartsWith("npc/", StringComparison.OrdinalIgnoreCase))
            {
                if (int.TryParse(Path.GetFileNameWithoutExtension(entry), NumberStyles.None, CultureInfo.InvariantCulture, out int fid) && x.Root != null
                    && Ms2.Ui.FeatureElements.SelectEnvironment(packs, x.Root) is { } e1) want[fid] = e1;
                continue;
            }
            foreach (var n in x.Descendants("npc"))
                if (int.TryParse((string)n.Attribute("id"), out int id) && Ms2.Ui.FeatureElements.SelectEnvironment(packs, n) is { } e2) want[id] = e2;
        }
        int icons = 0, cams = 0, notify = 0, offsets = 0;
        var failed = new List<string>();
        foreach (var (id, env) in want)
        {
            var row = table.Find(id);
            if (row == null) { failed.Add($"{id}: no row"); continue; }
            string icon = Attr(env, "rankIcon") ?? "";
            float check = float.TryParse(Attr(env, "checkCameraDistance"), NumberStyles.Float, CultureInfo.InvariantCulture, out float c) ? c : 0f;
            float extra = float.TryParse(Attr(env, "extraCameraDistance"), NumberStyles.Float, CultureInfo.InvariantCulture, out float x2) ? x2 : 0f;
            string bn = Attr(env, "bossNotify");
            bool notifyWant = bn != null && (bn == "1" || bn.Equals("true", StringComparison.OrdinalIgnoreCase));
            string off = (string)env.Element("model")?.Attribute("offset");
            if (row.RankIcon != icon) failed.Add($"{id}: rankIcon '{row.RankIcon}' want '{icon}'");
            else if (row.CheckCameraDistance != check || row.ExtraCameraDistance != extra) failed.Add($"{id}: camera {row.CheckCameraDistance}/{row.ExtraCameraDistance} want {check}/{extra}");
            else if (row.BossNotify != notifyWant) failed.Add($"{id}: bossNotify {row.BossNotify} want {notifyWant}");
            else if (off == null ? row.ModelOffset != System.Numerics.Vector3.Zero : row.ModelOffset == System.Numerics.Vector3.Zero && off.Split(',').Any(p => float.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) && f != 0))
                failed.Add($"{id}: offset {row.ModelOffset} want '{off}'");
            if (icon != "") icons++;
            if (check != 0 || extra != 0) cams++;
            if (notifyWant) notify++;
            if (off != null && row.ModelOffset != System.Numerics.Vector3.Zero) offsets++;
        }
        TestContext.Out.WriteLine($"{DataSets.Name}: {want.Count} npcs, {icons} rankIcon, {cams} camera distances, {notify} bossNotify, {offsets} model offsets, {failed.Count} fail");
        Assert.That(failed, Is.Empty, string.Join("\n", failed.Take(20)));
        Assert.That(icons + cams + notify + offsets, Is.GreaterThan(0), "the data has some of these attributes");
    }
}

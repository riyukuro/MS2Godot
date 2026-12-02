using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// Every effect xml's parts with an "attachInfo" (CNifEffectParam reads "onGround" there, nifeffectparam.cpp:393, default
/// false at :353; no other param reads it, so a non-nif part's value is counted and dropped): each nif part's
/// <see cref="EffectPart.OnGround"/> is the element's own onGround value, counted by attach type. The client sets onGround on
/// the part's root whatever its attach type (nifeffectparam.cpp:715, before the attach switch at :717-731) and snaps it each
/// frame (EffectNode::UpdateWorldData, effectservice.cpp:941-988), so every one of them is snapped on each step here
/// (EffectInstance.SetOnGround), on an actor's node (types 1-4) as on the world root (type 0). The rise above the hit
/// (effectservice.cpp:971-983) is 1, and 51 on a PropCollisionGroup 8 entity.
/// </summary>
[DataFixture]
public class EffectOnGroundSweepTests
{
    [Test]
    public void TheRiseAboveTheHitIsOneAndFiftyOneOnGroupEight()
    {
        Assert.That(EffectOnGround.RayUp, Is.EqualTo(60f));
        for (int g = 0; g < 32; g++)
            Assert.That(EffectOnGround.Lift(g), Is.EqualTo(g == 8 ? 51f : 1f), $"group {g}");
    }

    [Test, GameData]
    public void EveryPartsOnGroundIsItsAttachInfosValue()
    {
        using var packs = new PackSet(DataSets.Dir());
        int xmls = 0, unread = 0, parts = 0, withInfo = 0, rawOn = 0, rawOff = 0, notNif = 0;
        var onByKind = new int[5];
        // per attach type: the parts whose root follows its node's translate (update translate, so it moves with the node),
        // the effect folders and a few examples with their node
        var follows = new int[5];
        var dirsByKind = new SortedDictionary<string, int>[5];
        for (int k = 0; k < 5; k++) dirsByKind[k] = new(StringComparer.Ordinal);
        var attached = new List<string>();
        var onByType = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var values = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var examples = new List<string>();
        var bad = new List<string>();
        foreach (var entry in packs.List("Xml").Where(e => e.StartsWith("effect/", StringComparison.Ordinal) && e.EndsWith(".xml", StringComparison.Ordinal)).OrderBy(e => e, StringComparer.Ordinal))
        {
            XDocument x;
            List<EffectPart> list;
            try { x = PackXml.Parse(packs.Read("Xml", entry)); list = EffectTable.Parse(x); }
            catch { unread++; continue; }
            xmls++;
            // the oracle: the raw onGround values of the xml's attachInfo elements, in document order
            var raw = new List<bool>();
            foreach (var a in x.Descendants("attachInfo"))
            {
                string v = (string)a.Attribute("onGround");
                if (v == null) { raw.Add(false); continue; }
                values[v] = values.GetValueOrDefault(v) + 1;
                bool on = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase);
                if (!on && v != "0" && !v.Equals("false", StringComparison.OrdinalIgnoreCase)) bad.Add($"{entry}: onGround \"{v}\"");
                if (on) rawOn++; else rawOff++;
                if (on && EffectSkipTable.ParseEffectType((string)a.Parent?.Attribute("type")) != EffectSkipTable.TypeNif) { notNif++; on = false; }
                raw.Add(on);
            }
            var parsed = new List<bool>();
            foreach (var p in list)
            {
                parts++;
                if (p.AttachType == null && p.ParentNode == null && !p.AttachToNode && !p.OnGround) continue;
                withInfo++;
                if (!p.OnGround) continue;
                if (p.TypeId != EffectSkipTable.TypeNif) bad.Add($"{entry}: a {p.Type} part on the ground");
                onByKind[p.AttachKind]++;
                if (p.UpdateTranslate) follows[p.AttachKind]++;
                string dir = entry.Split('/') is { Length: > 2 } seg ? seg[1] : "-";
                dirsByKind[p.AttachKind][dir] = dirsByKind[p.AttachKind].GetValueOrDefault(dir) + 1;
                if (p.AttachKind != 0 && attached.Count < 100)
                    attached.Add($"{entry} type {p.AttachKind} node {p.ParentNode ?? "-"} {p.FilePath} delay {p.StartDelay} duration {p.Duration}{(p.Loop ? " loop" : "")}");
                onByType[p.Type ?? "?"] = onByType.GetValueOrDefault(p.Type ?? "?") + 1;
                if (examples.Count < 8 && p.AttachKind == 0) examples.Add($"{entry} {p.Type} {p.AttachType ?? "-"}");
            }
            int wantOn = raw.Count(b => b), gotOn = list.Count(p => p.OnGround);
            if (wantOn != gotOn) bad.Add($"{entry}: {gotOn} parts on the ground, the xml has {wantOn}");
        }
        TestContext.WriteLine($"{DataSets.Var}: effect xmls {xmls} (unreadable {unread}); parts {parts}, with attach info {withInfo}; " +
            $"onGround on {rawOn} / off {rawOff}, on a part that is not a nif (dropped) {notNif}; on the ground by attach type 0..4: {string.Join(" ", onByKind)} " +
            $"(every type snapped on each step); by part type: {string.Join(", ", onByType.Select(kv => $"{kv.Key} {kv.Value}"))}; " +
            $"values {string.Join(", ", values.Select(kv => $"\"{kv.Key}\" {kv.Value}"))}; failing {bad.Count}");
        foreach (var e in examples) TestContext.WriteLine("  e.g. " + e);
        for (int k = 0; k < 5; k++)
            TestContext.WriteLine($"  type {k}: {onByKind[k]} on the ground, {follows[k]} following the node's translate; folders {string.Join(", ", dirsByKind[k].Select(kv => $"{kv.Key} {kv.Value}"))}");
        foreach (var e in attached) TestContext.WriteLine("  attached " + e);
        foreach (var b in bad.Take(40)) TestContext.WriteLine("  BAD " + b);
        Assert.That(xmls, Is.GreaterThan(1000), "effect xmls read");
        Assert.That(rawOn, Is.GreaterThan(0), "parts with onGround");
        Assert.That(onByKind[0], Is.GreaterThan(0), "type 0 parts on the ground");
        Assert.That(onByKind.Skip(1).Sum(), Is.GreaterThan(0), "parts on an actor's node on the ground");
        Assert.That(bad, Is.Empty);
    }

    /// <summary>
    /// An item's characterIdle effect (ItemEffect::Load, itemdatastruct.cpp:1609-1625) is played by EquipApplier as a plain
    /// model nif (EffectNif.Build), which has no onGround snap. That holds only while no nif part of any item's idle effect has
    /// onGround: every item row's characterIdle on the data set, its nif parts counted, the ones on the ground listed. One on
    /// the ground fails here until the idle effect path snaps it (EffectInstance.SetOnGround).
    /// </summary>
    [Test, GameData]
    public void NoItemIdleEffectPartIsOnTheGround()
    {
        using var packs = new PackSet(DataSets.Dir());
        var table = new EffectTable(packs);
        var idle = new SortedDictionary<string, int>(StringComparer.OrdinalIgnoreCase);   // characterIdle value -> items
        foreach (var entry in packs.List("Xml").Where(e => (e.StartsWith("itemdata/", StringComparison.Ordinal) || e.StartsWith("item/", StringComparison.Ordinal)) && e.EndsWith(".xml", StringComparison.Ordinal)))
        {
            XDocument x;
            try { x = PackXml.Parse(packs.Read("Xml", entry)); } catch (System.Xml.XmlException) { continue; }
            var rows = entry.StartsWith("item/", StringComparison.Ordinal) ? new[] { x.Root } : x.Root?.Elements("item") ?? Enumerable.Empty<XElement>();
            foreach (var e in rows)
                if ((string)e?.Descendants("effect").FirstOrDefault()?.Attribute("characterIdle") is { Length: > 0 } fx)
                    idle[fx] = idle.GetValueOrDefault(fx) + 1;
        }
        int items = idle.Values.Sum(), xmls = 0, missing = 0, nif = 0;
        var onGround = new List<string>();
        foreach (var (xml, n) in idle)
        {
            if (table.Get(xml) is not { } parts) { missing++; continue; }
            xmls++;
            foreach (var p in parts.Where(p => p.TypeId == EffectSkipTable.TypeNif))
            {
                nif++;
                if (p.OnGround) onGround.Add($"{xml} ({n} items) type {p.AttachKind} node {p.ParentNode ?? "-"} {p.FilePath}");
            }
        }
        TestContext.WriteLine($"{DataSets.Var}: items with a characterIdle effect {items}, effect xmls {idle.Count} ({xmls} read, {missing} not found); nif parts {nif}, on the ground {onGround.Count}");
        foreach (var o in onGround.Take(40)) TestContext.WriteLine("  on the ground: " + o);
        Assert.That(xmls, Is.GreaterThan(0), "item idle effect xmls read");
        Assert.That(onGround, Is.Empty);
    }
}

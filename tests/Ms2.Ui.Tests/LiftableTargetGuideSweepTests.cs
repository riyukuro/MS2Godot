using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Quest;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The target guides (model "MS2LiftableTargetGuide" = 0x14e880f6) of every field of MS2_DATA (KMS2_DEV or KMS2) and MS2_GMS2_DATA
/// (GMS2), against the client: WorldService's field load (worldservice_1.cpp:6805-6818) makes a CLiftableTargetGuide for each such
/// entity into the id map m_570; CLiftableTargetGuide::vfunc_1 (@0x1414489c0, liftabletarget.cpp:169-180) needs Position, Rotation,
/// liftableTarget and the string property 0x86adffcf ("effectXml"), and FUN_141bd3920 marks them with the effect that string names
/// under the boxes' item_move rule (FUN_1414483e0).
/// </summary>
[NonParallelizable]
[DataFixture]
public class LiftableTargetGuideSweepTests
{
    /// <summary>Every guide of every field is attached with its own effect xml, in the map's order; the effect xml is in the Xml pack.</summary>
    [Test, GameData]
    public void EveryTargetGuideOfEveryFieldIsAttachedWithItsOwnEffect()
    {
        using var packs = new PackSet(DataSets.Dir());
        var flats = new FlatLibrary(packs);
        var effects = new EffectTable(packs);
        int fields = 0, withGuides = 0, guides = 0, dropped = 0, boxes = 0, noEffectFile = 0, both = 0;
        var problems = new List<string>();
        var effectNames = new SortedDictionary<string, int>();
        foreach (var entry in packs.List(XBlock.Archive).Where(e => e.StartsWith("xblock/") && e.EndsWith(".xblock")))
        {
            XBlock xb;
            try { xb = XBlock.Parse(packs.Read(XBlock.Archive, entry)); } catch (Exception) { continue; }
            var list = xb.Entities.Select(en => new FieldEntity { Raw = en, Flat = flats.Get(en.ModelName) }).Where(fe => fe.Flat != null).ToList();
            fields++;
            // AttachField puts an entity of both models with the guides only: that holds while no entity is both (the client's
            // two tag lists would hold it twice)
            both += list.Count(e => e.HasMixin("MS2LiftableTargetGuide") && e.HasMixin("MS2LiftableTargetBox"));

            // the independent derivation: the client's own conditions, in the load order, then ATL's stable id order
            var want = new List<(int Id, FieldEntity E)>();
            foreach (var e in list.Where(e => e.HasMixin("MS2LiftableTargetGuide")))
            {
                if (!e.Has("Position") || !e.Has("Rotation") || !e.Has("liftableTarget") || !e.Has("effectXml")) { dropped++; continue; }
                int id = (int)e.Number("liftableTarget"), at = 0;
                while (at < want.Count && want[at].Id < id) at++;
                want.Insert(at, (id, e));
            }

            var t = new LiftableTargetBoxes();
            boxes += t.AttachField(list);
            if (want.Count > 0) withGuides++;
            guides += want.Count;
            if (t.Guides.Count != want.Count || !t.Guides.Select(g => g.Entity).SequenceEqual(want.Select(w => w.E)))
                problems.Add($"{entry}: {t.Guides.Count} guides, the client {want.Count}, or another order");
            foreach (var g in t.Guides)
            {
                var name = g.Entity.Get("effectXml");
                if (!g.Guide || g.Effect != name) problems.Add($"{entry} {g.Entity.Raw.Id}: effect \"{g.Effect}\", the entity's \"{name}\"");
                effectNames[name] = effectNames.GetValueOrDefault(name) + 1;
                if (effects.Get(name).Count == 0) { noEffectFile++; problems.Add($"{entry} {g.Entity.Raw.Id}: effect \"{name}\" is not in the Xml pack"); }
            }
            foreach (var b in t.All) if (b.Guide || b.Effect != LiftableTargetBoxes.MarkerEffect) problems.Add($"{entry} box {b.Entity.Raw.Id}: not the box effect");
        }
        TestContext.Progress.WriteLine($"{DataSets.Var}: {fields} fields, {withGuides} with target guides, {guides} guides kept, {dropped} dropped for a missing property, " +
            $"{boxes} boxes; effects {string.Join(" ", effectNames.Select(k => $"{k.Key}={k.Value}"))}; {noEffectFile} effects not in the pack; {problems.Count} differences");
        Assert.That(guides, Is.GreaterThan(0));
        Assert.That(both, Is.Zero, "entities that are both a target box and a target guide");
        Assert.That(problems, Is.Empty, string.Join("\n", problems.Take(60)));
    }

    /// <summary>Every quest with an item_move condition that names one target id: a box or guide of some field carries that id, and the
    /// guide's mark follows the same rule as the box's (the craft's item, the quest in progress and not complete).</summary>
    [Test, GameData]
    public void EveryItemMoveQuestsTargetIsAMarkedBoxOrGuideOfSomeField()
    {
        using var packs = new PackSet(DataSets.Dir());
        var region = QuestLiftableTargetTests.Region(packs);
        var flats = new FlatLibrary(packs);
        var ids = new Dictionary<int, (int Boxes, int Guides)>();
        var fieldsOf = new Dictionary<int, SortedSet<string>>();
        foreach (var entry in packs.List(XBlock.Archive).Where(e => e.StartsWith("xblock/") && e.EndsWith(".xblock")))
        {
            XBlock xb;
            try { xb = XBlock.Parse(packs.Read(XBlock.Archive, entry)); } catch (Exception) { continue; }
            var t = new LiftableTargetBoxes();
            t.AttachField(xb.Entities.Select(en => new FieldEntity { Raw = en, Flat = flats.Get(en.ModelName) }).Where(fe => fe.Flat != null).ToList());
            foreach (var b in t.All) { ids[b.Id] = (ids.GetValueOrDefault(b.Id).Boxes + 1, ids.GetValueOrDefault(b.Id).Guides); if (!fieldsOf.TryGetValue(b.Id, out var fs)) fieldsOf[b.Id] = fs = new(); fs.Add(entry); }
            foreach (var g in t.Guides) { ids[g.Id] = (ids.GetValueOrDefault(g.Id).Boxes, ids.GetValueOrDefault(g.Id).Guides + 1); if (!fieldsOf.TryGetValue(g.Id, out var fs)) fieldsOf[g.Id] = fs = new(); fs.Add(entry); }
        }
        var table = QuestTable.Load(packs, new[] { "en" }, region, _ => true);
        int quests = 0, single = 0, onGuide = 0, onBox = 0, none = 0;
        var problems = new List<string>();
        foreach (var d in table.Quests.OrderBy(q => q.Id))
        {
            var items = d.Conditions.Where(c => c.Type == LiftableTargetBoxes.ItemMoveCondition).ToList();
            if (items.Count == 0) continue;
            quests++;
            foreach (var c in items)
            {
                if (c.Target.IdCount != 1) continue;
                single++;
                var hit = ids.Where(k => c.Target.Matches(k.Key)).Select(k => k.Value).ToList();
                if (hit.Sum(h => h.Guides) > 0) onGuide++;
                if (hit.Sum(h => h.Boxes) > 0) onBox++;
                if (hit.Count == 0) none++;

                // the mark: on exactly while this quest is in progress and incomplete with the craft's item
                var rec = new Ms2.Net.Packets.QuestRecord { Id = d.Id, State = 1, Progress = new long[d.Conditions.Count] };
                foreach (var k in ids.Keys.Where(k => c.Target.Matches(k)))
                {
                    var any = LiftableTargetBoxes.QuestWants(k, 30000856, new[] { rec }, _ => d);
                    var want = c.Code.Matches(30000856u) && !QuestRules.IsComplete(d, 1, rec.Progress);
                    if (any != want) problems.Add($"quest {d.Id} target {k}: marked {any}, the client {want}");
                }
            }
        }
        TestContext.Progress.WriteLine($"{DataSets.Var}: {quests} quests with item_move, {single} conditions with one target id: {onBox} on a box id, {onGuide} on a guide id, {none} on neither; {problems.Count} differences");
        foreach (var id in new[] { 20002276, 50100510 })
        {
            var d = table.Quests.FirstOrDefault(q => q.Id == id);
            if (d == null) continue;
            var c = d.Conditions.FirstOrDefault(c => c.Type == LiftableTargetBoxes.ItemMoveCondition);
            Assert.That(c, Is.Not.Null, $"quest {id}: no item_move condition");
            var hit = ids.Where(k => c.Target.Matches(k.Key)).ToList();
            TestContext.Progress.WriteLine($"{DataSets.Var}: quest {id} target {c.Target}: {string.Join(" ", hit.Select(h => $"id {h.Key} boxes {h.Value.Boxes} guides {h.Value.Guides} in {string.Join(",", fieldsOf[h.Key])}"))}");
            Assert.That(hit, Is.Not.Empty, $"quest {id}: no box or guide of any field has its target");
        }
        Assert.That(problems, Is.Empty, string.Join("\n", problems.Take(60)));
    }
}

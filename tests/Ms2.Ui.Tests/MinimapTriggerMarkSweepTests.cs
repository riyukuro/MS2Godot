using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// Every trigger object of every field of the data of MS2_DATA (KMS2_DEV) and MS2_GMS2_DATA (GMS2) against the client's
/// BuildTriggers (uiminimapentity.cpp:2851-2878): the world's MS2TriggerMesh (0x74b363a7) and MS2TriggerActor (0x4714f9ea)
/// objects go through AddTrigger (:2818-2843), which marks the ones with a non-empty icon property (0x6814a50e); each mark is
/// the entity "triggerobject" on layer "triggerobject" with the icon as its state, no label and the entity's IsVisible.
/// </summary>
[NonParallelizable]
[DataFixture]
public class MinimapTriggerMarkSweepTests
{
    [Test, GameData]
    public void EveryTriggerMeshAndActorWithAnIconHasItsMark()
    {
        using var packs = new PackSet(DataSets.Dir());
        var flats = new FlatLibrary(packs);
        int fields = 0, objects = 0, withIcon = 0, otherKinds = 0;
        var problems = new List<string>();
        var icons = new SortedDictionary<string, int>();
        foreach (var entry in packs.List(XBlock.Archive).Where(e => e.StartsWith("xblock/") && e.EndsWith(".xblock")))
        {
            XBlock xb;
            try { xb = XBlock.Parse(packs.Read(XBlock.Archive, entry)); } catch (Exception) { continue; }
            var ents = xb.Entities.Select(en => new FieldEntity { Raw = en, Flat = flats.Get(en.ModelName) }).ToList();
            fields++;
            var marks = MinimapIcons.TriggerMarks(ents);
            var want = new List<FieldEntity>();
            foreach (var model in new[] { "MS2TriggerMesh", "MS2TriggerActor" })
                want.AddRange(ents.Where(e => e.HasMixin(model)));
            objects += want.Count;
            var iconed = want.Where(e => !string.IsNullOrEmpty(e.Get("MinimapIconFrame"))).ToList();
            withIcon += iconed.Count;
            // a trigger of any other kind (box, camera, sound...) with an icon is not one of BuildTriggers' two lists
            otherKinds += ents.Count(e => !want.Contains(e) && e.HasMixin("MS2TriggerBox") && !string.IsNullOrEmpty(e.Get("MinimapIconFrame")));
            if (marks.Count != iconed.Count) { problems.Add($"{entry}: {marks.Count} marks for {iconed.Count} iconed trigger objects"); continue; }
            for (int i = 0; i < iconed.Count; i++)
            {
                var e = iconed[i];
                var m = marks[i];
                var icon = e.Get("MinimapIconFrame");
                icons[icon] = icons.GetValueOrDefault(icon) + 1;
                var expect = new MinimapIcons.Entity("triggerobject", icon, "triggerobject", null, e.Bool("IsVisible"), false);
                if (m.Id != (int)e.Number("TriggerObjectID") || m.Entity != expect || m.Position != e.Position)
                    problems.Add($"{entry}: mark {i} is {m.Id} {m.Entity}, the client's is {(int)e.Number("TriggerObjectID")} {expect}");
            }
        }
        TestContext.Progress.WriteLine($"{DataSets.Var}: {fields} fields, {objects} trigger meshes and actors, {withIcon} with an icon property ({string.Join(" ", icons.Select(k => k.Key + "=" + k.Value))}), {otherKinds} box triggers with one (not marked); {problems.Count} differences");
        Assert.That(withIcon, Is.GreaterThan(0));
        Assert.That(problems, Is.Empty, string.Join("\n", problems.Take(60)));
    }
}

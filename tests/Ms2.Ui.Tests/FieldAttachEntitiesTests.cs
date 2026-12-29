using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The entities the live session keeps of a built map (<see cref="FieldAttachEntities"/>): every attach step finds in
/// them what it finds in the full map, in the same order, and FindEntityByName finds every named entity's place.</summary>
[DataFixture]
public class FieldAttachEntitiesTests
{
    // Tria, Ellinia, Lith Harbor, a plot town, Perion, Kerning City, and maps with things to carry
    static readonly string[] Fields = { "02000001_", "02000023_", "02000062_", "02000064_", "02000100_", "02000076_", "02000314_", "02000051_", "02020041_" };

    [GameData]
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    public void EveryAttachStepFindsTheSameInTheKeptEntities(string variable)
    {
        var packs = TestData.Packs(DataSets.Dir());
        var table = InteractObjectTable.Shared(packs);
        // the named towns, and every 40th map of the data
        var all = packs.List(XBlock.Archive).Where(e => e.StartsWith("xblock/") && e.EndsWith(".xblock"))
            .Select(e => e["xblock/".Length..^".xblock".Length]).OrderBy(e => e, System.StringComparer.Ordinal).ToList();
        var maps = all.Where((_, i) => i % 40 == 0).Union(all.Where(m => Fields.Any(m.StartsWith))).Union(all.Where(WithTargetBoxes).Take(3)).ToList();

        // few maps have the lift target boxes: the first three
        bool WithTargetBoxes(string field) =>
            System.Text.Encoding.UTF8.GetString(packs.Read(XBlock.Archive, $"xblock/{field}.xblock")).Contains("\"MS2LiftableTargetBox\"");
        var found = new int[9];
        int keptCount = 0, fullCount = 0;
        Parallel.ForEach(maps, new ParallelOptions { MaxDegreeOfParallelism = 4 }, () => new FlatLibrary(packs), (field, _, flats) =>
        {
            var full = FieldMap.Load(packs, flats, field).Entities;
            var attach = new FieldAttachEntities(full);
            var kept = attach.Entities;
            var a = Results(full, table);
            var b = Results(kept, table);
            for (int i = 0; i < a.Length; i++) Assert.That(b[i], Is.EqualTo(a[i]), $"{field}: step {i}");
            var first = new Dictionary<string, FieldEntity>();
            foreach (var e in full)
                if (!string.IsNullOrEmpty(e.Name)) first.TryAdd(e.Name, e);
            foreach (var (name, e) in first)
                if (!attach.FindByName(name, out var at) || at != e.Position) Assert.Fail($"{field}: {name}");
            lock (found)
            {
                for (int i = 0; i < a.Length; i++) found[i] += a[i].Count;
                keptCount += kept.Count; fullCount += full.Count;
            }
            return flats;
        }, _ => { });
        TestContext.Out.WriteLine($"{maps.Count} maps: {keptCount} of {fullCount} entities kept; per step {string.Join(" ", found)}");
        for (int i = 0; i < found.Length; i++) Assert.That(found[i], Is.GreaterThan(0), $"step {i} is in no map of the test");
        Assert.That(keptCount, Is.LessThan(fullCount / 5));
    }

    /// <summary>What each attach step takes of <paramref name="list"/>, in its own order.</summary>
    static List<object>[] Results(IReadOnlyList<FieldEntity> list, InteractObjectTable table)
    {
        var portals = new LivePortals(2000001, null, null, null);
        portals.Attach(list);
        foreach (int id in list.Where(e => e.HasMixin("Portal")).Select(e => (int)e.Number("PortalID")))
            portals.Apply(new FieldPortalMessage { Mode = 0, Id = id, Visible = true, Enabled = true });
        var breakables = new BreakableObjects();
        breakables.AttachField(list);
        var lifts = new LiftableObjects();
        var lifted = new List<object>();
        lifts.FieldLiftAdded += l => lifted.Add(l.Entity);
        lifts.AttachField(list);
        var vibrates = new FieldVibrates();
        vibrates.AttachField(list, 0);
        var boxes = new LiftableTargetBoxes();
        boxes.AttachField(list);
        var taxi = new TaxiStationAction();
        taxi.Attach(list);
        return new[]
        {
            portals.All.Select(p => (object)p.Entity).ToList(),
            LiveInteractObjects.Registered(list, table).Select(r => (object)(r.Entity, r.Row, r.Name)).ToList(),
            breakables.Sorted.Select(m => (object)m.Entity).ToList(),
            lifted,
            vibrates.Sorted.Select(v => (object)v.Entity).ToList(),
            boxes.All.Concat(boxes.Guides).Select(x => (object)x.Entity).ToList(),
            taxi.StationRotations.Select(r => (object)r).ToList(),
            // the telescopes and the banners are read inside the session: the same tests as there
            list.Where(e => e.HasMixin(LiveInteractObjects.TelescopeModel)).Cast<object>().ToList(),
            list.Where(e => e.HasMixin(MouseInteract.UgcBannerMixin)).Cast<object>().ToList(),
        };
    }

    [Test]
    public void NoEntitiesAndNoNameFindNothing()
    {
        var none = new FieldAttachEntities(null);
        Assert.That(none.Entities, Is.Empty);
        Assert.That(none.FindByName("tree", out _), Is.False);
        var one = new FieldAttachEntities(new[] { new FieldEntity { Raw = new XEntity { Id = "a", ModelName = "MS2MapProp" }, Flat = new FlatModel { Name = "MS2MapProp" } } });
        Assert.That(one.FindByName(null, out _) || one.FindByName("", out _), Is.False);
    }
}

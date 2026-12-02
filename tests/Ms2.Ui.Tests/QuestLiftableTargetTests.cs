using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Quest;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The quest navigator's liftable target: WorldService::FindNearestLiftableObject (@0x141bd51a0, worldservice_1.cpp:7505-7537)
/// over the field's lifts, and every quest of the data sets whose navigation names a liftable.
/// </summary>
[DataFixture]
public class QuestLiftableTargetTests
{
    static LiftableObjects.Lift Lift(LiftableObjects l, string name, int itemId, double x, double y, double z = 0)
    {
        var lift = l.AddFieldLift(name, 1);
        lift.ItemId = itemId;
        lift.Position = new Vec3(x, y, z);
        return lift;
    }

    [Test]
    public void TheNearestLiftOfTheIdSetIsFoundByItsPlanarDistanceAndAHeldOrWrongItemIsSkipped()
    {
        // iterates the lifts, skips a nonzero GetState(), matches the item id (FUN_141447cc0), GetPlanarDistance (@0x140966ea0)
        var l = new LiftableObjects();
        Lift(l, "far", 7, 900, 0);
        var near = Lift(l, "near", 7, 0, 300, 5000);          // 3000 up does not count: the distance is the xy plane's
        Lift(l, "other", 8, 10, 10);
        var held = Lift(l, "held", 7, 1, 1);
        held.SetState(1);
        var hit = l.FindNearest(new HashSet<int> { 7 }, 0, 0);
        Assert.That(hit, Is.Not.Null);
        Assert.That((hit.Value.X, hit.Value.Y, hit.Value.Z, hit.Value.Dist), Is.EqualTo((0.0, 300.0, 5000.0, 300f)));
        Assert.That(l.FindNearest(new HashSet<int> { 9 }, 0, 0), Is.Null);
        Assert.That(l.FindNearest(new HashSet<int>(), 0, 0), Is.Null);
        near.SetState(2);
        Assert.That(l.FindNearest(new HashSet<int> { 7 }, 0, 0)?.Dist, Is.EqualTo(900f), "a lift in use is skipped");
    }

    [Test]
    [GameData]
    public void EveryLiftOfTheFieldIsAnnouncedWhenItIsAttached()
    {
        var d = DataSets.Dir();
        var packs = new PackSet(d);
        var map = FieldMap.Load(packs, new FlatLibrary(packs), "02000041_bf");
        var l = new LiftableObjects();
        var seen = new List<(string, int)>();
        l.FieldLiftAdded = x => seen.Add((x.Name, x.ItemId));
        int n = l.AttachField(map.Entities);
        Assert.That(n, Is.GreaterThan(0));
        Assert.That(seen, Has.Count.EqualTo(n));
        // SetAt replaces a lift of the same name, so the field's lifts are the distinct announced names
        Assert.That(seen.Select(x => x.Item1).Distinct(), Is.EquivalentTo(l.All.Select(x => x.Name)));
        Assert.That(seen.All(x => x.Item2 != 0), Is.True);
        Assert.That(l.All.Count, Is.EqualTo(l.Count));
    }

    internal sealed class State : IQuestState
    {
        public readonly List<QuestRecord> List = new();
        public IReadOnlyList<QuestRecord> Records => List;
        public QuestRecord Get(int id) => List.Find(r => r.Id == id);
        public bool CanStart(int questId) => false;
        public int PlayerLevel => 1;
        public long CharacterId => 0;
        public bool NpcFieldOpen(int npcId, int fieldId) => false;
    }

    /// <summary>The quests whose trace table names a liftable, identical on both data sets.</summary>
    internal static readonly int[] LiftableQuests = { 20002288, 50100510, 60100045, 91000070, 93000061, 93000062, 93000063 };

    /// <summary>One liftable target: the quest, the field its trace table points at, the lift item, that field's map and the
    /// quest's record in a quest state of its own.</summary>
    internal sealed record Target(int QuestId, int FieldId, int Item, FieldMap Map, QuestRecord Record, State State);

    /// <summary>Every (quest, field, lift item) of the data set whose trace table names a liftable.</summary>
    internal static IEnumerable<Target> Targets(PackSet packs, QuestTable table, FieldMeta meta)
    {
        var flats = new FlatLibrary(packs);
        foreach (var q in table.Quests)
        {
            if (!q.UseNavi) continue;
            // each liftable id of the quest with the fields the trace table gives it: a navi row's own map, else the meta's fields
            var ids = new SortedDictionary<int, List<int>>();
            void Add(int item, IEnumerable<int> fields)
            {
                if (!ids.TryGetValue(item, out var l)) ids[item] = l = new List<int>();
                foreach (int f in fields) if (!l.Contains(f)) l.Add(f);
            }
            var metaFields = (int item) => meta.LiftableFields.TryGetValue(item, out var f) ? f : new List<int>();
            foreach (var kv in q.Navigation)
                foreach (var n in kv.Value)
                    if (n.Kind == 2)
                        foreach (uint id in n.Ids) Add((int)id, n.Maps.Length != 0 ? n.Maps.Select(m => (int)m) : metaFields((int)id));
            for (int c = 0; c < q.Conditions.Count; c++)
                if (!q.Navigation.ContainsKey(c) && QuestNavigationMap.ClassifyCondition(q.Conditions[c].Type) == 2)
                    foreach (long id in q.Conditions[c].Code.Ids) Add((int)id, metaFields((int)id));
            if (ids.Count == 0) continue;
            foreach (var (item, fields) in ids)
            foreach (int field in fields)
            {
                string xb = FieldData.XBlockOf(packs, field);
                if (xb == null) continue;
                var state = new State();
                var rec = new QuestRecord(q.Id, 1, 0, 0, 1, false, false, new long[q.Conditions.Count]);
                state.List.Add(rec);
                yield return new Target(q.Id, field, item, FieldMap.Load(packs, flats, xb), rec, state);
            }
        }
    }

    /// <summary>A navigator of <paramref name="t"/>'s quest in its field over <paramref name="lifts"/>, the player 100 units
    /// off <paramref name="at"/>.</summary>
    internal static QuestNavigator Navigator(QuestTable table, QuestNavigationMap map, Target t, LiftableObjects lifts, Vec3 at)
    {
        var nav = new QuestNavigator(table, t.State)
        {
            Map = map,
            FieldId = () => t.FieldId,
            PlayerPosition = () => (at.X + 100, at.Y, at.Z),
            CanShowBeam = () => true,
            NearestLiftable = set => lifts.FindNearest(set, at.X + 100, at.Y),
        };
        nav.OnQuestAccepted(t.Record);
        nav.OnCompleteMyPc();
        nav.Frame();
        return nav;
    }

    /// <summary>The quest locale of the data read (not the fixture's name: a run may point both sets at one version).</summary>
    internal static string Region(PackSet packs) => UiDataRows.IsKr(packs) ? "KR" : "NA";

    /// <summary>
    /// The whole list: every quest whose trace table names a liftable. In each of the fields it points at, the field's own
    /// MS2Liftable entities carry the item id, and a navigator over them (the player 100 units off the lift) traces the quest
    /// to that lift. The marker side of the same list: QuestNavigationTests.EveryLiftableQuestMarksItsLift.
    /// </summary>
    [Test, GameData]
    public void EveryQuestWithALiftableNaviTargetTracesToTheFieldsLift()
    {
        using var packs = new PackSet(DataSets.Dir());
        var table = QuestTable.Load(packs, new[] { "en" }, Region(packs), _ => true);
        var meta = FieldMeta.Load(packs);
        var map = new QuestNavigationMap(table, meta, QuestMapGraph.From(meta));
        var listed = new List<string>();
        foreach (var t in Targets(packs, table, meta))
        {
            var lifts = new LiftableObjects();
            lifts.AttachField(t.Map.Entities);
            var mine = lifts.All.Where(x => x.ItemId == t.Item).ToList();
            Assert.That(mine, Is.Not.Empty, $"quest {t.QuestId}: the field {t.FieldId} has no lift of item {t.Item}");
            var at = mine[0].Position;
            var nav = Navigator(table, map, t, lifts, at);
            Assert.That(nav.Context.LiftableIds, Does.Contain(t.Item), $"quest {t.QuestId} field {t.FieldId}");
            Assert.That((nav.Result.QuestId, nav.Result.Kind), Is.EqualTo((t.QuestId, TraceKind.Liftable)), $"quest {t.QuestId} field {t.FieldId}");
            var want = lifts.FindNearest(new HashSet<int> { t.Item }, at.X + 100, at.Y).Value;
            Assert.That((nav.Result.X, nav.Result.Y, nav.Result.Z), Is.EqualTo((want.X, want.Y, want.Z)));
            listed.Add($"{t.QuestId}:{t.FieldId}:{t.Item}");
        }
        TestContext.WriteLine($"{DataSets.Name}: {listed.Count} quest/field liftable targets: {string.Join(" ", listed)}");
        Assert.That(listed, Does.Contain("60100045:2000084:30000119"));
        Assert.That(listed.Select(x => int.Parse(x.Split(':')[0])).Distinct().OrderBy(x => x), Is.EqualTo(LiftableQuests));
    }

    [Test]
    public void TheNearestInteractObjectIsFoundByItsPlanarDistance()
    {
        // FindNearestInteractObject (worldservice_1.cpp:7487): GetPlanarDistance, so height does not count
        var props = new Dictionary<string, (int RowId, Vec3 Position)>
        {
            ["low"] = (5, new Vec3(0, 500, 0)),
            ["high"] = (5, new Vec3(0, 300, 5000)),
            ["other"] = (6, new Vec3(1, 1, 0)),
        };
        var hit = Ms2.Ui.Hud.QuestNavigationFinders.NearestInteract(props, new HashSet<int> { 5 }, 0, 0);
        Assert.That(hit, Is.Not.Null);
        Assert.That((hit.Value.X, hit.Value.Y, hit.Value.Z, hit.Value.Dist), Is.EqualTo((0.0, 300.0, 5000.0, 300f)));
        Assert.That(Ms2.Ui.Hud.QuestNavigationFinders.NearestInteract(props, new HashSet<int> { 9 }, 0, 0), Is.Null);
        Assert.That(Ms2.Ui.Hud.QuestNavigationFinders.NearestInteract(props, new HashSet<int>(), 0, 0), Is.Null);
    }
}

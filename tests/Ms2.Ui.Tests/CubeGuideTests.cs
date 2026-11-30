using System.Numerics;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The placement guide of a carried liftable (Unk_PCCubeCraft m_spGuide, a CNifCubeGuide: CreateGuide cubecraft_2.cpp:419-464,
/// SetGuideVisible :658-665, Update :1527-1640, FUN_1410aa6f0 :868-940, the slide's Unk_EaseOut fishingmanager.cpp:312-320;
/// GitHub issue #70): its asset, when it is drawn, the cell it takes, the slide to a new cell, and the three assets in the data.
/// </summary>
public class CubeGuideTests
{
    sealed class Cells : ICubeCells
    {
        public readonly HashSet<int> Keys = new();
        public bool HasCubeAtKey(int key) => Keys.Contains(key);
    }

    sealed class Owner : ICubeCraftOwner
    {
        public bool IsLocal { get; set; } = true;
        public Vector3 Point { get; set; }
        public float RotZ { get; set; }
        public float TargetYaw { get; set; }
        public int StateId { get; set; } = 1;
        public Cells Cells = new();
        public ICubeCells Cubes => Cells;
    }

    static CubeCraftState Carry(Owner o, int craftMode = 2)
    {
        var c = new CubeCraftState { Owner = o };
        c.NewPc();
        c.ModelAttached();
        c.Set(2, craftMode, new CubeItemInfo { ItemId = 50100001 }, dead: false);
        return c;
    }

    [TestCase(0, true, "cubeMarkEnable")]
    [TestCase(0, false, "cubeMarkDisable")]
    [TestCase(2, true, "cubeMarkEnable")]
    [TestCase(2, false, "cubeMarkDisable")]
    [TestCase(1, true, "cubeMarkEmpty")]
    [TestCase(1, false, "cubeMarkEmpty")]
    [TestCase(3, true, null)]
    public void TheAssetFollowsTheCraftModeAndTheCheck(int craftMode, bool check, string key)
    {
        Assert.That(CubeGuide.AssetKey(craftMode, check), Is.EqualTo(key));
    }

    [Test]
    public void ACarriedLiftIsDrawnAndNothingElseIs()
    {
        var o = new Owner { Point = new Vector3(10f, 10f, 160f), RotZ = 90f, TargetYaw = 95f };
        var lift = Carry(o);
        Assert.That(CubeGuide.Draws(lift.Active(dead: false)), Is.True);
        Assert.That(CubeGuide.Draws(lift.Active(dead: true)), Is.False, "a dead pc has no craft");
        Assert.That(CubeGuide.Draws(null), Is.False);
        Assert.That(CubeGuide.Draws(Carry(new Owner { IsLocal = false }).Active(false)), Is.False, "another pc's craft has no guide");
        Assert.That(CubeGuide.Draws(Carry(o, craftMode: 0).Active(false)), Is.False, "craft mode 0 has no lift");
        Assert.That(CubeGuide.Draws(Carry(o, craftMode: 3).Active(false)), Is.False, "craft mode 3 has no guide");
    }

    [Test]
    public void TheGuideIsHiddenInStateSixteenAndShownAgainOnLeavingIt()
    {
        var o = new Owner { Point = new Vector3(10f, 10f, 160f), RotZ = 90f, TargetYaw = 95f };
        var c = Carry(o);
        c.Update();
        Assert.That(CubeGuide.Draws(c.Current), Is.True);
        o.StateId = 0x10;
        c.Update();
        Assert.That(CubeGuide.Draws(c.Current), Is.False, "state 0x10 hides it");
        c.Update();
        Assert.That(CubeGuide.Draws(c.Current), Is.False, "and keeps it hidden");
        o.StateId = 1;
        c.Update();
        Assert.That(CubeGuide.Draws(c.Current), Is.True, "any other state shows it again");
    }

    [Test]
    public void ACellChangeShowsAHiddenGuide()
    {
        var o = new Owner { Point = new Vector3(10f, 10f, 160f), RotZ = 90f, TargetYaw = 95f };
        var c = Carry(o);
        c.Update();                                   // the first Update takes the free cell of the column (one down)
        c.Current.SetGuideVisible(false);
        c.Update();
        Assert.That(CubeGuide.Draws(c.Current), Is.False, "the same cell leaves it hidden");
        o.Point = new Vector3(400f, 10f, 160f);
        c.Update();
        Assert.That(c.Current.Cell, Is.EqualTo(new Vector3(600f, 0f, 0f)));
        Assert.That(CubeGuide.Draws(c.Current), Is.True);
    }

    [Test]
    public void TheCellIsTheOneInFrontAndTheFirstFreeOneOfItsColumn()
    {
        var o = new Owner { Point = new Vector3(10f, 10f, 160f), RotZ = 90f, TargetYaw = 95f };
        var c = Carry(o);
        Assert.That(c.Current.Cell, Is.EqualTo(new Vector3(150f, 0f, 150f)), "the start takes the cell in front");
        c.Update();
        Assert.That(c.Current.Cell, Is.EqualTo(new Vector3(150f, 0f, 0f)), "Update tries the cell one down first (FUN_1410aeec0)");
        o.Cells.Keys.Add(CubeCell.Key(1, 0, 0));
        o.Point = new Vector3(10f, 11f, 160f);
        c.Update();
        Assert.That(c.Current.Cell, Is.EqualTo(new Vector3(150f, 0f, 150f)), "a cube there: the cell itself");
        o.Cells.Keys.Add(CubeCell.Key(1, 0, 1));
        o.Point = new Vector3(10f, 12f, 160f);
        c.Update();
        Assert.That(c.Current.Cell, Is.EqualTo(new Vector3(150f, 0f, 300f)), "and another: the cell above");
    }

    [TestCase(-1f, 0f)]
    [TestCase(0f, 0f)]
    [TestCase(0.5f, 0.8660254f)]
    [TestCase(1f, 1f)]
    [TestCase(2f, 1f)]
    public void TheEaseOutIsASquareRootArc(float t, float v)
    {
        Assert.That(CubeGuide.EaseOut(t), Is.EqualTo(v).Within(1e-6f));
    }

    [Test]
    public void TheSlideTakes200MsAlongTheStraightLine()
    {
        var from = new Vector3(0f, 0f, 0f);
        var to = new Vector3(150f, 0f, 150f);
        Assert.That(CubeGuide.Slide(from, to, 0f), Is.EqualTo(from));
        var mid = CubeGuide.Slide(from, to, 100f);
        Assert.That(mid.X, Is.EqualTo(150f * 0.8660254f).Within(1e-3f));
        Assert.That(mid.Z, Is.EqualTo(mid.X).Within(1e-3f));
        Assert.That(mid.Y, Is.EqualTo(0f));
        Assert.That(CubeGuide.Slide(from, to, CubeGuide.SlideMs), Is.EqualTo(to));
        Assert.That(CubeGuide.Slide(from, to, 5000f), Is.EqualTo(to));
        Assert.That(CubeGuide.Slide(to, to, 10f), Is.EqualTo(to), "no move, no division by zero");
    }

    [TestCase("./Data/Resource/Model/Effect/UGC_Test/Eff_Add_Cube_Mark_Enable.nif", "ugc_test/eff_add_cube_mark_enable.nif")]
    [TestCase(".\\Data\\Resource\\Model\\Effect\\UGC_Test\\Eff_Add_Cube_Mark_Empty.nif", "ugc_test/eff_add_cube_mark_empty.nif")]
    [TestCase("./Data/Resource/Model/Item/x.nif", null)]
    [TestCase("", null)]
    public void TheEntryIsTheAssetPathInsideTheEffectPack(string path, string entry)
    {
        Assert.That(CubeGuide.EffectEntry(path), Is.EqualTo(entry));
    }

    /// <summary>The whole list of guide assets: each commonResource key names an effect nif that is in the pack, and the
    /// build mark (the lift's) loads with a drawn mesh.</summary>
    [TestCase("MS2_DATA")]
    [TestCase("MS2_GMS2_DATA")]
    public void EveryGuideAssetIsInTheDataAndTheBuildMarkLoads(string variable)
    {
        var packs = TestData.Packs(RcGap.Data(variable));
        var tables = GameTables.Shared(packs, "en");
        foreach (var key in new[] { CubeGuide.EnableKey, CubeGuide.DisableKey, CubeGuide.EmptyKey })
        {
            string entry = CubeGuide.EffectEntry(tables.CommonResource(key));
            Assert.That(entry, Is.Not.Null, key);
            Assert.That(packs.Exists(CubeGuide.Archive, entry), Is.True, $"{key}: {entry}");
            TestContext.Out.WriteLine($"{variable} {key}: {entry}");
        }
        var nx = CoupleEmotionTableTests.NifXmlPath();
        if (nx == null) Assert.Ignore("MS2_NIFXML is not set and external/nifxml is not checked out");
        var spec = new Ms2.Formats.Nif.NifSpec(nx);
        string enable = CubeGuide.EffectEntry(tables.CommonResource(CubeGuide.EnableKey));
        var scene = Ms2.Formats.Model.EffectScene.Load(Ms2.Formats.Nif.NifFile.Load(spec, packs.Read(CubeGuide.Archive, enable)));
        Assert.That(scene.Meshes.Count, Is.GreaterThan(0));
    }

    /// <summary>The whole list of carriable objects: every map's MS2Liftable entities by kind (ItemStackCount). The guide
    /// does not depend on the kind or the item (craft mode 2's asset is the build mark whatever is carried), so each kind's
    /// carry is drawn.</summary>
    [TestCase("MS2_DATA")]
    [TestCase("MS2_GMS2_DATA")]
    public void EveryCarriableKindDrawsTheGuide(string variable)
    {
        var packs = TestData.Packs(RcGap.Data(variable));
        var flats = new FlatLibrary(packs);
        var kinds = new SortedDictionary<int, int>();
        var mapsOf = new SortedDictionary<int, HashSet<string>>();
        int maps = 0, failed = 0, withLifts = 0, lifts = 0;
        foreach (var entry in packs.List(XBlock.Archive).Where(n => n.StartsWith("xblock/") && n.EndsWith(".xblock")).OrderBy(n => n, StringComparer.Ordinal))
        {
            string name = entry["xblock/".Length..^".xblock".Length];
            FieldMap map;
            try { map = FieldMap.Load(packs, flats, name); } catch (Exception) { failed++; continue; }
            maps++;
            int n = 0;
            foreach (var e in map.Entities)
            {
                if (!e.HasMixin(LiftableObjects.Model)) continue;
                int kind = (int)e.Number("ItemStackCount");
                kinds[kind] = kinds.GetValueOrDefault(kind) + 1;
                if (!mapsOf.TryGetValue(kind, out var set)) mapsOf[kind] = set = new HashSet<string>();
                set.Add(name);
                n++;
            }
            lifts += n;
            if (n > 0) withLifts++;
        }
        TestContext.Out.WriteLine($"{variable}: {maps} maps ({failed} unreadable), {withLifts} with lifts, {lifts} MS2Liftable entities, {kinds.Count} kinds: "
            + string.Join(", ", kinds.Select(k => $"{k.Key} x{k.Value} on {mapsOf[k.Key].Count} maps")));
        Assert.That(maps, Is.GreaterThan(0));
        foreach (var kind in kinds.Keys)
        {
            var o = new Owner { Point = new Vector3(10f, 10f, 160f), RotZ = 90f, TargetYaw = 95f };
            var c = new CubeCraftState { Owner = o };
            c.NewPc();
            c.ModelAttached();
            c.Set(2, 2, new CubeItemInfo { ItemId = kind }, dead: false);
            c.Update();
            Assert.That(CubeGuide.Draws(c.Active(false)), Is.True, $"kind {kind}");
            Assert.That(CubeGuide.AssetKey(c.Current.Mode, true), Is.EqualTo(CubeGuide.EnableKey), $"kind {kind}");
        }
    }
}

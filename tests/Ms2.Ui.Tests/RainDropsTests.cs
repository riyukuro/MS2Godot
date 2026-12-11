using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The rain drop system (RainDropSystem and RainDropOnCubeEmitter, raindroponcubeemitter.cpp) that SetSkyObject turns on
/// for the rain sky objects (SetRainEnabled, effectservice.cpp:1898-1910): which weather enables it, where its drops land
/// (the cube column tops around the player) and how often, the shared flipbook and the per-frame work.
/// </summary>
[DataFixture]
public class RainDropsTests
{
    static FieldEntity Cube(double x, double y, double z, bool physX = true, bool salePost = false)
    {
        var flat = new FlatModel { Name = "cube" };
        flat.Mixins.Add("MS2CubeProp");
        if (salePost) flat.Mixins.Add("MS2SalePost");
        var raw = new XEntity { Id = "c", ModelName = flat.Name, Name = "c" };
        raw.Props["Position"] = $"{x}, {y}, {z}";
        raw.Props["GeneratePhysX"] = physX ? "True" : "False";
        return new FieldEntity { Raw = raw, Flat = flat };
    }

    // a flat floor of cubes at z 0 over cells -15..14 on both axes
    static RainCubeHeights Floor()
    {
        var h = new RainCubeHeights();
        for (int x = -15; x < 15; x++)
            for (int y = -15; y < 15; y++)
                h.Add(x, y, 0);
        return h;
    }

    [Test]
    public void OnlyTheRainSkyObjectsTurnTheDropSystemOn()
    {
        // SetSkyObject: SetRainEnabled(nIndex >= 3 && nIndex <= 4), the soft and heavy rain (weatherRainSoft, weatherRainHeavy)
        var on = Enumerable.Range(0, 9).Where(RainDropRule.Enabled).ToArray();
        Assert.That(on, Is.EqualTo(new[] { 3, 4 }));
    }

    [Test, GameData]
    public void TheRainMapEffectsHaveTheRainFallTypes()
    {
        using var packs = new PackSet(RcGap.Data(DataSets.Var));
        var table = new EffectTable(packs);
        int FallType(string id) => table.Get(id)!.Last(p => p.Type == "weather").FallType;
        Assert.That(RainDropRule.Enabled(FallType("BG/weather/Eff_Rain.xml")), Is.True, "Eff_Rain (the Kerning interchange's)");
        Assert.That(RainDropRule.Enabled(FallType("BG/weather/Eff_HeavyRain.xml")), Is.True, "Eff_HeavyRain");
        Assert.That(RainDropRule.Enabled(FallType("BG/weather/Eff_Snow.xml")), Is.False, "Eff_Snow");
        Assert.That(RainDropRule.Enabled(FallType("BG/weather/Eff_HeavySnow.xml")), Is.False, "Eff_HeavySnow");
    }

    [Test]
    public void AColumnTakesTheHighestPhysXCubeThatIsNotASalePost()
    {
        var h = RainCubeHeights.Build(new[]
        {
            Cube(150, 300, 0), Cube(150, 300, 450), Cube(150, 300, 300),   // column (1, 2): cells z 0, 3, 2
            Cube(600, 0, 900, physX: false),                               // no GeneratePhysX: no cube
            Cube(-600, 0, 900, salePost: true),                            // a sale post: no cube
        });
        Assert.That(h.GetHeight(1, 2), Is.EqualTo(3));
        Assert.That(h.GetHeight(4, 0), Is.EqualTo(int.MinValue));
        Assert.That(h.GetHeight(-4, 0), Is.EqualTo(int.MinValue));
        Assert.That(h.Count, Is.EqualTo(1));
    }

    [Test]
    public void ACellKeepsItsFirstCubeSoALaterPhysXCubeThereRaisesNothing()
    {
        // FUN_1410c1330 returns no cube when the cell key is already in the map: the first entity of a cell wins
        var h = RainCubeHeights.Build(new[]
        {
            Cube(150, 300, 450, physX: false), Cube(160, 310, 460),   // cell (1, 2, 3): the first has no GeneratePhysX
            Cube(150, 300, 0),                                         // cell (1, 2, 0): raises the column to 0
            Cube(0, 0, 300), Cube(10, 10, 310, physX: false),          // cell (0, 0, 2): the first raises it
        });
        Assert.That(h.GetHeight(1, 2), Is.EqualTo(0));
        Assert.That(h.GetHeight(0, 0), Is.EqualTo(2));
        Assert.That(h.Count, Is.EqualTo(2));
    }

    [Test]
    public void TheCellTruncatesTowardZeroAndTheKeyKeepsEightBitsAnAxis()
    {
        // FUN_1408a1430: (int)(p / 150.0f), so -149 is cell 0 and -151 cell -1; the height key wraps every 256 cells
        Assert.That(RainCubeHeights.Cell(new Vec3(-149, 149, 299)), Is.EqualTo((0, 0, 1)));
        Assert.That(RainCubeHeights.Cell(new Vec3(-151, -300, -450)), Is.EqualTo((-1, -2, -3)));
        Assert.That(RainCubeHeights.Key(256, 1), Is.EqualTo(RainCubeHeights.Key(0, 1)));
        Assert.That(RainCubeHeights.Key(-1, 0), Is.EqualTo(0xff));
        var h = new RainCubeHeights();
        h.Add(0, 0, 2);
        Assert.That(h.GetHeight(256, 0), Is.EqualTo(2), "the client's index finds the column 256 cells over too");
    }

    [Test]
    public void TheEmitterQueuesTheTwentyByTwentyColumnsAroundThePlayerOnTheirTops()
    {
        var e = new RainDropEmitter(Floor(), new Vec3(75, 75, 200), 0, random: new Random(1));
        Assert.That(e.Columns, Is.EqualTo(400));
        Assert.That(e.Queued, Is.EqualTo(400));
        var seen = new HashSet<(double, double)>();
        while (e.TryEmit(0, out var p))
        {
            Assert.That(p.Z, Is.EqualTo(153), "one cell above the top cube (z 0), 3 up: the top face");
            Assert.That(p.X % 150, Is.EqualTo(0));
            Assert.That(p.Y % 150, Is.EqualTo(0));
            Assert.That(p.X / 150, Is.InRange(-10, 9));
            Assert.That(p.Y / 150, Is.InRange(-10, 9));
            seen.Add((p.X, p.Y));
            if (seen.Count == 400) break;
        }
        Assert.That(seen.Count, Is.EqualTo(400), "every column once");
        Assert.That(e.TryEmit(0.5, out _), Is.False, "each column again only one cooldown (1 s) later");
        Assert.That(e.TryEmit(1.0, out _), Is.True);
    }

    [Test]
    public void AColumnWithoutACubeGetsNoDrop()
    {
        var h = new RainCubeHeights();
        h.Add(2, 3, 5);
        var e = new RainDropEmitter(h, new Vec3(0, 0, 0), 0);
        Assert.That(e.Columns, Is.EqualTo(1));
        Assert.That(e.TryEmit(0, out var p), Is.True);
        Assert.That(p, Is.EqualTo(new Vec3(300, 450, 6 * 150 + 3)));
        Assert.That(e.TryEmit(0, out _), Is.False);
    }

    [Test]
    public void MovingACellQueuesTheNewColumnsFirstAndDropsTheOldOnes()
    {
        var e = new RainDropEmitter(Floor(), new Vec3(75, 75, 0), 0, random: new Random(2));
        while (e.TryEmit(0, out _)) { }   // all 400 re-queued for t 1
        e.Refresh(new Vec3(100, 100, 0), 0.5);
        Assert.That(e.Queued, Is.EqualTo(400), "the same cell: nothing filled again");
        e.Refresh(new Vec3(75 + 150, 75, 0), 0.5);   // one cell east: column x 10 comes in, x -10 goes
        Assert.That(e.Columns, Is.EqualTo(400));
        for (int i = 0; i < 20; i++)
        {
            Assert.That(e.TryEmit(0.5, out var p), Is.True, "the new columns are due at once, at the front");
            Assert.That(p.X, Is.EqualTo(10 * 150));
        }
        Assert.That(e.TryEmit(0.5, out _), Is.False);
        int west = 0;
        while (e.TryEmit(1.0, out var p)) if (p.X == -10 * 150) west++;
        Assert.That(west, Is.EqualTo(20), "the queued drops of the columns that left the set emit once more");
        int later = 0;
        while (e.TryEmit(2.0, out var p)) { later++; Assert.That(p.X, Is.Not.EqualTo(-10 * 150), "and are not queued again"); }
        Assert.That(later, Is.EqualTo(400));
    }

    [Test]
    public void MarkDirtyFillsTheColumnsAgainInPlace()
    {
        var h = new RainCubeHeights();
        h.Add(0, 0, 0);
        var e = new RainDropEmitter(h, new Vec3(0, 0, 0), 0);
        h.Add(1, 0, 4);
        e.Refresh(new Vec3(0, 0, 0), 0);
        Assert.That(e.Columns, Is.EqualTo(1), "a clean emitter in the same cell keeps its set");
        e.MarkDirty();
        e.Refresh(new Vec3(0, 0, 0), 0);
        Assert.That(e.Columns, Is.EqualTo(2));
    }

    [Test]
    public void TheFlipbookRunsSixteenFramesASecondOnTheGameClock()
    {
        Assert.That(RainDropRule.Frame(0), Is.EqualTo(0));
        Assert.That(RainDropRule.Frame(0.06), Is.EqualTo(0));
        Assert.That(RainDropRule.Frame(0.0626), Is.EqualTo(1));
        Assert.That(RainDropRule.Frame(0.999), Is.EqualTo(15));
        Assert.That(RainDropRule.Frame(7.5), Is.EqualTo(8));
        Assert.That(RainDropRule.TextureName("./Data/Resource/Model/Effect/Textures/RainDrop/", 9),
            Is.EqualTo("./Data/Resource/Model/Effect/Textures/RainDrop/RainDrop9.dds"));
    }

    [Test]
    public void TheControllerMakesFiveHundredTwelveAttemptsASecond()
    {
        Assert.That(RainDropRule.Attempts(0, 1.0 / 60), Is.EqualTo(8));
        int total = 0;
        for (int i = 0; i < 60; i++) total += RainDropRule.Attempts(i / 60.0, (i + 1) / 60.0);
        Assert.That(total, Is.EqualTo(512));
        Assert.That(RainDropRule.Attempts(1, 1), Is.EqualTo(0));
    }

    [Test]
    public void EachColumnShowsOneDropASecondThatLivesOneSecond()
    {
        var e = new RainDropEmitter(Floor(), new Vec3(75, 75, 0), 0, random: new Random(3));
        var drops = new RainDropParticles(0, new Random(4));
        for (int f = 1; f <= 600; f++) drops.Step(f / 60.0, e);
        // 400 columns once a second, each drop 1 s: about 400 live (the re-queue takes the attempt's time, a frame late at most)
        Assert.That(drops.Alive, Is.InRange(380, 420));
        var live = Enumerable.Range(0, RainDropRule.MaxParticles).Where(drops.IsLive).ToList();
        Assert.That(live, Has.Count.EqualTo(drops.Alive));
        Assert.That(live.Select(s => Math.Abs(drops.Angle[s])), Has.All.LessThanOrEqualTo(6.2831855f));
        Assert.That(live.Select(s => drops.Position[s].Z), Has.All.EqualTo(153.0));
    }

    [Test]
    public void NoMoreThanFiveHundredTwelveDropsLive()
    {
        // a short cooldown queues more drops than the system holds: AddParticle fails at 0x200
        var e = new RainDropEmitter(Floor(), new Vec3(75, 75, 0), 0, cooldown: 0.25f, random: new Random(5));
        var drops = new RainDropParticles(0, new Random(6));
        for (int f = 1; f <= 120; f++) drops.Step(f / 60.0, e);
        Assert.That(drops.Alive, Is.EqualTo(RainDropRule.MaxParticles));
    }

    [Test]
    public void ADropDiesWhenItsAgePassesOneSecond()
    {
        var h = new RainCubeHeights();
        h.Add(0, 0, 0);
        var e = new RainDropEmitter(h, new Vec3(0, 0, 0), 0, cooldown: 100f);
        var drops = new RainDropParticles(0);
        drops.Step(1.0 / 512, e);   // attempt 1, born at 1/512
        Assert.That(drops.Alive, Is.EqualTo(1));
        drops.Step(1.0 / 512 + 0.999, e);
        Assert.That(drops.Alive, Is.EqualTo(1), "age under 1: still live");
        drops.Step(1.0 / 512 + 1.001, e);
        Assert.That(drops.Alive, Is.EqualTo(0));
        Assert.That(drops.ChangedCount, Is.EqualTo(1));
        Assert.That(drops.IsLive(drops.Changed[0]), Is.False);
    }

    [Test]
    public void TheFrameStepAllocatesNothing()
    {
        var e = new RainDropEmitter(Floor(), new Vec3(75, 75, 0), 0, random: new Random(7));
        var drops = new RainDropParticles(0, new Random(8));
        double t = 0;
        void Frame(int i)
        {
            t += 1.0 / 60;
            e.Refresh(new Vec3(75 + 150 * ((i / 30) % 3), 75, 0), t);   // a new cell every half second
            drops.Step(t, e);
            RainDropRule.Frame(t);
        }
        for (int i = 0; i < 300; i++) Frame(i);
        // three windows of 200 frames in a row: a per-frame allocation shows in each, the one-time compile of the loop in one
        long least = Ms2Godot.Tests.Alloc.LeastOfParts(3, k => { for (int i = 300 + 200 * k; i < 500 + 200 * k; i++) Frame(i); });
        Assert.That(least, Is.EqualTo(0));
    }

    /// <summary>The Kerning interchange (02000083, map effect Eff_Rain): its cube columns and the drops around the PC
    /// spawn, from its map entities on either data set.</summary>
    [Test, GameData]
    public void TheKerningInterchangeDropsLandOnItsCubeTops()
    {
        var packs = TestData.Packs(RcGap.Data(DataSets.Var));
        var map = FieldMap.Load(packs, new FlatLibrary(packs), "02000083_bf");
        var cubes = map.Entities.Where(RainCubeHeights.RaisesColumn).ToList();
        var h = RainCubeHeights.Build(map.Entities);
        TestContext.Out.WriteLine($"02000083: {cubes.Count} cubes, {h.Count} columns");
        Assert.That(h.Count, Is.GreaterThan(100));
        // each column's height is its highest cube's cell
        foreach (var c in cubes)
        {
            var (x, y, z) = RainCubeHeights.Cell(c.Position);
            Assert.That(h.GetHeight(x, y), Is.GreaterThanOrEqualTo(z));
        }
        var spawn = map.Entities.First(e => e.Name == "SpawnPointPC3").Position;
        var em = new RainDropEmitter(h, spawn, 0, random: new Random(9));
        TestContext.Out.WriteLine($"spawn {spawn}: {em.Columns} columns in the window");
        Assert.That(em.Columns, Is.GreaterThan(50));
        var (sx, sy, _) = RainCubeHeights.Cell(spawn);
        int n = 0;
        while (em.TryEmit(0, out var p))
        {
            int cx = (int)(p.X / 150), cy = (int)(p.Y / 150);
            Assert.That(cx - sx, Is.InRange(-10, 9));
            Assert.That(cy - sy, Is.InRange(-10, 9));
            Assert.That(p.Z, Is.EqualTo((h.GetHeight(cx, cy) + 1) * 150 + 3), "on the column's top face");
            if (++n == em.Columns) break;
        }
        Assert.That(n, Is.EqualTo(em.Columns));
    }

    /// <summary>The whole list of SetSkyObject's indexes 1..7 (CommonResource weatherSnowSoft .. weatherLeafFall,
    /// commonresource.cpp:146-152): each names an effect nif that loads with particle systems, and the rain drop flipbook
    /// (CommonResource rainDropPath, Create's "%sRainDrop%d.dds") has all its frames.</summary>
    [Test, GameData]
    public void EverySkyObjectLoadsAndTheRainDropFramesExist()
    {
        var nx = CoupleEmotionTableTests.NifXmlPath();
        if (nx == null) Assert.Ignore("MS2_NIFXML is not set and external/nifxml is not checked out");
        var spec = new Ms2.Formats.Nif.NifSpec(nx);
        var packs = TestData.Packs(RcGap.Data(DataSets.Var));
        var tables = GameTables.Shared(packs, "en");
        const string archive = "Resource/Model/Effect", prefix = "./Data/" + archive + "/";
        string Entry(string path)
        {
            path = path.Replace('\\', '/');
            Assert.That(path, Does.StartWith(prefix).IgnoreCase);
            return path[prefix.Length..].ToLowerInvariant();
        }
        string[] keys = { "weatherSnowSoft", "weatherSnowHeavy", "weatherRainSoft", "weatherRainHeavy", "weatherSandstorm", "weatherCherryBlossom", "weatherLeafFall" };
        for (int i = 0; i < keys.Length; i++)
        {
            string e = Entry(tables.CommonResource(keys[i]));
            Assert.That(packs.Exists(archive, e), Is.True, $"fallType {i + 1} {e}");
            var scene = EffectScene.Load(Ms2.Formats.Nif.NifFile.Load(spec, packs.Read(archive, e)));
            TestContext.Out.WriteLine($"fallType {i + 1} {keys[i]}: {e}, {scene.Systems.Count} systems, rain drops {RainDropRule.Enabled(i + 1)}");
            Assert.That(scene.Systems.Count, Is.GreaterThan(0), $"fallType {i + 1} {e}");
        }
        string drops = Entry(tables.CommonResource("rainDropPath"));
        for (int f = 0; f < RainDropRule.Frames; f++)
            Assert.That(packs.Exists(archive, RainDropRule.TextureName(drops, f).ToLowerInvariant()), Is.True, $"frame {f}");
    }
}

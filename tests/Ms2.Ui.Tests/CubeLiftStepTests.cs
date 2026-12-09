using System;
using System.Collections.Generic;
using System.Numerics;
using System.Xml.Linq;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The wheel's lift step in cube mode: Unk_PCCubeCraft::FUN_1410ac1c0 / FUN_1410ac380 (cubecraft_2.cpp:1178-1222)
/// with FUN_1410ae960's limits (:1407-1450) and AdjustLift (:590-596): the carried lift's height limits, the construction
/// guide's sweep (FUN_1410cdd80) and the column in front without a guide (FUN_1410cdf60). The guide's rise is
/// <see cref="CubeGuideFloatTests"/>.</summary>
public class CubeLiftStepTests
{
    internal sealed class Owner : ICubeCraftOwner
    {
        public bool IsLocal { get; set; } = true;
        public Vector3 Point { get; set; } = new(-1200f, -300f, 2251f);
        public float RotZ { get; set; }
        public float TargetYaw { get; set; }
        public int StateId { get; set; } = 1;
        public ICubeCells Cubes { get; set; }
    }

    /// <summary>The ground: one cube column up to the given cell (the map's cubes the craft's FreeCell tests).</summary>
    sealed class Ground(int x, int y, int top) : ICubeCells
    {
        public bool HasCubeAtKey(int key) => CubeCell.Unpack(key) is var (cx, cy, cz) && cx == x && cy == y && cz <= top;
    }

    static CubeCraftState Craft(int craftMode, Owner owner)
    {
        var c = new CubeCraftState { Owner = owner };
        c.NewPc();
        c.ModelAttached();
        c.Set(2, craftMode, new CubeItemInfo { ItemId = 30000772, InstanceId = 1, Count = 1 }, dead: false);
        return c;
    }

    [Test]
    public void ACarriedLiftGoesUpAndDownByACellWithinTheLimits()
    {
        var c = Craft(2, new Owner());
        Assert.That(c.LiftStep(true, 2, 2), Is.EqualTo(0));
        Assert.That(c.LiftStep(true, 2, 2), Is.EqualTo(0));
        Assert.That(c.Current.Lift, Is.EqualTo(300f));
        // two cells above the one in front at 0: CubeLiftHeightLimitUp 2 refuses the third, with common string 0x6f4
        Assert.That(c.LiftStep(true, 2, 2), Is.EqualTo(CubeCraftState.LiftUpRefusedText));
        Assert.That(c.Current.Lift, Is.EqualTo(300f));
        for (int i = 0; i < 4; i++) Assert.That(c.LiftStep(false, 2, 2), Is.EqualTo(0));
        Assert.That(c.Current.Lift, Is.EqualTo(-300f));
        Assert.That(c.LiftStep(false, 2, 2), Is.EqualTo(CubeCraftState.LiftDownRefusedText));
    }

    [Test]
    public void TheCellInFrontFollowsTheLift()
    {
        var c = Craft(2, new Owner { RotZ = 90f, Cubes = new Ground(-7, -2, 14) });   // facing +x; the ground's top cube at 2100-2250
        c.Update();
        Assert.That(c.Current.Cell.Z, Is.EqualTo(2250f));
        c.LiftStep(true, 2, 2);
        c.LiftStep(true, 2, 2);
        c.Update();
        Assert.That(c.Current.Cell, Is.EqualTo(new Vector3(-1050f, -300f, 2400f)));
    }

    [Test]
    public void NoStepWithoutBuildCellsOrForAnotherPc()
    {
        Assert.That(Craft(0, new Owner()).LiftStep(true, 2, 2), Is.EqualTo(CubeCraftState.LiftUpRefusedText));   // no cube map: no build cell
        Assert.That(Craft(2, new Owner { IsLocal = false }).LiftStep(true, 2, 2), Is.EqualTo(0));
        Assert.That(new CubeCraftState().LiftStep(true, 2, 2), Is.EqualTo(0));
    }

    const long Acct = 1001;
    const int Field = 2000062, MapId = 7;

    /// <summary>A 3 x 3 ground plot of the account at x, y 10..12, z 0 with heightLimit 3: the build cells (FUN_1410cd440)
    /// are x, y 9..13 and z -1..4.</summary>
    internal static CubeBuildContext Plot()
    {
        var map = new CubeCellMap();
        for (int x = 10; x <= 12; x++)
            for (int y = 10; y <= 12; y++)
                map.AddMapCube((x, y, 0), new Vector3(x * 150, y * 150, 0), new CubeTraits { Kind = 1, Group = 1 });
        map.Plots.Apply(new LoadCubesPlots(LoadCubesPlots.ModeOwners, Array.Empty<(int, byte)>(),
            new[] { new LoadCubesPlots.PlotOwner(1, MapId, "", Acct) }, Array.Empty<LoadCubesPlots.PlotSale>()));
        var table = new UgcMapTable(new Dictionary<int, XDocument>
        {
            [Field] = XDocument.Parse("<ugcmap><group no=\"1\" sellType=\"0\" heightLimit=\"3\"/></ugcmap>"),
        });
        map.RebuildBuildCells(Acct, _ => false, MapId, indoor: false, table, Field);
        return new CubeBuildContext { Cubes = map };
    }

    internal static Vector3 At(int x, int y, int z) => new(x * 150, y * 150, z * 150);

    /// <summary>The build mode (cube mode 1, craft mode 0, SetCraftModePacket.Plot) with the pc's construction guide made at
    /// its point (OnGuideObject create).</summary>
    internal static CubeCraftState BuildMode(Owner owner, CubeBuildContext ctx)
    {
        var c = new CubeCraftState { Owner = owner, BuildContext = ctx };
        c.NewPc();
        c.ModelAttached();
        c.Set(1, 0, new CubeItemInfo { ItemId = 30000772, InstanceId = 1, Count = 1 }, dead: false);
        c.CreateGuide(7, 1, owner.Point, Vector3.Zero, 30000772);
        return c;
    }

    /// <summary>The guide's cell (FUN_1410b7ba0 with -200, snap 0), as cells.</summary>
    internal static int GuideLayer(CubeCraftState c) => CubeCell.Of(CubeCell.InFrontOf(c.Guide.Position, 0f, -200f, 0)).Z;

    [Test]
    public void TheGuideLiftsWhereTheBuildCellsGo()
    {
        // the build mode, and the design mode, which the server enters the same way (cube mode 1, craft mode 0, a guide)
        var c = BuildMode(new Owner { Point = At(11, 11, 1) }, Plot());   // on the plot: the guide at z 200, cell 0
        Assert.That(GuideLayer(c), Is.EqualTo(0));
        // the cell one up is a build cell: the lift moves
        Assert.That(c.LiftStep(true, 2, 2), Is.EqualTo(0));
        Assert.That(c.Current.Lift, Is.EqualTo(150f));
        // two cells down is below the plot's lowest build cell (z -1): refused, common string 0x6f5, nothing moves
        Assert.That(c.LiftStep(false, 2, 2), Is.EqualTo(CubeCraftState.LiftDownRefusedText));
        Assert.That(c.Current.Lift, Is.EqualTo(150f));
        // off the plot (no build cell over the guide) the step up is refused too
        c.Guide.Position = At(30, 30, 1);
        Assert.That(c.LiftStep(true, 2, 2), Is.EqualTo(CubeCraftState.LiftUpRefusedText));
    }

    [Test]
    public void WithoutAGuideTheColumnInFrontDecides()
    {
        // craft mode 0 in cube mode 2: no construction guide, FUN_1410cdf60 on the cell in front at the lift
        var c = Craft(0, new Owner { Point = At(11, 11, 0) });
        c.BuildContext = Plot();
        for (int i = 0; i < 4; i++) Assert.That(c.LiftStep(true, 2, 2), Is.EqualTo(0), $"step {i}");
        Assert.That(c.Current.Lift, Is.EqualTo(600f));
        Assert.That(c.LiftStep(true, 2, 2), Is.EqualTo(CubeCraftState.LiftUpRefusedText), "cell 5 is above the build cells");
        for (int i = 0; i < 5; i++) c.LiftStep(false, 2, 2);
        Assert.That(c.Current.Lift, Is.EqualTo(-150f));
        Assert.That(c.LiftStep(false, 2, 2), Is.EqualTo(CubeCraftState.LiftDownRefusedText), "cell -2 is below them");
    }
}

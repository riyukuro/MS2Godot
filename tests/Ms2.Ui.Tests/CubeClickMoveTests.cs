using System;
using System.Collections.Generic;
using System.Numerics;
using System.Xml.Linq;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using NUnit.Framework;
using static Ms2.Ui.Tests.CubeLiftStepTests;
using Hit = Ms2.Ui.CubeCraftState.GuidePickHit;

namespace Ms2.Ui.Tests;

/// <summary>The construction guide's click move: UGCKeyMode1::vfunc_1 (@0x140ef1c70, uiugccubepalettedialog.cpp:1967-2028)
/// and UGCKeyMode2::vfunc_1 (@0x140ef2370, :2068-2116) on the picked meshes, with FUN_1410b8790's support search
/// (cubemapinformationservice_3.cpp:563-587).</summary>
public class CubeClickMoveTests
{
    static readonly Vector3 Start = At(11, 11, 1);

    static CubeCraftState Build(out CubeCellMap map)
    {
        var ctx = Plot();
        map = ctx.Cubes;
        return BuildMode(new Owner { Point = Start }, ctx);
    }

    static Vector3 Guide(float x, float y, float z) => new(x * 150, y * 150, z);

    [Test]
    public void AClickOnAMapCubeLiftsTheGuideAboveIt()
    {
        var c = Build(out _);
        // the plot's top cube at cell z 0: 75 up is its own cell, the support search ends there: 75 + 250 + 150
        Assert.That(c.ClickMoveGuide(new[] { new Hit(At(10, 12, 0)) }, skips: true), Is.True);
        Assert.That(c.Guide.Position, Is.EqualTo(Guide(10, 12, 475f)));
    }

    [Test]
    public void APlacedCubeOnTheGroundTakesNoOwnCellRise()
    {
        var c = Build(out var map);
        Assert.That(map.Place(CubeCell.Key(11, 11, 1), new CubeItemInfo { ItemId = 50100001, InstanceId = 2, Count = 1 }, _ => true), Is.True);
        // a placed cube is not a map cube (f2b8): the search goes on to the ground cube under it, another cube than the hit one
        Assert.That(c.ClickMoveGuide(new[] { new Hit(At(11, 11, 1)) }, skips: true), Is.True);
        Assert.That(c.Guide.Position, Is.EqualTo(Guide(11, 11, 150f + 75f + 250f)));
    }

    [Test]
    public void AnAwayGroundCubeIsNoSupport()
    {
        var c = Build(out var map);
        Assert.That(map.Place(CubeCell.Key(12, 12, 1), new CubeItemInfo { ItemId = 50100001, InstanceId = 2, Count = 1 }, _ => true), Is.True);
        Assert.That(map.SendAway(CubeCell.Key(12, 12, 0), 0, 0), Is.True);
        // GetCubeByKey misses the away cube under it: nothing found, GetCubeAtCell of the start cell is the hit cube itself
        Assert.That(c.ClickMoveGuide(new[] { new Hit(At(12, 12, 1)) }, skips: true), Is.True);
        Assert.That(c.Guide.Position, Is.EqualTo(Guide(12, 12, 150f + 75f + 250f + 150f)));
    }

    [Test]
    public void TheFirstHitThatPassesWins()
    {
        var c = Build(out var map);
        Assert.That(map.SendAway(CubeCell.Key(10, 10, 0), 0, 0), Is.True);
        var hits = new[]
        {
            new Hit(At(30, 30, 0)),   // no build cell there
            new Hit(At(11, 11, 1)),   // a build cell, but no cube 75 above it
            new Hit(At(10, 10, 0)),   // the cube there is away
            new Hit(At(12, 10, 0)),
            new Hit(At(10, 11, 0)),
        };
        Assert.That(c.ClickMoveGuide(hits, skips: true), Is.True);
        Assert.That(c.Guide.Position, Is.EqualTo(Guide(12, 10, 475f)));
    }

    [Test]
    public void ModeOneSkipsWorldObjectsAndMaterialKindsOneToThree()
    {
        var hits = new[]
        {
            new Hit(At(10, 10, 0), worldObject: true),
            new Hit(At(10, 11, 0), materialKind: 1),
            new Hit(At(10, 12, 0), materialKind: 2),
            new Hit(At(11, 10, 0), materialKind: 3),
            new Hit(At(11, 12, 0), materialKind: 4),
        };
        var c = Build(out _);
        Assert.That(c.ClickMoveGuide(hits, skips: true), Is.True);
        Assert.That(c.Guide.Position, Is.EqualTo(Guide(11, 12, 475f)));
        // mode 2 (F3) has no skips: the first mesh takes it
        Assert.That(c.ClickMoveGuide(hits, skips: false), Is.True);
        Assert.That(c.Guide.Position, Is.EqualTo(Guide(10, 10, 475f)));
    }

    [Test]
    public void AMassiveConstructionPassesTheBuildCellTest()
    {
        var c = Build(out var map);
        c.BuildContext.Massive = true;
        Assert.That(map.Place(CubeCell.Key(30, 30, 0), new CubeItemInfo { ItemId = 50100001, InstanceId = 2, Count = 1 }, _ => true, group: 0), Is.True);
        Assert.That(c.ClickMoveGuide(new[] { new Hit(At(30, 30, 0)) }, skips: true), Is.True);
        // massive: the support search takes any cube with GetCubeByKey, so not this one (no map cube): 20 + 1 cells down and
        // none, the start cell's cube is the hit one
        Assert.That(c.Guide.Position, Is.EqualTo(Guide(30, 30, 475f)));
    }

    [Test]
    public void NothingWithoutTheLocalPcsGuideInCubeMode()
    {
        var hits = new[] { new Hit(At(11, 11, 0)) };
        var c = Build(out _);
        var before = c.Guide.Position;
        ((Owner)c.Owner).IsLocal = false;
        Assert.That(c.ClickMoveGuide(hits, skips: true), Is.False);
        Assert.That(c.Guide.Position, Is.EqualTo(before));
        Assert.That(new CubeCraftState().ClickMoveGuide(hits, skips: true), Is.False);
        Assert.That(c.ClickMoveGuide(ReadOnlySpan<Hit>.Empty, skips: true), Is.False);
    }

    [Test]
    public void TheSupportSearchStopsAtTheFirstGroundCubeDown()
    {
        var map = Plot().Cubes;
        Assert.That(map.SupportCell((11, 11, 3), massive: false), Is.EqualTo((11, 11, 0)));
        Assert.That(map.SupportCell((11, 11, 0), massive: false), Is.EqualTo((11, 11, 0)));
        Assert.That(map.SupportCell((30, 30, 2), massive: false), Is.EqualTo((30, 30, 2)), "nothing under it: the start cell");
        Assert.That(map.SendAway(CubeCell.Key(11, 11, 0), 0, 0), Is.True);
        Assert.That(map.SupportCell((11, 11, 3), massive: false), Is.EqualTo((11, 11, 3)), "an away cube is no support");
    }

    [Test]
    public void TheHeightLimitInAMassiveConstructionCountsFromTheMapCubeUnderAPlacedStack()
    {
        var map = Plot().Cubes;
        for (int z = 1; z <= 3; z++)
            Assert.That(map.Place(CubeCell.Key(11, 11, z), new CubeItemInfo { ItemId = 50100001, InstanceId = 2 + z, Count = 1 }, _ => true, group: 0), Is.True);
        var table = new UgcMapTable(new Dictionary<int, XDocument>
        {
            [2000062] = XDocument.Parse("<ugcmap><group no=\"1\" sellType=\"0\" heightLimit=\"3\"/></ugcmap>"),
        });
        // FUN_1410d2590 -> FUN_1410b8790: a placed cube is no map cube (f2b8), so the search passes the stack and stops at the
        // ground cube at z 0 (kind 1, no lowering): 0 + 3 < 4
        Assert.That(map.HeightOk((11, 11, 4), 1, 7, false, craftMode: 0, massive: true, table, 2000062), Is.False);
        Assert.That(map.HeightOk((11, 11, 3), 1, 7, false, craftMode: 0, massive: true, table, 2000062), Is.True);
    }
}

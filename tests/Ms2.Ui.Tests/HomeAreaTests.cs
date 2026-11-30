using System.Numerics;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The house area rule FUN_1410c3670 (@0x1410c3670, cubemapinformationservice_3.cpp:4733-4796): the box over the map
/// cube cells with its low corner moved to max - area + 1, and GenerateAreaPhysX's three walls (:4403-4463).</summary>
public class HomeAreaTests
{
    static IEnumerable<int> Floor(int x0, int y0, int n, int z = 0)
    {
        for (int x = x0; x < x0 + n; x++)
            for (int y = y0; y < y0 + n; y++)
                yield return CubeCell.Key(x, y, z);
    }

    [Test]
    public void TheFullAreaKeepsTheWholeFloor()
    {
        var b = HomeArea.Bounds(Floor(0, 0, 10), 10);
        Assert.That(b, Is.EqualTo(new HomeAreaBounds(0, 0, 0, 9, 9, 0)));
        Assert.That(b.Value.Holds(0, 0) && b.Value.Holds(9, 9), Is.True);
    }

    [Test]
    public void ASmallerAreaKeepsTheHighCorner()
    {
        // p300.x / y = p30c - f2f8 + 1 (:4744-4745): area 6 over cells 0..9 keeps 4..9
        var b = HomeArea.Bounds(Floor(0, 0, 10), 6).Value;
        Assert.That((b.MinX, b.MinY, b.MaxX, b.MaxY), Is.EqualTo((4, 4, 9, 9)));
        Assert.That(b.Holds(4, 4), Is.True);
        Assert.That(b.Holds(3, 9), Is.False);
        Assert.That(b.Holds(9, 3), Is.False);
    }

    [Test]
    public void ZIsNotTestedAndNegativeCellsUnpack()
    {
        var keys = Floor(-5, -5, 4).Concat(Floor(-5, -5, 4, 2));
        var b = HomeArea.Bounds(keys, 2).Value;
        Assert.That(b, Is.EqualTo(new HomeAreaBounds(-3, -3, 0, -2, -2, 2)));
        Assert.That(b.Holds(-2, -3), Is.True);
        Assert.That(b.Holds(-4, -2), Is.False);
    }

    [Test]
    public void NoMapCubesNoBox() => Assert.That(HomeArea.Bounds([], 10), Is.Null);

    [Test]
    public void TheWallsFollowGenerateAreaPhysX()
    {
        // ptLo (0,0,0), ptHi (1350,1350,0), height 5: 1 the low y wall, 0 the low x wall, 2 the ceiling; each actor's z is
        // raised by half its size
        var w = HomeArea.Walls(HomeArea.Bounds(Floor(0, 0, 10), 10).Value, 5);
        Assert.That(w, Has.Length.EqualTo(3));
        Assert.That(w[0], Is.EqualTo(new HomeAreaWall(new Vector3(675, -150, 750), new Vector3(1500, 150, 1200))));
        Assert.That(w[1], Is.EqualTo(new HomeAreaWall(new Vector3(-150, 600, 750), new Vector3(150, 1650, 1200))));
        Assert.That(w[2], Is.EqualTo(new HomeAreaWall(new Vector3(675, 675, 1200), new Vector3(1500, 1500, 300))));
    }
}

/// <summary>The cube map's runtime side: the change events the field's cube layer draws from, rotation (FUN_1410c2840), the
/// remove rebuild of a map cube (FUN_1410c2610), the house setters and the resize answers.</summary>
public class CubeCellMapRuntimeTests
{
    const int Known = 50100001, OtherKnown = 50100002;
    static bool Exists(int id) => id is Known or OtherKnown;
    static CubeItemInfo Item(int id) => new() { ItemId = id, Count = 1 };

    static CubeCellMap Floor10(out List<CubeChange> log)
    {
        var m = new CubeCellMap();
        for (int x = 0; x < 10; x++)
            for (int y = 0; y < 10; y++)
                m.AddMapCube((x, y, 0), new Vector3(x * 150 + 75, y * 150 + 75, 0));
        var l = new List<CubeChange>();
        m.Changed += l.Add;
        log = l;
        return m;
    }

    [Test]
    public void APlaceRaisesPlacedWithItsRotation()
    {
        var m = Floor10(out var log);
        int key = CubeCell.Key(3, 3, 1);
        Assert.That(m.Place(key, Item(Known), Exists, 90f), Is.True);
        Assert.That(log, Is.EqualTo(new[] { new CubeChange(CubeChangeKind.Placed, key, log[0].Item, 90f) }));
        Assert.That(log[0].Item.ItemId, Is.EqualTo(Known));
        Assert.That(m.TryRotation(key, out var r) && r == 90f, Is.True);
    }

    [Test]
    public void AReplaceOnAMapCubeRemovesTheMapCubeThenPlaces()
    {
        var m = Floor10(out var log);
        int key = CubeCell.Key(2, 2, 0);
        Assert.That(m.Replace(key, Item(Known), Exists, 180f), Is.True);
        Assert.That(log.Select(c => c.Kind), Is.EqualTo(new[] { CubeChangeKind.MapRemoved, CubeChangeKind.Placed }));
        Assert.That(m.IsMapCubeAt(key), Is.False);
        Assert.That(m.TryMapCell(key, out var cell, out _) && cell == (2, 2, 0), Is.True);
    }

    [Test]
    public void ARemoveWithoutKeepRebuildsTheMapCube()
    {
        // FUN_1410c4b50 without the keep byte goes through FUN_1410c2610 (:1724-1747): an f2b8 key gets its map cube back
        var m = Floor10(out var log);
        int key = CubeCell.Key(4, 4, 0);
        m.Replace(key, Item(Known), Exists);
        log.Clear();
        Assert.That(m.RemoveCube(key, keep: false), Is.True);
        Assert.That(log.Select(c => c.Kind), Is.EqualTo(new[] { CubeChangeKind.Removed, CubeChangeKind.MapRestored }));
        Assert.That(m.IsMapCubeAt(key), Is.True);
        Assert.That(m.TryRotation(key, out _), Is.False);
        Assert.That(m.EntityCount, Is.EqualTo(100));
    }

    [Test]
    public void ARemoveWithKeepLeavesTheCellEmpty()
    {
        var m = Floor10(out var log);
        int key = CubeCell.Key(4, 4, 0);
        m.Replace(key, Item(Known), Exists);
        log.Clear();
        Assert.That(m.RemoveCube(key, keep: true), Is.True);
        Assert.That(log.Select(c => c.Kind), Is.EqualTo(new[] { CubeChangeKind.Removed }));
        Assert.That(m.HasCubeAtKey(key), Is.False);
    }

    [Test]
    public void ARemoveOffTheMapCellsRebuildsNothing()
    {
        var m = Floor10(out var log);
        int key = CubeCell.Key(4, 4, 1);
        m.Place(key, Item(Known), Exists);
        log.Clear();
        Assert.That(m.RemoveCube(key, keep: false), Is.True);
        Assert.That(log.Select(c => c.Kind), Is.EqualTo(new[] { CubeChangeKind.Removed }));
        Assert.That(m.HasCubeAtKey(key), Is.False);
    }

    [Test]
    public void ARotateAnswerTurnsTheCube()
    {
        // OnResponseCube 0xe (:10073-10091) to FUN_1410c2840 (:1586-1600)
        var m = Floor10(out var log);
        int key = CubeCell.Key(1, 1, 1);
        m.Place(key, Item(Known), Exists);
        log.Clear();
        var (x, y, z) = CubeCell.Unpack(key);
        Assert.That(m.Apply(new ResponseCubeRotate(0, 7, CubeCell.Key(x, y, z), 270f)), Is.True);
        Assert.That(log, Has.Count.EqualTo(1));
        Assert.That((log[0].Kind, log[0].Key, log[0].Rotation), Is.EqualTo((CubeChangeKind.Rotated, key, 270f)));
        Assert.That(m.TryRotation(key, out var r) && r == 270f, Is.True);
    }

    [Test]
    public void ARotateOnAnEmptyCellOrAnErrorTurnsNothing()
    {
        var m = Floor10(out var log);
        Assert.That(m.Apply(new ResponseCubeRotate(0, 7, CubeCell.Key(1, 1, 5), 90f)), Is.False);
        m.Place(CubeCell.Key(1, 1, 1), Item(Known), Exists);
        log.Clear();
        Assert.That(m.Apply(new ResponseCubeRotate(3, 7)), Is.False);
        Assert.That(log, Is.Empty);
    }

    [Test]
    public void SetHomeWithInfoRunsTheRuleAndWithoutDoesNot()
    {
        var m = Floor10(out _);
        int runs = 0;
        m.AreaApplied += () => runs++;
        m.SetHome(99, 6, 4, hasInfo: false);
        Assert.That((runs, m.Bounds), Is.EqualTo((0, (HomeAreaBounds?)null)));
        Assert.That(m.ShowsMapCell(CubeCell.Key(0, 0, 0)), Is.True);
        m.SetHome(99, 6, 4, hasInfo: true);
        Assert.That(runs, Is.EqualTo(1));
        Assert.That(m.Bounds, Is.EqualTo(new HomeAreaBounds(4, 4, 0, 9, 9, 0)));
        Assert.That(m.ShowsMapCell(CubeCell.Key(3, 9, 0)), Is.False);
        Assert.That(m.ShowsMapCell(CubeCell.Key(4, 4, 0)), Is.True);
    }

    [Test]
    public void TheShowRuleIsNotOwnerGatedButPlacedDrawsAre()
    {
        // FUN_1410c3670 compares the cell with p300 / p30c directly (:4751); FUN_1410d0e30's IsCellInBounds passes without an owner
        var m = Floor10(out _);
        m.SetHome(0, 6, 5, hasInfo: true);
        Assert.That(m.ShowsMapCell(CubeCell.Key(0, 0, 0)), Is.False);
        Assert.That(m.DrawsPlacedAt(CubeCell.Key(0, 0, 0)), Is.True);
        m.SetHome(5, 6, 5, hasInfo: true);
        Assert.That(m.DrawsPlacedAt(CubeCell.Key(0, 0, 0)), Is.False);
        Assert.That(m.DrawsPlacedAt(CubeCell.Key(5, 5, 0)), Is.True);
        Assert.That(m.DrawsPlacedAt(CubeCell.Key(0, 0, 3)), Is.True);   // not an f2b8 key
    }

    [Test]
    public void AResizeRunsTheRuleOnlyWhenAValueChanged()
    {
        // scenestategame.cpp:10411-10550: the setter, then FUN_1410c3670 when the value differs
        var m = Floor10(out _);
        m.SetHome(5, 10, 5, hasInfo: true);
        int runs = 0;
        m.AreaApplied += () => runs++;
        Assert.That(m.Apply(new ResponseCubeResize(ResponseCubeResize.ModeArea, 0, 10, null)), Is.False);
        Assert.That(m.Apply(new ResponseCubeResize(ResponseCubeResize.ModeArea, 2, 6, null)), Is.False);
        Assert.That(runs, Is.Zero);
        Assert.That(m.Apply(new ResponseCubeResize(ResponseCubeResize.ModeArea, 0, 6, null)), Is.True);
        Assert.That((runs, m.Area, m.Bounds?.MinX), Is.EqualTo((1, 6, 4)));
        Assert.That(m.Apply(new ResponseCubeResize(ResponseCubeResize.ModeBoth, 0, 6, 8)), Is.True);
        Assert.That((runs, m.Height), Is.EqualTo((2, 8)));
    }
}

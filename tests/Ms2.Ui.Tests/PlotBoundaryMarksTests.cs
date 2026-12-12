using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The own plot boundary marks: FUN_1410ccc00 (@0x1410ccc00, cubemapinformationservice_3.cpp:5980-6038) puts the marks on a
/// plot's open sides and FUN_1410ca170's 200 ms tick (:4996-5062) shows and hides them by the pc's distance to the plot.
/// </summary>
public class PlotBoundaryMarksTests
{
    const long Acct = 1001, Other = 2002;
    const int Block = 7, Plot = 5, Inner = 2, Outer = 5;

    sealed class Clock { public long Now; }

    static PlotBoundaryMarks Marks(Clock clock, List<PlotBoundaryMarks.Mark> spawned, List<object> destroyed)
    {
        var m = new PlotBoundaryMarks { NowMs = () => clock.Now };
        m.Spawn = mark => { spawned.Add(mark); return spawned.Count; };
        m.Destroy = e => destroyed.Add(e);
        return m;
    }

    // a group 0 floor at x 0..40, y 0..6, z 0 with a two cube ground plot of group 5 at x 30, 31, y 3
    static CubeCellMap Field(long owner, params (int X, int Y, int Z, int Kind, int Group)[] extra)
    {
        var map = new CubeCellMap();
        foreach (var e in extra) map.AddMapCube(CubeCell.Key(e.X, e.Y, e.Z), new CubeTraits { Kind = e.Kind, Group = e.Group });
        map.AddMapCube(CubeCell.Key(30, 3, 0), new CubeTraits { Kind = 1, Group = Plot });
        map.AddMapCube(CubeCell.Key(31, 3, 0), new CubeTraits { Kind = 1, Group = Plot });
        for (int x = 0; x <= 40; x++)
            for (int y = 0; y <= 6; y++)
                map.AddMapCube(CubeCell.Key(x, y, 0), new CubeTraits { Kind = 1, Group = 0 });
        if (owner != 0) map.Plots.SetOwner(Plot, Block, "", owner);
        return map;
    }

    static Vector3 At(int x, int y = 3) => new(x * 150, y * 150, 0);

    [Test]
    public void TheMarksGoOnTheOpenSidesOfEachBase()
    {
        var map = Field(Acct);
        var into = new List<PlotBoundaryMarks.Mark>();
        PlotBoundaryMarks.SideMarks(map, Plot, into, new HashSet<int>());
        // base 30: x-1 open (another group), x+1 the plot's own cube, y-1 and y+1 open; then base 31
        Assert.That(into, Is.EqualTo(new[]
        {
            new PlotBoundaryMarks.Mark(new Vector3(29 * 150 + 75, 450, 150), 90f),
            new PlotBoundaryMarks.Mark(new Vector3(4500, 450 - 75, 150), 0f),
            new PlotBoundaryMarks.Mark(new Vector3(4500, 450 + 75, 150), 0f),
            new PlotBoundaryMarks.Mark(new Vector3(32 * 150 - 75, 450, 150), 90f),
            new PlotBoundaryMarks.Mark(new Vector3(4650, 450 - 75, 150), 0f),
            new PlotBoundaryMarks.Mark(new Vector3(4650, 450 + 75, 150), 0f),
        }));
    }

    [Test]
    public void AStackedRunIsMarkedOnceAtItsBase()
    {
        var map = new CubeCellMap();
        map.AddMapCube(CubeCell.Key(2, 2, 0), new CubeTraits { Kind = 1, Group = Plot });
        map.AddMapCube(CubeCell.Key(2, 2, 1), new CubeTraits { Kind = 1, Group = Plot });
        var into = new List<PlotBoundaryMarks.Mark>();
        PlotBoundaryMarks.SideMarks(map, Plot, into, new HashSet<int>());
        Assert.That(into, Has.Count.EqualTo(4), "both keys run down to (2, 2, 0)");
        Assert.That(into[0], Is.EqualTo(new PlotBoundaryMarks.Mark(new Vector3(225, 300, 150), 90f)));
    }

    [Test]
    public void ACubeOfKindZeroIsAnOpenSideAndANonGroundBaseDropsACell()
    {
        var map = new CubeCellMap();
        map.AddMapCube(CubeCell.Key(3, 3, 1), new CubeTraits { Kind = 2, Group = Plot });
        map.AddMapCube(CubeCell.Key(4, 3, 1), new CubeTraits { Kind = 0, Group = Plot });
        map.AddMapCube(CubeCell.Key(3, 2, 1), new CubeTraits { Kind = 4, Group = Plot });
        var into = new List<PlotBoundaryMarks.Mark>();
        PlotBoundaryMarks.SideMarks(map, Plot, into, new HashSet<int>());
        // the (3, 2, 1) object cube is its own base: its y+1 side is the (3, 3, 1) cube of the group, closed
        // (3, 3, 1): x-1 open, x+1 kind 0 open, y-1 closed, y+1 open; each a cell down: z 0 + 150
        Assert.That(into, Has.Count.EqualTo(6), "three for (3, 2, 1), three for (3, 3, 1), none for the kind 0 cube");
        Assert.That(into, Does.Contain(new PlotBoundaryMarks.Mark(new Vector3(375, 450, 150), 90f)));
        Assert.That(into, Does.Contain(new PlotBoundaryMarks.Mark(new Vector3(525, 450, 150), 90f)));
        Assert.That(into, Does.Contain(new PlotBoundaryMarks.Mark(new Vector3(450, 525, 150), 0f)));
        Assert.That(into, Does.Not.Contain(new PlotBoundaryMarks.Mark(new Vector3(450, 375, 150), 0f)), "the y-1 cube is the group's");
    }

    [Test]
    public void TheOwnPlotShowsBetweenTheTwoDistancesAndHidesInside()
    {
        var clock = new Clock();
        var spawned = new List<PlotBoundaryMarks.Mark>();
        var destroyed = new List<object>();
        var marks = Marks(clock, spawned, destroyed);
        var map = Field(Acct);

        marks.Tick(map, At(26), 90f, Acct, Block, Inner, Outer);
        Assert.That(marks.Has(Plot), Is.True, "in the outer box, out of the inner one");
        Assert.That(spawned, Has.Count.EqualTo(6));

        marks.Tick(map, At(26), 90f, Acct, Block, Inner, Outer);
        Assert.That(spawned, Has.Count.EqualTo(6), "a group with marks is not shown again");

        marks.Tick(map, At(29), 90f, Acct, Block, Inner, Outer);
        Assert.That(marks.Has(Plot), Is.False, "in the inner box");
        Assert.That(destroyed, Is.EqualTo(new object[] { 1, 2, 3, 4, 5, 6 }));
    }

    [Test]
    public void TheOwnPlotHidesWhenThePcWalksAway()
    {
        var clock = new Clock();
        var marks = Marks(clock, new List<PlotBoundaryMarks.Mark>(), new List<object>());
        var map = Field(Acct);
        marks.Tick(map, At(26), 90f, Acct, Block, Inner, Outer);
        marks.Tick(map, At(25), 90f, Acct, Block, Inner, Outer);
        Assert.That(marks.Has(Plot), Is.True, "still within the outer distance");
        marks.Tick(map, At(5), 90f, Acct, Block, Inner, Outer);
        Assert.That(marks.Has(Plot), Is.False);
    }

    [Test]
    public void AnotherAccountsPlotIsNeverShownByTheTick()
    {
        var marks = Marks(new Clock(), new List<PlotBoundaryMarks.Mark>(), new List<object>());
        marks.Tick(Field(Other), At(26), 90f, Acct, Block, Inner, Outer);
        Assert.That(marks.GroupCount, Is.Zero);
        marks.Tick(Field(0), At(26), 90f, Acct, Block, Inner, Outer);
        Assert.That(marks.GroupCount, Is.Zero, "no owner");
    }

    [Test]
    public void WithNoOwnPlotAndNoMarksTheTickReturnsBeforeTheBoxWalks()
    {
        var spawned = new List<PlotBoundaryMarks.Mark>();
        var marks = Marks(new Clock(), spawned, new List<object>());
        var map = Field(Other);
        Assert.That(map.Plots.FindOwnerById(Acct), Is.Null, "the pc owns no plot on the map");
        marks.Tick(map, At(26), 90f, Acct, Block, Inner, Outer);
        Assert.That((marks.GroupCount, spawned.Count), Is.EqualTo((0, 0)));
        marks.Tick(Field(Acct), At(26), 90f, Acct, Block, Inner, Outer);
        Assert.That((marks.Has(Plot), spawned.Count), Is.EqualTo((true, 6)), "the same tick on a map with the pc's plot shows it");
    }

    [Test]
    public void AnotherAccountsTimedMarksGoWhenTheTimerExpires()
    {
        var clock = new Clock { Now = 1000 };
        var marks = Marks(clock, new List<PlotBoundaryMarks.Mark>(), new List<object>());
        var map = Field(Other);
        marks.Show(map, Plot, 3000);
        clock.Now = 3999;
        marks.Tick(map, At(29), 90f, Acct, Block, Inner, Outer);
        Assert.That(marks.Has(Plot), Is.True, "not the pc's plot: the inner box does not hide it, only the timer");
        clock.Now = 4000;
        marks.Tick(map, At(29), 90f, Acct, Block, Inner, Outer);
        Assert.That(marks.Has(Plot), Is.False);
    }

    [Test]
    public void MarksOfAPlotWithNoOwnerStay()
    {
        var marks = Marks(new Clock(), new List<PlotBoundaryMarks.Mark>(), new List<object>());
        var map = Field(0);
        marks.Show(map, Plot, 3000);
        marks.Tick(map, At(5), 90f, Acct, Block, Inner, Outer);
        Assert.That(marks.Has(Plot), Is.True);
    }

    [Test]
    public void TheWalkStopsAfterADistanceHide()
    {
        var marks = Marks(new Clock(), new List<PlotBoundaryMarks.Mark>(), new List<object>());
        // a second own plot, group 6, at x 36
        var map = Field(Acct, (36, 3, 0, 1, 6));
        map.Plots.SetOwner(6, Block, "", Acct);
        marks.Show(map, Plot, 0);
        marks.Show(map, 6, 0);
        Assert.That(marks.Groups, Is.EqualTo(new[] { Plot, 6 }));
        marks.Tick(map, At(5), 90f, Acct, Block, Inner, Outer);
        Assert.That((marks.Has(Plot), marks.Has(6)), Is.EqualTo((false, true)), "group 5 hidden, the walk broke before 6");
        marks.Tick(map, At(5), 90f, Acct, Block, Inner, Outer);
        Assert.That(marks.Has(6), Is.False);
    }

    [Test]
    public void ShowStartsTheTimerAndHideOfNoneDoesNothing()
    {
        var clock = new Clock { Now = 50 };
        var destroyed = new List<object>();
        var marks = Marks(clock, new List<PlotBoundaryMarks.Mark>(), destroyed);
        var map = Field(Acct);
        marks.Hide(Plot);
        Assert.That(destroyed, Is.Empty);
        marks.Show(new CubeCellMap(), Plot, 0);
        Assert.That(marks.Has(Plot), Is.False, "a group with no cube gets no record");
        marks.Show(map, Plot, 0);
        marks.Clear();
        Assert.That((marks.GroupCount, destroyed.Count), Is.EqualTo((0, 6)));
    }
}

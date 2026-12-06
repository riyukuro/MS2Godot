using System;
using System.Collections.Generic;
using System.Numerics;
using System.Xml.Linq;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// CubeMapInformationService::FUN_1410d2fb0 (@0x1410d2fb0, cubemapinformationservice_3.cpp:3525-3560), the manufacture
/// dialog's and precheck's workbench count (uimanufacturedialog.cpp:689, manufacturemanager.cpp:327): the owner's first plot
/// group, the cells up to the height above its map cubes, the cubes whose item has the category's icon code.
/// </summary>
public class CubeWorkbenchCountTests
{
    const long Acct = 1001, Other = 2002;
    const int Field = 2000001, MapId = 0, Bench = 0x1d, Desk = 50400001, Chair = 50400002, Floor = 50100001;

    CubeCellMap map;
    UgcMapTable ugc;

    static int IconOf(int id) => id switch { Desk => Bench, Chair => 0x1c, _ => 0 };
    static CubeItemInfo Item(int id) => new() { ItemId = id, Count = 1 };

    [SetUp]
    public void SetUp()
    {
        map = new CubeCellMap();
        // group 1 at x 0-1 and group 2 at x 5-6, both a 2 x 2 floor at z 0
        foreach (var (group, x0) in new[] { (1, 0), (2, 5) })
            for (int x = x0; x < x0 + 2; x++)
                for (int y = 0; y < 2; y++)
                    map.AddMapCube((x, y, 0), new Vector3(x * 150, y * 150, 0), new CubeTraits { Kind = 1, Group = group });
        map.SetHome(Acct, 10, 4, hasInfo: true);
        ugc = new UgcMapTable(new Dictionary<int, XDocument>
        {
            [Field] = XDocument.Parse("<ugcmap><group no=\"1\" heightLimit=\"2\"/><group no=\"2\" heightLimit=\"3\"/></ugcmap>"),
        });
    }

    void Owners(params (int Group, long Owner)[] rows)
    {
        var owners = new LoadCubesPlots.PlotOwner[rows.Length];
        for (int i = 0; i < rows.Length; i++) owners[i] = new LoadCubesPlots.PlotOwner(rows[i].Group, MapId, "", rows[i].Owner);
        map.Plots.Apply(new LoadCubesPlots(LoadCubesPlots.ModeOwners, Array.Empty<(int, byte)>(), owners, Array.Empty<LoadCubesPlots.PlotSale>()));
    }

    void Put(int x, int y, int z, int item) =>
        Assert.That(map.Place(CubeCell.Key(x, y, z), Item(item), _ => true, 0, 1, MapId), Is.True);

    int Count(int category = Bench, bool indoor = false, int field = Field) =>
        map.WorkbenchCount(Acct, category, MapId, indoor, ugc, field, IconOf);

    [Test]
    public void OwnPlotWorkbenchesWithinTheHeightCount()
    {
        Owners((1, Acct));
        Put(0, 0, 1, Desk);
        Put(1, 1, 2, Desk);
        Put(0, 1, 1, Chair);    // another category
        Put(1, 0, 3, Desk);     // above group 1's height limit (2)
        Assert.That(Count(), Is.EqualTo(2));
        Assert.That(Count(0x1c), Is.EqualTo(1));
        // indoors the house height (4) counts instead
        Assert.That(Count(indoor: true), Is.EqualTo(3));
    }

    [Test]
    public void NoWorkbenchOutsideTheOwnPlotOrWithoutTheFieldsUgcMap()
    {
        // the old dialog read every workbench as missing; the census finds it on the own plot only
        Put(0, 0, 1, Desk);
        Assert.That(Count(), Is.Zero, "no owner row");
        Owners((1, Other));
        Assert.That(Count(), Is.Zero, "another account's plot");
        Owners((1, Acct));
        Assert.That(Count(), Is.EqualTo(1));
        Assert.That(Count(field: Field + 1), Is.Zero, "no UGC map for the field (f218 null)");
        Assert.That(map.WorkbenchCount(Acct, Bench, MapId, false, null, Field, IconOf), Is.Zero);
    }

    [Test]
    public void OnlyTheLowestOwnGroupIsCounted()
    {
        // fd8 is a std::map: the walk takes the lowest group the account owns and stops there
        Owners((1, Acct), (2, Acct));
        Put(5, 0, 1, Desk);
        Assert.That(Count(), Is.Zero, "group 2's bench is not counted while group 1 is the account's");
        Owners((1, Other), (2, Acct));
        Assert.That(Count(), Is.EqualTo(1), "group 1 is another account's: group 2 is the first own one");
    }

    [Test]
    public void AGroupTheUgcMapDoesNotListIsSkipped()
    {
        ugc = new UgcMapTable(new Dictionary<int, XDocument>
        {
            [Field] = XDocument.Parse("<ugcmap><group no=\"2\" heightLimit=\"3\"/></ugcmap>"),
        });
        Owners((1, Acct), (2, Acct));
        Put(5, 0, 3, Desk);
        Assert.That(Count(), Is.EqualTo(1));
    }

    [Test]
    public void ACubeAwayIsNotSeen()
    {
        Owners((1, Acct));
        Put(0, 0, 1, Desk);
        Assert.That(map.SendAway(CubeCell.Key(0, 0, 1), 1000, 0), Is.True);
        Assert.That(Count(), Is.Zero);
    }
}

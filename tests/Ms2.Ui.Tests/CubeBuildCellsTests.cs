using System;
using System.Collections.Generic;
using System.Numerics;
using System.Xml.Linq;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// MyPC::FUN_14152feb0's plot test (mypc.cpp:4156-4166): FUN_1410cd440 (@0x1410cd440, cubemapinformationservice_3.cpp:5724-5808)
/// marks the cells around the plots the pc may build on, and FUN_1410cdd80 (@0x1410cdd80, :2340-2353) finds the pc's cell
/// among them; off them the build mode ask is refused with notice 0x3c.
/// </summary>
public class CubeBuildCellsTests
{
    const long Acct = 1001, Other = 2002;
    const int Field = 2000062, MapId = 7;

    static CubeCellMap Map(long owner)
    {
        var map = new CubeCellMap();
        // a 3 x 3 ground plot at x, y 10..12, z 0, group 1
        for (int x = 10; x <= 12; x++)
            for (int y = 10; y <= 12; y++)
                map.AddMapCube((x, y, 0), new Vector3(x * 150, y * 150, 0), new CubeTraits { Kind = 1, Group = 1 });
        map.Plots.Apply(new LoadCubesPlots(LoadCubesPlots.ModeOwners, Array.Empty<(int, byte)>(),
            new[] { new LoadCubesPlots.PlotOwner(1, MapId, "", owner) }, Array.Empty<LoadCubesPlots.PlotSale>()));
        return map;
    }

    static UgcMapTable Table(int sellType = 0, int heightLimit = 3) => new(new Dictionary<int, XDocument>
    {
        [Field] = XDocument.Parse($"<ugcmap><group no=\"1\" sellType=\"{sellType}\" heightLimit=\"{heightLimit}\"/></ugcmap>"),
    });

    static Vector3 At(int x, int y, int z) => new(x * 150, y * 150, z * 150);

    [Test]
    public void ThePcOnItsOwnPlotMayAskTheBuildModeAndOffItMayNot()
    {
        var map = Map(Acct);
        map.RebuildBuildCells(Acct, _ => false, MapId, indoor: false, Table(), Field);
        Assert.That(map.InBuildCells(At(11, 11, 1)), Is.True, "standing on the plot");
        Assert.That(map.InBuildCells(At(13, 11, 1)), Is.True, "one cell past the plot's edge is still marked (3 x 3)");
        Assert.That(map.InBuildCells(At(11, 11, 4)), Is.True, "heightLimit 3: z up to 3 + 1");
        Assert.That(map.InBuildCells(At(11, 11, 5)), Is.False, "above the height");
        Assert.That(map.InBuildCells(At(30, 30, 1)), Is.False, "a town cell far from any plot");
    }

    [Test]
    public void AnotherAccountsPlotOrASalePlotMarksNothing()
    {
        var other = Map(Other);
        other.RebuildBuildCells(Acct, _ => false, MapId, indoor: false, Table(), Field);
        Assert.That(other.InBuildCells(At(11, 11, 1)), Is.False, "another account's plot");
        other.RebuildBuildCells(Acct, id => id == Other, MapId, indoor: false, Table(), Field);
        Assert.That(other.InBuildCells(At(11, 11, 1)), Is.True, "the house owner or second owner pass");

        var sale = Map(Acct);
        sale.RebuildBuildCells(Acct, _ => false, MapId, indoor: false, Table(sellType: 1), Field);
        Assert.That(sale.InBuildCells(At(11, 11, 1)), Is.False, "sellType 1 group (FUN_1408a0890 flag set)");
        sale.RebuildBuildCells(Acct, _ => false, MapId, indoor: false, null, Field);
        Assert.That(sale.InBuildCells(At(11, 11, 1)), Is.False, "no UGC map for the field");
    }

    [Test]
    public void AFieldWithoutPlotsMarksNothing()
    {
        var map = new CubeCellMap();
        map.RebuildBuildCells(Acct, _ => false, MapId, indoor: false, Table(), Field);
        Assert.That(map.InBuildCells(At(0, 0, 0)), Is.False);
    }
}

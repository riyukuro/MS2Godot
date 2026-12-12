using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The plot tables of CSceneStateGame::OnLoadCubes modes 1-3 (@0x141728110, scenestategame.cpp:10902-10944).</summary>
public class CubePlotsTests
{
    static LoadCubesPlots States(params (int, byte)[] s) => new(LoadCubesPlots.ModeStates, s, [], []);
    static LoadCubesPlots Owners(params LoadCubesPlots.PlotOwner[] o) => new(LoadCubesPlots.ModeOwners, [], o, []);
    static LoadCubesPlots Sales(params LoadCubesPlots.PlotSale[] s) => new(LoadCubesPlots.ModeSales, [], [], s);

    [Test]
    public void ModeOneAddsEachPlotOnceAndDropsItsState()
    {
        // FUN_1410bbc00 (cubemapinformationservice_3.cpp:1006-1013): an empty fd8 entry for a missing plot; the state is unused
        var plots = new CubePlots();
        plots.Apply(States((7, 1), (7, 0), (-3, 1)));
        Assert.That((plots.PlotCount, plots.HasPlot(7), plots.HasPlot(-3), plots.HasPlot(1)), Is.EqualTo((2, true, true, false)));
        Assert.That((plots.FindOwner(7, 0), plots.SaleState(7, 0)), Is.EqualTo(((CubePlots.Owner)null, ((byte, long)?)null)));
    }

    [Test]
    public void ModeTwoOverwritesAPairsOwnerInPlaceAndKeepsTheFirstOwnerOfAnId()
    {
        var plots = new CubePlots();
        plots.Apply(Owners(new(4, 101, "a", 10), new(5, 102, "b", 10)));
        var first = plots.FindOwner(4, 101);
        Assert.That((first.OwnerId, first.Name), Is.EqualTo((10L, "a")));
        // AddOwner (:1334-1338): the id is held, so (5, 102)'s owner is not put in f148
        Assert.That((plots.OwnerIdCount, plots.FindOwnerById(10)), Is.EqualTo((1, first)));
        Assert.That(plots.FindOwner(5, 102).Name, Is.EqualTo("b"));

        // SetCubeOwner (ugcmapdata_1.cpp:252-266): a known pair's owner is overwritten in place, so f148 sees the new values
        plots.Apply(Owners(new LoadCubesPlots.PlotOwner(4, 101, "c", 11)));
        Assert.That(plots.FindOwner(4, 101), Is.SameAs(first));
        Assert.That((first.OwnerId, first.Name), Is.EqualTo((11L, "c")));
        Assert.That(plots.FindOwnerById(10), Is.SameAs(first));
        Assert.That((plots.OwnerIdCount, plots.FindOwnerById(11)), Is.EqualTo((2, first)));
    }

    [Test]
    public void ModeThreeSetsAPairsSaleStateAndValue()
    {
        // SetSaleState (cubemapinformationservice_3.cpp:2255-2265): made on first use, then overwritten
        var plots = new CubePlots();
        plots.Apply(Sales(new LoadCubesPlots.PlotSale(5, 102, 2, 900)));
        Assert.That(plots.SaleState(5, 102), Is.EqualTo(((byte)2, 900L)));
        plots.Apply(Sales(new LoadCubesPlots.PlotSale(5, 102, 1, -1)));
        Assert.That(plots.SaleState(5, 102), Is.EqualTo(((byte)1, -1L)));
        Assert.That(plots.SaleState(5, 103), Is.Null);
        Assert.That(plots.PlotCount, Is.EqualTo(0));
    }

    [Test]
    public void SaleStateMakesThePairsRecordThenOverwritesIt()
    {
        // SetSaleState (@0x1410c7a50, cubemapinformationservice_3.cpp:2255-2266), ResponseCube 0x16
        var plots = new CubePlots();
        plots.SetSaleState(1101, 3, 1, 50);
        Assert.That(plots.SaleState(1101, 3), Is.EqualTo(((byte)1, 50L)));
        plots.SetSaleState(1101, 3, 2, 0);
        Assert.That((plots.SaleState(1101, 3), plots.SaleState(1101, 4)), Is.EqualTo((((byte, long)?)((byte)2, 0L), ((byte, long)?)null)));
    }

    [Test]
    public void PlotReleaseNeedsThePlotItsOwnerAndItsSalePost()
    {
        // FUN_1410c44b0 (cubemapinformationservice_3.cpp:2553-2580), ResponseCube 5: fd8 plot, owner, ff8 sale post, each an
        // early return; then the owner is handed out before RemoveCubeOwner / RemoveOwner (:2570-2580)
        var plots = new CubePlots();
        plots.Apply(States((1101, 0)));
        plots.SetOwner(1101, 3, "a", 77);
        int calls = 0;
        bool post = false;
        CubePlots.Owner seen = null;
        bool keptDuring = false;
        bool Remove(int plot, int block) => plots.RemoveOwner(plot, block, _ => post, o =>
        {
            calls++; seen = o; keptDuring = plots.FindOwner(1101, 3) == o && plots.FindOwnerById(77) == o;
        });

        Assert.That((Remove(1202, 3), Remove(1101, 4), calls), Is.EqualTo((false, false, 0)));   // no plot; no owner
        Assert.That((Remove(1101, 3), calls, plots.FindOwner(1101, 3)?.OwnerId), Is.EqualTo((false, 0, (long?)77)));   // no post
        post = true;
        var owner = plots.FindOwner(1101, 3);
        Assert.That((Remove(1101, 3), calls, seen, keptDuring), Is.EqualTo((true, 1, owner, true)));
        Assert.That((plots.FindOwner(1101, 3), plots.FindOwnerById(77)), Is.EqualTo(((CubePlots.Owner)null, (CubePlots.Owner)null)));
        Assert.That((Remove(1101, 3), calls), Is.EqualTo((false, 1)));
    }
}

using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>CGameRule's housing sale rates (m_6b0 contract, m_6d0 extension; GetUgcMapContractSaleRate /
/// GetUgcMapExtensionSaleRate) as the game event list sets them (GameEventManagerCli Add, Remove, Update and Clear with
/// GameEventUGCMapContractSale / GameEventUGCMapExtensionSale's OnStart and vfunc_6).</summary>
public class UgcMapSaleRuleTests
{
    static GameEventMessage Events(byte kind, params UgcMapSaleEvent[] e) =>
        new(kind, Array.Empty<ShutdownInteractObjectEvent>(), Array.Empty<int>(), false) { UgcMapSaleEvents = e };

    static GameEventMessage Removed(params int[] ids) =>
        new(2, Array.Empty<ShutdownInteractObjectEvent>(), ids, false);

    [Test]
    public void EachKindKeepsItsLargestRunningRate()
    {
        var r = new UgcMapSaleRule();
        Assert.That((r.ContractRate, r.ExtensionRate), Is.EqualTo((0u, 0u)), "no event");
        r.Apply(Events(0, new UgcMapSaleEvent(5, 2000, false), new UgcMapSaleEvent(6, 3000, false), new UgcMapSaleEvent(7, 1000, true)));
        Assert.That((r.ContractRate, r.ExtensionRate), Is.EqualTo((3000u, 1000u)), "the largest per kind, the kinds apart");
        r.Apply(Events(1, new UgcMapSaleEvent(5, 5000, false)));
        Assert.That(r.ContractRate, Is.EqualTo(3000u), "an id already held is not started again");
        r.Apply(Removed(99));
        Assert.That((r.ContractRate, r.ExtensionRate), Is.EqualTo((3000u, 1000u)), "an id not held: nothing");
        r.Apply(Removed(6));
        Assert.That(r.ContractRate, Is.EqualTo(2000u), "the largest of the rest");
        r.Apply(Events(3, new UgcMapSaleEvent(7, 4000, true)));
        Assert.That(r.ExtensionRate, Is.EqualTo(4000u), "an update replaces the held event's rate");
        r.Apply(Removed(5, 7));
        Assert.That((r.ContractRate, r.ExtensionRate), Is.EqualTo((0u, 0u)), "no event left");
    }

    [Test]
    public void ANewGameSceneEndsEveryEvent()
    {
        var r = new UgcMapSaleRule();
        r.Apply(Events(3, new UgcMapSaleEvent(8, 4000, false), new UgcMapSaleEvent(9, 500, true)));
        Assert.That((r.ContractRate, r.ExtensionRate), Is.EqualTo((4000u, 500u)), "an update of an id not held starts it");
        r.Clear();
        Assert.That((r.ContractRate, r.ExtensionRate), Is.EqualTo((0u, 0u)));
    }

    [Test]
    public void TheContractRateCutsAMesoPlotPrice()
    {
        // FUN_1408a09d0 (ugcmapdata_1.cpp:181-199): price - price * rate / 10000 for a meso or merat item
        var doc = System.Xml.Linq.XDocument.Parse("""
            <ugcmap>
              <group no="1" contractPrice="100000" contractPriceItemCode="90000001" extensionPrice="30000" extensionPriceItemCode="90000001" />
              <group no="2" contractPrice="100000" contractPriceItemCode="30000001" />
            </ugcmap>
            """);
        var maps = new Ms2.Formats.World.UgcMapTable(new Dictionary<int, System.Xml.Linq.XDocument> { [61000001] = doc });
        var r = new UgcMapSaleRule();
        r.Apply(Events(0, new UgcMapSaleEvent(5, 2500, false), new UgcMapSaleEvent(6, 1000, true)));
        bool meso(int id) => id == 90000001;
        Assert.That(maps.Price(61000001, 1, false, meso, r.ContractRate), Is.EqualTo((90000001, 75000L)), "a quarter off the contract");
        Assert.That(maps.Price(61000001, 1, true, meso, r.ExtensionRate), Is.EqualTo((90000001, 27000L)), "a tenth off the extension");
        Assert.That(maps.Price(61000001, 2, false, meso, r.ContractRate), Is.EqualTo((30000001, 100000L)), "another item: no cut");
    }
}

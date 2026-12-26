using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The recorded global shop lists (needs MS2_SNIFFS and the global item data).</summary>
[DataFixture]
[NonParallelizable]
public class GlobalShopListRecordedTests
{
    /// <summary>Every recorded global shop list ends with its last entry; how many entries have a buy period is only written out.</summary>
    [Test]
    [GameData("gms2")]   // the recorded items are the global game's
    public void EveryRecordedShopListIsReadToItsEnd()
    {
        var all = Gms2Sniffs.Inbound("gms2", ProtocolProfile.Gms2.Number(Inbound.Shop));
        if (all.Count == 0) Assert.Ignore("no recorded sessions");
        int lists = 0, entries = 0, periods = 0;
        var bad = new List<string>();
        Gms2Sniffs.WithGms2ItemData(() => {
            foreach (var (file, data) in all) {
                if (data.Length == 0 || data[0] != 1) continue;
                var r = new ByteReader(data);
                lists++;
                try {
                    var got = ShopPacket.Read(r, ProtocolProfile.Gms2).Products;
                    entries += got.Count; periods += got.Count(p => p.Period != null);
                    if (r.Available != 0) bad.Add($"{file}: {r.Available} left");
                } catch (Exception e) { bad.Add($"{file}: {e.Message}"); }
            }
        });
        TestContext.Out.WriteLine($"{lists} lists, {entries} entries, {periods} with a buy period, {bad.Count} not read to the end");
        Assert.That(bad, Is.Empty, string.Join("\n", bad.Take(5)));
    }
}

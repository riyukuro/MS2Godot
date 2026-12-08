using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2Godot.Movement;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// LoadRiding (@0x140784a20) reads every &lt;riding&gt; row of Xml riding/%08d.xml that IsElementAvailable accepts and keeps the
/// last one. The GMS2 data holds a second NA row for mounts 50600143, 50600227, 50600248, 50600294, 50600295 and 50600297 (run
/// speeds 4.6 / 6.5 against the default row's 5.25 / 7) and an NA row after a CN row for 50600236.
/// </summary>
[DataFixture]
public class RideDataLocaleTests
{
    [Test]
    [GameData]
    public void EveryMountLoadsTheLastAvailableRow()
    {
        using var packs = new PackSet(DataSets.Dir());
        var bad = new List<string>();
        int multi = 0;
        foreach (var e in packs.List("Xml").Where(n => n.StartsWith("riding/") && n.EndsWith(".xml") && n.Count(c => c == '/') == 1))
        {
            if (!int.TryParse(e[7..^4], out int id)) continue;
            var rows = PackXml.Parse(packs.Read("Xml", e)).Root?.Elements("riding").Where(r => FeatureElements.IsAvailable(packs, r)).ToList();
            if (rows == null || rows.Count == 0) continue;
            if (rows.Count > 1) multi++;
            var b = rows[^1].Element("basic");
            if (b == null) continue;
            var d = RideData.Load(packs, id);
            float run = float.Parse((string)b.Attribute("runSpeed") ?? "0", System.Globalization.CultureInfo.InvariantCulture);
            if (Math.Abs(d.RunSpeed - run) > 1e-4f) bad.Add($"{id}: runSpeed {d.RunSpeed} expected {run}");
        }
        TestContext.Out.WriteLine($"{multi} mounts with more than one available row");
        Assert.That(bad, Is.Empty, string.Join("; ", bad.Take(10)));
        if (LobbyFeatures.LocaleOf(packs) == "NA") Assert.That(multi, Is.EqualTo(7), "the GMS2 data's mounts with a second available row");
    }

    /// <summary>Passengers::FUN_140784010 checks each &lt;passenger&gt; with IsElementAvailable: a seat of another locale is not a seat.</summary>
    [Test]
    [GameData]
    public void SeatsOfAnotherLocaleAreSkipped()
    {
        using var packs = new PackSet(DataSets.Dir());
        string other = LobbyFeatures.LocaleOf(packs) == "KR" ? "NA" : "KR";
        var riding = System.Xml.Linq.XElement.Parse(
            $"<riding><passengers><passenger passengerID=\"1\"/><passenger passengerID=\"2\" locale=\"{other}\"/></passengers></riding>");
        Assert.That(RideData.AvailableSeats(packs, riding).Select(p => (string)p.Attribute("passengerID")), Is.EqualTo(new[] { "1" }));
    }
}

using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The fields that carry a house (a UGC map: an xblock named "..._UGC") and the field type the house layer keys on: the
/// run-time cubes (world/FieldCubes) index a field's map cubes only when its CFieldData map type is
/// <see cref="Hud.HomeMenuEntry.HomeMapType"/>, while the area rule runs on any field whose LoadUgcMap carries house info
/// (CSceneStateGame::OnLoadUgcMap, scenestategame.cpp:2264 / :2310, no map-type test). The Maple2 server sends house info only
/// for a home instance field (LoadUgcMapPacket.LoadHome), so the two agree when every UGC-named field is a house map type.
/// </summary>
[NonParallelizable]
public class HomeFieldMapTypeTests
{
    [TestCase("MS2_DATA")]
    [TestCase("MS2_GMS2_DATA")]
    public void EveryUgcNamedFieldIsAHouseMapType(string variable)
    {
        var d = Environment.GetEnvironmentVariable(variable);
        if (string.IsNullOrEmpty(d) || !Directory.Exists(d)) Assert.Ignore($"{variable} is not set");
        using var packs = new PackSet(d);
        var other = new List<string>();
        int ugc = 0;
        foreach (var fd in FieldData.Document(packs).Root!.Elements("fieldData"))
        {
            var xb = (string)FieldData.DefaultEnvironment(fd)?.Element("xblock")?.Attribute("name");
            if (xb == null || (int?)fd.Attribute("id") is not int id) continue;
            if (xb.IndexOf("ugc", StringComparison.OrdinalIgnoreCase) < 0) continue;
            ugc++;
            int type = FieldData.FromEntry(fd).MapType;
            if (type != Hud.HomeMenuEntry.HomeMapType) other.Add($"{id} {xb} map type {type}");
        }
        TestContext.Progress.WriteLine($"{variable}: {ugc} UGC-named fields, {other.Count} not map type {Hud.HomeMenuEntry.HomeMapType}: {string.Join("; ", other)}");
        Assert.That(ugc, Is.GreaterThan(0));
        Assert.That(other, Is.Empty);
    }
}

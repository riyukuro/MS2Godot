using Ms2.Formats.Pack;
using Ms2.Ui;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

public class LobbyFeaturesTests
{
    // a client folder with loose feature tables only (the client reads a loose Xml/table file before the pack entry)
    static string Client(string root, int server, int chat)
    {
        Directory.CreateDirectory(Path.Combine(root, "Resource"));
        var table = Path.Combine(root, "Xml", "table");
        Directory.CreateDirectory(table);
        File.WriteAllText(Path.Combine(table, "feature_setting.xml"), $"<ms2><setting type=\"Live\" KR=\"{server}\"/></ms2>");
        File.WriteAllText(Path.Combine(table, "feature.xml"), $"<ms2><feature name=\"Chat\" KR=\"{chat}\"/></ms2>");
        return root;
    }

    /// <summary>The lobby's server line names the channel, except in the global client.</summary>
    [TestCase(0, 3, "Aria <font size='15'>| CH.3</font>")]
    [TestCase(0, 0, "Aria <font size='15'>| CH.1</font>")]
    [TestCase(2, 3, "Aria")]
    public void TheServerLineNamesTheChannelOutsideTheGlobalClient(int region, int channel, string line) =>
        Assert.That(LobbyFeatures.ServerLine("Aria", channel, region), Is.EqualTo(line));

    /// <summary>
    /// table/feature.xml's names that are off: a level above the Live server type's, or one left at zero (which
    /// CFeatureManager::LoadFeature skips, featuremanager.cpp:804). The HUD's feature filter uses this set (StubHudData), so
    /// a feature the data leaves on (LapentaFrontierQuest, level 39 under Live) is not dropped by a hand-written list.
    /// </summary>
    [Test]
    public void DisabledIsTheTablesOffFeatures()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ms2-features-off-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(dir, "Resource"));
            var table = Path.Combine(dir, "Xml", "table");
            Directory.CreateDirectory(table);
            File.WriteAllText(Path.Combine(table, "feature_setting.xml"), "<ms2><setting type=\"Live\" KR=\"30\"/></ms2>");
            File.WriteAllText(Path.Combine(table, "feature.xml"),
                "<ms2><feature name=\"On\" KR=\"9\"/><feature name=\"Zero\" KR=\"0\"/><feature name=\"None\"/>" +
                "<feature name=\"Above\" KR=\"31\"/><feature name=\"Edge\" KR=\"30\"/></ms2>");
            var packs = new PackSet(dir);
            Assert.That(LobbyFeatures.Enabled(packs), Is.EquivalentTo(new[] { "On", "Edge" }));
            Assert.That(LobbyFeatures.Disabled(packs), Is.EquivalentTo(new[] { "Zero", "None", "Above" }));
            Assert.That(LobbyFeatures.IsEnabled(packs, "On"), Is.True);
            Assert.That(LobbyFeatures.IsEnabled(packs, "Edge"), Is.True, "a level equal to the server type's is on");
            Assert.That(LobbyFeatures.IsEnabled(packs, "Above"), Is.False);
            Assert.That(LobbyFeatures.IsEnabled(packs, "Zero"), Is.False);
            Assert.That(LobbyFeatures.IsEnabled(packs, "Missing"), Is.False, "an unknown name is off, as the client answers");
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    /// <summary>
    /// CFileSystem::LoadXmlFile (filesystem.cpp:393) and CPackFile::Read (ms2filestring.cpp:357-360): loose base, then loose
    /// locale copy, then packed locale copy before packed base.
    /// </summary>
    [Test]
    public void XmlLookupChecksPackedLocaleBeforePackedBase()
    {
        var seen = new List<string>();
        string Read(string source, Dictionary<string, string> files, string path)
        {
            seen.Add(source + ":" + path);
            return files.TryGetValue(path, out var text) ? text : null;
        }
        var packed = new Dictionary<string, string>
        {
            ["table/kr/feature.xml"] = "packed-locale",
            ["table/feature.xml"] = "packed-base",
        };
        var empty = new Dictionary<string, string>();
        Assert.That(LobbyFeatures.ResolveXml("table/feature.xml", "KR", p => Read("loose", empty, p), p => Read("pack", packed, p)),
            Is.EqualTo("packed-locale"));
        Assert.That(seen, Is.EqualTo(new[]
        {
            "loose:table/feature.xml",
            "loose:table/kr/feature.xml",
            "pack:table/kr/feature.xml",
        }));
    }

    [Test]
    public void EachClientFolderKeepsItsOwnLevels()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ms2-features-" + Guid.NewGuid().ToString("N"));
        try
        {
            var on = new PackSet(Client(Path.Combine(dir, "on"), server: 3, chat: 2));
            var off = new PackSet(Client(Path.Combine(dir, "off"), server: 1, chat: 2));
            Assert.That(LobbyFeatures.IsEnabled(on, "Chat"), Is.True);
            Assert.That(LobbyFeatures.IsEnabled(off, "Chat"), Is.False, "the second client's server level, not the first's");
            Assert.That(LobbyFeatures.LevelOf(off, "Chat"), Is.EqualTo(2));
            Assert.That(LobbyFeatures.Stamp(on), Is.Not.EqualTo(LobbyFeatures.Stamp(off)));
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }
}

[NonParallelizable]
public class StubHudDataFeaturesTests
{
    static string MakeClient(string root, int server, string featuresXml)
    {
        Directory.CreateDirectory(Path.Combine(root, "Resource"));
        var table = Path.Combine(root, "Xml", "table");
        Directory.CreateDirectory(table);
        File.WriteAllText(Path.Combine(table, "feature_setting.xml"), $"<ms2><setting type=\"Live\" KR=\"{server}\"/></ms2>");
        File.WriteAllText(Path.Combine(table, "feature.xml"), $"<ms2>{featuresXml}</ms2>");
        return root;
    }

    /// <summary>
    /// StubHudData.FeaturesOn/FeaturesOff clear and return empty sets when Settings.DataDir becomes empty or points to an
    /// unreadable folder (never returning a previous folder's stale sets), and reload when switching to another folder.
    /// </summary>
    [Test]
    public void FeaturesClearOnEmptyOrFailedDataDirAndReloadOnSwitch()
    {
        var root = Path.Combine(Path.GetTempPath(), "ms2-stubhud-features-" + Guid.NewGuid().ToString("N"));
        string prevDir = Ms2Godot.Settings.DataDir;
        try
        {
            var dirA = MakeClient(Path.Combine(root, "a"), 10, "<feature name=\"AlphaOn\" KR=\"5\"/><feature name=\"AlphaOff\" KR=\"20\"/>");
            var dirB = MakeClient(Path.Combine(root, "b"), 10, "<feature name=\"BetaOn\" KR=\"5\"/><feature name=\"BetaOff\" KR=\"20\"/>");
            var dirBad = Path.Combine(root, "missing-resource");
            Directory.CreateDirectory(dirBad);

            var hud = Ms2Godot.Ui.StubHudData.Instance;
            Ms2Godot.Settings.DataDir = dirA;
            Assert.That(hud.FeaturesOn, Is.EquivalentTo(new[] { "AlphaOn" }));
            Assert.That(hud.FeaturesOff, Is.EquivalentTo(new[] { "AlphaOff" }));

            // Empty DataDir must clear and return empty sets (not dirA's stale sets)
            Ms2Godot.Settings.DataDir = "";
            Assert.That(hud.FeaturesOn, Is.Empty, "empty DataDir must return empty FeaturesOn");
            Assert.That(hud.FeaturesOff, Is.Empty, "empty DataDir must return empty FeaturesOff");

            Ms2Godot.Settings.DataDir = null;
            Assert.That(hud.FeaturesOn, Is.Empty, "null DataDir must return empty FeaturesOn");
            Assert.That(hud.FeaturesOff, Is.Empty, "null DataDir must return empty FeaturesOff");

            // Reloading dirA after clearing works cleanly
            Ms2Godot.Settings.DataDir = dirA;
            Assert.That(hud.FeaturesOn, Is.EquivalentTo(new[] { "AlphaOn" }));

            // Failed load (no Resource/ subdir -> PackSet throws) must clear and return empty sets
            Ms2Godot.Settings.DataDir = dirBad;
            Assert.That(hud.FeaturesOn, Is.Empty, "failed DataDir load must return empty FeaturesOn");
            Assert.That(hud.FeaturesOff, Is.Empty, "failed DataDir load must return empty FeaturesOff");

            // Switching to another valid folder loads its own sets
            Ms2Godot.Settings.DataDir = dirB;
            Assert.That(hud.FeaturesOn, Is.EquivalentTo(new[] { "BetaOn" }));
            Assert.That(hud.FeaturesOff, Is.EquivalentTo(new[] { "BetaOff" }));
        }
        finally
        {
            Ms2Godot.Settings.DataDir = prevDir;
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }
}

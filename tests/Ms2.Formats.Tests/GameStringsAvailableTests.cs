using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Ui;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// CScriptTable::Load (client/ms2/scripttable.cpp:83) and CLoadingDescriptionTable::LoadXml (via FUN_14028faa0) skip every row
/// where IsElementAvailable (@0x14028f710) returns false. The KMS string tables hold rows of another locale (the script texts
/// 2449+ NA rows) and rows of a feature the data lacks (loading tips), which must not load.
/// </summary>
[DataFixture]
public class GameStringsAvailableTests
{
    [Test]
    [GameData]
    public void ScriptAndTipRowsAreFilteredByLocaleAndFeature()
    {
        using var packs = new PackSet(DataSets.Dir());
        var text = new GameStrings(packs, "kr");
        bool kr = LobbyFeatures.LocaleOf(packs) == "KR";

        foreach (var (prefix, element) in new[] { ("scriptnpc", "key"), ("scriptquest", "key"), ("loadingdescription", "tip") })
        {
            var all = text.Rows(prefix, element).ToList();
            var kept = text.Rows(prefix, element, available: true).ToList();
            Assert.That(kept.All(e => FeatureElements.IsAvailable(packs, e)), Is.True, prefix + ": every kept row is available");
            Assert.That(kept.Count, Is.EqualTo(all.Count(e => FeatureElements.IsAvailable(packs, e))), prefix);
            if (kr) Assert.That(kept.Count, Is.LessThan(all.Count), prefix + ": the KR data holds rows of another locale or feature that are skipped");
            else Assert.That(kept.Count, Is.EqualTo(all.Count), prefix + ": the GMS2 data holds none");
        }
    }

    [Test]
    [GameData]
    public void LoadingTipsSkipFeatureGatedRows()
    {
        using var packs = new PackSet(DataSets.Dir());
        var text = new GameStrings(packs, "kr");
        string locale = LobbyFeatures.LocaleOf(packs);
        var expect = new HashSet<string>();
        int n = 0;
        foreach (var t in text.Rows("loadingdescription", "tip"))
        {
            var loc = (string)t.Attribute("locale");
            if (!string.IsNullOrEmpty(loc) && !string.Equals(loc, locale, StringComparison.OrdinalIgnoreCase)) continue;
            if (!FeatureElements.IsAvailable(packs, t)) continue;
            var id = (string)t.Attribute("id");
            if (id != null && expect.Add(id) && !string.IsNullOrEmpty((string)t.Attribute("text"))) n++;
        }
        Assert.That(new LoadingTipTable(packs, text, null, locale).Count, Is.EqualTo(n));
    }
}

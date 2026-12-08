using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Ui;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// CReactorDataTable::LoadReactors (@0x14076b2e0, commonfiles/reactordata.cpp:275): each &lt;reactor&gt; row of
/// table/reactor.xml is gated by IsElementAvailable (@0x14028f710, commonutil.cpp:1047) so another locale's row
/// cannot overwrite the active locale's reactor or leak foreign reactor ids.
/// </summary>
[DataFixture]
public class ReactorTableTests
{
    [Test]
    [GameData]
    public void ReactorTableAppliesLocaleAndFeatureFilter()
    {
        using var packs = new PackSet(DataSets.Dir());
        var table = new ReactorTable(packs);
        string locale = LobbyFeatures.LocaleOf(packs);

        if (locale == "KR")
        {
            Assert.That(table.Count, Is.EqualTo(3), "only KR rows 10000000..10000002");
            Assert.That(table.Get(10000000)?.GameEventId, Is.EqualTo(900051u));
            Assert.That(table.Get(10000001)?.GameEventId, Is.EqualTo(900051u));
            Assert.That(table.Get(10000002)?.GameEventId, Is.EqualTo(900080u), "KR event 900080 must not be overwritten by NA's 900070");
            Assert.That(table.Get(10000003), Is.Null, "CN row excluded on KR");
            Assert.That(table.Get(10000004), Is.Null, "CN row excluded on KR");
            Assert.That(table.Get(10000005), Is.Null, "CN/NA row excluded on KR");
        }
        else if (locale == "NA")
        {
            Assert.That(table.Count, Is.EqualTo(2), "only NA rows 10000002 and 10000005");
            Assert.That(table.Get(10000002)?.GameEventId, Is.EqualTo(900070u));
            Assert.That(table.Get(10000005)?.GameEventId, Is.EqualTo(900071u));
            Assert.That(table.Get(10000000), Is.Null, "KR/CN row excluded on NA");
            Assert.That(table.Get(10000001), Is.Null, "KR/CN row excluded on NA");
            Assert.That(table.Get(10000003), Is.Null, "CN row excluded on NA");
            Assert.That(table.Get(10000004), Is.Null, "CN row excluded on NA");
        }
        else
        {
            Assert.Fail($"Unexpected locale: {locale}");
        }
    }
}

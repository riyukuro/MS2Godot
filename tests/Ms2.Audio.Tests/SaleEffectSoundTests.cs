using System.Linq;
using System.Text;
using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Audio.Tests;

/// <summary>
/// The sale effect (com_forsaleA_01, UGC_Test/Eff_Com_forsaleA_01.xml) has a nif part and a soundEvent part naming
/// MS2Sound/Sound/system event 09400015. No group of the event project has an event of that name (the 094000xx events are
/// Item/09400001 to 09400009), so the client's getEvent fails and it makes no sound event (CSoundEventMgr FUN_14177b3d0 /
/// FUN_14177b6a0, soundeventmgr.cpp:940-967, 975-1000: a failed getEvent logs and returns null). The effect is silent in the
/// client wherever it plays; ours, which plays nothing for a sale post without a model (Ms2.Ui.SalePosts.EffectAt), loses
/// no sound by that.
/// </summary>
[DataFixture]
public class SaleEffectSoundTests
{
    [GameData]
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    public void TheSaleEffectsSoundEventIsNotInTheEventProject(string variable)
    {
        using var packs = new PackSet(PanLevelTests.DataDir(variable));
        var xml = Encoding.UTF8.GetString(packs.Read("Xml", "effect/ugc_test/eff_com_forsalea_01.xml"));
        Assert.That(xml, Does.Contain("type=\"soundEvent\" group=\"MS2Sound/Sound/system\" event=\"09400015\""), "the effect's sound part");
        var fev = PanLevelTests.Fev(variable);
        Assert.That(fev.FindEvent("09400015", "MS2Sound/Sound/system"), Is.Null);
        Assert.That(fev.AllEvents.Where(e => e.Name == "09400015").Select(e => e.FullPath), Is.Empty, "no group has it");
        Assert.That(fev.FindEvent("09400009", "MS2Sound/Sound/Item"), Is.Not.Null, "the project is loaded and its 094000xx events found");
    }
}

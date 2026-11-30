using Ms2.Audio;
using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Audio.Tests;

/// <summary>
/// The system sound keys of the npc talk dialog (cinematiccomponent.cpp:45-47: s_nextKey, s_getItem, s_deadPanelty) are rows of
/// table/systemSound.xml that resolve to a sound, on the data of MS2_DATA and of MS2_GMS2_DATA, so PlaySystemSound has
/// something to play for each key the dialog sends.
/// </summary>
[NonParallelizable]
public class TalkDialogSystemSoundTests
{
    [TestCase("MS2_DATA")]
    [TestCase("MS2_GMS2_DATA")]
    public void EveryTalkDialogKeyResolvesToASound(string variable)
    {
        var d = Environment.GetEnvironmentVariable(variable);
        if (string.IsNullOrEmpty(d) || !Directory.Exists(d)) Assert.Ignore($"{variable} is not set");
        using var packs = new PackSet(d);
        var table = SystemSoundTable.Parse(System.Text.Encoding.UTF8.GetString(packs.Read("Xml", "table/systemsound.xml")));
        foreach (var key in new[] { "cinematic_nextkey", "cinematic_getItem", "PC_cure_deadPanelty" })
            Assert.That(table.Resolve(key, 0, 1, false), Is.Not.Null.And.Not.Empty, key);
    }
}

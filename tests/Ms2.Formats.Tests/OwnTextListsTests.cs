using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The files hold what the lists in the code held, text by text; goes with the lists.</summary>
public class OwnTextListsTests
{
    [Test]
    public void TheFilesHoldTheTextsOfTheListsInTheCode()
    {
        // four halves of two tooltips came from a table of their own (OptionTooltips)
        static Dictionary<string, string> InFile(string folder) => OwnTexts.Of(folder).Where(r => !(r.Key.Contains("_opt_turns_down_only_the_loudest") || r.Key.Contains("_opt_default_on_off_the_originals_raw_mix")
            || r.Key.Contains("_opt_makes_the_low_volume_steps") || r.Key.Contains("_opt_default_off_off_the_originals_straight"))).ToDictionary(r => r.Key, r => r.Value);
        var english = (IReadOnlyDictionary<string, string>)typeof(GameStrings).GetField("OwnFlashTextList", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        Assert.That(InFile("en"), Is.EquivalentTo(english), "en");
        Assert.That(InFile("kr"), Is.EquivalentTo(OwnKoreanText.Rows), "kr");
        Assert.That(OwnPhoneText.Languages, Has.Count.EqualTo(6));
        foreach (var (folder, rows) in OwnPhoneText.Languages) Assert.That(InFile(folder), Is.EquivalentTo(rows), folder);
        foreach (var (folder, rows) in OwnCommonWords.Rows) Assert.That(OwnTexts.CommonOf(folder), Is.EquivalentTo(rows), folder);
    }
}

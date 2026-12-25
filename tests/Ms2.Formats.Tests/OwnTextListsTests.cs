using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The text files were written from the lists that stood in the code: every key and every text is the same, both ways.</summary>
public class OwnTextListsTests
{
    // left out: the game has the same sentence under a key of its own, and the windows ask for that one
    static readonly string[] TheGames = new[] { "bag_no_trade", "bag_no_sell", "bag_no_store", "bag_no_dismantle", "bag_no_lock", "bag_search", "bag_points", "bag_picture", "shop_locked", "map_finds", "option_results" }
        .Select(k => "$s_ms2godot_" + k).ToArray();
    static Dictionary<string, string> Ours(IReadOnlyDictionary<string, string> rows) => rows.Where(r => !TheGames.Contains(r.Key)).ToDictionary(r => r.Key, r => r.Value);

    [Test]
    public void TheFilesHaveEveryTextOfTheLists()
    {
        var english = (IReadOnlyDictionary<string, string>)typeof(GameStrings).GetField("OwnFlashTextList", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null);
        Assert.That(OwnTexts.English, Is.EqualTo(Ours(english)), "en");
        Assert.That(OwnTexts.Of("kr"), Is.EqualTo(Ours(OwnKoreanText.Rows)), "kr");
        Assert.That(OwnPhoneText.Languages, Has.Count.EqualTo(6));
        foreach (var (folder, rows) in OwnPhoneText.Languages) Assert.That(OwnTexts.Of(folder), Is.EqualTo(Ours(rows)), folder);
    }
}

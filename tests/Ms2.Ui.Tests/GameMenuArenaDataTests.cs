using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The arena entry's closed season box (needs MS2_DATA; the CI's two data sets run it on both regions).</summary>
public partial class GameMenuTests
{
    /// <summary>FUN_14193b670 and the key row 400020 show GetStringByKey(s_pvp_arena_close_test_season_msg) with feature 0x4e off
    /// (uigamemenudialog.cpp:1825, keytable.cpp:816): the key resolves to text in the common table.</summary>
    [Test]
    [GameData]
    public void TheClosedSeasonBoxKeyResolvesToText()
    {
        var tables = GameTables.Shared(Packs(), "en");
        Assert.That(tables.Common(FieldShortcuts.PvpArenaClosedKey), Is.Not.Null.And.Not.Empty.And.Not.EqualTo(FieldShortcuts.PvpArenaClosedKey));
    }
}

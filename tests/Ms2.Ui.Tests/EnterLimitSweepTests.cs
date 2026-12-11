using Ms2.Formats.Pack;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The whole list of the dungeon enter refusals the server sends (FieldEntrance result 2: the limit 12 to 18 of every room; result 1;
/// the room dungeon error codes 1 to 0x21): each must show a notice with text, on both data sets. A refusal whose text comes out empty
/// is dropped by the HUD (nothing shows), so an empty text is the failure.
/// </summary>
[DataFixture]
public class EnterLimitSweepTests
{
    static readonly PerDataSet<GameTables> tablesBySet = new();
    static readonly PerDataSet<PackSet> packsBySet = new();
    static PackSet Packs() => packsBySet.Value ??= new PackSet(DataSets.Dir());
    static GameTables Tables() => tablesBySet.Value ??= GameTables.Shared(Packs(), "en");

    static string Common(GameTables t, int id) => t.Common(id) ?? "";
    static string Key(GameTables t, string k) => t.Common(k) ?? "";

    [Test, GameData]
    public void EveryRoomShowsATextForEveryLimitTheServerSends()
    {
        var t = Tables();
        int rooms = 0;
        var empty = new List<string>();
        foreach (var room in t.DungeonRooms.RoomList)
        {
            rooms++;
            for (int reason = 12; reason <= 18; reason++)
            {
                var text = EnterLimitNotice.Text(reason, room, id => Common(t, id), k => Key(t, k), id => "achievement " + id, id => "effect " + id);
                if (string.IsNullOrEmpty(text)) empty.Add($"room {room.Id} reason {reason}");
                else if (text.Contains('{')) empty.Add($"room {room.Id} reason {reason}: unfilled format in '{text}'");
            }
        }
        TestContext.Progress.WriteLine($"{DataSets.Var}: {rooms} rooms x 7 limits, {empty.Count} without a text");
        Assert.That(rooms, Is.GreaterThan(0));
        Assert.That(empty, Is.Empty, string.Join("\n", empty.Take(40)));
    }

    [Test, GameData]
    public void ARoomTheTableLacksAndTheOtherResultsShowATextToo()
    {
        var t = Tables();
        for (int reason = 12; reason <= 18; reason++)
            Assert.That(EnterLimitNotice.Text(reason, null, id => Common(t, id), k => Key(t, k)), Is.Not.Empty, "no room, reason " + reason);
        Assert.That(Common(t, 0x99d), Is.Not.Empty, "FieldEntrance result 1 (s_field_limit_admin)");
    }

    [Test, GameData]
    public void EveryRoomDungeonErrorCodeTheServerSendsShowsOrNamesWhyNot()
    {
        var t = Tables();
        var bad = new List<string>();
        for (int code = 1; code <= 0x21; code++)
        {
            var n = DungeonRoomErrorNotice.Of(code, 4, k => Key(t, k), _ => 1_700_000_000);
            if (n.Kind == RoomErrorKind.Purchase) continue;   // 6: the extra ticket prompt, a shop window
            // 0x1f to 0x21 answer the united-reward reset, which the client asks for only with feature 185 (DungeonRewardCountJoin02,
            // uidungeonhelper.cpp:273) on. Data with the feature off has no reset button, so no such answer comes; the KMS data has
            // no text for them either (the key is absent from its common strings).
            if (code is >= 0x1f and <= 0x21 && !LobbyFeatures.IsEnabled(Packs(), "DungeonRewardCountJoin02") && string.IsNullOrEmpty(n.Text)) continue;
            if (string.IsNullOrEmpty(n.Text)) bad.Add($"{DataSets.Var} code {code} ({DungeonRoomErrorNotice.KeyOf(code)}): kind {n.Kind}, no text");
        }
        Assert.That(bad, Is.Empty, string.Join("\n", bad));
    }
}

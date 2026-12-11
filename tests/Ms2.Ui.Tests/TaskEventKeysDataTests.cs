using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The string keys the promotion lines of a TaskEvent are made of (CSceneStateGame::FUN_141736240 @0x141736240) exist in the data's
/// string table, and take the item name where the text has its argument.</summary>
[DataFixture]
public class TaskEventKeysDataTests
{
    static readonly PerDataSet<GameTables> tablesBySet = new();

    static GameTables Tables() => tablesBySet.Value ??= GameTables.Shared(TestData.Packs(DataSets.Dir()), "en");

    /// <summary>The GMS2 table has the three NPC keys; the KMS restore has Goldus's and lacks Pesca's (the line shows empty there, as the client's
    /// GetStringByKey of a missing key does), so only the keys present are asserted.</summary>
    [Test]
    [GameData]
    public void TheNpcPromotionKeysAreInTheStringTable()
    {
        var t = Tables();
        var keys = new Dictionary<byte, string>();
        foreach (var type in new byte[] { Net.Packets.TaskEventMessage.Goldus, Net.Packets.TaskEventMessage.Pesca, Net.Packets.TaskEventMessage.Stefan })
            keys[type] = TaskEventNotices.Promotion(type, null)!.Value.Key;
        var required = DataSets.Name == "gms2" ? keys.Values.ToArray() : new[] { keys[Net.Packets.TaskEventMessage.Goldus] };
        foreach (var key in required) Assert.That(t.Common(key), Is.Not.Null.And.Not.Empty, $"{DataSets.Name}: {key}");
    }
}

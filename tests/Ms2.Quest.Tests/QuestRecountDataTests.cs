using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Quest.Tests;

/// <summary>
/// The condition types CQuestManager::UpdateQuestProgress counts itself (questmanager_2.cpp:1377-1429, IsConditionTypeCounted @0x14029f3b0:
/// item_exist 3, item_inven 4, meso_donation 0x49, equip_exist 0xad) over every quest of a data set: the loader keeps each of them, in
/// the file's order, with the code the recount reads (the item id of types 3 and 4, the id list of type 0xad).
/// </summary>
[DataFixture]
public class QuestRecountDataTests
{
    [Test]
    [GameData]
    public void EveryUncountedConditionOfTheDataIsKeptWithTheCodeTheRecountReads()
    {
        var packs = new PackSet(DataSets.Dir());
        var (table, rows) = QuestSweep.Load(packs);
        var perType = new SortedDictionary<int, int>();
        int quests = 0, withUncounted = 0, otherTypes = 0, conditions = 0;
        var bad = new List<string>();
        foreach (var (id, row) in rows)
        {
            if (table.Quest(id) is not { } q) continue;
            quests++;
            var raw = row.Elements("condition").Select(c => ConditionTypes.FromName((string)c.Attribute("type") ?? "")).Where(t => t != 0).ToList();
            conditions += raw.Count;
            if (raw.Count != q.Conditions.Count) { bad.Add($"{id} has {q.Conditions.Count} of {raw.Count} conditions"); continue; }
            bool any = false;
            for (int i = 0; i < raw.Count; i++)
            {
                var c = q.Conditions[i];
                if (c.Type != raw[i]) { bad.Add($"{id}[{i}] type {c.Type} != {raw[i]}"); continue; }
                if (Ms2.Net.Packets.QuestBook.IsConditionTypeCounted(c.Type)) { otherTypes++; continue; }
                any = true;
                perType[c.Type] = perType.GetValueOrDefault(c.Type) + 1;
                if (c.Type is 3 or 4 && c.Code.FirstValue == 0) bad.Add($"{id}[{i}] item condition without an item id");
                if (c.Type == 0xad && c.Code.IdCount == 0) bad.Add($"{id}[{i}] equip_exist without ids");
                if (c.Goal < 1) bad.Add($"{id}[{i}] goal {c.Goal}");
            }
            if (any) withUncounted++;
        }
        TestContext.WriteLine($"{DataSets.Name}: {quests} quests, {conditions} conditions, {withUncounted} quests with an uncounted type " +
                              $"({string.Join(", ", perType.Select(p => $"type {p.Key} x{p.Value}"))}), {otherTypes} counted conditions untouched");
        Assert.That(bad, Is.Empty, string.Join("; ", bad.Take(8)));
        Assert.That(withUncounted, Is.GreaterThan(0));
    }
}

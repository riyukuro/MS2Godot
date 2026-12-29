using System;
using System.Collections.Generic;
using System.Linq;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;

namespace Ms2Godot.Tests;

/// <summary>An instrument with three score slots and some scores, without a server: what is asked for is told, and the check itself says when a
/// play begins and ends.</summary>
sealed class InstrumentStock
{
    public const long First = 9001;
    const long Instrument = 9000;
    public readonly InstrumentManager Manager;
    public readonly List<Item> Scores = new();
    readonly Dictionary<long, Item> items = new();
    readonly InstrumentTable table = InstrumentTable.Of([new InstrumentTable.Instrument(1, 1, 0, 3)], [new InstrumentTable.Category(1, 1, 0, "o4")]);
    readonly GameTables tables;
    readonly PlayInstrumentDialogController.KeptState kept = new();
    public int Now = 100000;
    /// <summary>The page it opens on.</summary>
    public int Tab;

    public InstrumentStock(GameTables tables, int many, Action<object> sent)
    {
        this.tables = tables;
        foreach (int id in Enumerable.Range(35100001, 400).Concat(Enumerable.Range(35200001, 400)).Concat(Enumerable.Range(35000001, 400)))
        {
            if (Scores.Count == many) break;
            if (tables.Items.Get(id) is not { IsScoreItem: true, CustomNote: false } || string.IsNullOrEmpty(tables.ItemName(id))) continue;
            var it = InventoryController.ToItem(new EquipItem { Id = id, Uid = First + Scores.Count, Rarity = 1, Amount = 1, RemainUses = 10 }, tables.Items);
            Scores.Add(it);
            items[it.Uid] = it;
        }
        items[Instrument] = Item.Create(new ItemData { Id = 1, Type = 1 }, 1);
        Manager = new InstrumentManager
        {
            Send = p => sent(p), LocalObjectId = static () => 5, CategoryOfInstrument = table.CategoryOfInstrument,
            FindItem = uid => items.GetValueOrDefault(uid),
        };
    }

    public PlayInstrumentDialogController Window()
    {
        // a close puts the instrument away
        Manager.EnterPcState();
        Manager.SetInstrument(1, Instrument);
        return Made();
    }

    PlayInstrumentDialogController Made() => new()
    {
        Manager = Manager, Table = table, FindItem = uid => items.GetValueOrDefault(uid), Kept = kept, SavedTab = Tab, Tick = () => Now,
        BagScores = () => Scores, IsPartyLeader = static () => true,
        KeyName = static k => ((char)('A' + k % 26)).ToString(), KeyDisplayName = static k => "F" + (k - 0x3a),
        GetMasteryExp = static () => 400, GetMasteryGrade = static () => 1, MasteryGradeValue = static g => g == 1 ? 0u : 1000u,
        SlotItemUid = static key => long.TryParse(key, out long uid) ? uid : 0,
    };

    /// <summary>The server's word that the player's score plays, and that it ended.</summary>
    public void Plays(PlayInstrumentDialogController c, int seconds) => c.ShowPlays(Now, Now + seconds * 1000);
    public void Ends(PlayInstrumentDialogController c) => c.ShowEnds();
}

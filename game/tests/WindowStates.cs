using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.ChatEmoticons;
using Ms2.Ui.Items;
using Ms2.Ui.Skills;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>What a character has in the checks of the emotes', the chat's and the skills' windows.</summary>
static class WindowStates
{
    public const int PetHas = 20000004, PetOther = 20000013, PetGone = 20000001;

    /// <summary>Every emote of the data's, each fifth a favourite and each seventh new.</summary>
    public static int LearnEmotes(UiAssets assets, EmotionList into)
    {
        var ids = new List<int>();
        foreach (var lang in new[] { "kr", "en" })
        {
            string file = $"string/{lang}/kordynamicaction.xml";
            if (!assets.Packs.Exists("Xml", file)) continue;
            using var s = new MemoryStream(assets.Packs.Read("Xml", file));
            foreach (var e in XDocument.Load(s).Root!.Elements("key")) if (int.TryParse((string)e.Attribute("skillID"), out int id) && id > 0 && !ids.Contains(id)) ids.Add(id);
        }
        into.Apply(new EmoteMessage.List([.. ids.Select((id, i) => new EmoteEntry(id, 1, i % 5 != 0, 0, i, i % 7 == 0))]), 0);
        return ids.Count;
    }

    /// <summary>Every pack of emoticons, each fourth one run out, and a few favourites.</summary>
    // a pack that is over is over by every clock: the check of the windows puts its own over the state's
    public static void GiveEmoticons(ChatEmoticonState s)
    {
        foreach (var e in s.Table.Emoticons) if (s.FindGroup(e.GroupId) == null) s.AddGroup(e.GroupId, e.GroupId % 4 == 1 ? 1 : e.GroupId % 4 == 2 ? 4_000_000_000 : long.MaxValue);
        s.Now = () => 1_700_000_000;
        foreach (var e in s.Table.Emoticons.Where((_, i) => i % 17 == 0).Take(9)) s.Apply(new ChatStampMessage.MovedToEnd(e.Id));
    }

    /// <summary>Every item for the world chat goes into the bag.</summary>
    public static void GiveWorldChatItems(ItemDataTable items, ItemBook book)
    {
        long uid = 9_000_000;
        foreach (int id in items.Ids().Where(i => items.Get(i)?.FunctionName is "SuperWorldChat" or "WeddingChat").Take(24))
        {
            var item = new EquipItem { Id = id, Uid = uid++, Rarity = 1, Amount = 3 };
            for (short free = 0; free < 200 && book.Get(item.Uid) == null; free++) { item.InventorySlot = free; book.Apply(new ItemMessage.Add(item)); }
        }
    }

    /// <summary>The ready ways to spend the skill points of the first job that has some. The Korean files have none, and there nothing opens the window.</summary>
    public static IReadOnlyList<AutoDistributePreset> Presets(UiAssets assets)
    {
        var table = AutoDistributeTable.Load(assets.Packs);
        for (int job = 10; job <= 130; job += 10)
            for (int sub = 0; sub < 10; sub++) if (table.For(job, job + sub) is { Count: > 2 } some) return some;
        return [.. new[] { "s_word_stat_str", "s_word_stat_dex", "s_word_stat_int" }.Select(n => new AutoDistributePreset(n, n, 0, [], []))];
    }

    /// <summary>One item that the bag has, and one that is gone.</summary>
    public static PetOption[] PetOptions() => [new(3, 60, PetHas), new(9, 0, PetGone)];
}

using Ms2.Formats.Cache;

namespace Ms2.Ui;

/// <summary>
/// The texts of the additional effects by effect, level and tag (stringAdditionalDescription.xml), thousands of rows of which a session
/// asks for the buffs it meets: packed, a text made for the one who asks. Which row a level reads is CStringTable::FUN_141815160
/// (stringtable.cpp:1216): its own, else the one of the highest level below it.
/// </summary>
sealed class LevelTexts
{
    const int RowTag = 7;       // stands for a row without any text, which still is the level's row

    readonly PackedTexts texts;

    static long Key(uint id, int level, int tag) => ((long)id << 16 | (uint)level) << 3 | (uint)tag;

    public LevelTexts(Dictionary<uint, SortedDictionary<ushort, Dictionary<string, string>>> rows)
    {
        var keys = new List<long>();
        var all = new List<string>();
        foreach (var (id, levels) in rows)
            foreach (var (level, row) in levels)
            {
                int before = all.Count;
                for (int t = 0; t < GameTables.SkillDescTags.Length; t++)
                    if (row.TryGetValue(GameTables.SkillDescTags[t], out var text)) { keys.Add(Key(id, level, t)); all.Add(text); }
                if (all.Count == before) { keys.Add(Key(id, level, RowTag)); all.Add(""); }
            }
        texts = new(keys.ToArray(), all.ToArray(), inBlocks: true);
    }

    /// <summary>The level whose row <paramref name="level"/> of an effect reads, -1 without one.</summary>
    public int LevelOf(uint id, ushort level) => texts.Floor(Key(id, level, RowTag), out long key) && key >> 19 == id ? (int)(key >> 3 & 0xffff) : -1;

    /// <summary>The text of a tag in the row of exactly this level, null without one.</summary>
    public string Text(uint id, ushort level, string tag) =>
        Array.IndexOf(GameTables.SkillDescTags, tag) is >= 0 and var t ? texts.Get(Key(id, level, t)) : null;
}

using System.Globalization;
using Ms2.Formats.Cache;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Ui;

namespace Ms2.Formats.World;

/// <summary>
/// The region spawn data the client holds: table/mapspawntag.xml (per field, per spawn point id: tags, difficulty range,
/// population) and table/npcregionspawndata.xml (per npc: main and sub tags, rare degree, difficulty; GMS2: the npc files,
/// <see cref="NpcFileRows"/>). The client's CNpcDataTable::FindSpawnResult picks the npcs a tag list names and weights them (CalcNpcSpawnWeight).
/// </summary>
public sealed class RegionSpawnTable
{
    public sealed record Region(int SpawnPointId, int MinDifficulty, int MaxDifficulty, int Population, string[] Tags);
    internal readonly record struct NpcSpawn(int NpcId, string[] Main, string[] Sub, int RareDegree, int Difficulty);

    /// <summary>Field and spawn point as one number, in order of the field and then the spawn point, both signed.</summary>
    static long Place(int fieldId, int spawnPointId) => (long)fieldId << 32 | (uint)(spawnPointId ^ int.MinValue);
    readonly record struct Row(int MinDifficulty, int MaxDifficulty, int Population, string[] Tags);

    // the regions in order of field and spawn point, plain values: a region is made for the one who asks
    readonly long[] places;
    readonly Row[] rows;
    /// <summary>CNpcDataTable::m_mapSpawn: one row per npc id, the last read kept (SetAt); in id order, as FindSpawnResult
    /// walks its hits (a CRBMap by npc id).</summary>
    readonly NpcSpawn[] npcs;

    public RegionSpawnTable(PackSet packs)
    {
        var lists = new Dictionary<string, string[]>(StringComparer.Ordinal);      // a few hundred tag lists for all rows
        string[] Same(string[] tags)
        {
            if (tags.Length == 0) return [];
            string all = string.Join(',', tags);
            return lists.TryGetValue(all, out var same) ? same : lists[all] = tags;
        }
        // LoadMapSpawnTag (fielddata.cpp:488): the available <region> of each mapCode and spawnPointID (FUN_14028fd90)
        var known = new Dictionary<long, int>();
        var keys = new long[1024];
        var read = new Row[1024];
        if (Root(packs, "table/mapspawntag.xml") is { Exists: true } tags)
            foreach (var r in FeatureElements.Collect(packs, tags, "region", "mapCode", "spawnPointID"))
                if (int.TryParse(r["mapCode"], out int map) && int.TryParse(r["spawnPointID"], out int sp))
                {
                    long key = Place(map, sp);
                    if (!known.TryGetValue(key, out int at))
                    {
                        known[key] = at = known.Count;
                        if (at == keys.Length)
                        {
                            Array.Resize(ref keys, 2 * at);
                            var more = new Row[2 * at];
                            Array.Copy(read, more, at);
                            read = more;
                        }
                        keys[at] = key;
                    }
                    read[at] = new Row(I(r, "difficultyMin"), I(r, "difficulty"), I(r, "population"), Same(List(r["tag"])));      // the last one stays
                }
        var order = IdSort.Order(keys.AsSpan(0, known.Count));
        (places, rows) = (new long[known.Count], new Row[known.Count]);
        for (int i = 0; i < rows.Length; i++)
        {
            int from = order?[i] ?? i;
            (places[i], rows[i]) = (keys[from], read[from]);
        }
        // LoadRegionSpawn (npcdata.cpp:1249): a row of another locale or a feature that is off is skipped
        var knownNpcs = new Dictionary<int, int>();
        var spawns = new NpcSpawn[1024];
        if (packs.Exists("Xml", NpcSpawnData))
        {
            foreach (var r in Root(packs, NpcSpawnData).Elements("NpcRegionSpawnData"))
                if (FeatureElements.IsAvailable(packs, r) && int.TryParse(r["npcID"], out int id)) Keep(Spawn(id, r));
        }
        else foreach (var r in NpcFileRows(packs)) Keep(r);
        var ids = new long[knownNpcs.Count];
        for (int i = 0; i < ids.Length; i++) ids[i] = spawns[i].NpcId;
        order = IdSort.Order(ids);
        npcs = new NpcSpawn[ids.Length];
        for (int i = 0; i < npcs.Length; i++) npcs[i] = spawns[order?[i] ?? i];

        void Keep(NpcSpawn r)
        {
            if (!knownNpcs.TryGetValue(r.NpcId, out int at)) knownNpcs[r.NpcId] = at = knownNpcs.Count;
            if (at == spawns.Length)
            {
                var more = new NpcSpawn[2 * at];
                Array.Copy(spawns, more, at);
                spawns = more;
            }
            spawns[at] = r with { Main = Same(r.Main), Sub = Same(r.Sub) };
        }
    }

    static NpcSpawn Spawn(int id, TableXml.Node r) =>
        new(id, List(r["mainTags"]), List(r["subTags"]), I(r, "rareDegree"), I(r, "difficulty"));

    const string NpcSpawnData = "table/npcregionspawndata.xml";

    /// <summary>
    /// GMS2 has no table/npcregionspawndata.xml: an npc's mainTags, subTags, rareDegree and difficulty are on the
    /// &lt;basic&gt; of its npc/&lt;aa&gt;/&lt;bb&gt;/&lt;id&gt;.xml environment. Those of an npc with a main or sub tag.
    /// INFERRED from the data, the GMS2 client's reader is not in the restored source.
    /// </summary>
    internal static IEnumerable<NpcSpawn> NpcFileRows(PackSet packs)
    {
        foreach (var f in PerFileTable.Read(packs, "npc/"))
        {
            var basic = f.Environment.Element("basic") is { Exists: true } b ? b : f.Environment;
            if (string.IsNullOrWhiteSpace(basic["mainTags"]) && string.IsNullOrWhiteSpace(basic["subTags"])) continue;
            yield return Spawn((int)f.Id, basic);
        }
    }

    static TableXml.Node Root(PackSet packs, string entry) =>
        packs.Exists("Xml", entry) && TableXml.Read(packs, "Xml", entry).Root is { Name: "ms2" } r ? r : default;

    static int I(TableXml.Node e, string a) => int.TryParse(e[a], NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : 0;
    static string[] List(string s)
    {
        var tags = (s ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        for (int i = 0; i < tags.Length; i++) tags[i] = RecentStrings.Of(tags[i]);      // a few tags in forty thousand places
        return tags;
    }

    /// <summary>The field's region spawn row for a spawn point id, or null (towns have none).</summary>
    public Region Find(int fieldId, int spawnPointId)
    {
        long place = Place(fieldId, spawnPointId);
        int i = IdSort.First(places, place);
        if (i == places.Length || places[i] != place) return null;
        var r = rows[i];
        return new Region(spawnPointId, r.MinDifficulty, r.MaxDifficulty, r.Population, r.Tags);
    }

    public bool HasRegions(int fieldId)
    {
        int i = IdSort.First(places, Place(fieldId, int.MinValue));
        return i < places.Length && (int)(places[i] >> 32) == fieldId;
    }

    /// <summary>CLua::CalcNpcSpawnWeight (the script, cut to an int as the client does).</summary>
    internal static int Weight(int main, int sub, int rareDegree, int difficultyDiff)
    {
        float mainWeight = main == 0 ? 1 : (main + 1) * 20;
        float subWeight = sub == 0 ? 1 : (sub + 1);
        float diffWeight = difficultyDiff > 10 ? 1 : 12 - difficultyDiff;
        return (int)(mainWeight + subWeight + rareDegree * 0.01f + diffWeight);
    }

    /// <summary>FindSpawnResult: the npcs the row's tags pick, with their weights. An npc counts only when the row names all its main tags.</summary>
    public List<(int NpcId, int Weight)> Candidates(Region r)
    {
        var result = new List<(int, int)>();
        foreach (var n in npcs)
        {
            if (n.Difficulty > r.MaxDifficulty || n.Difficulty < r.MinDifficulty) continue;
            int main = 0, sub = 0;
            foreach (var t in r.Tags)
            {
                foreach (var x in n.Main) if (x == t) main++;
                foreach (var x in n.Sub) if (x == t) sub++;
            }
            if (main == 0 && sub == 0) continue;
            if (main != n.Main.Length) continue;
            result.Add((n.NpcId, Weight(main, sub, n.RareDegree, r.MaxDifficulty - n.Difficulty)));
        }
        return result;
    }
}

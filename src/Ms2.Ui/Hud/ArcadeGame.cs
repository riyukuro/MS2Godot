using System.Xml.Linq;

namespace Ms2.Ui.Hud;

/// <summary>
/// CArcadeMainData (arcademaindata.cpp): one row of Table/arcadeGame.xml. The rankings window and the arcade lobby list the same rows.
/// </summary>
public readonly record struct ArcadeGame(int Id, int SortingOrder, string Banner, int TargetField, bool IsEvent)
{
    static int Int(XElement e, string name) => int.TryParse((string)e.Attribute(name), out var v) ? v : 0;

    /// <summary>CArcadeDataTable::GetMainDataList: Table/arcadeGame.xml's rows by sortingOrder, then id (Unk_ArcadeMainLess,
    /// arcademaindata.cpp:76); the table reads every row (no feature test). A later row of an id replaces the earlier one
    /// (m_mapMain.SetAt).</summary>
    public static List<ArcadeGame> MainList(GameTables t)
    {
        var list = new List<ArcadeGame>();
        if (t?.ArcadeGameXml?.Root is not { Name.LocalName: "ms2" } root) return list;
        var byId = new Dictionary<int, ArcadeGame>();
        foreach (var e in root.Elements("arcadeGame"))
        {
            var g = new ArcadeGame(Int(e, "id"), Int(e, "sortingOrder"), (string)e.Attribute("arcadeBanner") ?? "", Int(e, "targetField"),
                (string)e.Attribute("isEventArcade") is "1" or "true" or "True");
            byId[g.Id] = g;
        }
        list.AddRange(byId.Values.OrderBy(g => g.SortingOrder).ThenBy(g => g.Id));
        return list;
    }

    /// <summary>CArcadeDataTable::LoadRecord / GetRecords (arcademaindata.cpp:170,226): the record holders of an arcade game
    /// (Table/arcadeGameRecord.xml, a rank row's npc and score), highest score first.</summary>
    public static List<(int Score, string Name)> Records(GameTables t, int id)
    {
        var list = new List<(int, string)>();
        if (t?.ArcadeGameRecordXml?.Root is not { Name.LocalName: "ms2" } root) return list;
        foreach (var g in root.Elements("arcadeGame"))
        {
            if (Int(g, "id") != id) continue;
            list.Clear();   // m_mapRecord.SetAt: the last row of an id
            foreach (var r in g.Elements("rank"))
                list.Add((Int(r, "score"), t.NpcNameWithTitle(Int(r, "npcID"))));
        }
        list.Sort((a, b) => b.Item1 != a.Item1 ? b.Item1.CompareTo(a.Item1) : string.CompareOrdinal(b.Item2, a.Item2));   // std::greater on the pair
        return list;
    }
}

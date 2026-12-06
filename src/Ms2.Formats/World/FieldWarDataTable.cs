using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Ui;

namespace Ms2.Formats.World;

/// <summary>
/// FieldWarDataTable (commonfiles/fieldwardata.cpp): Table/FieldWarData.xml. Load (@0x1403826e0) takes the available
/// <c>fieldWar</c> rows under &lt;ms2&gt; by fieldWarID (FUN_14028faa0) and files each (FieldWarData::IsValid is always true)
/// under its id; GetData (@0x140382be0) finds one by id, null when the table has none.
/// </summary>
public sealed class FieldWarDataTable
{
    public const string File = "fieldwardata.xml";

    /// <summary>FieldWarData::Load (@0x1403821a0, fieldwardata.cpp:53): the attributes as written; pickWeight defaults to 1.</summary>
    public sealed record Data(int Id, int GroupId, int PickWeight, int FieldId, int RewardId, int UiFieldId);

    readonly Dictionary<int, Data> byId = new();

    public FieldWarDataTable(PackSet packs)
    {
        string entry = TablePath.Resolve(packs, File);
        if (entry == null) return;
        var root = Ms2.Formats.Text.PackXml.Parse(packs.Read("Xml", entry))?.Root;
        if (root is not { Name.LocalName: "ms2" }) return;
        Load(FeatureElements.Collect(packs, root, "fieldWar", "fieldWarID"));
    }

    /// <summary>The rows as FUN_14028faa0 kept them.</summary>
    public FieldWarDataTable(IEnumerable<XElement> rows) => Load(rows);

    void Load(IEnumerable<XElement> rows)
    {
        foreach (var e in rows)
        {
            var d = new Data(Int(e, "fieldWarID", 0), Int(e, "fieldWarGroupID", 0), Int(e, "pickWeight", 1),
                Int(e, "fieldID", 0), Int(e, "rewardID", 0), Int(e, "uiFieldID", 0));
            byId[d.Id] = d;   // AddData (@0x140382cd0): m_byID[id], a later row with the same id replaces the earlier one
        }
    }

    static int Int(XElement e, string name, int fallback) =>
        int.TryParse((string)e.Attribute(name), out int v) ? v : fallback;

    public int Count => byId.Count;
    public IEnumerable<Data> Rows => byId.Values;

    /// <summary>GetData: the row of the field war id, null when none.</summary>
    public Data Get(int id) => byId.TryGetValue(id, out var d) ? d : null;
}

using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.World;

namespace Ms2.Ui.Skills;

/// <summary>A &lt;tailEffect&gt; row of Table/tailEffect.xml (TailEffectData, CTailEffectDataTable::Load @0x1408534b0,
/// taileffectdatatable.cpp:57-66): the link effect, the effect played where a link goes, the spacing and the follow speed.
/// A missing attribute keeps 0 / "".</summary>
public sealed class TailEffectData
{
    public int Id;
    public string EffectPath = "", EndEffectPath = "";
    public float Distance, Speed;

    public static TailEffectData Load(XElement e) => new()
    {
        Id = Xml.Int(e, "id"),
        EffectPath = (string)e.Attribute("effectPath") ?? "",
        EndEffectPath = (string)e.Attribute("endEffectPath") ?? "",
        Distance = Xml.Float(e, "distance"),
        Speed = Xml.Float(e, "speed"),
    };
}

/// <summary>CTailEffectDataTable (taileffectdatatable.cpp): each &lt;tailEffect&gt; under &lt;ms2&gt; by id, a later row of an id
/// replacing the earlier (CMap::SetAt, :65). A data set without the file has no rows.</summary>
public sealed class TailEffectTable
{
    readonly Dictionary<int, TailEffectData> rows = new();

    public static readonly TailEffectTable Empty = new();

    public int Count => rows.Count;
    public IEnumerable<TailEffectData> All => rows.Values;

    public static TailEffectTable Load(PackSet packs)
    {
        if (packs == null) return Empty;
        string path = packs.Exists("Xml", "table/taileffect.xml") ? "table/taileffect.xml"
            : packs.Exists("Xml", "table/tailEffect.xml") ? "table/tailEffect.xml" : null;
        return path != null ? Load(GameStrings.Parse(packs.Read("Xml", path))) : Empty;
    }

    public static TailEffectTable Load(XDocument doc)
    {
        var root = doc?.Root?.Name == "ms2" ? doc.Root : null;
        if (root == null) return Empty;
        var t = new TailEffectTable();
        foreach (var e in root.Elements("tailEffect"))
        {
            var row = TailEffectData.Load(e);
            t.rows[row.Id] = row;
        }
        return t;
    }

    /// <summary>GetData @0x1408537c0: the row of the id, null without one.</summary>
    public TailEffectData Find(int id) => rows.TryGetValue(id, out var d) ? d : null;
}

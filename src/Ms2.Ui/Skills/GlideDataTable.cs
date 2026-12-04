using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.World;

namespace Ms2.Ui.Skills;

/// <summary>
/// A &lt;glide&gt; row of Table/glideData.xml (SkillGlideData, read by SkillGlideData::Load @0x140802830,
/// skillleveldata.cpp:387-408): the StateGlide motion, effects and sequences of one glide id. A missing attribute keeps 0 / "" /
/// false.
/// </summary>
public sealed class GlideData
{
    public int Id;
    public float Gravity, HeightLimit, HorizontalAccelerate, HorizontalVelocity, VerticalAccelerate, VerticalVelocity,
        VerticalVibrateAmplitude, VerticalVibrateFrequency, GlideVerticalAccelerateLimit, GlideHorizontalAccelerateLimit;
    public string EffectRun = "", EffectIdle = "", AniIdle = "", AniRun = "";
    public bool OnGroundDisable;
    public int NameTagOffset;

    /// <summary>SkillGlideData::Load @0x140802830.</summary>
    public static GlideData Load(XElement e) => new()
    {
        Id = (int)Xml.UInt(e, "id"),
        Gravity = Xml.Float(e, "gravity"),
        HeightLimit = Xml.Float(e, "heightLimit"),
        HorizontalAccelerate = Xml.Float(e, "horizontalAccelerate"),
        HorizontalVelocity = Xml.Float(e, "horizontalVelocity"),
        VerticalAccelerate = Xml.Float(e, "verticalAccelerate"),
        VerticalVelocity = Xml.Float(e, "verticalVelocity"),
        VerticalVibrateAmplitude = Xml.Float(e, "verticalVibrateAmplitude"),
        VerticalVibrateFrequency = Xml.Float(e, "verticalVibrateFrequency"),
        GlideVerticalAccelerateLimit = Xml.Float(e, "glideVerticalAccelerateLimit"),
        GlideHorizontalAccelerateLimit = Xml.Float(e, "glideHorizontalAccelerateLimit"),
        EffectRun = (string)e.Attribute("effectRun") ?? "",
        EffectIdle = (string)e.Attribute("effectIdle") ?? "",
        AniIdle = (string)e.Attribute("aniIdle") ?? "",
        AniRun = (string)e.Attribute("aniRun") ?? "",
        OnGroundDisable = Xml.GetBool(e, "onGroundDisable", false),
        NameTagOffset = Xml.Int(e, "nameTagOffset"),
    };
}

/// <summary>
/// SkillDataTable's glide rows (m_glides, SkillDataTable::LoadGlideData @0x1407eef70, skilloverlapcompare.cpp:1382-1401): each
/// &lt;glide&gt; under &lt;ms2&gt; of Table/glideData.xml by id, the first row of an id kept (unordered_map::insert). A data set
/// without the file (GMS2) has no rows. STILL-OPEN: GMS2 skills carry a &lt;glideProperty&gt; instead
/// (SkillGlideData::LoadGlideProperty @0x140802a40), whose reader into the table is not recovered.
/// </summary>
public sealed class GlideDataTable
{
    readonly Dictionary<int, GlideData> rows = new();

    public static readonly GlideDataTable Empty = new();

    public int Count => rows.Count;
    public IEnumerable<GlideData> Rows => rows.Values;

    public static GlideDataTable Load(PackSet packs)
    {
        if (packs == null) return Empty;
        string path = packs.Exists("Xml", "table/glidedata.xml") ? "table/glidedata.xml"
            : packs.Exists("Xml", "table/glideData.xml") ? "table/glideData.xml" : null;
        return path != null ? Load(GameStrings.Parse(packs.Read("Xml", path))) : Empty;
    }

    public static GlideDataTable Load(XDocument doc)
    {
        var root = doc?.Root?.Name == "ms2" ? doc.Root : null;
        if (root == null) return Empty;
        var t = new GlideDataTable();
        foreach (var g in root.Elements("glide"))
        {
            var row = GlideData.Load(g);
            t.rows.TryAdd(row.Id, row);
        }
        return t;
    }

    /// <summary>SkillDataTable::GetGlideData @0x1407ee470 (skilloverlapcompare.cpp:1267): the row of the id, null without one.</summary>
    public GlideData Find(int id) => rows.TryGetValue(id, out var g) ? g : null;
}

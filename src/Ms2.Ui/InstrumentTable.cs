using System.Globalization;
using Ms2.Formats.Pack;
using Ms2.Formats.World;

namespace Ms2.Ui;

/// <summary>
/// The instrument tables the instrument manager and the play dialog read (unit_14072bdc0_instrumenttable.cpp, itemdatatable.cpp:1186):
/// table/instrumentinfo.xml (&lt;instrument id category equipItemId soloRelayScoreCount ...&gt;) and table/instrumentcategoryinfo.xml
/// (&lt;category id GMId percussionId defaultOctave&gt;). The score rows (CItemDataTable::LoadMusicScore, itemdatatable.cpp:1186) are table/musicscore.xml,
/// or the score item's own file where that table is absent; the item table applies them (<see cref="Ms2.Ui.Items.ItemData.MusicPlayTime"/>).
/// Rows of an unavailable feature or locale are left out (<see cref="FeatureElements.IsAvailable"/>).
/// </summary>
public sealed class InstrumentTable
{
    /// <summary>An instrument (CInstrumentData, unit_14072bdc0_instrumenttable.cpp:47-66): its category, equip item,
    /// solo relay count, model/effect assets and ready/play animation sequence names.</summary>
    public readonly record struct Instrument(int Id, int Category, int EquipItemId, int SoloRelayScoreCount)
    {
        public string Asset { get; init; } = "";
        public string ReadyEffect { get; init; } = "";
        public string PlayEffect { get; init; } = "";
        public bool IsExpensive { get; init; }
        public string AnimationReady { get; init; } = "";
        public string AnimationPlayIdle { get; init; } = "";
        public string AnimationPlayLevel1 { get; init; } = "";
        public string AnimationPlayLevel2 { get; init; } = "";
        public string AnimationPlayLevel3 { get; init; } = "";
        public string AnimationPlayLevel4 { get; init; } = "";
    }

    /// <summary>A category: the General MIDI program, the percussion id (above 0: a drum kit) and the default octave text.
    /// CInstrumentCategoryData m_strDefaultOctave is a CString read raw (unit_14072bdc0_instrumenttable.cpp:106, "" without the
    /// attribute; the data holds a note name such as "o4"); only the meret market's preview puts it in front of its notes
    /// (StringFormat("{0}{1}", m_strDefaultOctave, ...), uimeratmarketdialog.cpp:4930): the instrument dialog starts at octave 4.</summary>
    public readonly record struct Category(int Id, int GmId, int PercussionId, string DefaultOctave)
    {
        /// <summary>IsPercussion: a percussion id above 0.</summary>
        public bool IsPercussion => PercussionId > 0;
        /// <summary>m_strIcon, the row's icon attribute (unit_14072bdc0_instrumenttable.cpp:105): GetCategoryIconById
        /// (@0x14072ceb0) gives it for a gift of a custom score (scenestategame.cpp:11653).</summary>
        public string Icon { get; init; } = "";
    }

    readonly Dictionary<int, Instrument> instruments = new();
    readonly Dictionary<int, Category> categories = new();

    public int InstrumentCount => instruments.Count;
    public int CategoryCount => categories.Count;
    /// <summary>Every category row (GetCategories).</summary>
    public IEnumerable<Category> Categories => categories.Values;

    /// <summary>Every instrument row.</summary>
    public IEnumerable<Instrument> Instruments => instruments.Values;

    public Instrument? FindInstrument(int id) => instruments.TryGetValue(id, out var v) ? v : null;
    public Category? FindCategory(int id) => categories.TryGetValue(id, out var v) ? v : null;

    /// <summary>GetInstrumentCategory: the category row of the instrument (none when either is unknown).</summary>
    public Category? CategoryOfInstrument(int instrumentId) => FindInstrument(instrumentId) is { } i ? FindCategory(i.Category) : null;

    public static InstrumentTable Load(PackSet packs)
    {
        var t = new InstrumentTable();
        if (packs == null) return t;
        foreach (var e in Rows(packs, "table/instrumentinfo.xml", "instrument"))
            t.instruments[Num(e, "id")] = new Instrument(Num(e, "id"), Num(e, "category"), Num(e, "equipItemId"), Num(e, "soloRelayScoreCount"))
            {
                Asset = (string)e.Attribute("asset") ?? "",
                ReadyEffect = (string)e.Attribute("readyEffect") ?? "",
                PlayEffect = (string)e.Attribute("playEffect") ?? "",
                IsExpensive = ((string)e.Attribute("isExpensive") ?? "") is "1" or "true" or "True",
                AnimationReady = (string)e.Attribute("animationReady") ?? "",
                AnimationPlayIdle = (string)e.Attribute("animationPlayIdle") ?? "",
                AnimationPlayLevel1 = (string)e.Attribute("animationPlayLevel1") ?? "",
                AnimationPlayLevel2 = (string)e.Attribute("animationPlayLevel2") ?? "",
                AnimationPlayLevel3 = (string)e.Attribute("animationPlayLevel3") ?? "",
                AnimationPlayLevel4 = (string)e.Attribute("animationPlayLevel4") ?? "",
            };
        foreach (var e in Rows(packs, "table/instrumentcategoryinfo.xml", "category"))
            t.categories[Num(e, "id")] = new Category(Num(e, "id"), Num(e, "GMId"), Num(e, "percussionId"), (string)e.Attribute("defaultOctave") ?? "")
                { Icon = (string)e.Attribute("icon") ?? "" };
        return t;
    }

    /// <summary>A table made from rows (the tests).</summary>
    public static InstrumentTable Of(IEnumerable<Instrument> i, IEnumerable<Category> c)
    {
        var t = new InstrumentTable();
        foreach (var v in i) t.instruments[v.Id] = v;
        foreach (var v in c) t.categories[v.Id] = v;
        return t;
    }

    static IEnumerable<System.Xml.Linq.XElement> Rows(PackSet packs, string path, string element)
    {
        if (!packs.Exists("Xml", path)) yield break;
        var root = Ms2.Formats.Text.PackXml.Parse(packs.Read("Xml", path)).Root;
        if (root == null || root.Name.LocalName != "ms2") yield break;
        foreach (var e in root.Elements(element))
            if (FeatureElements.IsAvailable(packs, e) && int.TryParse((string)e.Attribute("id"), NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
                yield return e;
    }

    static int Num(System.Xml.Linq.XElement e, string name) =>
        int.TryParse((string)e.Attribute(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : 0;
}

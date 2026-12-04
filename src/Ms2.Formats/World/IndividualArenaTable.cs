using System.Globalization;
using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;

namespace Ms2.Formats.World;

/// <summary>
/// CIndividualArenaDataTable (individualarenadata.cpp:60-135): Load (@0x14051a360) reads table/IndividualArena.xml, each
/// <c>individualArena</c> under &lt;ms2&gt; whose arenaType is not 0 into a row filed under that arenaType (a later row replaces the earlier).
/// arenaName and arenaDetail are keys of MakeIndividualArenaStringMap (@0x14084d0c0: s_empty_string_IndividualArena 0, s_arenaname_1..3 = 1..3,
/// s_arenadetail_1..3 = 4..6); a key it does not hold fails the whole Load (the table stays empty and not ready). The other attributes
/// are read as written and stay 0 (or empty) when blank. GetData (@0x14051a980) finds a row by arenaType.
/// </summary>
public sealed class IndividualArenaTable
{
    public const string File = "individualarena.xml";

    /// <summary>MakeIndividualArenaStringMap's keys and ids.</summary>
    public static readonly IReadOnlyDictionary<string, int> StringIds = new Dictionary<string, int>
    {
        ["s_empty_string_IndividualArena"] = 0,
        ["s_arenaname_1"] = 1, ["s_arenaname_2"] = 2, ["s_arenaname_3"] = 3,
        ["s_arenadetail_1"] = 4, ["s_arenadetail_2"] = 5, ["s_arenadetail_3"] = 6,
    };

    /// <summary>IndividualArenaData: arenaType (+0x18), arenaName id (+0x1c), arenaDetail id (+0x20), bannerPath (+0x28), fieldID (+0x30),
    /// playerCount (+0x34), reward item 1 (+0x38) with its winner and loser counts, reward item 2 (+0x44) with its counts.</summary>
    public sealed record Arena(int ArenaType, int NameId, int DetailId, string BannerPath, uint FieldId, int PlayerCount,
        uint RewardItemId1, int Reward1Winner, int Reward1Loser, uint RewardItemId2, int Reward2Winner, int Reward2Loser);

    readonly SortedDictionary<int, Arena> rows = new();

    /// <summary>Load's result (SetInit): false when the file is missing, has no &lt;ms2&gt; root or a row names a string the map lacks.</summary>
    public bool Loaded { get; }

    public IndividualArenaTable(PackSet packs)
        : this(HousingTable.EntryOf(packs, File) is { } e ? PackXml.Parse(packs.Read("Xml", e)) : null) { }

    public IndividualArenaTable(XDocument doc)
    {
        if (doc?.Root is not { Name.LocalName: "ms2" } root) return;
        var found = new SortedDictionary<int, Arena>();
        foreach (var n in root.Elements("individualArena"))
        {
            int type = Int(n, "arenaType");
            if (type == 0) continue;
            if (!StringIds.TryGetValue((string)n.Attribute("arenaName") ?? "", out int name)) return;
            if (!StringIds.TryGetValue((string)n.Attribute("arenaDetail") ?? "", out int detail)) return;
            found[type] = new Arena(type, name, detail, (string)n.Attribute("bannerPath") ?? "", (uint)Int(n, "fieldID"), Int(n, "playerCount"),
                (uint)Int(n, "rewardItemId1"), Int(n, "reward1Winner"), Int(n, "reward1Loser"),
                (uint)Int(n, "rewardItemId2"), Int(n, "reward2Winner"), Int(n, "reward2Loser"));
        }
        foreach (var kv in found) rows[kv.Key] = kv.Value;
        Loaded = true;
    }

    /// <summary>GetData(arenaType): the row, else null.</summary>
    public Arena Get(int arenaType) => rows.TryGetValue(arenaType, out var a) ? a : null;

    /// <summary>The rows by arenaType ascending.</summary>
    public IEnumerable<Arena> Rows => rows.Values;

    /// <summary>The arena string file (StringManager category 4, stringidinterfacebase.cpp:226: StringIndividualArena.xml, key
    /// attribute "id", text attribute "name").</summary>
    public const string StringFile = "stringindividualarena";

    /// <summary>
    /// StringXmlProc&lt;IndividualArenaStringId&gt;::LoadData (uiindividualpvpdialog.cpp:451-489): each &lt;key&gt; row's id names a
    /// string of <see cref="StringIds"/> and takes its text; a row whose id the map lacks fails the whole load (no text at all).
    /// <paramref name="rows"/> are the file's id to text rows.
    /// </summary>
    public static IReadOnlyDictionary<int, string> Texts(IReadOnlyDictionary<string, string> rows)
    {
        var d = new Dictionary<int, string>();
        if (rows == null) return d;
        foreach (var (key, text) in rows)
        {
            if (!StringIds.TryGetValue(key, out int id)) return new Dictionary<int, string>();
            d[id] = text;
        }
        return d;
    }

    static int Int(XElement n, string a) =>
        int.TryParse((string)n.Attribute(a), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;
}

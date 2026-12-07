using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.World;

namespace Ms2.Ui;

/// <summary>
/// WeddingEmotionTable (commonfiles/weddingemotiondata.cpp:68-116, @0x140903250 / @0x140903740): loads
/// <c>Table/weddingEmotion.xml</c> (<c>&lt;weddingEmotion code="N" anim="a,b"/&gt;</c>) mapping each wedding emotion code
/// to its ordered animation name list for <c>StateWeddingEmotion</c> (state 0x47, stateweddingemotiondata.cpp).
/// </summary>
public sealed class WeddingEmotionTable
{
    public static readonly WeddingEmotionTable Empty = new(new Dictionary<uint, IReadOnlyList<string>>());

    readonly Dictionary<uint, IReadOnlyList<string>> rows;

    WeddingEmotionTable(Dictionary<uint, IReadOnlyList<string>> rows) { this.rows = rows; }

    /// <summary>All loaded rows by code.</summary>
    public IReadOnlyDictionary<uint, IReadOnlyList<string>> All => rows;

    /// <summary>WeddingEmotionTable::FindByCode (@0x140903740, weddingemotiondata.cpp:110): null when absent.</summary>
    public IReadOnlyList<string> FindByCode(uint code) => rows.TryGetValue(code, out var anims) ? anims : null;

    /// <summary>WeddingEmotionTable::Load (@0x140903250, weddingemotiondata.cpp:68-107): reads Table/weddingEmotion.xml.
    /// Skips rows with code 0 or empty anim; rejects duplicate codes by returning an empty table (matching the client's 0).</summary>
    public static WeddingEmotionTable Load(PackSet packs)
    {
        if (packs == null || !packs.Exists("Xml", "table/weddingemotion.xml")) return Empty;
        return Parse(Ms2.Formats.Text.PackXml.Parse(packs.Read("Xml", "table/weddingemotion.xml")));
    }

    public static WeddingEmotionTable Parse(XDocument doc)
    {
        var root = doc?.Element("ms2");
        if (root == null) return Empty;
        var map = new Dictionary<uint, IReadOnlyList<string>>();
        var seen = new HashSet<uint>();
        foreach (var node in root.Elements("weddingEmotion"))
        {
            uint code = unchecked((uint)ReservedWords.Atoi((string)node.Attribute("code") ?? "0"));
            if (code == 0) continue;
            if (!seen.Add(code)) return Empty;
            string anim = (string)node.Attribute("anim") ?? "";
            if (anim.Length == 0) continue;
            var parts = anim.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length == 0) continue;
            map[code] = parts;
        }
        return new WeddingEmotionTable(map);
    }
}

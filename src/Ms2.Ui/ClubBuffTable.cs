using System.Globalization;
using System.Xml.Linq;

namespace Ms2.Ui;

/// <summary>
/// CClubDataTable (commonfiles/clubcommon.cpp:1373-1530, 0x68 bytes): the club buffs of Table/clubBuff.xml, one
/// <see cref="ClubBuffRow"/> per &lt;clubBuff&gt; (ClubBuffData::FUN_140211280: id, additionalEffectId, additionalEffectLevel).
/// The rows sit in a CRBMap keyed by the id with the exe's signed compare (Unk_BuffKeyTraits), so GetAllBuffs and
/// GetFirstBuff walk them in signed id order; a later row of the same id replaces the kept one (SetAt).
/// </summary>
public sealed class ClubBuffTable
{
    /// <summary>A table with no rows (the file missing: LoadClubBuff returns 0 and nothing is kept).</summary>
    public static readonly ClubBuffTable Empty = new(Array.Empty<ClubBuffRow>());

    readonly ClubBuffRow[] rows;

    ClubBuffTable(ClubBuffRow[] rows) => this.rows = rows;

    /// <summary>GetAllBuffs (@0x140211990): every row, in signed id order.</summary>
    public IReadOnlyList<ClubBuffRow> Rows => rows;

    /// <summary>LoadClubBuff (@0x1402113f0): the &lt;clubBuff&gt; children of &lt;ms2&gt;; no &lt;ms2&gt; root keeps nothing.</summary>
    public static ClubBuffTable Parse(XDocument doc)
    {
        if (doc?.Root is not { Name.LocalName: "ms2" } root) return Empty;
        var byId = new SortedDictionary<int, ClubBuffRow>();
        foreach (var e in root.Elements("clubBuff"))
        {
            var row = new ClubBuffRow(Int(e, "id"), Int(e, "additionalEffectId"), Int(e, "additionalEffectLevel"));
            byId[row.Id] = row;
        }
        return byId.Count == 0 ? Empty : new ClubBuffTable(byId.Values.ToArray());
    }

    /// <summary>XmlGetAttr into an int: a missing or unreadable attribute leaves the ctor's 0. The KMS and GMS2 files write
    /// the effect ids with a trailing blank ("110002001 ").</summary>
    static int Int(XElement e, string name) =>
        int.TryParse(((string)e.Attribute(name) ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : 0;

    /// <summary>FindBuffById (@0x1402116a0): the row of the id, null without one.</summary>
    public ClubBuffRow FindById(int id)
    {
        foreach (var r in rows) if (r.Id == id) return r;
        return null;
    }

    /// <summary>FindBuffByEffect (@0x140211760): the first row (in id order) with the effect id and level, null without one.</summary>
    public ClubBuffRow FindByEffect(int effectId, int effectLevel)
    {
        foreach (var r in rows) if (r.EffectId == effectId && r.EffectLevel == effectLevel) return r;
        return null;
    }

    /// <summary>GetFirstBuff (@0x140211a40): the row of the lowest id; null on an empty table.</summary>
    public ClubBuffRow First => rows.Length == 0 ? null : rows[0];
}

/// <summary>ClubBuffData (0x30 bytes): m_id (+0x18, "id"), m_effectId (+0x28, "additionalEffectId") and m_effectLevel (+0x2c,
/// "additionalEffectLevel"); m_1c..m_24 are never read from the file.</summary>
public sealed record ClubBuffRow(int Id, int EffectId, int EffectLevel);

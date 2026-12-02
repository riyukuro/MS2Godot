using System.Globalization;
using System.Xml.Linq;

namespace Ms2.Ui.Skills;

/// <summary>One &lt;level&gt; of a stance row (StanceLevelData::Load @0x140829150, commonfiles/stanceleveldata.cpp:46).</summary>
public sealed class StanceLevelData
{
    public uint Level, HitCount, MultiplyDamageRate, MaxAccDamageRate;

    /// <summary>DamageRate @0x1408291e0 (stanceleveldata.cpp:56): <c>min((unsigned)(multiplyDamageRate * base) / 1000, maxAccDamageRate)</c>.</summary>
    public uint DamageRate(int baseRate) => Math.Min(unchecked(MultiplyDamageRate * (uint)baseRate) / 1000, MaxAccDamageRate);
}

/// <summary>One &lt;v&gt; row of Table/stance.xml (StanceData::Load @0x140829330, stanceleveldata.cpp:75): the stance effect, the
/// effect whose overlap count is the hit count, the skills that count, the skills that finish the stance, and the steps.</summary>
public sealed class StanceData
{
    /// <summary>stanceAdditionalID: the effect that runs the stance (its time is the bar's).</summary>
    public uint StanceAdditionalId;
    /// <summary>hitCountAdditinoalID (sic, the file's spelling): the effect whose overlap count picks the step.</summary>
    public uint HitCountAdditionalId;
    public readonly HashSet<uint> DamageSkillIds = new(), FinishStanceSkillIds = new();
    public readonly List<StanceLevelData> Levels = new();

    /// <summary>HasDamageSkill @0x1408294a0.</summary>
    public bool HasDamageSkill(uint skillId) => DamageSkillIds.Contains(skillId);

    /// <summary>LevelData @0x140829550 (stanceleveldata.cpp:112): the last level, in file order, up to the first whose hitCount
    /// is above <paramref name="hitCount"/>; the first level when none is reached; null without levels.</summary>
    public StanceLevelData LevelData(uint hitCount)
    {
        if (Levels.Count == 0) return null;
        int found = 0;
        for (int i = 0; i < Levels.Count; i++)
        {
            if (hitCount < Levels[i].HitCount) break;
            found = i;
        }
        return Levels[found];
    }
}

/// <summary>
/// StanceTable (commonfiles/stanceleveldata.cpp:137-223), Table/stance.xml, loaded at start (ms2.cpp:1812). The rows go into
/// std::maps by their stance effect and their hit count effect, where the first row of an id stays (insert), and every row's
/// finish skills into a third map (the first stays). AdditionalData::Load sets its flags from it (m_b48 = HasStance,
/// m_b49 = HasHitCountStance, additionalactionadditional.cpp:720-723), which <see cref="AdditionalBuffList"/> asks here.
/// A data set without the file has no stances (the GMS2 data ships none, and no uistancebar movie).
/// </summary>
public sealed class StanceTable
{
    public static readonly StanceTable Empty = new();

    readonly Dictionary<uint, StanceData> stances = new(), hitCountStances = new(), finishSkills = new();

    /// <summary>The rows in file order (the whole-list tests walk them).</summary>
    public readonly List<StanceData> Rows = new();

    /// <summary>Load @0x140829730: &lt;ms2&gt;'s &lt;v&gt; rows; null or a document without &lt;ms2&gt; gives an empty table.</summary>
    public static StanceTable Parse(XDocument doc)
    {
        var t = new StanceTable();
        if (doc?.Root is not { Name.LocalName: "ms2" } root) return t;
        foreach (var v in root.Elements("v"))
        {
            var d = new StanceData { StanceAdditionalId = U(v, "stanceAdditionalID"), HitCountAdditionalId = U(v, "hitCountAdditinoalID") };
            Tokens(v, "damageSkillIDs", d.DamageSkillIds);
            Tokens(v, "finishStanceSkillIDs", d.FinishStanceSkillIds);
            foreach (var l in v.Elements("level"))
                d.Levels.Add(new StanceLevelData
                {
                    Level = U(l, "level"), HitCount = U(l, "hitCount"),
                    MultiplyDamageRate = U(l, "multiplyDamageRate"), MaxAccDamageRate = U(l, "maxAccDamageRate"),
                });
            t.Rows.Add(d);
            t.stances.TryAdd(d.StanceAdditionalId, d);
            t.hitCountStances.TryAdd(d.HitCountAdditionalId, d);
        }
        // (:160-169) the finish skills, walked over m_stances in key order
        foreach (var d in t.stances.OrderBy(e => e.Key).Select(e => e.Value))
            foreach (uint skill in d.FinishStanceSkillIds)
                t.finishSkills.TryAdd(skill, d);
        return t;
    }

    /// <summary>HasStance @0x140829c80: AdditionalData's m_b48 (GetFlag48 @0x140170ec0).</summary>
    public bool HasStance(uint id) => stances.ContainsKey(id);
    /// <summary>HasHitCountStance @0x140829cf0: AdditionalData's m_b49 (GetFlag49 @0x140170ee0).</summary>
    public bool HasHitCountStance(uint id) => hitCountStances.ContainsKey(id);
    /// <summary>Stance @0x140829d60.</summary>
    public StanceData Stance(uint id) => stances.GetValueOrDefault(id);
    /// <summary>HitCountStance @0x140829e20.</summary>
    public StanceData HitCountStance(uint id) => hitCountStances.GetValueOrDefault(id);
    /// <summary>HasFinishSkill @0x140829ee0.</summary>
    public bool HasFinishSkill(uint skillId) => finishSkills.ContainsKey(skillId);
    /// <summary>FinishSkillStance @0x140829f50.</summary>
    public StanceData FinishSkillStance(uint skillId) => finishSkills.GetValueOrDefault(skillId);

    /// <summary>XmlGetAttr(unsigned): an absent or unreadable attribute leaves 0.</summary>
    static uint U(XElement e, string name) =>
        uint.TryParse((string)e.Attribute(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out uint v) ? v : 0;

    /// <summary>XmlTokenList: the attribute's comma separated ids into a set.</summary>
    static void Tokens(XElement e, string name, HashSet<uint> into)
    {
        foreach (var part in ((string)e.Attribute(name) ?? "").Split(','))
            if (uint.TryParse(part.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out uint v)) into.Add(v);
    }
}

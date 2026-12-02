using System.Xml.Linq;

namespace Ms2.Ui.Skills;

/// <summary>
/// The item skill level-up tiers' table (client/ms2/skilltieroptionmanager.cpp): LoadItemOptionSkillTier @0x14080bc00 reads
/// Table/itemOptionSkillTier.xml. Per available &lt;skillTier&gt; (IsElementAvailable) the id (XmlGetAttr, unsigned) and its
/// skillIDs split at ','; a row without a skill is skipped. Each skill goes into the tier's CRBMultiMap under its job group
/// (JobTable::GetJobGroupBySkill, 0 for a skill no job has), so the whole list walks by job group and, within one, in the
/// row's order. A later row of the same id replaces the earlier (s_options.SetAt).
/// </summary>
public sealed class SkillTierOptionTable
{
    /// <summary>The special abilities IsSkillLevelUpTier accepts (skill_levelup_tier_1 to _14).</summary>
    public const int FirstAbility = 0x4d, LastAbility = 0x5a;

    public static readonly SkillTierOptionTable Empty = new(null, null, null);

    readonly Dictionary<uint, List<(int Job, uint Skill)>> options = new();

    /// <param name="available">IsElementAvailable of a row (its feature and locale); null takes every row.</param>
    public SkillTierOptionTable(XDocument doc, Func<XElement, bool> available, JobTable jobs)
    {
        var root = doc?.Root;
        if (root == null || root.Name != "ms2") return;
        foreach (var e in root.Elements("skillTier"))
        {
            if (available != null && !available(e)) continue;
            uint id = Xml.UInt(e, "id");
            var row = new List<(int, uint)>();
            foreach (var token in ((string)e.Attribute("skillIDs") ?? "").Split(','))
            {
                if (token.Length == 0) continue;                        // XmlSplit drops empty tokens
                uint skill = (uint)Xml.Atoll(token);
                int job = jobs?.GetJobGroupBySkill(skill) ?? 0;
                // CRBMultiMap::Insert: after every entry whose key is not greater
                int at = row.Count;
                while (at > 0 && row[at - 1].Item1 > job) at--;
                row.Insert(at, (job, skill));
            }
            if (row.Count == 0) continue;
            options[id] = row;
        }
    }

    /// <summary>The tier ids that have a row.</summary>
    public IEnumerable<uint> Tiers => options.Keys;

    /// <summary>IsSkillLevelUpTier: the special ability is one of the 14 tier options.</summary>
    public static bool IsTierAbility(int special) => special >= FirstAbility && special <= LastAbility;

    /// <summary>GetSkillTier: the tier id (1-14) of a tier special ability.</summary>
    public static uint TierOf(int special) => (uint)(special - (FirstAbility - 1));

    /// <summary>FUN_14080c370 @0x14080c370: the tier's skills of the job group, in the row's order, added to
    /// <paramref name="into"/>; false when the tier has no row.</summary>
    public bool SkillsOf(uint tier, int jobGroup, List<uint> into)
    {
        if (!options.TryGetValue(tier, out var row)) return false;
        foreach (var (job, skill) in row)
            if (job == jobGroup) into.Add(skill);
        return true;
    }

    /// <summary>GetTierSkills @0x14080c1c0: every skill of the tier by job group, added to <paramref name="into"/>; false when
    /// the tier has no row.</summary>
    public bool TierSkills(uint tier, List<uint> into)
    {
        if (!options.TryGetValue(tier, out var row)) return false;
        foreach (var (_, skill) in row) into.Add(skill);
        return true;
    }
}

/// <summary>
/// CSkillTierOptionManager (skilltieroptionmanager.cpp), the own PC's (m_spSkillTier1110): per tier the level its option
/// total gives, and per skill of the player's job group the level of the tier that last changed it.
/// </summary>
public sealed class SkillTierOptionManager
{
    readonly Dictionary<int, ushort> tierLevels = new();      // m_tierLevels
    readonly Dictionary<uint, ushort> skillLevels = new();    // m_skillLevels
    readonly List<uint> skills = new();

    /// <summary>
    /// Update @0x14080b8e0 (PC::Update, pc.cpp:4469, each frame): per tier ability (0x4d-0x5a in order) the level is the
    /// PC's option total (PC::FUN_141662980: CEquipment::GetAbilityTotal of a plain-number ability, else 0) as an unsigned
    /// short. A tier whose level differs from the kept one (0 when none) sets it on each of its skills of
    /// <paramref name="jobGroup"/> (FUN_14080c370). True when any tier changed; the caller then sends status 0xe.
    /// </summary>
    public bool Update(SkillTierOptionTable table, Func<int, int> abilityTotal, int jobGroup)
    {
        bool changed = false;
        for (int sa = SkillTierOptionTable.FirstAbility; sa <= SkillTierOptionTable.LastAbility; sa++)
        {
            ushort level = (ushort)abilityTotal(sa);
            tierLevels.TryGetValue(sa, out ushort old);
            tierLevels[sa] = level;
            if (old == level) continue;
            changed = true;
            skills.Clear();
            table?.SkillsOf(SkillTierOptionTable.TierOf(sa), jobGroup, skills);
            foreach (uint s in skills) skillLevels[s] = level;
        }
        return changed;
    }

    /// <summary>GetSkillLevel @0x14080baf0: the skill's tier level, 0 when none.</summary>
    public ushort GetSkillLevel(uint skillId) => skillLevels.TryGetValue(skillId, out var v) ? v : (ushort)0;

    /// <summary>Clear @0x14080bb80 (the own job change, CSceneStateGame::OnJob mode 2, scenestategame.cpp:7481).</summary>
    public void Clear()
    {
        skillLevels.Clear();
        tierLevels.Clear();
    }
}

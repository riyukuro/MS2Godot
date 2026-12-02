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
        Span<int> totals = stackalloc int[AbilityCount];
        for (int i = 0; i < totals.Length; i++) totals[i] = abilityTotal(SkillTierOptionTable.FirstAbility + i);
        return Update(table, totals, jobGroup);
    }

    /// <summary>The number of tier abilities (0x4d-0x5a).</summary>
    public const int AbilityCount = SkillTierOptionTable.LastAbility - SkillTierOptionTable.FirstAbility + 1;

    /// <summary><see cref="Update(SkillTierOptionTable, Func{int, int}, int)"/> over the totals already read, by ability - 0x4d.</summary>
    public bool Update(SkillTierOptionTable table, ReadOnlySpan<int> totals, int jobGroup)
    {
        bool changed = false;
        for (int sa = SkillTierOptionTable.FirstAbility; sa <= SkillTierOptionTable.LastAbility; sa++)
        {
            ushort level = (ushort)totals[sa - SkillTierOptionTable.FirstAbility];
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

    /// <summary>How many times <see cref="Clear"/> ran (not a client field): a reader that skips an unchanged
    /// <see cref="Update(SkillTierOptionTable, ReadOnlySpan{int}, int)"/> updates again after a clear.</summary>
    public int Clears { get; private set; }

    /// <summary>GetSkillLevel @0x14080baf0: the skill's tier level, 0 when none.</summary>
    public ushort GetSkillLevel(uint skillId) => skillLevels.TryGetValue(skillId, out var v) ? v : (ushort)0;

    /// <summary>Clear @0x14080bb80 (the own job change, CSceneStateGame::OnJob mode 2, scenestategame.cpp:7481).</summary>
    public void Clear()
    {
        Clears = unchecked(Clears + 1);
        skillLevels.Clear();
        tierLevels.Clear();
    }
}

/// <summary>
/// PC::Update's CSkillTierOptionManager::Update (pc.cpp:4469-4473) as the own HUD runs it each frame, with the totals read
/// only when an input changed. Not a client type: the client reads the 14 totals every frame. The inputs are the worn part
/// of each tier ability (compared by value), the own buffs (<see cref="AdditionalBuffList.Changes"/>), the hot time sums
/// (<see cref="SpecialAbilityHotTimes.Version"/>), the PC bang flag, the job group, the manager's
/// <see cref="SkillTierOptionManager.Clears"/> and the objects themselves. With the same inputs the totals are the same,
/// so the skipped update would have changed nothing. A read takes the buffs' sums in one walk
/// (<see cref="AdditionalBuffList.SpecialAbilities"/>). No allocation.
/// </summary>
public sealed class SkillTierTick
{
    const int First = SkillTierOptionTable.FirstAbility;
    readonly int[] totals = new int[SkillTierOptionManager.AbilityCount];
    readonly int[] worn = new int[SkillTierOptionManager.AbilityCount];
    bool valid, pcBang;
    int buffChanges, hotVersion, jobGroup, clears;
    SkillTierOptionManager manager;
    SkillTierOptionTable table;
    Items.ItemOptionTables options;
    AdditionalBuffList buffs;
    SpecialAbilityHotTimes hotTimes;

    /// <summary>How many ticks read the totals (the rest were skipped).</summary>
    public int Reads { get; private set; }

    /// <summary>
    /// The update for this frame: per tier ability 0 unless it is a plain number (IsSpecialNumber, PC::FUN_141662980), else
    /// CEquipment::GetAbilityTotal (equipment.cpp:740-746) of the kept worn part (<paramref name="wornTiers"/>, by
    /// ability - 0x4d), the buffs' sum and the hot time sum (with the PC bang events when <paramref name="pcBang"/>).
    /// True when a tier level changed (the caller sends status 0xe).
    /// </summary>
    public bool Tick(SkillTierOptionManager manager, SkillTierOptionTable table, Items.ItemOptionTables options,
        ReadOnlySpan<int> wornTiers, AdditionalBuffList buffs, SpecialAbilityHotTimes hotTimes, bool pcBang, int jobGroup)
    {
        int bc = buffs?.Changes ?? 0, hv = hotTimes?.Version ?? 0, cl = manager.Clears;
        if (valid && bc == buffChanges && hv == hotVersion && cl == clears && pcBang == this.pcBang && jobGroup == this.jobGroup
            && ReferenceEquals(manager, this.manager) && ReferenceEquals(table, this.table) && ReferenceEquals(options, this.options)
            && ReferenceEquals(buffs, this.buffs) && ReferenceEquals(hotTimes, this.hotTimes) && wornTiers.SequenceEqual(worn))
            return false;
        valid = true;
        buffChanges = bc; hotVersion = hv; clears = cl; this.pcBang = pcBang; this.jobGroup = jobGroup;
        this.manager = manager; this.table = table; this.options = options; this.buffs = buffs; this.hotTimes = hotTimes;
        wornTiers.CopyTo(worn);
        Reads++;
        if (buffs != null) buffs.SpecialAbilities(First, totals);
        else Array.Clear(totals);
        for (int i = 0; i < totals.Length; i++)
        {
            int sa = First + i;
            totals[i] = options == null || !options.IsSpecialNumber(sa) ? 0 : worn[i] + totals[i] + (hotTimes?.Total(sa, pcBang) ?? 0);
        }
        return manager.Update(table, totals, jobGroup);
    }
}

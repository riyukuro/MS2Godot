using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Ui;

namespace Ms2.Formats.World;

/// <summary>
/// DungeonMissionDataTable (commonfiles/dungeonmissiondatatable.cpp, ctor @0x140318c80): Table/DungeonMission.xml. ReadFromXml (@0x140318d40)
/// takes the &lt;ms2&gt; root, then each available DungeonMission row through DungeonMissionData::Create (@0x140314d60): a row without a type is
/// dropped, the others are loaded and kept whatever their Load returned (Create does not look at it), and a row whose id is 0 is dropped.
/// The rows go in with std::map::insert, so the first row of an id stays. A missing file or root gives no rows.
/// The per-type attributes (value1 and value2 of PlayTime, KillNpc, LastHitNpc, DamageBySkill and the others) are read by the type's own
/// Load (<see cref="DungeonMissionData.Create"/>); no client panel uses them, they are the rules the server scores a mission by.
/// </summary>
public sealed class DungeonMissionTable
{
    readonly SortedDictionary<uint, DungeonMissionData> missions = new();

    /// <summary>The table of a data set (<c>Table/DungeonMission.xml</c> through <see cref="TablePath"/>); empty without the file.</summary>
    public DungeonMissionTable(PackSet packs)
        : this(Root(packs), e => FeatureElements.IsAvailable(packs, e)) { }

    /// <summary>The table from the xml itself (tests): <paramref name="root"/> is the file's root (null for none), <paramref name="available"/> IsElementAvailable (every row when null).</summary>
    public DungeonMissionTable(XElement root, Func<XElement, bool> available)
    {
        if (root is not { Name.LocalName: "ms2" }) return;
        available ??= _ => true;
        foreach (var e in root.Elements("DungeonMission"))
        {
            if (!available(e)) continue;
            var d = DungeonMissionData.Create(e);
            if (d == null || d.Id == 0) continue;
            missions.TryAdd(d.Id, d);
        }
    }

    static XElement Root(PackSet packs)
    {
        string entry = packs == null ? null : TablePath.Resolve(packs, "DungeonMission.xml");
        return entry == null ? null : Ms2.Formats.Text.PackXml.Parse(packs.Read("Xml", entry))?.Root;
    }

    /// <summary>GetMission (@0x140318ce0): the mission of an id, null when none.</summary>
    public DungeonMissionData GetMission(uint id) => missions.TryGetValue(id, out var m) ? m : null;

    public int Count => missions.Count;

    /// <summary>Every mission, by id.</summary>
    public IEnumerable<DungeonMissionData> All => missions.Values;
}

/// <summary>DungeonMissionData (commonfiles/dungeonmissiondata.cpp, the base fields every mission type loads): a score of <see cref="MaxScore"/> split into <see cref="ApplyCount"/> steps.</summary>
public sealed class DungeonMissionData
{
    public uint Id;
    /// <summary>The type attribute; the client builds the class "DungeonMissionData" + type, the classes of types it does not know being the base class.</summary>
    public string Type = "";
    public short MaxScore;
    public short ApplyCount = 1;
    public bool IsPenaltyType;

    /// <summary>Create (@0x140314d60) and Load (@0x140314960): the row's id, type, maxScore, applyCount and isPenaltyType, each left alone when missing or unreadable (<see cref="XmlAttr"/>).
    /// Null for a row without a type. The base Load's checks (id 0, applyCount 0 or less, a score the steps do not divide) only log, and the callers ignore its result.</summary>
    public static DungeonMissionData Create(XElement e)
    {
        string type = XmlAttr.Str(e, "type");
        if (string.IsNullOrEmpty(type)) return null;
        var d = new DungeonMissionData();
        XmlAttr.UInt(e, "id", ref d.Id);
        d.Type = type;
        XmlAttr.Short(e, "maxScore", ref d.MaxScore);
        XmlAttr.Short(e, "applyCount", ref d.ApplyCount);
        XmlAttr.Bool(e, "isPenaltyType", ref d.IsPenaltyType);
        d.LoadValues(e);
        return d;
    }

    // ---- the per-type values (dungeonmissiondata.cpp, each class's Load, m_value1 at +0x30 and m_value2 at +0x34 or +0x40) ----

    /// <summary>PlayTime (@0x140314fd0): value1 and value2 as ints, 0 when missing.</summary>
    public int PlayTime1, PlayTime2;
    /// <summary>LimitUserCount (@0x140315110): value1, the user count, 1 when missing.</summary>
    public uint LimitUserCount = 1;
    /// <summary>KillNpc (@0x140315220): value1 the npc id set, value2 the kill count (1 when missing).</summary>
    public SortedSet<uint> KillNpcIds = new();
    public uint KillCount = 1;
    /// <summary>DamageBySkill (@0x1403153c0): value1 the skill id set, value2 the skill level set.</summary>
    public SortedSet<uint> DamageSkillIds = new();
    public SortedSet<ushort> DamageSkillLevels = new();
    /// <summary>UseSkill (@0x1403154e0): value1, the skill id, 0 when missing.</summary>
    public uint UseSkillId;
    /// <summary>GainBuff (@0x1403155f0): value1, the buff id set.</summary>
    public SortedSet<uint> GainBuffIds = new();
    /// <summary>LastHitNpc (@0x1403156f0): value1, the npc id set.</summary>
    public SortedSet<uint> LastHitNpcIds = new();
    /// <summary>UseInteractObject (@0x1403157f0): value1, 0 when missing.</summary>
    public int UseInteractObject;
    /// <summary>DamageToNpc (@0x140315900): value1 the total damage, <see cref="DamagePerApply"/> that over applyCount, value2 the npc id set.</summary>
    public long DamageTotal, DamagePerApply;
    public SortedSet<uint> DamageNpcIds = new();

    /// <summary>
    /// Each type's Load after the base one. Whether it returns false (KillNpc with a value2 of 0; the base checks) only logs, and
    /// <see cref="Create"/>'s callers ignore it, so <see cref="LoadFailed"/> only records it. A type the client has no class for
    /// (DeathCount and the others in the data) is the base class and reads nothing more.
    /// </summary>
    void LoadValues(XElement e)
    {
        switch (Type)
        {
            case "PlayTime":
                XmlAttr.Int(e, "value1", ref PlayTime1);
                XmlAttr.Int(e, "value2", ref PlayTime2);
                break;
            case "LimitUserCount":
                XmlAttr.UInt(e, "value1", ref LimitUserCount);
                break;
            case "KillNpc":
                Set(e, "value1", KillNpcIds);
                XmlAttr.UInt(e, "value2", ref KillCount);
                if (KillCount == 0) LoadFailed = true;      // "DataKillNpc mission value2 is 0"
                break;
            case "DamageBySkill":
                Set(e, "value1", DamageSkillIds);
                foreach (var t in XmlAttr.Tokens(XmlAttr.Str(e, "value2") ?? "")) DamageSkillLevels.Add(unchecked((ushort)XmlAttr.Atoi(t)));
                break;
            case "UseSkill":
                XmlAttr.UInt(e, "value1", ref UseSkillId);
                break;
            case "GainBuff":
                Set(e, "value1", GainBuffIds);
                break;
            case "LastHitNpc":
                Set(e, "value1", LastHitNpcIds);
                break;
            case "UseInteractObject":
                XmlAttr.Int(e, "value1", ref UseInteractObject);
                break;
            case "DamageToNpc":
                XmlAttr.Long(e, "value1", ref DamageTotal);
                Set(e, "value2", DamageNpcIds);
                DamagePerApply = ApplyCount == 0 ? 0 : DamageTotal / ApplyCount;   // the client divides without a check: an applyCount of 0 faults
                break;
        }
    }

    /// <summary>A type's Load returned false (only logged by the client).</summary>
    public bool LoadFailed;

    static void Set(XElement e, string name, SortedSet<uint> set)
    {
        var l = new List<uint>();
        XmlAttr.UIntList(e, name, l);
        foreach (var v in l) set.Add(v);
    }

    /// <summary>DamageToNpc::IsTargetNpc (@0x140315990): any npc with no ids listed, else the listed ones.</summary>
    public bool IsDamageTarget(uint npcId) => DamageNpcIds.Count == 0 || DamageNpcIds.Contains(npcId);

    static short Clamp(short v, short lo, short hi) => v < lo ? lo : v > hi ? hi : v;

    /// <summary>GetScore (@0x140314c20): the score of <paramref name="count"/> applied steps; a penalty mission starts from the full score and loses a step's share each time.</summary>
    public short GetScore(short count)
    {
        short unit = MaxScore;
        if (ApplyCount > 1) unit = (short)(MaxScore / ApplyCount);
        short applied = Clamp(count, 0, ApplyCount);
        if (!IsPenaltyType) return Clamp((short)(unit * applied), 0, MaxScore);
        return Clamp((short)(MaxScore - unit * applied), 0, MaxScore);
    }

    /// <summary>The mission names the client's DungeonMissionCli::vfunc_4 and the room panels show: string table 0x3c (dungeonMissionName.xml) by <see cref="Id"/>.</summary>
    public const int NameTable = 0x3c;
}

using System.Globalization;
using System.Xml.Linq;
using Ms2.Formats.Pack;

namespace Ms2.Ui;

/// <summary>
/// The wedding affinity part of WeddingTable (weddingrewarditem.cpp): the grades of table/weddingexp.xml (LoadExp, &lt;v grade value&gt;),
/// the rewards of table/weddingreward.xml (LoadReward, &lt;v type rewardExp rewardLimit&gt;) and the skills of table/weddingskill.xml
/// (LoadSkill, WeddingSkillData::Read @0x1409079c0). A row of an unavailable feature or locale is left out
/// (<see cref="FeatureElements.IsAvailable"/>). The halls are <see cref="WeddingHallTable"/>. The GMS2 data's skill table has no rows.
/// </summary>
public sealed class WeddingTable
{
    /// <summary>The reward types (commonenum.cpp, Parse_14021baf0): the married life exp is the one the dialog's affinity adds a day.</summary>
    public const int MarriedLife = 1, CoupleMessage = 2, Attendance = 3, LogoutPenalty = 4, MarriageRegister = 5, WeddingExpItem = 6;

    /// <summary>WeddingRewardData: the exp and the limit (1 a day, 2 a month, 0 none).</summary>
    public readonly record struct Reward(long Exp, int Limit);

    /// <summary>WeddingSkillData: type 0 passive (an additional effect with its start and add value), 1 item (the item, its rank and count).</summary>
    public sealed record Skill(int Id, int Type, int RequireGrade, int EffectId, float StartValue, float AddValue, int MaxCount, int ItemId, int ItemRank, int ItemCount)
    {
        /// <summary>WeddingSkillData::GetLevel (@0x140907ad0): 0 for an item skill or a grade below the required one, else the grade steps
        /// past it plus one, at most the max count plus one.</summary>
        public ushort Level(int grade)
        {
            if (Type != 0 || grade < RequireGrade) return 0;
            ushort max = (ushort)(MaxCount + 1), level = (ushort)(grade - RequireGrade + 1);
            return Math.Min(max, level);
        }

        /// <summary>WeddingSkillData::GetValue (@0x140907b50): the percent value of the level (the start value at level 0).</summary>
        public float Value(int grade)
        {
            ushort level = Level(grade);
            if (level == 0) return StartValue * 100.0f;
            return (StartValue + (level - 1) * AddValue) * 100.0f;
        }
    }

    readonly SortedDictionary<int, long> exps = new();
    readonly Dictionary<int, Reward> rewards = new();
    readonly SortedDictionary<int, Skill> skills = new();
    readonly List<Maintenance> maintenance = new();

    /// <summary>WeddingMaintenanceData (weddingMaintenance.xml &lt;mainternance world dayOfWeek time_range="h:m:s-h:m:s"&gt;): a weekly closed window.
    /// The day of week counts from 1 (Sunday); the times are seconds of the day.</summary>
    public readonly record struct Maintenance(int World, int DayOfWeek, int StartSeconds, int EndSeconds)
    {
        /// <summary>WeddingMaintenanceData::IsMaintenance (@0x1409077a0). A window that wraps past midnight (start after end) is on from the
        /// start on its day and, as the client has it, from the end on the next.</summary>
        public bool IsMaintenance(int world, long unix)
        {
            if (World != 0 && World != world) return false;
            var t = Ms2.Net.MsTime.LocalTm(unix);
            int day = (int)t.DayOfWeek + 1, now = t.Hour * 3600 + t.Minute * 60 + t.Second;
            if (StartSeconds > EndSeconds)
            {
                if (day == DayOfWeek) return now > StartSeconds;
                if (day == DayOfWeek + 1) return now >= EndSeconds;
                return false;
            }
            return day == DayOfWeek && now >= StartSeconds && now < EndSeconds;
        }
    }

    /// <summary>WeddingTable::IsMaintenance (@0x140909130): any window holds the time for the world.</summary>
    public bool IsMaintenance(int world, long unix)
    {
        foreach (var m in maintenance) if (m.IsMaintenance(world, unix)) return true;
        return false;
    }

    public int GradeCount => exps.Count;

    /// <summary>The skills in id order (GetSkills, the map the skill page walks).</summary>
    public IEnumerable<Skill> Skills => skills.Values;

    public Skill FindSkill(int id) => skills.TryGetValue(id, out var s) ? s : null;

    /// <summary>WeddingTable::GetGrade (@0x140908f90): one below the first grade (in grade order) whose value is above the exp; past
    /// every grade the max grade.</summary>
    public int Grade(long exp)
    {
        foreach (var (grade, value) in exps)
            if (value > exp) return grade - 1;
        return MaxGrade;
    }

    /// <summary>WeddingTable::GetExpValue (@0x140909070): the exp a grade starts at; 0 for no such grade.</summary>
    public long ExpValue(int grade) => exps.TryGetValue(grade, out long v) ? v : 0;

    /// <summary>WeddingTable::GetMaxGrade (@0x1409090f0): the highest grade key (0 for an empty table; the client reads past the end).</summary>
    public int MaxGrade => exps.Count == 0 ? 0 : exps.Keys.Last();

    /// <summary>WeddingTable::GetRewardExp (@0x140908e60): the reward's exp when its limit has passed since the last time (a day:
    /// IsNotRecentDayChange, a month: IsMonthChanged); 0 for no such reward or a limit not passed.</summary>
    public long RewardExp(int type, long lastTime, long now)
    {
        if (!rewards.TryGetValue(type, out var r)) return 0;
        bool passed = r.Limit switch
        {
            1 => Ms2.Net.MsTime.IsNotRecentDayChange(lastTime, now) != 0,
            2 => IsMonthChanged(lastTime, now),
            _ => true,
        };
        return passed ? r.Exp : 0;
    }

    /// <summary>IsMonthChanged (@0x14086ae10, timeutil.cpp:361): the local year and month of the time and of now differ.</summary>
    public static bool IsMonthChanged(long time, long now)
    {
        DateTime a = Ms2.Net.MsTime.LocalTm(time), b = Ms2.Net.MsTime.LocalTm(now);
        int monthA = a.Year * 100 + a.Month, monthB = b.Year * 100 + b.Month;
        return monthA != 0 && monthB != 0 && monthA != monthB;
    }

    /// <summary>GetDayNumberDifference (@0x14086b900, timeutil.cpp:506): the local calendar days from a to b.</summary>
    public static int DayNumberDifference(long a, long b) =>
        (int)(Ms2.Net.MsTime.LocalTm(b).Date - Ms2.Net.MsTime.LocalTm(a).Date).TotalDays;

    public static WeddingTable Load(PackSet packs)
    {
        var t = new WeddingTable();
        foreach (var v in Rows(packs, "table/weddingexp.xml"))
            t.exps[Num(v, "grade", 1)] = Long(v, "value");
        foreach (var v in Rows(packs, "table/weddingreward.xml"))
        {
            int type = RewardType((string)v.Attribute("type"));
            if (type == 0) continue;
            t.rewards[type] = new Reward(Long(v, "rewardExp"), RewardLimit((string)v.Attribute("rewardLimit")));
        }
        foreach (var v in Rows(packs, "table/weddingskill.xml"))
        {
            var s = new Skill(Num(v, "id"), string.Equals((string)v.Attribute("type"), "item", StringComparison.OrdinalIgnoreCase) ? 1 : 0,
                Num(v, "requireGrade"), Num(v, "additionalEffectID"), Float(v, "startValue"), Float(v, "addValue"), Num(v, "maxCount"),
                Num(v, "itemID"), Num(v, "grade"), Num(v, "count"));
            t.skills[s.Id] = s;
        }
        t.LoadMaintenance(packs);
        return t;
    }

    /// <summary>WeddingTable::LoadMaintenance (@0x140908660): the &lt;mainternance&gt; rows (the client's spelling) of table/weddingMaintenance.xml;
    /// a row without dayOfWeek or with a time_range that is not two "h:m:s" times is left out.</summary>
    void LoadMaintenance(PackSet packs)
    {
        const string path = "table/weddingmaintenance.xml";
        if (packs == null || !packs.Exists("Xml", path)) return;
        var root = Ms2.Formats.Text.PackXml.Parse(packs.Read("Xml", path)).Root;
        if (root == null || root.Name.LocalName != "ms2") return;
        foreach (var v in root.Elements("mainternance"))
        {
            if (!FeatureElements.IsAvailable(packs, v)) continue;
            if (!int.TryParse((string)v.Attribute("dayOfWeek"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int day)) continue;
            var parts = ((string)v.Attribute("time_range") ?? "").Split('-');
            if (parts.Length != 2 || !DayTime(parts[0], out int start) || !DayTime(parts[1], out int end)) continue;
            maintenance.Add(new Maintenance(Num(v, "world"), day, start, end));
        }
    }

    /// <summary>Unk_DayTime::Parse: "h:m:s" as seconds of the day.</summary>
    static bool DayTime(string text, out int seconds)
    {
        seconds = 0;
        var p = text.Trim().Split(':');
        if (p.Length != 3) return false;
        if (!int.TryParse(p[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int h) ||
            !int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int m) ||
            !int.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int sec)) return false;
        seconds = h * 3600 + m * 60 + sec;
        return true;
    }

    public int MaintenanceCount => maintenance.Count;

    /// <summary>A table with maintenance windows (the tests).</summary>
    public WeddingTable WithMaintenance(params Maintenance[] rows) { maintenance.AddRange(rows); return this; }

    /// <summary>A table made from rows (the tests).</summary>
    public static WeddingTable Of(IEnumerable<(int Grade, long Value)> grades, IEnumerable<(int Type, Reward Row)> rewardRows = null, IEnumerable<Skill> skillRows = null)
    {
        var t = new WeddingTable();
        foreach (var (g, v) in grades) t.exps[g] = v;
        foreach (var (type, r) in rewardRows ?? Array.Empty<(int, Reward)>()) t.rewards[type] = r;
        foreach (var s in skillRows ?? Array.Empty<Skill>()) t.skills[s.Id] = s;
        return t;
    }

    static IEnumerable<XElement> Rows(PackSet packs, string path)
    {
        if (packs == null || !packs.Exists("Xml", path)) yield break;
        var root = Ms2.Formats.Text.PackXml.Parse(packs.Read("Xml", path)).Root;
        if (root == null || root.Name.LocalName != "ms2") yield break;
        foreach (var v in root.Elements("v"))
            if (FeatureElements.IsAvailable(packs, v)) yield return v;
    }

    /// <summary>Parse_14021baf0 (commonenum.cpp): the reward type names; 0 for an unknown one (the row is dropped).</summary>
    static int RewardType(string name) => name?.ToLowerInvariant() switch
    {
        "marriedlife" => MarriedLife,
        "couplemessage" => CoupleMessage,
        "attendance" => Attendance,
        "logoutpanelty" => LogoutPenalty,
        "marriageregister" => MarriageRegister,
        "weddingexpitem" => WeddingExpItem,
        _ => 0,
    };

    /// <summary>Parse_14021bbd0: day 1, month 2, else 0.</summary>
    static int RewardLimit(string name) => name?.ToLowerInvariant() switch { "day" => 1, "month" => 2, _ => 0 };

    static int Num(XElement e, string name, int fallback = 0) =>
        int.TryParse((string)e.Attribute(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : fallback;

    static long Long(XElement e, string name) =>
        long.TryParse((string)e.Attribute(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out long v) ? v : 0;

    static float Float(XElement e, string name) =>
        float.TryParse((string)e.Attribute(name), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : 0f;
}

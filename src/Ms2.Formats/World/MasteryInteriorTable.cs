using System.Globalization;
using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;

namespace Ms2.Formats.World;

/// <summary>
/// The grade and point halves of CMasteryInteriorTable (commonfiles/masteryinteriortable.cpp; the extend half is
/// <see cref="HousingExtendTable"/>):
/// <list type="bullet">
/// <item>LoadMastery (@0x140661df0, :114-158): Xml.m2d : table/masteryUGCHousing.xml, &lt;ms2&gt;&lt;masteryUGCHousing&gt;&lt;v
/// value grade ...&gt;, keyed by grade (SetAt: a later row wins); the largest grade is MaxGrade. A row whose reward id, rank
/// and count lists differ in length fails the load there (the rows before it stay).</item>
/// <item>LoadRewards (@0x140662ae0, :241-264): table/ugcHousingPointReward.xml, &lt;ms2&gt;&lt;v housingPoint individualDropBoxId
/// icon stringKey&gt;, keyed by housingPoint.</item>
/// </list>
/// </summary>
public sealed class MasteryInteriorTable
{
    public const string MasteryFile = "masteryugchousing.xml", RewardFile = "ugchousingpointreward.xml";

    /// <summary>InteriorPointReward: the point it needs, its drop box, its icon path and its string key.</summary>
    public sealed record PointReward(long Point, uint DropBox, string Icon, string Key);

    /// <summary>MasteryInteriorInfo::m_items: a grade's reward item, its rank and count.</summary>
    public readonly record struct GradeItem(uint ItemId, int Rank, int Count);

    readonly Dictionary<int, uint> values = new();
    readonly Dictionary<int, GradeItem[]> items = new();
    readonly SortedDictionary<long, PointReward> rewards = new();

    public MasteryInteriorTable(PackSet packs) : this(Doc(packs, MasteryFile), Doc(packs, RewardFile)) { }

    /// <summary>The tables from already parsed documents (tests).</summary>
    public MasteryInteriorTable(XDocument mastery, XDocument reward)
    {
        LoadMastery(mastery);
        LoadRewards(reward);
    }

    /// <summary>m_nMaxGrade: the largest grade read (0 for none).</summary>
    public int MaxGrade { get; private set; }
    public int GradeCount => values.Count;
    public int RewardCount => rewards.Count;

    /// <summary>GetMastery (@0x1406635c0)->m_nValue: the experience the grade needs, null without its row.</summary>
    public uint? Value(int grade) => values.TryGetValue(grade, out uint v) ? v : null;

    /// <summary>m_items of the grade's row (rewardJobItemID / Rank / Count in list order); empty above MaxGrade or without the
    /// row. GetInteriorItems (@0x140663010, :277-298) then keeps the ids that are not 0, whose item exists and whose
    /// limit recommends the job: that filter is the caller's.</summary>
    public IReadOnlyList<GradeItem> Items(int grade) =>
        grade <= MaxGrade && items.TryGetValue(grade, out var a) ? a : Array.Empty<GradeItem>();

    /// <summary>GetPointReward (@0x140663640): the row of the largest housingPoint key not above the points and above 0, or null.</summary>
    public PointReward Reward(long points)
    {
        long best = 0;
        foreach (long k in rewards.Keys)
            if (k <= points && k > best) best = k;
        return best != 0 && rewards.TryGetValue(best, out var r) ? r : null;
    }

    /// <summary>GetDropBox (@0x1406634b0): <see cref="Reward"/>'s individualDropBoxId, 0 without one.</summary>
    public uint DropBox(long points) => Reward(points)?.DropBox ?? 0;

    void LoadMastery(XDocument doc)
    {
        if (doc?.Root is not { Name.LocalName: "ms2" } root || root.Element("masteryUGCHousing") is not { } mastery) return;
        foreach (var v in mastery.Elements("v"))
        {
            // XmlTokenList of the three reward lists: a length mismatch makes LoadMastery return false at this row
            string[] ids = Tokens(v, "rewardJobItemID"), ranks = Tokens(v, "rewardJobItemRank"), counts = Tokens(v, "rewardJobItemCount");
            if (ids.Length != ranks.Length || ranks.Length != counts.Length) return;
            int grade = (int)UInt(v, "grade");
            if (grade >= MaxGrade) MaxGrade = grade;
            values[grade] = UInt(v, "value");
            var row = new GradeItem[ids.Length];
            for (int i = 0; i < row.Length; i++) row[i] = new GradeItem(Num<uint>(ids[i]), Num<int>(ranks[i]), Num<int>(counts[i]));
            items[grade] = row;
        }
    }

    void LoadRewards(XDocument doc)
    {
        if (doc?.Root is not { Name.LocalName: "ms2" } root) return;
        foreach (var v in root.Elements("v"))
        {
            long point = long.TryParse((string)v.Attribute("housingPoint"), NumberStyles.Integer, CultureInfo.InvariantCulture, out long p) ? p : 0;
            rewards[point] = new PointReward(point, UInt(v, "individualDropBoxId"), (string)v.Attribute("icon") ?? "", (string)v.Attribute("stringKey") ?? "");
        }
    }

    static string[] Tokens(XElement e, string name) =>
        ((string)e.Attribute(name) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    static T Num<T>(string s) where T : struct, IParsable<T> => T.TryParse(s, CultureInfo.InvariantCulture, out T v) ? v : default;

    static uint UInt(XElement e, string name) =>
        uint.TryParse((string)e.Attribute(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out uint n) ? n : 0;

    static XDocument Doc(PackSet packs, string file) =>
        packs != null && HousingTable.EntryOf(packs, file) is { } e ? PackXml.Parse(packs.Read("Xml", e)) : null;
}

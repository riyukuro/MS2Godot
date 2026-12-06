using System.Globalization;
using Ms2.Formats.Pack;
using Ms2.Formats.World;

namespace Ms2.Ui;

/// <summary>
/// The wedding hall rows of table/weddingpackage.xml (WeddingTable: &lt;package id&gt; with its &lt;weddingHall id fieldID nightFieldID merat&gt;):
/// what the wedding billboard reads of a ticket's package and hall (WeddingPackage::FindHall, GetHallFieldId, WeddingHallData m_nMerat).
/// Each hall keeps its fields, merat, grade, movie, text key, planner picture and merged reward items; each package its planner npc. A package or hall of an unavailable feature or locale is left out
/// (<see cref="FeatureElements.IsAvailable"/>); the GMS2 data's table has no rows.
/// </summary>
public sealed class WeddingHallTable
{
    /// <summary>A hall: the day and the night field (its map name is the hall text) and the merat price.</summary>
    public readonly record struct Hall(int FieldId, int NightFieldId, int Merat)
    {
        /// <summary>WeddingHallData m_nGrade: the hall class (1 to 3) the reservation coupon and the change rule compare.</summary>
        public int Grade { get; init; }
        /// <summary>WeddingHallData::GetReservationCouponId: the coupon item of the hall class (1 to 3), 0 for any other.</summary>
        public int ReservationCouponId => Grade switch { 1 => 0xd4, 2 => 0xd5, 3 => 0xd6, _ => 0 };
        /// <summary>The movie the hall page plays (m_strVideoPath) and the string key of its text (m_strDesc).</summary>
        public string VideoPath { get; init; }
        public string Desc { get; init; }
        /// <summary>The planner picture name (m_strIllust).</summary>
        public string Illust { get; init; }
        /// <summary>The reward items shown on the hall page, equal (item, rarity) rows merged with their counts added.</summary>
        public IReadOnlyList<RewardItem> Rewards { get; init; }
    }

    /// <summary>A weddingItem row: item id, rarity (grade attribute) and count.</summary>
    public readonly record struct RewardItem(int ItemId, int Rarity, int Count);

    readonly Dictionary<(int Package, int Hall), Hall> halls = new();
    readonly SortedDictionary<int, int> planners = new();
    readonly Dictionary<int, SortedDictionary<int, Hall>> byPackage = new();

    public int Count => halls.Count;

    /// <summary>WeddingPackage::FindHall of the package: null when the package or the hall is none.</summary>
    public Hall? Find(int packageId, int hallId) => halls.TryGetValue((packageId, hallId), out var h) ? h : null;

    /// <summary>WeddingTable::FindPackage: whether the package is in the table.</summary>
    public bool HasPackage(int packageId) => byPackage.ContainsKey(packageId);

    /// <summary>The package's halls in id order (WeddingPackage m_halls is a map by hall id); empty for no package.</summary>
    public IEnumerable<KeyValuePair<int, Hall>> HallsOf(int packageId) =>
        byPackage.TryGetValue(packageId, out var m) ? m : Enumerable.Empty<KeyValuePair<int, Hall>>();

    /// <summary>WeddingTable::FindPackageByPlanner: the first package (by id) whose planner npc is the given one, 0 for none.</summary>
    public int PackageByPlanner(int npcId)
    {
        foreach (var (pid, planner) in planners) if (planner == npcId) return pid;
        return 0;
    }

    /// <summary>WeddingTable::GetHallGrade: 0 for no hall.</summary>
    public int Grade(int packageId, int hallId) => Find(packageId, hallId)?.Grade ?? 0;

    /// <summary>WeddingTable::GetHallFieldId: the night field of the hall at night, else its day field; 0 for no hall.</summary>
    public int FieldId(int packageId, int hallId, bool night) =>
        Find(packageId, hallId) is { } h ? (night ? h.NightFieldId : h.FieldId) : 0;

    /// <summary>The merat the ticket sort compares (a missing hall: 0).</summary>
    public int Merat(int packageId, int hallId) => Find(packageId, hallId)?.Merat ?? 0;

    /// <summary>IsNightTime (weddingproxy.cpp:729): the local hours 6 to 17 are day, the rest night.</summary>
    public static bool IsNight(long unixSeconds)
    {
        int hour = Ms2.Net.MsTime.LocalTm(unixSeconds).Hour;
        return !(hour >= 6 && hour <= 0x11);
    }

    public static WeddingHallTable Load(PackSet packs)
    {
        var t = new WeddingHallTable();
        const string path = "table/weddingpackage.xml";
        if (packs == null || !packs.Exists("Xml", path)) return t;
        var root = Ms2.Formats.Text.PackXml.Parse(packs.Read("Xml", path)).Root;
        if (root == null || root.Name.LocalName != "ms2") return t;
        foreach (var p in root.Elements("package"))
        {
            if (!FeatureElements.IsAvailable(packs, p) || !int.TryParse((string)p.Attribute("id"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int pid)) continue;
            t.planners[pid] = Num(p, "planner");
            t.byPackage[pid] = new SortedDictionary<int, Hall>();
            foreach (var h in p.Elements("weddingHall"))
            {
                if (!FeatureElements.IsAvailable(packs, h) || !int.TryParse((string)h.Attribute("id"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int hid)) continue;
                var rewards = new List<RewardItem>();
                foreach (var r in h.Elements("weddingItem"))
                {
                    var row = new RewardItem(Num(r, "itemID"), Num(r, "grade"), Num(r, "count"));
                    int at = rewards.FindIndex(x => x.ItemId == row.ItemId && x.Rarity == row.Rarity);
                    if (at < 0) rewards.Add(row); else rewards[at] = rewards[at] with { Count = rewards[at].Count + row.Count };
                }
                var hall = new Hall(Num(h, "fieldID"), Num(h, "nightFieldID"), Num(h, "merat"))
                {
                    Grade = Num(h, "grade"),
                    VideoPath = (string)h.Attribute("videoPath") ?? "",
                    Desc = (string)h.Attribute("desc") ?? "",
                    Illust = (string)h.Attribute("mcillust") ?? "",
                    Rewards = rewards,
                };
                t.halls[(pid, hid)] = hall;
                t.byPackage[pid][hid] = hall;
            }
        }
        return t;
    }

    /// <summary>A table made from rows (the tests).</summary>
    public static WeddingHallTable Of(params (int Package, int Hall, Hall Row)[] rows)
    {
        var t = new WeddingHallTable();
        foreach (var (p, h, row) in rows)
        {
            t.halls[(p, h)] = row;
            if (!t.byPackage.TryGetValue(p, out var m)) t.byPackage[p] = m = new SortedDictionary<int, Hall>();
            m[h] = row;
        }
        return t;
    }

    static int Num(System.Xml.Linq.XElement e, string name) =>
        int.TryParse((string)e.Attribute(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : 0;
}

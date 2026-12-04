using System.Globalization;
using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.World;

namespace Ms2.Ui.Items;

/// <summary>RewardPreviewItemTag (rewardpreviewitem.h:24): the badge of a preview item; the order is the sort's (Compare lists the higher tag first).</summary>
public enum RewardPreviewItemTag { None = 0, New = 1, Event = 2 }

/// <summary>
/// RewardPreviewItem (client/ms2/rewardpreviewitem.cpp): one item of a reward preview, its ItemEntity (itemID, grade, count), its tag, the
/// jobs and level range it is shown to, and whether it is tradable.
/// </summary>
public sealed class RewardPreviewItem
{
    public int ItemId, Rank, Count;
    public RewardPreviewItemTag Tag;
    public bool Tradable;
    /// <summary>reqJobs, a comma list of job group ids (XmlTokenList); empty: every job.</summary>
    public readonly List<int> ReqJobs = new();
    /// <summary>reqLevel, "low-high" (GetLevelRangeAttr uidungeoncategory.cpp:210); 0-0: every level.</summary>
    public int ReqLevelLow, ReqLevelHigh;

    /// <summary>Load (@0x140dc2f80): ItemEntity::vfunc_2 (@0x14026ae40: itemID, grade, count), itemTag, reqJobs, reqLevel.</summary>
    public static RewardPreviewItem Load(XElement e)
    {
        var r = new RewardPreviewItem
        {
            ItemId = Int(e, "itemID"), Rank = Int(e, "grade"), Count = Int(e, "count"),
            Tag = ParseTag((string)e.Attribute("itemTag") ?? ""),
        };
        if ((string)e.Attribute("reqJobs") is { } jobs)
            foreach (var t in jobs.Split(',')) r.ReqJobs.Add(ItemData.Atoi(t));
        if ((string)e.Attribute("reqLevel") is { } range)
        {
            var p = range.Split('-');
            if (p.Length == 2)      // a range of another shape is left unread (GetLevelRangeAttr returns 2)
            {
                r.ReqLevelLow = (ushort)ItemData.Atoi(p[0]);
                r.ReqLevelHigh = (ushort)ItemData.Atoi(p[1]);
            }
        }
        return r;
    }

    /// <summary>ParseRewardPreviewItemTag (@0x140dc4ee0): "new" and "event", any case; else none.</summary>
    public static RewardPreviewItemTag ParseTag(string s) =>
        string.Equals(s, "new", StringComparison.OrdinalIgnoreCase) ? RewardPreviewItemTag.New
        : string.Equals(s, "event", StringComparison.OrdinalIgnoreCase) ? RewardPreviewItemTag.Event
        : RewardPreviewItemTag.None;

    /// <summary>Set (@0x140dc3020): the id, rank and tradable flag of a drop result.</summary>
    public static RewardPreviewItem Of(ItemDropEntry result, RewardPreviewItemTag tag = RewardPreviewItemTag.None) =>
        new() { ItemId = result.ItemId, Rank = result.Rank, Tradable = result.Tradable, Tag = tag };

    /// <summary>IsJobValid (@0x140dc3630): no job list passes; else the job group (1 counted as 10) must be listed.</summary>
    public bool IsJobValid(int jobGroup)
    {
        if (ReqJobs.Count == 0) return true;
        if (jobGroup == 1) jobGroup = 10;
        return ReqJobs.Contains(jobGroup);
    }

    /// <summary>IsLevelValid (@0x140dc36e0): 0-0 passes; else the level must lie in the range.</summary>
    public bool IsLevelValid(int level) =>
        (ReqLevelLow == 0 && ReqLevelHigh == 0) || (level >= ReqLevelLow && level <= ReqLevelHigh);

    /// <summary>IsValid (@0x140dc3090).</summary>
    public bool IsValid(int jobGroup, int level) => IsJobValid(jobGroup) && IsLevelValid(level);

    static int Int(XElement e, string a) => ItemData.Atoi((string)e.Attribute(a) ?? "0");

    /// <summary>
    /// RewardPreviewItem::Compare (@0x140dc3140), the preview's sort: false when either item's data is unknown; a higher tag first; a
    /// higher rank first (the data's rank, else the entry's); the type ascending; for type 1 the subtype descending; then the id ascending.
    /// </summary>
    public static bool Less(ItemDataTable items, RewardPreviewItem a, RewardPreviewItem b)
    {
        var da = items.Get(a.ItemId);
        var db = items.Get(b.ItemId);
        if (da == null || db == null) return false;
        if (a.Tag != b.Tag) return a.Tag > b.Tag;
        int ra = da.Rank == 0 ? a.Rank : da.Rank, rb = db.Rank == 0 ? b.Rank : db.Rank;
        if (ra != rb) return ra > rb;
        if (da.Type != db.Type) return da.Type < db.Type;
        if (da.Type == 1 && da.Subtype != db.Subtype) return da.Subtype > db.Subtype;
        return (uint)da.Id < (uint)db.Id;
    }
}

/// <summary>
/// CRewardPreviewTable (rewardpreviewitem.cpp), its two lists of &lt;preview id&gt; rows of an &lt;ms2&gt; root, each holding its available
/// &lt;item&gt; children (RewardPreviewInfo::Load @0x140dc37b0), a later row of an id replacing the earlier (SetAt):
/// the dungeon part (@0x140dc4c60 LoadDungeon, :412): Table/RewardPreview_dungeon.xml by room id, id 0 skipped; the GMS2 data has
/// it in the region folder (table/na/);
/// the boss part (@0x140dc49e0 LoadBoss, :268-292): Table/RewardPreview_boss.xml by npc id, a row whose id does not read as a number
/// skipped (XmlGetAttr's unsigned form). The GMS2 data has no boss file, so there the boss list is empty.
/// </summary>
public sealed class RewardPreviewTable
{
    readonly Dictionary<int, List<RewardPreviewItem>> dungeon = new();
    readonly Dictionary<int, List<RewardPreviewItem>> boss = new();

    public static readonly RewardPreviewTable Empty = new();

    RewardPreviewTable() { }

    public RewardPreviewTable(PackSet packs)
    {
        if (packs == null) return;
        foreach (var (p, items) in Rows(packs, "RewardPreview_boss.xml"))
            if (BossId(p) is { } id) boss[id] = items;
        foreach (var (p, items) in Rows(packs, "RewardPreview_dungeon.xml"))
        {
            int id = ItemData.Atoi((string)p.Attribute("id") ?? "0");
            if (id != 0) dungeon[id] = items;
        }
    }

    static IEnumerable<(XElement Row, List<RewardPreviewItem> Items)> Rows(PackSet packs, string file)
    {
        string entry = TablePath.Resolve(packs, file);
        if (entry == null) yield break;
        var root = Ms2.Formats.Text.PackXml.Parse(packs.Read("Xml", entry))?.Root;
        if (root is not { Name.LocalName: "ms2" }) yield break;
        foreach (var p in root.Elements("preview"))
        {
            var items = new List<RewardPreviewItem>();
            foreach (var i in p.Elements("item"))
                if (FeatureElements.IsAvailable(packs, i)) items.Add(RewardPreviewItem.Load(i));
            yield return (p, items);
        }
    }

    /// <summary>XmlGetAttr(row, "id", unsigned&amp;) (QueryUnsignedAttribute, sscanf "%u"): null when the id is absent or does not start
    /// with a number.</summary>
    internal static int? BossId(XElement p)
    {
        string s = (string)p.Attribute("id");
        if (s == null) return null;
        int i = 0;
        while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        bool neg = i < s.Length && s[i] == '-';
        if (i < s.Length && (s[i] == '-' || s[i] == '+')) i++;
        int start = i;
        long v = 0;
        while (i < s.Length && s[i] >= '0' && s[i] <= '9') v = unchecked(v * 10 + (s[i++] - '0'));
        if (i == start) return null;
        return unchecked((int)(uint)(neg ? -v : v));
    }

    /// <summary>The ids of the rooms that have a preview.</summary>
    public IEnumerable<int> DungeonIds => dungeon.Keys;

    /// <summary>GetDungeon (@0x140dc3d30): the room's preview items, null when it has none.</summary>
    public IReadOnlyList<RewardPreviewItem> GetDungeon(int roomId) => dungeon.TryGetValue(roomId, out var l) ? l : null;

    /// <summary>The ids of the npcs that have a boss preview.</summary>
    public IEnumerable<int> BossIds => boss.Keys;

    /// <summary>GetBoss (@0x140dc3c70): the npc's preview items, null when it has none.</summary>
    public IReadOnlyList<RewardPreviewItem> GetBoss(int npcId) => boss.TryGetValue(npcId, out var l) ? l : null;

    /// <summary>RewardPreviewInfo::GetValid (@0x140dc3950): the items IsValid for the player's job group and level, in the data's
    /// order (no sort).</summary>
    public static List<RewardPreviewItem> GetValid(IReadOnlyList<RewardPreviewItem> items, int jobGroup, int level)
    {
        var l = new List<RewardPreviewItem>();
        if (items != null)
            foreach (var i in items) if (i.IsValid(jobGroup, level)) l.Add(i);
        return l;
    }
}

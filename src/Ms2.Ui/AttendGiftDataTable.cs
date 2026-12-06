using System.Globalization;
using System.Xml.Linq;

namespace Ms2.Ui;

/// <summary>
/// AttendGiftData (Table/attendgiftdata.xml, the day groups of a cash attendance event): <c>&lt;ms2&gt;&lt;AttendGiftData giftID&gt;
/// &lt;group daygroup&gt;&lt;v itemID count grade/&gt;...&lt;/group&gt;...</c>. An event names one table (GameEventCashAttend i0), its days are the
/// groups in document order (GameEventCashAttendCli::GetGroupCount and GetDayGroup @0x140ce3fc0: null for a day past the count).
/// </summary>
public sealed class AttendGiftDataTable
{
    public readonly record struct Gift(int ItemId, int Count, int Grade);

    readonly Dictionary<int, List<IReadOnlyList<Gift>>> byId = new();

    public AttendGiftDataTable(XDocument doc)
    {
        var root = doc?.Root;
        if (root == null) return;
        foreach (var table in root.Elements("AttendGiftData"))
        {
            if (!int.TryParse((string)table.Attribute("giftID"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int id)) continue;
            var days = new List<IReadOnlyList<Gift>>();
            foreach (var group in table.Elements("group"))
            {
                var gifts = new List<Gift>();
                foreach (var v in group.Elements("v"))
                    gifts.Add(new Gift(Int(v, "itemID"), Int(v, "count"), Int(v, "grade")));
                days.Add(gifts);
            }
            byId[id] = days;
        }
    }

    static int Int(XElement e, string name) =>
        int.TryParse((string)e.Attribute(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : 0;

    public int Count => byId.Count;

    /// <summary>The table ids, in ascending order.</summary>
    public IEnumerable<int> Ids => byId.Keys.OrderBy(k => k);

    /// <summary>GetGroupCount: the days of a table (0 for an unknown one).</summary>
    public int GroupCount(int tableId) => byId.TryGetValue(tableId, out var d) ? d.Count : 0;

    /// <summary>GetDayGroup: the gifts of a zero based day; null at or past the count.</summary>
    public IReadOnlyList<Gift> DayGroup(int tableId, int day) =>
        byId.TryGetValue(tableId, out var d) && (uint)day < (uint)d.Count ? d[day] : null;
}

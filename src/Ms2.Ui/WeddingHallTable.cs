using System.Globalization;
using Ms2.Formats.Pack;
using Ms2.Formats.World;

namespace Ms2.Ui;

/// <summary>
/// The wedding hall rows of table/weddingpackage.xml (WeddingTable: &lt;package id&gt; with its &lt;weddingHall id fieldID nightFieldID merat&gt;):
/// what the wedding billboard reads of a ticket's package and hall (WeddingPackage::FindHall, GetHallFieldId, WeddingHallData m_nMerat).
/// Only the three attributes the billboard needs are kept. A package or hall of an unavailable feature or locale is left out
/// (<see cref="FeatureElements.IsAvailable"/>); the GMS2 data's table has no rows.
/// </summary>
public sealed class WeddingHallTable
{
    /// <summary>A hall: the day and the night field (its map name is the hall text) and the merat price.</summary>
    public readonly record struct Hall(int FieldId, int NightFieldId, int Merat);

    readonly Dictionary<(int Package, int Hall), Hall> halls = new();

    public int Count => halls.Count;

    /// <summary>WeddingPackage::FindHall of the package: null when the package or the hall is none.</summary>
    public Hall? Find(int packageId, int hallId) => halls.TryGetValue((packageId, hallId), out var h) ? h : null;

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
            foreach (var h in p.Elements("weddingHall"))
            {
                if (!FeatureElements.IsAvailable(packs, h) || !int.TryParse((string)h.Attribute("id"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int hid)) continue;
                t.halls[(pid, hid)] = new Hall(Num(h, "fieldID"), Num(h, "nightFieldID"), Num(h, "merat"));
            }
        }
        return t;
    }

    /// <summary>A table made from rows (the tests).</summary>
    public static WeddingHallTable Of(params (int Package, int Hall, Hall Row)[] rows)
    {
        var t = new WeddingHallTable();
        foreach (var (p, h, row) in rows) t.halls[(p, h)] = row;
        return t;
    }

    static int Num(System.Xml.Linq.XElement e, string name) =>
        int.TryParse((string)e.Attribute(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : 0;
}

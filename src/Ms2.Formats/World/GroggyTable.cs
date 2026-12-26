using System.Globalization;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Ui;

namespace Ms2.Formats.World;

/// <summary>
/// The global client's groggy table (table/groggy.xml, LoadGroggyData @gms 0x14029d450): the maps in which a player who loses all hp
/// goes down first and can be rescued by the others instead of dying at once. The Korean client has no such state, though its data has the file.
/// </summary>
public sealed class GroggyTable
{
    /// <summary>CGroggyData: the hits a rescue takes, count, the ms until the player dies, whether enemies may rescue, and the share of
    /// the hp a rescued player gets.</summary>
    public sealed record Row(int Map, int Hp, int Count, long Interval, bool EnemyRescuable, float FillHp);

    readonly Dictionary<int, Row> rows = new();
    public IReadOnlyDictionary<int, Row> Rows => rows;

    /// <summary>GetGroggyData (@gms 0x14029d8c0): null for a map without the state.</summary>
    public Row Get(int map) => rows.GetValueOrDefault(map);

    public GroggyTable(PackSet packs)
    {
        const string file = "table/groggy.xml";
        if (!packs.Exists("Xml", file)) return;
        foreach (var e in PackXml.Read(packs, "Xml", file).Root!.Elements("groggy"))
        {
            if (!FeatureElements.IsAvailable(packs, e)) continue;
            string Text(string name) => (string)e.Attribute(name);
            long Number(string name) => long.TryParse(Text(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out long v) ? v : 0;
            int map = (int)Number("mapCode");
            rows[map] = new Row(map, (int)Number("hp"), (int)Number("count"), Number("interval"),
                Text("enermyRescuable") is "1" or "true", Number("rescueeFillHpPercent") * 0.01f);
        }
    }
}

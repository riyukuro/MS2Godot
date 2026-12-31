using System.Xml.Linq;
using Ms2.Quest;

namespace Ms2.Ui.Items;

/// <summary>
/// SetItemTable (GetXmlPath("Table", "SetItemInfo.xml"), setitemtable.cpp:104): the available &lt;set&gt; rows, one per id
/// (FUN_14028faa0), each a SetItemInfo (setiteminfo.cpp:40): id, showEffectIfItsSetItemMotion, isDisableTooltip, the
/// itemIDs list and the available &lt;part&gt;s by count (SetItemOptionPart::Load, setitemoptionpart.cpp:33). LoadSets stops at
/// the first bad row (a set id of 0 or one already read, a part count of 0 or one already read, unequal additionalEffectID
/// and additionalEffectLevel lists), keeping the sets read before it. Per item id the sets that list it, in file order
/// (the std::multimap m_byItem). GMS2 has no &lt;part&gt; in a set: its optionID names an &lt;option id&gt; row of
/// table/setitemoption.xml that holds the parts, their values as &lt;name&gt;_value_base and &lt;name&gt;_rate_base (the rate in
/// the KMS rows' thousandths: pen_rate_base 0.02 is KMS's pen 20). GMS2 CSetItemTable::LoadSetItemOption (@0x140452c30)
/// reads all 35 stats (0..0x22, @0x140453020..0x1404530ed) and special abilities (@0x1404530f3..0x140453277), remapping
/// sgi / sgi_boss by sgi_target / sgi_boss_target via jump table @0x4535e4 (@0x14045313b..0x140453175: 1-&gt;9 sgi,
/// 2-&gt;10 sgi_leader, 3|7-&gt;11 sgi_elite, 4|6-&gt;12 sgi_boss, 5-&gt;unchanged). It holds a set's items by id, so they are listed in
/// that order; the KMS client in the file's.
/// </summary>
public sealed class SetItemTable
{
    public static readonly SetItemTable Empty = new(null, null, null, null, null);
    const string ValueBase = "_value_base", RateBase = "_rate_base";

    /// <summary>The 16 stats SetItemOptionPart::Load reads by their option name (DAT_1439f48d0).</summary>
    static readonly int[] StatKeys = { 0, 1, 2, 3, 4, 13, 14, 15, 16, 17, 20, 23, 24, 25, 26, 31 };
    /// <summary>The 4 specials it reads by their option name (DAT_1439f4910).</summary>
    static readonly int[] SpecialKeys = { 7, 11, 12, 25 };

    /// <summary>SetItemOptionPart: the bonus at a piece count.</summary>
    public sealed class Part
    {
        public int Count { get; init; }
        /// <summary>additionalEffectID with additionalEffectLevel.</summary>
        public (int Id, ushort Level)[] Effects { get; init; } = Array.Empty<(int, ushort)>();
        /// <summary>m_stats / m_specials (std::map, so walked in key order): the non-zero values.</summary>
        public Options Stats { get; init; }
        public Options Specials { get; init; }
        /// <summary>animationPrefix, setEffect and groundAttribute (setitemoptionpart.cpp:47-49; GetAnimationPrefix
        /// @0x1407bce70, GetSetEffect @0x1407bce90): "" without the attribute.</summary>
        public string AnimationPrefix { get; init; } = "";
        public string SetEffect { get; init; } = "";
        public string GroundAttribute { get; init; } = "";
    }

    /// <summary>The option values of a part by option key, ascending: one array, a part has only a few.</summary>
    public readonly struct Options : IEnumerable<KeyValuePair<int, int>>
    {
        readonly KeyValuePair<int, int>[] rows;
        internal Options(SortedDictionary<int, int> values) => rows = values.Count == 0 ? null : values.ToArray();
        KeyValuePair<int, int>[] Rows => rows ?? Array.Empty<KeyValuePair<int, int>>();
        public int Count => Rows.Length;
        public int this[int key] => TryGetValue(key, out int value) ? value : throw new KeyNotFoundException();
        public bool ContainsKey(int key) => TryGetValue(key, out _);
        public bool TryGetValue(int key, out int value)
        {
            foreach (var (k, v) in Rows)
                if (k == key) { value = v; return true; }
            value = 0;
            return false;
        }
        public Enumerator GetEnumerator() => new(Rows);
        IEnumerator<KeyValuePair<int, int>> IEnumerable<KeyValuePair<int, int>>.GetEnumerator() => ((IEnumerable<KeyValuePair<int, int>>)Rows).GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => Rows.GetEnumerator();

        public struct Enumerator
        {
            readonly KeyValuePair<int, int>[] rows;
            int at;
            internal Enumerator(KeyValuePair<int, int>[] rows) { this.rows = rows; at = -1; }
            public bool MoveNext() => ++at < rows.Length;
            public readonly KeyValuePair<int, int> Current => rows[at];
        }
    }

    /// <summary>SetItemInfo.</summary>
    public sealed class Set
    {
        public int Id { get; init; }
        public bool ShowEffect { get; init; }
        public bool DisableTooltip { get; init; }
        public int[] ItemIds { get; init; } = Array.Empty<int>();
        /// <summary>m_parts, in file order.</summary>
        public Part[] Parts { get; init; } = Array.Empty<Part>();

        /// <summary>GetOptionPart: the part of a piece count, null when none; a set has one to a few.</summary>
        public Part PartOf(int count)
        {
            foreach (var p in Parts)
                if (p.Count == count) return p;
            return null;
        }
    }

    readonly Dictionary<int, Set> sets = new();
    // the items of a set that are in no other set have the same array of that one set
    readonly Dictionary<int, Set[]> byItem = new();

    /// <param name="collect">FUN_14028faa0: the available child rows of a name, one per key value.</param>
    /// <param name="available">IsElementAvailable, for the parts.</param>
    /// <param name="statName">GetStatName: a stat's option name.</param>
    /// <param name="specialName">FUN_14081d380: a special's option name.</param>
    /// <param name="optionDoc">GMS2's table/setitemoption.xml, null when the data has none.</param>
    public SetItemTable(XDocument doc, Func<XElement, string, string, IEnumerable<XElement>> collect, Func<XElement, bool> available,
        Func<int, string> statName, Func<int, string> specialName, XDocument optionDoc = null)
    {
        var root = doc?.Root;
        if (root == null || root.Name.LocalName != "ms2" || collect == null) return;
        var options = new Dictionary<int, XElement>();
        Dictionary<string, int> gms2Stats = null, gms2Specials = null;
        if (optionDoc?.Root is { } optionRoot && optionRoot.Name.LocalName == "ms2")
        {
            foreach (var o in collect(optionRoot, "option", "id"))
                options.TryAdd(I(o, "id"), o);
            if (options.Count > 0)
            {
                gms2Stats = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                for (int k = 0; k < 0x23; k++)
                    if (statName(k) is { Length: > 0 } sn) gms2Stats.TryAdd(sn, k);
                gms2Specials = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                for (int k = 1; k < 0xcf; k++)
                    if (specialName(k) is { Length: > 0 } sp) gms2Specials.TryAdd(sp, k);
            }
        }
        var texts = new Dictionary<string, string>(StringComparer.Ordinal);
        string Text(XElement e, string name)
        {
            var t = S(e, name);
            if (texts.TryGetValue(t, out var same)) return same;
            return texts[t] = t;
        }
        var parts = new List<Part>();
        foreach (var e in collect(root, "set", "id"))
        {
            var itemIds = Tokens(e, "itemIDs");
            if (options.Count > 0) itemIds.Sort((a, b) => ((uint)a).CompareTo((uint)b));   // SetItemTable::LoadSets @0x140452610 keeps them in a std::set
            var partRows = e.Elements("part").ToList();
            bool fromOption = false;
            if (partRows.Count == 0 && options.TryGetValue(I(e, "optionID"), out var option))
            {
                fromOption = true;
                partRows = option.Elements("part").Select(KmsPart).ToList();
            }
            parts.Clear();
            foreach (var pe in partRows)
            {
                if (!available(pe)) continue;
                int count = I(pe, "count");
                if (count == 0) return;
                var ids = Tokens(pe, "additionalEffectID");
                var levels = Tokens(pe, "additionalEffectLevel");
                if (ids.Count != levels.Count) return;
                var effects = ids.Count == 0 ? Array.Empty<(int, ushort)>() : new (int, ushort)[ids.Count];
                for (int i = 0; i < ids.Count; i++) effects[i] = (ids[i], (ushort)levels[i]);
                SortedDictionary<int, int> stats = new(), specials = new();
                if (fromOption)
                    ReadGms2PartStatsAndSpecials(pe, stats, specials, gms2Stats, gms2Specials);
                else
                {
                    foreach (int k in StatKeys)
                        if (I(pe, statName(k)) is var v && v != 0) stats[k] = v;
                    foreach (int k in SpecialKeys)
                        if (I(pe, specialName(k)) is var v && v != 0) specials[k] = v;
                }
                if (count < 1 || parts.Exists(p => p.Count == count)) return;    // AddOptionPart
                parts.Add(new Part { Count = count, Effects = effects, Stats = new(stats), Specials = new(specials),
                    AnimationPrefix = Text(pe, "animationPrefix"), SetEffect = Text(pe, "setEffect"), GroundAttribute = Text(pe, "groundAttribute") });
            }
            int setId = I(e, "id");
            if (setId == 0 || sets.ContainsKey(setId)) return;
            var s = new Set { Id = setId, ShowEffect = Flag(e, "showEffectIfItsSetItemMotion"), DisableTooltip = Flag(e, "isDisableTooltip"),
                ItemIds = itemIds.ToArray(), Parts = parts.ToArray() };
            var alone = new[] { s };
            foreach (int id in s.ItemIds)
                byItem[id] = byItem.TryGetValue(id, out var list) ? [.. list, s] : alone;
            sets[s.Id] = s;
        }
    }

    /// <summary>HasSetItem: some set lists the item.</summary>
    public bool HasSetItem(int itemId) => byItem.ContainsKey(itemId);

    /// <summary>GetSetItemInfos: the sets that list the item, in file order.</summary>
    public Set[] SetsOf(int itemId) => byItem.TryGetValue(itemId, out var l) ? l : Array.Empty<Set>();

    /// <summary>Every set, in no order.</summary>
    public IReadOnlyCollection<Set> All => sets.Values;
    /// <summary>GetSetItemInfo: the set of an id, null when none.</summary>
    public Set Get(int setId) => sets.TryGetValue(setId, out var s) ? s : null;

    /// <summary>IsShowEffect (@0x1407c5160, setitemtable.cpp:170): the set's showEffectIfItsSetItemMotion, false without the set.</summary>
    public bool IsShowEffect(int setId) => Get(setId)?.ShowEffect ?? false;

    /// <summary>GMS2 CSetItemTable::LoadSetItemOption (@0x140453020..0x140453277): reads all 35 stats and special abilities
    /// case-insensitively, remapping sgi/sgi_boss by sgi_target/sgi_boss_target via jump table @0x4535e4 (@0x14045313b..0x140453175).</summary>
    static void ReadGms2PartStatsAndSpecials(XElement pe, SortedDictionary<int, int> ofStats, SortedDictionary<int, int> ofSpecials,
        Dictionary<string, int> stats, Dictionary<string, int> specials)
    {
        foreach (var a in pe.Attributes())
        {
            string n = a.Name.LocalName;
            if (!int.TryParse(a.Value, out int v) || v == 0) continue;
            if (stats.TryGetValue(n, out int sk)) { ofStats[sk] = v; continue; }
            if (!specials.TryGetValue(n, out int spk)) continue;
            if (spk == 9) spk = Gms2SgiTargetKey(spk, I(pe, "sgi_target"));
            else if (spk == 12) spk = Gms2SgiTargetKey(spk, I(pe, "sgi_boss_target"));
            ofSpecials[spk] = v;
        }
    }

    static int Gms2SgiTargetKey(int baseKey, int target) => target switch
    {
        1 => 9,         // sgi (normal)
        2 => 10,        // sgi_leader
        3 or 7 => 11,   // sgi_elite
        4 or 6 => 12,   // sgi_boss
        _ => baseKey,   // 0, 5, or unset
    };

    /// <summary>A GMS2 option part in the KMS part's shape: &lt;name&gt;_value_base as &lt;name&gt;, &lt;name&gt;_rate_base as
    /// &lt;name&gt; in thousandths, rounded; the other attributes as they are.</summary>
    static XElement KmsPart(XElement pe)
    {
        var part = new XElement("part");
        foreach (var a in pe.Attributes())
        {
            string n = a.Name.LocalName;
            bool rate = n.EndsWith(RateBase, StringComparison.Ordinal);
            if (!rate && !n.EndsWith(ValueBase, StringComparison.Ordinal)) { part.SetAttributeValue(n, a.Value); continue; }
            if (!double.TryParse(a.Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double x)) continue;
            double v = Math.Round(rate ? x * 1000 : x);
            if (v <= int.MaxValue && v >= int.MinValue)
                part.SetAttributeValue(n[..^(rate ? RateBase.Length : ValueBase.Length)], ((int)v).ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        return part;
    }

    /// <summary>XmlQuery(..., bool&amp;) (setiteminfo.cpp:44-46, tinyxmlhelper.cpp:211): "true", "yes" or "1" in any case; the
    /// data writes "true".</summary>
    static bool Flag(XElement e, string name)
    {
        bool v = false;
        QuestTable.QueryBool(e, name, ref v);
        return v;
    }

    /// <summary>XmlGetAttr into an int: 0 without the attribute.</summary>
    static int I(XElement e, string name) => !string.IsNullOrEmpty(name) && int.TryParse((string)e.Attribute(name), out int v) ? v : 0;

    /// <summary>XmlGetAttr into a string: "" without the attribute.</summary>
    static string S(XElement e, string name) => (string)e.Attribute(name) ?? "";

    /// <summary>XmlTokenList: the comma separated numbers.</summary>
    static List<int> Tokens(XElement e, string name)
    {
        var list = new List<int>();
        foreach (var s in ((string)e.Attribute(name) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (int.TryParse(s, out int v)) list.Add(v);
        return list;
    }
}

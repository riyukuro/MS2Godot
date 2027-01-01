using System.Globalization;
using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Ui;

namespace Ms2.Formats.World;

/// <summary>
/// The client's string tables (Xml.m2d : string/&lt;lang&gt;/*.xml). Tables are read in the preferred language first and filled
/// in from the others (en, then kr), as the player's data may hold only some of them translated.
/// </summary>
public sealed class GameStrings
{
    readonly PackSet packs;
    public readonly string[] Languages;

    /// <summary>
    /// Whether Korean text of one language gives way to a later language's English row (<see cref="Replaces"/>): only when the
    /// first language is not kr. The game runs in the kr folder, which the restore patch fills with English where it has no
    /// Korean row of its own; with kr first, the en folder's rows are no replacement for the kr folder's text (they are
    /// other words: the ban and reserved name lists, the event titles, the cutscene lines).
    /// </summary>
    public bool KoreanGivesWay => !string.Equals(Languages[0], "kr", StringComparison.OrdinalIgnoreCase);

    public GameStrings(PackSet packs, params string[] languages)
    {
        this.packs = packs;
        Languages = (languages.Length > 0 ? languages : new[] { "en" }).Concat(new[] { "en", "kr" }).Distinct().ToArray();
        Languages = WithOwnFolder(packs, Languages);
    }

    /// <summary>The string folder of a data set that has none of <paramref name="languages"/>: the Chinese files hold string/cn alone, and
    /// their client reads that one. Null when the data has one of them, or no strings at all.</summary>
    static string OnlyLanguage(PackSet packs, string[] languages)
    {
        if (packs == null) return null;
        bool Has(string lang) => packs.Exists("Xml", $"string/{lang}/stringcommon.xml");
        try { return languages.Any(Has) ? null : TablePath.RegionFolders.FirstOrDefault(Has); }
        catch (FileNotFoundException) { return null; }
    }

    /// <summary>The string folder to read for <paramref name="language"/>: itself, or the only one the data has (string/cn) when it has
    /// neither that one nor en nor kr.</summary>
    public static string Folder(PackSet packs, string language) => OnlyLanguage(packs, [language, "en", "kr"]) ?? language;

    /// <summary><paramref name="languages"/>, with the data's only string folder in front when the data has none of them.</summary>
    public static string[] WithOwnFolder(PackSet packs, string[] languages) =>
        OnlyLanguage(packs, [.. languages, "en", "kr"]) is { } own ? [own, .. languages] : languages;

    /// <summary>
    /// The &lt;key&gt; rows (or other elements) of every table whose name starts with <paramref name="prefix"/>, preferred language
    /// first. With <paramref name="available"/> a row of another locale or of a feature the data does not have is skipped, as
    /// the loaders that check it skip it (CScriptTable::Load: IsElementAvailable @0x14028f710; CLoadingDescriptionTable::LoadXml:
    /// the same test inside FUN_14028faa0). The season names (CSeasonDataTable::ReadNames) read every row.
    /// </summary>
    public IEnumerable<XElement> Rows(string prefix, string element = "key", bool available = false) =>
        RowFiles(prefix, element, available).SelectMany(f => f);

    /// <summary>The rows of <see cref="Rows"/> one list per table file (preferred language first), for the loaders that fold
    /// each file's rows by id (FUN_14028faa0, <see cref="FeatureElements.Collect{T, TKey}"/>).</summary>
    public IEnumerable<List<XElement>> RowFiles(string prefix, string element = "key", bool available = false)
    {
        foreach (var lang in Languages)
            foreach (var entry in Tables(lang, prefix))
            {
                XDocument x;
                try { x = Parse(packs.Read("Xml", entry)); } catch { continue; }
                yield return x.Descendants(element).Where(e => !available || FeatureElements.IsAvailable(packs, e)).ToList();
            }
    }

    /// <summary>
    /// The available &lt;key id name&gt; rows of the script strings (scriptnpc*.xml, then scriptquest*.xml), each prefix's in the order
    /// of <see cref="Rows"/>; an id that is no number is left out. The files are read side by side.
    /// </summary>
    internal IEnumerable<(long Id, string Name)> ScriptRows()
    {
        var files = new List<string>();
        foreach (var prefix in new[] { "scriptnpc", "scriptquest" })
            foreach (var lang in Languages) files.AddRange(Tables(lang, prefix));
        var read = new List<(long, string)>[files.Count];
        Parallel.For(0, files.Count, i =>
        {
            TableXml table;
            try { table = TableXml.Read(packs, "Xml", files[i]); } catch (Exception bad) when (TableXml.Unreadable(bad)) { return; }
            using (table)
            {
                var rows = read[i] = new(table.ItemCount);
                for (int k = 0; k < table.ItemCount; k++)
                    if (table.At(k) is var r && r.Is("key") && FeatureElements.IsAvailable(packs, r) && long.TryParse(r["id"], out long id)) rows.Add((id, r["name"]));
            }
        });
        return read.Where(rows => rows != null).SelectMany(rows => rows);
    }

    /// <summary>The entries string/&lt;lang&gt;/&lt;prefix&gt;*.xml.</summary>
    IEnumerable<string> Tables(string lang, string prefix)
    {
        string start = $"string/{lang}/{prefix}";   // once per language, not per entry of the archive
        return packs.List("Xml").Where(n => n.StartsWith(start, StringComparison.OrdinalIgnoreCase)
                                             && n.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)).OrderBy(n => n);
    }

    /// <summary>
    /// One table as id -> attribute. Inside one language the table is string/&lt;lang&gt;/&lt;name&gt;.xml and then its parts
    /// &lt;name&gt;_&lt;n&gt;.xml in number order, and the last available row of an id wins (the client's loader SetAts every
    /// row it keeps, in file order: customValue loader FUN_141814310, stringtable.cpp:1076-1106; the GMS2 data has 34
    /// ids with two available rows, e.g. field 23006003 "Shadow Altar" then "Hard Shadow Altar").
    /// A row of a client table with no text is skipped there (stringtable.cpp:1102; not in the race name loader
    /// @0x141813f10 nor in stringcommon's), so it never hides another language's text, except from a text that is only a placeholder
    /// (<see cref="IsUntranslated"/>): such a text never makes an entry for an id a language has an available empty row for,
    /// so the id stays "" as the client's own folder gives it (the kr folder leaves four NPC titles empty, the en folder holds
    /// NPCTITLE_11004101_NAME and three more for them). The first language's text wins
    /// over the later languages', but a localisation marker left where a language has no translation is filled in from the
    /// next language that has a real text, and a marker row never replaces a real text of its own language. A marker that no
    /// language has a real text for is dropped, so the id reads as missing ("") and no surface shows a raw key. The GMS2 data
    /// keeps most skill names in skillname_&lt;job&gt;.xml next to a skillname.xml without them (no id in both). In the KMS
    /// data no table read here has such parts (only the kor*description tables, which are not), so its tables read as before.
    /// STILL-OPEN: the GMS2 exe is packed, so how its string table load orders the parts is not read; the order here
    /// (main file, then _1, _2, ...) only matters for an id in two files, which the data does not have.
    /// With <paramref name="only"/> the table holds just the rows of these ids, each with the text the whole table gives it.
    /// </summary>
    public Dictionary<string, string> Table(string name, string valueAttr, string idAttr = "id", IReadOnlySet<string> only = null)
    {
        var d = MergedRows(name, valueAttr, idAttr, only);
        FixPlurals(name, valueAttr, d);
        return ExpandObjectWords(name, valueAttr, d);
    }

    /// <summary>The rows of <see cref="Table"/> as the languages and parts merge, before the plural names are built and the object
    /// words replaced (the raw winning text of every id, or of the ids in <paramref name="only"/>: a row wins or loses against
    /// the other rows of its own id alone).</summary>
    public Dictionary<string, string> MergedRows(string name, string valueAttr, string idAttr = "id", IReadOnlySet<string> only = null)
    {
        var set = sets.GetValue(packs, _ => new SetTables());
        lock (set.Reads) set.Reads[name] = set.Reads.GetValueOrDefault(name) + 1;   // its own lock: a shared table's read holds the gate of that table only
        var d = new Dictionary<string, string>(StringComparer.Ordinal);
        bool gated = IsClientTable(name) || string.Equals(name, "stringcommon", StringComparison.OrdinalIgnoreCase);
        bool skipEmpty = IsClientTable(name) && !string.Equals(name, "racename", StringComparison.OrdinalIgnoreCase);
        HashSet<string> claimed = skipEmpty ? new(StringComparer.Ordinal) : null;   // ids an earlier language has an available empty row for
        // the languages' files side by side, then merged in the languages' order
        var files = Array.ConvertAll(Languages, lang => (packs.Exists("Xml", $"string/{lang}/{name}.xml") ? new[] { $"string/{lang}/{name}.xml" } : Array.Empty<string>())
            .Concat(Parts(lang, name)).ToArray());
        var read = new (Dictionary<string, string> Own, HashSet<string> Empty)[Languages.Length];
        void ReadLanguage(int i)
        {
            read[i] = (new(StringComparer.Ordinal), skipEmpty ? new(StringComparer.Ordinal) : null);
            foreach (var entry in files[i]) AddRows(read[i].Own, entry, valueAttr, idAttr, gated, skipEmpty, read[i].Empty, only);
        }
        if (files.Count(f => f.Length > 0) > 1) Parallel.For(0, files.Length, ReadLanguage);
        else for (int i = 0; i < files.Length; i++) ReadLanguage(i);
        var ours = valueAttr == "value" && string.Equals(name, "stringcommon", StringComparison.OrdinalIgnoreCase) ? OwnTexts.CommonOf(Languages[0]) : null;
        foreach (var (own, empty) in read)
        {
            foreach (var (id, value) in own)
            {
                if (!d.TryGetValue(id, out string had))
                {
                    if (claimed != null && IsUntranslated(value) && claimed.Contains(id)) continue;   // the id stays "" as the client's own folder gives it
                    d[id] = value;
                }
                else if (Replaces(had, value, KoreanGivesWay)) d[id] = value;
            }
            if (empty != null) claimed.UnionWith(empty);
            if (ours == null) continue;
            // our own row in the player's language comes before another language's
            foreach (var (id, text) in ours)
                if ((only == null || only.Contains(id)) && (!d.TryGetValue(id, out string had) || Replaces(had, text, KoreanGivesWay))) d[id] = text;
            ours = null;
        }
        // a placeholder key left from a language read before the language that has the empty row (the preferred language's own
        // table is the one with the placeholder): the id is "" there too
        if (claimed != null)
            foreach (var id in claimed)
                if (d.TryGetValue(id, out string left) && IsBareKey(left)) d.Remove(id);
        // a marker no language has a real text for is no text: the id is "" for every surface, never the raw key
        foreach (var id in d.Where(kv => IsUntranslated(kv.Value)).Select(kv => kv.Key).ToList()) d.Remove(id);
        return d;
    }

    /// <summary>
    /// The plural name tables of an English client (the singular words never read them): a row that is only the data marker ":s",
    /// ends in it ("Gem Box:s", the kr rows are "&lt;Korean name&gt;:s"), or holds Hangul is no plural name, and the client prints
    /// the row as it is ("Gather &lt;Hangul&gt;:s (9/20)"). This client builds the plural from the singular English name
    /// (<see cref="EnglishPlural"/>), the text before the marker when it is English. A row without the marker and without Hangul
    /// stays as it is, and so does a name that is Hangul in the singular table too (no "s" after Korean). A marked row whose id
    /// the singular table lacks reads empty, as the singular word does. The kr, jp and cn clients read no plural table.
    /// </summary>
    void FixPlurals(string name, string valueAttr, Dictionary<string, string> d)
    {
        string singular = name.ToLowerInvariant() switch
        {
            "itemnameplural" => "itemname", "npcnameplural" => "npcname", "stringmasteryreceipenameplural" => "stringmasteryreceipename", _ => null,
        };
        if (singular == null || valueAttr != "name" || d.Count == 0 || !ReadsPlurals(Languages.FirstOrDefault())) return;
        IReadOnlyDictionary<string, string> names = null;
        foreach (var (id, value) in d.ToList())
        {
            if (value == null || IsPluralName(value)) continue;      // null: a row without the text
            d[id] = PluralName(value, (names ??= Shared(singular)).GetValueOrDefault(id, ""));
        }
    }

    /// <summary>Whether a client of this language reads the plural tables: the kr, jp and cn clients read the singular ones.</summary>
    public static bool ReadsPlurals(string language) => (language ?? "").ToLowerInvariant() is not ("kr" or "jp" or "cn");

    /// <summary>Whether a plural table's row is a plural name as it stands: without the marker ":s" and without Hangul.</summary>
    public static bool IsPluralName(string value) => !value.EndsWith(":s", StringComparison.Ordinal) && !HasHangul(value);

    /// <summary>The plural name of a plural table's row (<see cref="FixPlurals"/>): the row as it stands, or built from the English
    /// text before its marker, else from the <paramref name="singular"/> name; a name with no English text stays without the marker.</summary>
    public static string PluralName(string value, string singular)
    {
        if (IsPluralName(value)) return value;
        string own = value.EndsWith(":s", StringComparison.Ordinal) ? value[..^2].TrimEnd() : "";
        string basis = own.Length != 0 && !HasHangul(own) ? own : singular ?? "";
        if (basis.Length == 0) basis = own;
        return HasHangul(basis) ? basis : EnglishPlural(basis);
    }

    /// <summary>Simple English plural of a name: consonant + y gives ies; ss, us, is, x, z, ch and sh give es; else s. A name already
    /// plural (Knuckles, Boots) stays; a name that does not end in a letter stays, and one ending in a bracket ("Scroll (Top)")
    /// takes the plural on the word before it ("Scrolls (Top)").</summary>
    public static string EnglishPlural(string name)
    {
        if (string.IsNullOrEmpty(name)) return name;
        if (name[^1] == ')' && name.LastIndexOf(" (", StringComparison.Ordinal) is int p and > 0) return EnglishPlural(name[..p]) + name[p..];
        if (!char.IsLetter(name[^1])) return name;
        char c = char.ToLowerInvariant(name[^1]);
        string lower = name.ToLowerInvariant();
        if (c == 'y' && name.Length > 1 && "aeiou".IndexOf(lower[^2]) < 0 && char.IsLetter(name[^2])) return name[..^1] + "ies";
        if (c == 's')
            return lower.EndsWith("ss", StringComparison.Ordinal) || lower.EndsWith("us", StringComparison.Ordinal) || lower.EndsWith("is", StringComparison.Ordinal)
                ? name + "es" : name;
        if (c is 'x' or 'z' || lower.EndsWith("ch", StringComparison.Ordinal) || lower.EndsWith("sh", StringComparison.Ordinal)) return name + "es";
        return name + "s";
    }

    [ThreadStatic] static HashSet<(string Table, string Attr)> expanding;

    /// <summary>
    /// CStringTable::Load (@0x141810f70, stringtable.cpp:631-647) loads every table of table/string.xml and then runs
    /// CReservedWordTable::ReplaceObjectWords over each text that holds a "$", in place, so every reader of such a table gets the
    /// names: the interact object actions' "$item:30001033$", the achievements' "$map:61000001$", the recommend contents'
    /// "$dungeonTitle:N$" and the rest. Done here once per read for the rows a table's own client cache holds (<see cref="IsClientTable"/>,
    /// the attribute its loader reads: "name", or the customValue's). A word whose table has words of its own reads replaced, as the
    /// client's scan replaces inserted text again (FUN_1416fc320). A table (and attribute) read while its own words are being
    /// expanded, which only a cycle of words could cause, is returned as it is, never expanded twice; the data has no such cycle
    /// (a data test builds the word graph). $script and $quest read empty here (no script or quest table at this layer); no client
    /// table holds either word in the KMS or GMS2 data.
    /// </summary>
    Dictionary<string, string> ExpandObjectWords(string name, string valueAttr, Dictionary<string, string> d)
    {
        if (!LoadsAttribute(name, valueAttr)) return d;
        List<string> keys = null;
        foreach (var (id, value) in d)
            if (value != null && value.Contains('$')) (keys ??= new()).Add(id);
        if (keys == null) return d;
        expanding ??= new();
        var key = (name.ToLowerInvariant(), valueAttr);
        if (!expanding.Add(key)) return d;
        try
        {
            var words = new ReservedWords(this, null);
            foreach (var id in keys) d[id] = words.ReplaceObjectWords(d[id]);
        }
        finally { expanding.Remove(key); }
        return d;
    }

    /// <summary>
    /// The tables more than one surface reads by id: the npc names, titles and function names (string tables 2, 19 and 10: the npc
    /// table's row names, the name tags' title row, the mouse hover text, the minimap, the reserved words $npc, $npcName,
    /// $npcTitle, $npcFunction) and the map names (table 3: the map
    /// window, the minimap, the lobby's last position, $map, the portal hover text). Each is read once per data set and
    /// language order and every reader gets the same rows (<see cref="Shared"/>), as the client's one CStringTable holds them.
    /// </summary>
    public static readonly IReadOnlySet<string> SharedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "npcname", "npctitle", "npcfunctionname", "mapname" };

    /// <summary>The per data set state: the shared tables (by language order and table) and the count of table reads.
    /// Rows and Ids are guarded by the set itself, held only to look up or store; a table's first read holds its own gate
    /// (<see cref="Gates"/>), so a second reader of that table waits for it and the readers of other tables do not.</summary>
    sealed class SetTables
    {
        public readonly Dictionary<string, IReadOnlyDictionary<string, string>> Rows = new(StringComparer.Ordinal);
        public readonly Dictionary<string, IReadOnlyDictionary<int, string>> Ids = new(StringComparer.Ordinal);
        public readonly Dictionary<string, object> Gates = new(StringComparer.Ordinal);
        public readonly Dictionary<string, int> Reads = new(StringComparer.OrdinalIgnoreCase);
    }

    static readonly PackCache<SetTables> sets = new();

    string SharedKey(string name) => string.Join(",", Languages) + "|" + name.ToLowerInvariant();

    /// <summary>
    /// The table's "name" rows as <see cref="Table"/> reads them, read once per data set and language order and then shared by
    /// every reader (<see cref="SharedNames"/>, and every table <see cref="ReservedWords.Lookup"/> reads). Nothing may change the rows.
    /// </summary>
    public IReadOnlyDictionary<string, string> Shared(string name) => Shared(name, "name");

    IReadOnlyDictionary<string, string> Shared(string name, string valueAttr)
    {
        var set = sets.GetValue(packs, _ => new SetTables());
        string key = SharedKey(name) + (valueAttr == "name" ? "" : "|" + valueAttr);
        object gate;
        lock (set)
        {
            if (set.Rows.TryGetValue(key, out var had)) return had;
            if (!set.Gates.TryGetValue(key, out gate)) set.Gates[key] = gate = new object();
        }
        lock (gate)
        {
            lock (set)
                if (set.Rows.TryGetValue(key, out var had)) return had;   // read by the reader this one waited for
            var read = Table(name, valueAttr);
            if (string.Equals(name, "mapname", StringComparison.OrdinalIgnoreCase)) read = DesignLabField.WithMapName(read, Languages[0]);   // our own name of the Design Lab
            var rows = NumberedTexts.Of(read);
            lock (set)
            {
                if (set.Rows.TryGetValue(key, out var had)) return had;   // adopted meanwhile (Adopt takes no gate)
                set.Rows[key] = rows;
                return rows;
            }
        }
    }

    /// <summary>
    /// The shared rows of the table: the ones already shared, else <paramref name="rows"/> (the same table read
    /// before), which are shared from now on and must not change.
    /// </summary>
    public IReadOnlyDictionary<string, string> Adopt(string name, IReadOnlyDictionary<string, string> rows)
    {
        var set = sets.GetValue(packs, _ => new SetTables());
        string key = SharedKey(name);
        lock (set)
            if (set.Rows.TryGetValue(key, out var had)) return had;
        rows = NumberedTexts.Of(rows);
        lock (set)
        {
            if (set.Rows.TryGetValue(key, out var had)) return had;
            set.Rows[key] = rows;
            return rows;
        }
    }

    /// <summary>
    /// The shared rows by numeric id (CStringTable::FUN_141811980's key): the ids that parse as an int. The loader
    /// (FUN_141814310, stringtable.cpp:1076) skips a row with empty text and stores the rest with CAtlMap::SetAt, so of two
    /// rows that parse to the same number the later one wins; here the later in the rows' order. Such pairs of the shared
    /// tables have one text (KMS npcname 02040998 and 2040998, SharedNameTablesTests), so that order never changes a name.
    /// The same rows as <see cref="Shared"/> (<see cref="NumberedTexts.Ids"/>); a table with word keys gets a table by number, built once.
    /// </summary>
    public IReadOnlyDictionary<int, string> SharedIds(string name)
    {
        var set = sets.GetValue(packs, _ => new SetTables());
        string key = SharedKey(name);
        lock (set)
            if (set.Ids.TryGetValue(key, out var had)) return had;
        var rows = Shared(name);
        if (rows is NumberedTexts numbered) return numbered.Ids;
        var t = new Dictionary<int, string>(rows.Count);
        foreach (var (k, v) in rows)
            if (!string.IsNullOrEmpty(v) && int.TryParse(k, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n)) t[n] = v;
        lock (set)
        {
            if (set.Ids.TryGetValue(key, out var had)) return had;
            set.Ids[key] = t;
            return t;
        }
    }

    /// <summary>How many times the data set's string/&lt;lang&gt;/&lt;name&gt;.xml table was read (<see cref="Table"/> calls).</summary>
    public static int Reads(PackSet packs, string name)
    {
        if (!sets.TryGetValue(packs, out var set)) return 0;
        lock (set.Reads) return set.Reads.GetValueOrDefault(name);
    }

    HashSet<string> clientTables;
    HashSet<(string Table, string Attr)> clientAttrs;

    /// <summary>Whether the client's cache of the table reads <paramref name="attr"/> (CStringTable::FUN_141813c80: "name", or
    /// the customValue parser's attribute, stringFieldEnterance's uiDescription).</summary>
    public bool LoadsAttribute(string name, string attr)
    {
        if (!IsClientTable(name)) return false;
        return clientAttrs.Contains((name.ToLowerInvariant(), attr));
    }

    /// <summary>
    /// A table the client's CStringTable loads (the rows of table/string.xml that are available themselves: CStringTable::Load
    /// @0x141810f70, stringtable.cpp:615). Every one of them is read by LoadNames / LoadRaceNames / the customValue loader
    /// (FUN_141813c80, stringtable.cpp:1034-1150), which skip each &lt;key&gt; row whose IsElementAvailable (commonutil.cpp:1047)
    /// is false: a locale that is not the client's, or a feature that is off. The other string files (stringcommon, the quest
    /// and script texts, the Flash tables) have their own readers and are not listed here. Data without table/string.xml
    /// gates nothing. stringcommon's own reader applies the same check (CommonString::LoadCommon @0x140259340,
    /// commonstringtable.cpp:5054-5055), so <see cref="Table"/> gates it too.
    /// </summary>
    public bool IsClientTable(string name)
    {
        if (clientTables == null)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var attrs = new HashSet<(string, string)>();
            if (TablePath.Resolve(packs, "string.xml") is { } path)
                foreach (var k in Text.XmlRows.Elements(packs, "Xml", path, "key", rootChildren: true))
                    if (FeatureElements.IsAvailable(packs, k) && k["name"] is { } n)
                    {
                        set.Add(n);
                        bool custom = string.Equals(k["parser"], "customValue", StringComparison.Ordinal);
                        attrs.Add((n.ToLowerInvariant(), custom ? k["parserValue"] ?? "" : "name"));
                    }
            clientAttrs = attrs;
            clientTables = set;
        }
        return clientTables.Contains(name);
    }

    void AddRows(Dictionary<string, string> d, string entry, string valueAttr, string idAttr, bool gated, bool skipEmpty, HashSet<string> empty,
        IReadOnlySet<string> only)
    {
        using var table = TableXml.Read(packs, "Xml", entry);
        for (int i = 0; i < table.ItemCount; i++)       // every <key>, at any depth
        {
            var r = table.At(i);
            if (!r.Is("key")) continue;
            var id = r[idAttr];
            if (id == null || only?.Contains(id) == false) continue;
            if (gated && !FeatureElements.IsAvailable(packs, r["locale"] ?? "", r["feature"] ?? "")) continue;
            string value = r[valueAttr];
            if (skipEmpty && string.IsNullOrEmpty(value)) { empty.Add(id); continue; }
            if (d.TryGetValue(id, out string had) && IsUntranslated(value) && !IsUntranslated(had)) continue;
            d[id] = value;
        }
    }

    /// <summary>
    /// CItemDataTable::LoadItemNameIds (@0x1405594b0, itemdatatable.cpp:927): the "id" of the &lt;key&gt; rows of itemName.xml in
    /// the string folder (FUN_14071ae20) that FUN_14028faa0(root, "key", "id") keeps (<see cref="FeatureElements.Collect{T, TKey}"/>:
    /// the available rows, one per id, a repeat folded by its feature and locale), in the kept rows' order. The folder is the first
    /// language that has the file; a data set that splits the table into numbered parts reads them after it, in part order, as one
    /// table.
    /// </summary>
    public List<int> ItemNameIds()
    {
        var ids = new List<int>();
        foreach (var lang in Languages)
        {
            string entry = $"string/{lang}/itemname.xml";
            var split = Parts(lang, "itemname");
            bool own = packs.Exists("Xml", entry);
            if (!own && split.Count == 0) continue;
            var rows = new List<KeyRow>(40000);
            if (own) KeyRows(entry, rows);
            foreach (var part in split) KeyRows(part, rows);
            var kept = FeatureElements.Collect(packs, rows, static r => r.Id, static r => r.Feature, static r => r.Locale);
            ids.Capacity = kept.Count;
            foreach (var r in kept) ids.Add(r.Id);
            break;
        }
        return ids;
    }

    /// <summary>An itemName.xml &lt;key&gt; row's id, feature and locale ("" when missing).</summary>
    readonly record struct KeyRow(int Id, string Feature, string Locale);

    void KeyRows(string entry, List<KeyRow> rows)
    {
        int before = rows.Count;
        KeyRow last = new(0, "", "");
        void Add(TableXml.Node r)
        {
            if (r.Is("key") && r.TryGet("id", out var id)
                && uint.TryParse(id, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out uint n))
                rows.Add(last = new KeyRow((int)n, Same(r, "feature", last.Feature), Same(r, "locale", last.Locale)));
        }
        using (var file = TableXml.Rows(packs, "Xml", entry))
        {
            while (file.Next()) Add(file.Row);
            if (!file.NotPlain) return;
        }
        rows.RemoveRange(before, rows.Count - before);
        using var table = TableXml.Read(packs, "Xml", entry);
        foreach (var r in table.Root.Elements()) Add(r);
    }

    /// <summary>The attribute's text ("" when missing): the row's before it, where it is the same.</summary>
    static string Same(TableXml.Node r, string name, string last) =>
        !r.TryGet(name, out var v) || v.IsEmpty ? "" : System.Text.Ascii.Equals(v, last) ? last : r[name];


    Dictionary<string, List<(long N, string Entry)>> parts;   // "lang/name" (lower case) -> its parts, built on first use

    /// <summary>The entries string/&lt;lang&gt;/&lt;name&gt;_&lt;n&gt;.xml (n decimal digits) in the order of n; one scan of
    /// the archive's string entries finds the parts of every table.</summary>
    internal IReadOnlyList<string> Parts(string lang, string name)
    {
        if (parts == null)
        {
            var index = new Dictionary<string, List<(long N, string Entry)>>(StringComparer.Ordinal);
            foreach (var e in packs.List("Xml"))
            {
                if (!e.StartsWith("string/", StringComparison.OrdinalIgnoreCase) || !e.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)) continue;
                int us = e.LastIndexOf('_'), dot = e.Length - 4;
                if (us < 0 || dot - us - 1 is < 1 or > 9 || e.IndexOf('/', 7) is var slash && (slash < 0 || slash > us)) continue;
                long n = 0;
                bool digits = true;
                for (int i = us + 1; i < dot && digits; i++)
                    if (e[i] is >= '0' and <= '9') n = n * 10 + (e[i] - '0'); else digits = false;
                if (!digits) continue;
                string key = e.Substring(7, us - 7).ToLowerInvariant();
                if (!index.TryGetValue(key, out var list)) index[key] = list = new();
                list.Add((n, e));
            }
            foreach (var list in index.Values) list.Sort((x, y) => x.N != y.N ? x.N.CompareTo(y.N) : string.CompareOrdinal(x.Entry, y.Entry));
            parts = index;
        }
        return parts.TryGetValue($"{lang}/{name}".ToLowerInvariant(), out var found) ? found.ConvertAll(p => p.Entry) : Array.Empty<string>();
    }

    /// <summary>Common UI strings (stringcommon.xml: key id -> value) with the client's $key:N$ action key names replaced.</summary>
    public Func<string, string> Common()
    {
        var (common, keys) = CommonTables();
        return Common(common, keys, KoreanGivesWay, OwnTexts.CommonOf(Languages[0]));
    }

    /// <summary>The tables <see cref="Common()"/> reads: stringcommon.xml (value) and keyname.xml (name). Read once per data set and
    /// language order (<see cref="Shared(string)"/>): the field screen, the options, the item tables and the login each ask.</summary>
    public (IReadOnlyDictionary<string, string> Common, IReadOnlyDictionary<string, string> Keys) CommonTables() =>
        (Shared("stringcommon", "value"), Shared("keyname"));

    /// <summary>
    /// Our own English for common strings the client asks for that a data set's tables lack or hold in Korean only: the auto
    /// gathering buff pushes' boxes (smartpush.cpp:1375-1455) and the limit break's item name, price and refusals (item.cpp:2301,
    /// uiunlimitedenchantdialog.cpp:279-309) have rows in the KMS kr folder alone, and the GMS2 data has none, though its limit break
    /// is on and takes the price. Written by us, not copied from a data set, and read in the language of the game: the limit break's
    /// by their keys (<see cref="OwnTexts.CommonOf"/>), the others by their sentences (<see cref="OwnWords"/>). A row of the data wins
    /// (<see cref="Common(Dictionary{string, string}, Dictionary{string, string}, bool, IReadOnlyDictionary{string, string})"/>).
    /// </summary>
    public static IReadOnlyDictionary<string, string> OwnCommonText => ownCommonText.Value;

    static readonly Lazy<IReadOnlyDictionary<string, string>> ownCommonText = new(() => new Dictionary<string, string>(OwnTexts.EnglishCommon)
    {
        ["s_mastery_autogatheringbuff_button"] = "foraging boost",
        ["s_mastery_autominingbuff_button"] = "mining boost",
        ["s_mastery_autobreedingbuff_button"] = "ranching boost",
        ["s_mastery_autofarmingbuff_button"] = "farming boost",
        ["s_mastery_autointeraction_lack_buff_item"] = "There is no item for a {0} in your bag.",
        ["s_mastery_autointeraction_buff_use"] = "Use {0} now?",
    });

    /// <summary><see cref="Common()"/> over its tables. <see cref="OwnCommonText"/> stands in for a row the tables lack, and with
    /// <paramref name="koreanGivesWay"/> (<see cref="KoreanGivesWay"/>) for a Korean one; <paramref name="ours"/> are the same strings in
    /// the player's language, before the English.</summary>
    public static Func<string, string> Common(Dictionary<string, string> common, Dictionary<string, string> keys, bool koreanGivesWay = false,
        IReadOnlyDictionary<string, string> ours = null) => Common((IReadOnlyDictionary<string, string>)common, keys, koreanGivesWay, ours);

    public static Func<string, string> Common(IReadOnlyDictionary<string, string> common, IReadOnlyDictionary<string, string> keys, bool koreanGivesWay = false,
        IReadOnlyDictionary<string, string> ours = null) => id =>
    {
        bool has = common.TryGetValue(id, out var s) && s != null;
        if (!has || koreanGivesWay && IsKorean(s))
        {
            if (ours != null && ours.TryGetValue(id, out var own)) return own;
            if (OwnCommonText.TryGetValue(id, out own)) return OwnWords.Of(own);
        }
        if (!has) return null;
        return ReplaceKeys(TouchWords.Shown(id, s, null), keys).Replace("\\n", "\n");
    };

    /// <summary>"$key:57$" -> the key's name (keyname.xml, e.g. Space).</summary>
    public static string ReplaceKeys(string s, IReadOnlyDictionary<string, string> keys)
    {
        int i;
        while ((i = s.IndexOf("$key:", StringComparison.Ordinal)) >= 0)
        {
            int j = s.IndexOf('$', i + 5);
            if (j < 0) break;
            var id = s[(i + 5)..j];
            s = s[..i] + (keys.TryGetValue(id, out var n) ? n : id) + s[(j + 1)..];
        }
        return s;
    }

    /// <summary>
    /// The Flash translator's whole map, as NiGFxLocalizeManager::LoadStringTables (@0x1422eb940, nigfxlocalizemanager.cpp:105-134)
    /// fills it: korFlash.xml by "value" (loader 1, FUN_141628610), usmSubtitleText.xml by "name" (loader 2, LoadUsmSubtitleText),
    /// stringMovie.xml by "name" (loader 3, LoadStringMovie), each from the string folder (FUN_14071ae20, ms2memfile.cpp:543-566;
    /// set at ms2memfile.cpp:324-327). A later row replaces an earlier one. Loader 4 (flashDebug.xml, GetXmlDebugPath) is the
    /// developer layout's file and is not in the packed data. A file the data lacks is skipped (its loader returns false).
    /// The kr folder's table also takes the en folder's rows for the keys it does not have (<see cref="FillMissing"/>): the KMS2
    /// data's kr korFlash.xml lacks 56 (restored data) or 57 (KMS2) keys the en one has (the daily mission dialog's title, points and tooltip, Mushking
    /// Royale, the meso market), so the client, which runs in the kr folder, shows "$s_dailymission_title" as it is. An
    /// en text beats the key on screen. So do the tables of every other language (a global copy's de one lacks 279 keys its en one
    /// has, 129 of them in Korean only in kr; a language no data set has, French, lacks all). After the en rows, another language's
    /// table takes the kr rows for the keys it does not have: the restored data's en korFlash.xml lacks the merge option window's "$s_item_merge_select_option" (its
    /// button while the old and new options are up) and its two hints, which the kr one has, and the client reads kr. A kr
    /// row in Hangul is not taken there (<see cref="HasHangul"/>): the raw KMS2_DEV data's kr table holds 11 such keys the en
    /// one lacks (game option agreement rows, the blue marble trap tag) and the KMS2 data's 72, and an English window keeps
    /// the key it showed before instead of Korean text. This fill is ours: the client reads only the kr folder.
    /// </summary>
    public static Dictionary<string, string> FlashTable(PackSet packs, string language, string locale)
    {
        language = Folder(packs, language);
        var en = language != "en" && FindXml(packs, "string/en/korflash.xml") != null ? FolderFlashTable(packs, "en", locale) : null;
        var kr = language != "kr" && FindXml(packs, "string/kr/korflash.xml") != null ? Filled("kr", null) : null;   // the kr folder's whole map: the movie subtitles carry markers too
        return Filled(language, kr);

        Dictionary<string, string> Filled(string folder, Dictionary<string, string> later)
        {
            var map = FolderFlashTable(packs, folder, locale);
            // the kr folder of a translated data set can be in another language
            return FillFlashTable(map, OwnTranslation(packs, folder, locale), later, en, korean: folder == "kr" && MostlyKorean(map),
                ours: folder is "kr" or "en" ? null : OwnTexts.Of(folder));
        }
    }

    /// <summary>More of the texts are in Hangul than not.</summary>
    static bool MostlyKorean(Dictionary<string, string> map)
    {
        int korean = 0;
        foreach (var text in map.Values) if (IsKorean(text)) korean++;
        return korean * 2 > map.Count;
    }

    /// <summary>Our own text of a key in the language of a string folder whose table <paramref name="map"/> is (the kr folder of a
    /// translated data set can be in another language); null: English.</summary>
    internal static string OwnRow(Dictionary<string, string> map, string folder, string key) =>
        folder == "en" || folder == "kr" && !MostlyKorean(map) ? null : OwnTexts.Of(folder)?.GetValueOrDefault(key);

    /// <summary>The fills of <see cref="FlashTable"/> over the tables it read, in its order (docs/translations.md, "Which text
    /// wins"): the folder's own tables (<paramref name="map"/>, filled in place) keep every key they have a text for, not a placeholder
    /// (<see cref="IsUntranslated"/>: the KMS data's jp tables have one for each wedding and limit break text); then our translation
    /// file (<paramref name="own"/>, <see cref="OwnTranslation"/>); then the en folder's tables (<paramref name="en"/>); then the kr
    /// folder's map (<paramref name="kr"/>, a language other than kr: its untranslated rows and its rows not in Hangul); then the
    /// built-in English (<see cref="OwnFlashText"/>). Null tables are skipped. <paramref name="korean"/>: the
    /// folder is in Korean, so our own Korean rows (<see cref="OwnTexts"/>) come before any English;
    /// <paramref name="ours"/>: the same for another language.</summary>
    public static Dictionary<string, string> FillFlashTable(Dictionary<string, string> map, IReadOnlyDictionary<string, string> own,
        IReadOnlyDictionary<string, string> kr, IReadOnlyDictionary<string, string> en, bool korean = false,
        IReadOnlyDictionary<string, string> ours = null)
    {
        if (own != null) Fill(own);
        if (korean) Fill(OwnTexts.Of("kr"));
        if (ours != null) Fill(ours);
        if (en != null) Fill(en);
        if (kr != null)
        {
            FillUntranslated(map, kr);
            FillMissing(map, kr, skipHangul: true);
        }
        Fill(OwnFlashText);
        return map;

        // a row that is only the data's placeholder is as good as none
        void Fill(IReadOnlyDictionary<string, string> rows)
        {
            FillUntranslated(map, rows);
            FillMissing(map, rows);
        }
    }

    /// <summary>
    /// Our own English for Flash keys a data set's string tables lack while its feature.xml turns the feature on, so the client's
    /// translator would show the raw key: the GMS2 data enables UnlimitedEnchant (NA level 1, Live row 47) and its bag button
    /// and dialog ask for these keys, yet no GMS2 table has a row for them (the KMS tables do). Written here, not copied from
    /// either data set; it fills only keys no table of the data has (<see cref="FillMissing"/>), so a data set that carries the
    /// text keeps its own. It also holds the wedding, mentoring and collection event rows and the
    /// text of our own features (keys starting $s_ms2godot_), which no data set has. A
    /// string folder's translation file (<see cref="OwnTranslation"/>, docs/translations.md) translates every key here and wins
    /// over this English. The client reads no such list (ours).
    /// </summary>
    public static IReadOnlyDictionary<string, string> OwnFlashText => OwnTexts.English;

    /// <summary>
    /// Our translation file of one string folder: Xml/string/&lt;folder&gt;/<see cref="OwnTranslationFile"/>, the korflash.xml
    /// row format (&lt;key id="..." value="..." locale="..."/&gt;, "\n" a line break). It translates our own keys
    /// (<see cref="OwnFlashText"/>) and fills only keys the folder's own tables lack, before the kr and English fills, so the data's
    /// text always wins. The data sets ship no such file; a translation patch package adds it. Empty when the folder has none.
    /// The file comes from a player's own patch package, so it is not trusted: one larger than <see cref="OwnTranslationMaxBytes"/>
    /// or one that does not read (bad XML, a DOCTYPE) is left out whole with one <see cref="Warning"/>, and the data's tables and
    /// the built-in English fill as without it.
    /// </summary>
    public static Dictionary<string, string> OwnTranslation(PackSet packs, string language, string locale)
    {
        return FindXml(packs, $"string/{language}/{OwnTranslationFile}") is { } entry
            ? OwnTranslationOrEmpty(packs.Read("Xml", entry), locale, entry, Warning)
            : new Dictionary<string, string>();
    }

    /// <summary>The rows of the translation file <paramref name="name"/> (<see cref="OwnTranslationRows"/>), or none, with one
    /// line to <paramref name="warn"/>, when it is too large or does not read.</summary>
    public static Dictionary<string, string> OwnTranslationOrEmpty(byte[] xml, string locale, string name, Action<string> warn)
    {
        try { return OwnTranslationRows(xml, locale); }
        catch (Exception e) when (e is InvalidDataException or System.Xml.XmlException)
        {
            warn?.Invoke($"{name}: left out, {e.Message}");
            return new Dictionary<string, string>();
        }
    }

    /// <summary>The largest translation file read (<see cref="OwnTranslation"/>): our keys fit in a few KB in any language.</summary>
    public const int OwnTranslationMaxBytes = 1 << 20;

    /// <summary>Where a translation file that is left out is reported (<see cref="OwnTranslation"/>); the client's log
    /// (any thread).</summary>
    public static Action<string> Warning = line => Console.Error.WriteLine(line);

    /// <summary>The rows of one translation file (<see cref="OwnTranslation"/>): korflash.xml's reading, and a row without text
    /// (no value, an empty one, or the key itself), or with other values ({0}) than our English, left out, so the next fill's text shows. Throws
    /// <see cref="InvalidDataException"/> for a file over <see cref="OwnTranslationMaxBytes"/> and
    /// <see cref="System.Xml.XmlException"/> for one that is not well-formed or carries a DOCTYPE (no DTD is read, no
    /// entity resolved).</summary>
    public static Dictionary<string, string> OwnTranslationRows(byte[] xml, string locale)
    {
        if (xml.Length > OwnTranslationMaxBytes) throw new InvalidDataException($"{xml.Length} bytes, over {OwnTranslationMaxBytes}");
        var map = FlashKeys(xml, locale, "value", new(), UntrustedXml);
        foreach (var key in map.Where(kv => string.IsNullOrEmpty(kv.Value) || kv.Value == kv.Key || OwnFlashText.TryGetValue(kv.Key, out string english) && !OwnTexts.AsksForTheSame(english, kv.Value)).Select(kv => kv.Key).ToList())
            map.Remove(key);
        return map;
    }

    /// <summary>The name of our translation file in a string folder (<see cref="OwnTranslation"/>).</summary>
    public const string OwnTranslationFile = "ms2godot.xml";

    /// <summary>The three Flash string files of one string folder, as the client loads them.</summary>
    static Dictionary<string, string> FolderFlashTable(PackSet packs, string language, string locale)
    {
        var map = new Dictionary<string, string>();
        foreach (var (file, attr) in FlashFiles)
            if (FindXml(packs, $"string/{language}/{file}") is { } entry)
                FlashKeys(packs.Read("Xml", entry), locale, attr, map);
        return map;
    }

    /// <summary>The keys <paramref name="map"/> does not have, from <paramref name="fallback"/>; a marker text is not taken, nor
    /// with <paramref name="skipHangul"/> a text holding Hangul (the kr rows a non-kr table takes).</summary>
    public static void FillMissing(Dictionary<string, string> map, IReadOnlyDictionary<string, string> fallback, bool skipHangul = false)
    {
        foreach (var (key, text) in fallback)
            if (!map.ContainsKey(key) && !IsUntranslated(text) && !(skipHangul && HasHangul(text))) map[key] = text;
    }

    static readonly System.Text.RegularExpressions.Regex ParticleToken = new(@"\$pp2?:[^$]*\$", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>
    /// A text in Korean: it holds Hangul outside the "$pp:a,b$" particle tokens (an English row keeps the token its Korean row
    /// has, and the token's two particles are Hangul).
    /// </summary>
    public static bool IsKorean(string text) =>
        !string.IsNullOrEmpty(text) && HasHangul(text.Contains("$pp", StringComparison.Ordinal) ? ParticleToken.Replace(text, "") : text);

    /// <summary>
    /// Whether <paramref name="later"/>, a later language's row of the same id, replaces <paramref name="had"/>: it is real
    /// text, and <paramref name="had"/> is a localisation marker, or Korean text while <paramref name="later"/> is not. The en
    /// folder of the KMS data holds some rows in Korean where the kr folder's patched row is English, and the English row wins
    /// wherever one exists in any language. Korean text never replaces Korean text, and only gives way at all when
    /// <paramref name="koreanGivesWay"/> (<see cref="KoreanGivesWay"/>: the first language is not kr).
    /// </summary>
    public static bool Replaces(string had, string later, bool koreanGivesWay = true) =>
        !IsUntranslated(later) && (IsUntranslated(had) || koreanGivesWay && !string.IsNullOrEmpty(later) && IsKorean(had) && !IsKorean(later));

    /// <summary>Whether a text holds a Hangul syllable or jamo (U+AC00-U+D7A3, U+1100-U+11FF, U+3130-U+318F).</summary>
    public static bool HasHangul(string text)
    {
        foreach (var c in text)
            if (c is >= '\uAC00' and <= '\uD7A3' or >= '\u1100' and <= '\u11FF' or >= '\u3130' and <= '\u318F') return true;
        return false;
    }

    /// <summary>
    /// A text the data's own localisation step left as its marker: "KORFLASH_&lt;KEY&gt;_VALUE" in the Flash tables (the other
    /// languages' korFlash.xml of the KMS2 data hold 122 of them, e.g. the limit break button, with the feature name after
    /// a ":[F]"), and "STRINGCOMMON_&lt;KEY&gt;_VALUE:[F]&lt;Feature&gt;" in stringcommon.xml (the en table's limit break label is
    /// one; the kr table's is real). The client never reads these as text: the game runs in the kr folder, where every row
    /// is real. <see cref="Table"/> takes the next language's text for a marker, as <see cref="FillUntranslated"/> does for
    /// the Flash tables. The system mail tables have a third form, "SYSTEMMAILCONTENT&lt;LOCALE&gt;_&lt;id&gt;_SENDER", "_SUBJECT"
    /// and "_CONTENT": every row of the en and de folders' systemMailContentKR.xml (400) and systemMailContentCN.xml (71) in
    /// the KMS2 and GMS2 data is one, while the kr folder's rows are real. STILL-OPEN: what the retail client shows for them
    /// when its language is not KR is not in the decompile. The fourth form is the bare key of <see cref="IsBareKey"/>,
    /// "&lt;TABLE&gt;_&lt;id&gt;_&lt;ATTRIBUTE&gt;" with no feature part.
    /// </summary>
    public static bool IsUntranslated(string text) =>
        text != null && (text.StartsWith("KORFLASH_", StringComparison.Ordinal) || IsFeatureMarker(text) || IsSystemMailMarker(text) || IsBareKey(text) || IsCommonKey(text));

    /// <summary>
    /// "STRINGCOMMON_&lt;WORD KEY&gt;_VALUE": the en stringcommon.xml's placeholder for a row it has no text for, with the id's own
    /// words as the key and no feature part (STRINGCOMMON_S_MICROGAME_COUPLE_DANCE_FAIL_MESSAGE_VALUE). Upper case letters,
    /// digits and "_" only.
    /// </summary>
    static bool IsCommonKey(string text)
    {
        if (!text.StartsWith("STRINGCOMMON_", StringComparison.Ordinal) || !text.EndsWith("_VALUE", StringComparison.Ordinal)) return false;
        foreach (var c in text)
            if (c is not (>= 'A' and <= 'Z' or >= '0' and <= '9' or '_')) return false;
        return true;
    }

    /// <summary>
    /// "&lt;TABLE&gt;_&lt;id&gt;_&lt;ATTRIBUTE&gt;" with no feature part: the placeholder key a language's table holds for an id it
    /// has no text for, the same shape as <see cref="IsFeatureMarker"/> without the ":[F]" (the en npctitle rows of the four
    /// NPC titles the kr folder leaves empty are NPCTITLE_11004101_NAME and so on). Upper case letters, "_", digits, "_",
    /// upper case letters; nothing else.
    /// </summary>
    static bool IsBareKey(string text)
    {
        int i = 0;
        while (i < text.Length && text[i] is >= 'A' and <= 'Z') i++;
        if (i == 0 || i >= text.Length || text[i++] != '_') return false;
        int digits = i;
        while (i < text.Length && text[i] is >= '0' and <= '9') i++;
        if (i == digits || i >= text.Length || text[i++] != '_') return false;
        int attr = i;
        while (i < text.Length && text[i] is >= 'A' and <= 'Z') i++;
        return i > attr && i == text.Length;
    }

    /// <summary>
    /// "&lt;TABLE&gt;_&lt;id&gt;_&lt;ATTRIBUTE&gt;:[F]&lt;Feature&gt;": the marker a language's table holds for a row it has no text for
    /// (MAPNAME_02000554_NAME:[F]EpicApocalypse01, NPCNAME_..._NAME, STRINGCOMMON_..._VALUE, ACHIEVEDESCRIPTION_..._DESC).
    /// The part before ":[F]" is upper case letters, digits and underscores only, and a feature name follows it.
    /// </summary>
    static bool IsFeatureMarker(string text)
    {
        int at = text.IndexOf(":[F]", StringComparison.Ordinal);
        if (at < 3 || at + 4 >= text.Length) return false;
        for (int i = 0; i < at; i++)
            if (text[i] is not ((>= 'A' and <= 'Z') or (>= '0' and <= '9') or '_')) return false;
        return text.IndexOf('_') > 0;
    }

    /// <summary>"SYSTEMMAILCONTENT" + upper-case letters + "_" + digits + "_SENDER", "_SUBJECT" or "_CONTENT".</summary>
    static bool IsSystemMailMarker(string text)
    {
        const string Head = "SYSTEMMAILCONTENT";
        if (!text.StartsWith(Head, StringComparison.Ordinal)) return false;
        int i = Head.Length;
        while (i < text.Length && text[i] is >= 'A' and <= 'Z') i++;
        if (i >= text.Length || text[i++] != '_') return false;
        int digits = i;
        while (i < text.Length && text[i] is >= '0' and <= '9') i++;
        if (i == digits) return false;
        var tail = text.AsSpan(i);
        return tail.SequenceEqual("_SENDER") || tail.SequenceEqual("_SUBJECT") || tail.SequenceEqual("_CONTENT");
    }

    /// <summary>A row that is only the localisation marker takes the same key's text from <paramref name="fallback"/> (the kr folder's
    /// table: the data's own text, or the patch package's English), so a language without a translation shows words instead of the
    /// marker. A key the fallback lacks, or holds as a marker too, keeps what the language's table says.</summary>
    public static void FillUntranslated(Dictionary<string, string> map, IReadOnlyDictionary<string, string> fallback)
    {
        foreach (var key in map.Where(kv => IsUntranslated(kv.Value)).Select(kv => kv.Key).ToList())
            if (fallback.TryGetValue(key, out var text) && !IsUntranslated(text)) map[key] = text;
    }

    static readonly (string File, string Attr)[] FlashFiles =
        [("korflash.xml", "value"), ("usmsubtitletext.xml", "name"), ("stringmovie.xml", "name")];

    /// <summary>The Xml entry of a path, its case as the data has it (the client's file system ignores case).</summary>
    static string FindXml(PackSet packs, string path)
    {
        if (packs.Exists("Xml", path)) return path;
        foreach (var e in packs.List("Xml"))
            if (string.Equals(e, path, StringComparison.OrdinalIgnoreCase)) return e;
        return null;
    }

    /// <summary>
    /// korFlash.xml rows as NiGFxLocalizeManager::ParseStringXml (nigfxlocalizemanager.cpp:171) reads them. A row whose locale
    /// attribute is set and differs (case-insensitive, whole name) from the client's locale is skipped; the feature attribute is
    /// not looked at. A row without the value attribute gets its own key as text (XmlGetAttr returns 1 for a missing attribute and
    /// the client then sets text = key); a row without an id keeps the previous row's key (the key variable is outside the loop);
    /// an empty id is added as an empty key. The "\\n" and "\\r" escapes of a present value become line breaks; the later row
    /// replaces an earlier one (SetAt). A key that is not in the map is the caller's: the C++ GetString gives "" for it, while the
    /// Flash translator shows the key itself. The text attribute is "value" for korFlash.xml and "name" for usmSubtitleText.xml
    /// and stringMovie.xml (NiGFxLocalizeManager::LoadStringTables @0x1422eb940, nigfxlocalizemanager.cpp:112-134).
    /// </summary>
    public static Dictionary<string, string> FlashKeys(byte[] xml, string locale, string textAttribute = "value") =>
        FlashKeys(xml, locale, textAttribute, new());

    /// <summary>The same rows read with <paramref name="attr"/> as the text attribute, added to <paramref name="map"/> (AddString's
    /// SetAt: a later row replaces an earlier one).</summary>
    public static Dictionary<string, string> FlashKeys(byte[] xml, string locale, string attr, Dictionary<string, string> map) =>
        FlashKeys(xml, locale, attr, map, null);

    /// <summary>The reader settings of a file from outside the data (<see cref="OwnTranslationRows"/>): a DOCTYPE throws, no
    /// external resource is opened.</summary>
    static readonly System.Xml.XmlReaderSettings UntrustedXml = new()
    {
        DtdProcessing = System.Xml.DtdProcessing.Prohibit,
        XmlResolver = null,
        MaxCharactersInDocument = OwnTranslationMaxBytes,
    };

    static Dictionary<string, string> FlashKeys(byte[] xml, string locale, string attr, Dictionary<string, string> map,
        System.Xml.XmlReaderSettings settings)
    {
        using var xr = System.Xml.XmlReader.Create(new MemoryStream(xml), settings);
        string key = "";
        while (xr.Read())
        {
            if (xr.NodeType != System.Xml.XmlNodeType.Element || xr.Name != "key") continue;
            var rowLocale = xr.GetAttribute("locale");
            if (!string.IsNullOrEmpty(rowLocale) && !string.Equals(rowLocale, locale, StringComparison.OrdinalIgnoreCase)) continue;
            if (xr.GetAttribute("id") is { } id) key = id;
            var v = xr.GetAttribute(attr);
            map[key] = v == null ? key : v.Replace("\\n", "\n").Replace("\\r", "\r");
        }
        return map;
    }

    public static XDocument Parse(byte[] data) => PackXml.Parse(data);
}

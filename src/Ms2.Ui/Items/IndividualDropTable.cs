using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Formats.World;

namespace Ms2.Ui.Items;

/// <summary>One entry GetBoxItems and GetUniqueBoxItems emit (ItemDropResult, itemdroptable.cpp:945); <paramref name="Tradable"/> is the row's
/// tradableCountDeduction (IsTradableCountDeduction, ItemDropData::Load :220); <paramref name="LifeType"/> is the kind of life the
/// item gets (ItemDropItemLife: 1 minutes, 2 an end date, 3 weekly, 4 monthly), 0 for none.</summary>
public sealed record ItemDropEntry(int ItemId, int Count, int Rank, int Enchant, int Tooltip, bool Tradable = false, int MaxCount = 0, int LifeType = 0);

/// <summary>
/// ItemDropTable's individual boxes (ms2/commonfiles/itemdroptable.cpp), the part the select-item-box dialog lists.
/// LoadIndividualBoxes (@0x1402ed0a0) reads table/individualItemDrop_Final.xml: each available &lt;dropBox&gt; keeps its
/// available &lt;group&gt;s (ItemDropIndividualBox::Load @0x1402e8f80; a box without a group is dropped) and each group keeps
/// its available &lt;v&gt; items (ItemDropIndividualGroup::Load @0x1402e8a20; a group without an item is dropped).
/// Each entry exposes both <see cref="ItemDropEntry.Count"/> (minCount) and <see cref="ItemDropEntry.MaxCount"/> (maxCount)
/// for client preview UI (random draws are server-side); CShutdownEventDropBox::AddShutdown (@0x1407d0150,
/// shopeventmanager.cpp:222) has no client callers in gameevent.cpp.
/// <para>The GMS2 data has no individualItemDrop_Final.xml: it writes one flat &lt;individualDropBox individualDropBoxID
/// dropGroup item item2 minCount maxCount enchantLevel showTooltip smartDropRate isApplySmartGenderDrop PackageUIShowGrade&gt;
/// per item over eleven table/individualitemdrop*.xml files, each from the region folder (table/na/) when it holds the file.
/// <see cref="AddGms2Row"/> reads them as the same boxes: the rows of a box and dropGroup are one group, in the order they
/// come, the groups in ascending dropGroup, a group's flags from its first row (isApplySmartGenderDrop is written True/TRUE/0), and PackageUIShowGrade into
/// Rank (GMS2 IndividualDropBox row loader @0x140272db0 -> +0x28 @0x140272e05, emitted by GetBoxItems/GetUniqueBoxItems
/// @0x1402762c4).</para>
/// </summary>
public sealed class IndividualDropTable
{
    internal sealed record Item(int ItemId, int ItemId2, int Rank, int Enchant, int Count, int Tooltip, bool Tradable, bool ShowIconOnGachaUI = true, int MaxCount = 0, int LifeType = 0);
    internal sealed record Group(bool SmartGender, int SmartDropRate, List<Item> Items);

    readonly PackSet packs;
    Places places;
    readonly ConcurrentDictionary<int, List<Group>> built = new();

    public static readonly IndividualDropTable Empty = new(null);

    public IndividualDropTable(PackSet packs) { this.packs = packs; }

    /// <summary>
    /// Where each box's rows lie in the files, from one pass over them that builds no box and keeps no text; a box is built from its own
    /// rows when it is first asked for (<see cref="Box"/>).
    /// </summary>
    sealed class Places
    {
        /// <summary>The data has the flat GMS2 rows (no individualItemDrop_Final.xml).</summary>
        public bool Gms2;
        /// <summary>The files; Rows are the read rows of one that is not plain, whose places are numbers in that list.</summary>
        public readonly List<(string Entry, List<TableXml.Node> Rows)> Files = new();
        /// <summary>The boxes in the order the files name them, each with its first and its last piece.</summary>
        public readonly Dictionary<int, (int First, int Last)> Boxes = new();
        /// <summary>The first <see cref="Count"/>: rows of one box that follow each other in a file; Next is the box's next piece, 0 at the
        /// last. An array: a pass writes here at every row, and the game's first seconds run a List of such a type as unoptimized code.</summary>
        public Piece[] Pieces = new Piece[1024];
        public int Count;
    }

    struct Piece { public int Box, File, Start, Length, Next; }

    const string KmsFile = "table/individualitemdrop_final.xml";

    // built whole, then published by one write: a thread that finds it set reads all of it (GameTables.Shared). One that comes while
    // another reads waits for the rest of that read (GameTables.PrefetchItemTooltip)
    Places All()
    {
        if (places is { } there) return there;
        lock (built) return places ??= FindAll();
    }

    /// <summary>The passes over the files so far.</summary>
    public int Loads;

    Places FindAll()
    {
        Loads++;
        var files = new List<string>();
        bool gms2 = false;
        if (packs != null)
        {
            if (packs.Exists("Xml", KmsFile)) files.Add(KmsFile);
            else
            {
                gms2 = true;
                foreach (var file in Gms2Files)
                    if (TablePath.Resolve(packs, file) is { } name) files.Add(name);
            }
        }
        // a file the pass does not take is read as a tree instead, and all of it from the start
        var trees = new HashSet<string>();
        while (true)
        {
            var found = new Places { Gms2 = gms2 };
            if (files.Find(f => !Find(found, f, trees.Contains(f))) is not { } odd) return found;
            trees.Add(odd);
        }
    }

    // the places of a file's boxes; false: the file is not plain, and what was found of it does not count
    bool Find(Places found, string entry, bool tree)
    {
        if (tree)
        {
            // the rows as they are, never written out again: such a file may hold characters no XML writer takes
            var kept = new List<TableXml.Node>();
            foreach (var row in TableXml.Read(packs, "Xml", entry).Keep().Root.Elements())
                if (Add(found, row, kept.Count, 1, false)) kept.Add(row);
            found.Files.Add((entry, kept));
            return true;
        }
        using var rows = TableXml.Rows(packs, "Xml", entry);
        bool follows = false;      // the row before this one is a box's too
        while (rows.Next()) follows = Add(found, rows.Row, rows.Start, rows.Length, follows);
        found.Files.Add((entry, null));
        return !rows.NotPlain;
    }

    // a row of the file being read (its number is the count of those done) into the places; false: it is no box's
    bool Add(Places found, TableXml.Node row, int start, int length, bool follows)
    {
        if (!row.Is(found.Gms2 ? "individualDropBox" : "dropBox") || !FeatureElements.IsAvailable(packs, row)) return false;
        int next = found.Count, box = Int(row, found.Gms2 ? "individualDropBoxID" : "dropBoxID");
        if (!found.Gms2)
        {
            if (!HasItem(row)) return false;
            found.Boxes[box] = (next, next);      // the last box of an id counts
        }
        else if (follows && found.Pieces[next - 1].Box == box)
        {
            ref var end = ref found.Pieces[next - 1];
            end.Length = start + length - end.Start;
            return true;
        }
        else if (!found.Boxes.TryGetValue(box, out var at)) found.Boxes[box] = (next, next);
        else
        {
            found.Pieces[at.Last].Next = next;
            found.Boxes[box] = (at.First, next);
        }
        if (next == found.Pieces.Length) Array.Resize(ref found.Pieces, next * 2);
        found.Pieces[found.Count++] = new Piece { Box = box, File = found.Files.Count, Start = start, Length = length };
        return true;
    }

    // whether the box keeps a group (one with an item)
    bool HasItem(TableXml.Node box)
    {
        foreach (var g in box.Elements("group"))
            if (FeatureElements.IsAvailable(packs, g))
                foreach (var v in g.Elements("v"))
                    if (FeatureElements.IsAvailable(packs, v)) return true;
        return false;
    }

    /// <summary>The box's groups, null for a box the table does not hold.</summary>
    internal List<Group> Box(int boxId)
    {
        if (built.TryGetValue(boxId, out var had)) return had;
        var all = All();
        if (!all.Boxes.TryGetValue(boxId, out var at)) return null;
        var groups = new SortedDictionary<uint, Group>();
        var kms = new List<Group>();
        var parts = new List<(int, int)>();
        for (int i = at.First, next; ; i = next)
        {
            var piece = all.Pieces[i];
            parts.Add((piece.Start, piece.Length));
            next = piece.Next;
            if (next != 0 && all.Pieces[next].File == piece.File) continue;
            var (entry, kept) = all.Files[piece.File];
            if (kept != null)
                foreach (var (row, _) in parts) Add(kept[row]);
            else
                using (var x = TableXml.Parts(packs.OpenRead("Xml", entry), parts))
                    foreach (var row in x.Root.Elements())
                        Add(Int(row, all.Gms2 ? "individualDropBoxID" : "dropBoxID") == boxId ? row
                            : throw new InvalidDataException($"{entry} is not the file it was: box {boxId} is no longer at its place"));
            if (next == 0) break;
            parts.Clear();
        }
        return built.GetOrAdd(boxId, all.Gms2 ? groups.Values.ToList() : kms);

        void Add(TableXml.Node row) { if (all.Gms2) AddGms2Row(groups, row); else AddKmsGroups(kms, row); }
    }

    void AddKmsGroups(List<Group> groups, TableXml.Node box)
    {
        foreach (var g in box.Elements("group"))
        {
            if (!FeatureElements.IsAvailable(packs, g)) continue;
            var items = new List<Item>();
            foreach (var v in g.Elements("v"))
            {
                if (!FeatureElements.IsAvailable(packs, v)) continue;
                int min = v.Has("minCount") ? Int(v, "minCount") : 1;
                items.Add(new Item(Int(v, "itemID"), Int(v, "itemID2"), Int(v, "uiItemRank"), Int(v, "enchantLevel"), min, Int(v, "showTooltip"),
                    Bool(v, "tradableCountDeduction"), GachaIcon(v), Math.Max(min, Int(v, "maxCount")), LifeType(v)));
            }
            if (items.Count != 0) groups.Add(new Group(Int(g, "isApplySmartGenderDrop") != 0, Int(g, "smartDropRate"), items));
        }
    }

    /// <summary>The files of the GMS2 table in the order the client loads them (LoadIndividualBoxes, GMS2 @0x140277810).</summary>
    static readonly string[] Gms2Files =
    {
        "individualitemdrop.xml", "individualitemdrop_monster.xml", "individualitemdrop_gacha.xml", "individualitemdrop_event.xml",
        "individualitemdrop_eventnpc.xml", "individualitemdrop_charge.xml", "individualitemdrop_quest_obj.xml", "individualitemdrop_quest_mob.xml",
        "individualitemdrop_pet.xml", "individualitemdrop_gearbox.xml", "individualitemdrop_newgacha.xml",
    };

    /// <summary>The experience item, whose GMS2 rows give their counts in units of <see cref="Gms2ExpUnit"/>.</summary>
    const int Gms2ExpItem = 90000008;
    const float Gms2ExpUnit = 10000f;

    /// <summary>
    /// One of the GMS2 data's flat rows into its box (LoadIndividualBoxes, GMS2 @0x140277810). A row's counts are floats, 0 when missing, the
    /// experience item's times 10000, then cut to whole numbers (CItemDropInitParam::Load @0x1402730c0). Its item id is "item", or
    /// "itemCode" when the row has one (@0x140272db0, after @0x140272fd0). A box keeps its groups in a map, so they list in ascending
    /// dropGroup, whatever the file's order; a group whose dropCount and dropCountProbability lists differ in length does not load
    /// (@0x140274bc0) and the row that would have made it is lost.
    /// </summary>
    static void AddGms2Row(SortedDictionary<uint, Group> groups, TableXml.Node e)
    {
        uint groupId = (uint)Int(e, "dropGroup");
        if (!groups.TryGetValue(groupId, out var group))
        {
            if (Tokens(e, "dropCount", (byte)',') != Tokens(e, "dropCountProbability", (byte)',')) return;
            groups[groupId] = group = new Group(Bool(e, "isApplySmartGenderDrop"), Int(e, "smartDropRate"), new List<Item>());
        }
        int id = Int(e, "itemCode") is var code && code != 0 ? code : Int(e, "item");
        group.Items.Add(new Item(id, Int(e, "item2"), Int(e, "PackageUIShowGrade"), Int(e, "enchantLevel"), Gms2Count(e, "minCount", id),
            Int(e, "showTooltip"), Bool(e, "tradableCountDeduction"), GachaIcon(e), Gms2Count(e, "maxCount", id), LifeType(e)));
    }

    static int Gms2Count(TableXml.Node e, string a, int item)
    {
        float v = e.TryGet(a, out var s) && float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : 0;
        return (int)(item == Gms2ExpItem ? v * Gms2ExpUnit : v);
    }

    // the parts of a list that are not empty
    static int Tokens(TableXml.Node e, string a, byte between)
    {
        if (!e.TryGet(a, out var s)) return 0;
        int n = 0;
        for (int i = 0; i < s.Length; i++) if (s[i] != between && (i == 0 || s[i - 1] == between)) n++;
        return n;
    }

    static int Int(TableXml.Node e, string a) => e.TryGet(a, out var s) && ItemData.TryScanInt(s, out long v) ? (int)v : 0;

    /// <summary>XmlQuery(showIconOnGachaUI) (itemdroptable.cpp:224): true unless the attribute says otherwise (the
    /// ItemDropDataIndividual ctor's m_showIconOnGachaUI(true), :939).</summary>
    static bool GachaIcon(TableXml.Node e) => !e.Has("showIconOnGachaUI") || Bool(e, "showIconOnGachaUI");

    /// <summary>ItemDropItemLife::LoadFromXml (@0x14026f290, commonstruct_wa.cpp:574): itemLifeType when the row's life loads (1
    /// needs an itemLifeValue, 2 an itemLifeDateTime of six parts), else 0. A life that loads is valid (IsValid, :623).</summary>
    static int LifeType(TableXml.Node e) => Int(e, "itemLifeType") switch
    {
        1 when Int(e, "itemLifeValue") != 0 => 1,
        2 when Tokens(e, "itemLifeDateTime", (byte)'-') == 6 => 2,
        3 => 3,
        4 => 4,
        _ => 0,
    };

    static bool Bool(TableXml.Node e, string a) =>
        e.TryGet(a, out var s) && (Ascii.EqualsIgnoreCase(s, "true"u8) || (ItemData.TryScanInt(s, out long v) && (int)v != 0));

    /// <summary>The ids of the table's boxes.</summary>
    public IEnumerable<int> BoxIds => All().Boxes.Keys;

    /// <summary>True when the table holds the box.</summary>
    public bool Has(int boxId) => All().Boxes.ContainsKey(boxId);

    /// <summary>
    /// GetBoxItems (@0x1402eaf10): false for a missing box. Per item: skipped when its data is unknown; when
    /// <paramref name="skipHidden"/> and showTooltip is 2; when the group applies the smart gender drop and the item's
    /// gender does not allow <paramref name="gender"/>; when the group's smartDropRate is above 0 and the item does not
    /// recommend <paramref name="job"/>. An itemID2 adds a second entry of the same count, rank and enchant.
    /// </summary>
    public bool GetBoxItems(ItemDataTable items, int boxId, int job, int gender, bool skipHidden, List<ItemDropEntry> output)
    {
        if (Box(boxId) is not { } groups) return false;
        foreach (var g in groups)
            foreach (var i in g.Items)
            {
                var data = items.Get(i.ItemId);
                if (data == null) continue;
                if (skipHidden && i.Tooltip == 2) continue;
                if (g.SmartGender && !data.IsGenderAllowed(gender)) continue;
                if (g.SmartDropRate > 0 && !data.IsJobRecommended(job)) continue;
                output.Add(new ItemDropEntry(i.ItemId, i.Count, i.Rank, i.Enchant, i.Tooltip, i.Tradable, i.MaxCount, i.LifeType));
                if (i.ItemId2 != 0) output.Add(new ItemDropEntry(i.ItemId2, i.Count, i.Rank, i.Enchant, i.Tooltip, i.Tradable, i.MaxCount, i.LifeType));
            }
        return true;
    }

    /// <summary>ItemDropTable::IsGlobalBox (@0x1402ec060): the ids below 10000000 are global boxes, not individual ones.</summary>
    public static bool IsGlobalBox(int boxId) => (uint)boxId < 10000000;

    /// <summary>
    /// GetUniqueBoxItems (@0x1402eb730, itemdroptable.cpp:1294-1345), what the dungeon room's reward preview lists: false for a global
    /// box or an unknown one. Per item, in group order: skipped when its data is unknown, when its id was already emitted (by this call:
    /// the client's set lives in the call, so a second box of the preview may list it again), when showTooltip is 2, when the group applies
    /// the smart gender drop and the item's gender does not allow <paramref name="gender"/>, or when the group's smartDropRate is above 0
    /// and the item does not recommend <paramref name="job"/>. The first entry has count 1; an itemID2 adds a second one with the row's
    /// count, and marks that id seen too. Both carry the row's rank, enchant, showTooltip and tradable flag. The client's first test,
    /// ShutdownDropBox()->IsShutdown(box) (:1298), is left out: that list is only filled by CShutdownEventDropBox::AddShutdown
    /// (@0x1407d0150), which no client code calls, so it never refuses a box.
    /// <para>The GMS2 client (@0x140276f80) lists the rows with showTooltip 2 too, and asks for the gender and the job in every
    /// group, whatever its smart drop settings are.</para>
    /// </summary>
    public bool GetUniqueBoxItems(ItemDataTable items, int boxId, int job, int gender, List<ItemDropEntry> output)
    {
        if (IsGlobalBox(boxId) || Box(boxId) is not { } groups) return false;
        bool gms2 = All().Gms2;
        var seen = new HashSet<int>();
        foreach (var g in groups)
            foreach (var i in g.Items)
            {
                var data = items.Get(i.ItemId);
                if (data == null || seen.Contains(i.ItemId) || (!gms2 && i.Tooltip == 2)) continue;
                if ((gms2 || g.SmartGender) && !data.IsGenderAllowed(gender)) continue;
                if ((gms2 || g.SmartDropRate > 0) && !data.IsJobRecommended(job)) continue;
                output.Add(new ItemDropEntry(i.ItemId, 1, i.Rank, i.Enchant, i.Tooltip, i.Tradable, i.MaxCount, i.LifeType));
                seen.Add(i.ItemId);
                if (i.ItemId2 != 0)
                {
                    output.Add(new ItemDropEntry(i.ItemId2, i.Count, i.Rank, i.Enchant, i.Tooltip, i.Tradable, i.MaxCount, i.LifeType));
                    seen.Add(i.ItemId2);
                }
            }
        return true;
    }

    /// <summary>
    /// GetBoxItems(nBoxId, out) (itemdroptable.cpp:1171), the overload the gacha dialog lists: false for a missing box; every
    /// item of every group, no data, job, gender or tooltip filter, with its showIconOnGachaUI; an itemID2 adds a second
    /// entry of the same count, rank and enchant whose flag is the ItemDropResult ctor's true (:951).
    /// </summary>
    public bool GetBoxItems(int boxId, List<(ItemDropEntry Entry, bool ShowIconOnGachaUI)> output)
    {
        if (Box(boxId) is not { } groups) return false;
        foreach (var g in groups)
            foreach (var i in g.Items)
            {
                output.Add((new ItemDropEntry(i.ItemId, i.Count, i.Rank, i.Enchant, i.Tooltip, i.Tradable, i.MaxCount, i.LifeType), i.ShowIconOnGachaUI));
                if (i.ItemId2 != 0) output.Add((new ItemDropEntry(i.ItemId2, i.Count, i.Rank, i.Enchant, i.Tooltip, i.Tradable, i.MaxCount, i.LifeType), true));
            }
        return true;
    }
}

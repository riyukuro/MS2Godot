using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Ui;

namespace Ms2.Formats.World;

/// <summary>
/// CChapterBookTable (commonfiles/chapterbooktable.cpp): Table/chapterBook.xml. Load (@0x1401d8ff0) takes the available
/// <c>chapterbook</c> rows under &lt;ms2&gt; by id (FUN_14028faa0), reads each with CChapterBookData::Read (@0x1401d8bc0) and files
/// it under its id; a skill point reward fills the skill map and a stat point reward the stat map under the row's epilogue quest.
/// </summary>
public sealed class ChapterBookTable
{
    public const string File = "chapterbook.xml";

    /// <summary>Unk_ChapterReward: type (1 item, 2 stat point, 3 skill point), the point value, the item (type 1) and the skill
    /// point kind (type 3: 1, or 2 for the second value 1).</summary>
    public sealed record Reward(int Type, int Value, int ItemId, int Rank, int Count, int Kind);

    /// <summary>CChapterBookData: id, prologue and epilogue quest ids, and up to two rewards.</summary>
    public sealed record Book(int Id, int Prologue, int Epilogue, IReadOnlyList<Reward> Rewards);

    readonly Dictionary<int, Book> books = new();
    readonly Dictionary<int, (int Kind, int Points)> skill = new();
    readonly Dictionary<int, int> stat = new();

    public ChapterBookTable(PackSet packs)
    {
        string entry = TablePath.Resolve(packs, File);
        if (entry == null) return;
        var root = Ms2.Formats.Text.PackXml.Parse(packs.Read("Xml", entry))?.Root;
        if (root is not { Name.LocalName: "ms2" }) return;
        Load(FeatureElements.Collect(packs, root, "chapterbook", "id"));
    }

    /// <summary>The rows as FUN_14028faa0 kept them.</summary>
    public ChapterBookTable(IEnumerable<XElement> rows) => Load(rows);

    void Load(IEnumerable<XElement> rows)
    {
        foreach (var e in rows)
        {
            var book = Read(e);
            foreach (var r in book.Rewards)
            {
                if (r.Type == 3) skill[book.Epilogue] = (r.Kind, r.Value);
                else if (r.Type == 2) stat[book.Epilogue] = r.Value;
            }
            books[book.Id] = book;
        }
    }

    /// <summary>CChapterBookData::Read: id, prologue, epilogue, then rewardType1/rewardValue1 and rewardType2/rewardValue2 (a
    /// type that is not item, statPoint or skillPoint, ignoring case, skips the slot).</summary>
    static Book Read(XElement e)
    {
        int id = Atoi(e, "id"), prologue = Atoi(e, "prologue"), epilogue = Atoi(e, "epilogue");
        var rewards = new List<Reward>();
        for (int i = 1; i <= 2; i++)
        {
            int type = TypeOf((string)e.Attribute("rewardType" + i));
            string value = (string)e.Attribute("rewardValue" + i) ?? "";
            if (type == 0) continue;
            if (type == 1)
            {
                // ItemEntity::vfunc_1 (commonstruct_wa.cpp:52): "itemId,rank,count", a missing field keeps the default 1
                var v = Split(value);
                rewards.Add(new Reward(1, 0, v.Count >= 1 ? v[0] : 0, v.Count >= 2 ? v[1] : 1, v.Count >= 3 ? v[2] : 1, 1));
            }
            else if (type == 3)
            {
                var v = Split(value);
                int kind = 1;
                if (v.Count > 1) kind = v[1] == 0 ? 1 : v[1] == 1 ? 2 : 1;
                rewards.Add(new Reward(3, v.Count > 0 ? v[0] : 0, 0, 1, 1, kind));
            }
            else rewards.Add(new Reward(2, ReservedWords.Atoi(value), 0, 1, 1, 1));
        }
        return new Book(id, prologue, epilogue, rewards);
    }

    /// <summary>FUN_1401d9640: "item" 1, "statPoint" 2, "skillPoint" 3 (ignoring case), else 0.</summary>
    static int TypeOf(string s)
    {
        if (string.IsNullOrEmpty(s)) return 0;
        if (s.Equals("item", StringComparison.OrdinalIgnoreCase)) return 1;
        if (s.Equals("statPoint", StringComparison.OrdinalIgnoreCase)) return 2;
        if (s.Equals("skillPoint", StringComparison.OrdinalIgnoreCase)) return 3;
        return 0;
    }

    /// <summary>ParseIntArray (@0x1401d9a30): the comma separated tokens through _wtoi.</summary>
    static List<int> Split(string s)
    {
        var list = new List<int>();
        foreach (var t in s.Split(',', StringSplitOptions.RemoveEmptyEntries)) list.Add(ReservedWords.Atoi(t));
        return list;
    }

    static int Atoi(XElement e, string a) => ReservedWords.Atoi((string)e.Attribute(a) ?? "");

    public int Count => books.Count;

    /// <summary>Every row, in id order.</summary>
    public IEnumerable<Book> Books => books.Values.OrderBy(b => b.Id);

    /// <summary>Get(id): the row, else null.</summary>
    public Book Get(int id) => books.TryGetValue(id, out var b) ? b : null;

    /// <summary>GetByEpilogue: every row whose epilogue is the quest, in id order (the client walks its hash map).</summary>
    public IEnumerable<Book> GetByEpilogue(int epilogue) => books.Values.Where(b => b.Epilogue == epilogue).OrderBy(b => b.Id);

    /// <summary>FindIdByPrologue (@0x1401d9540): the id of the row whose prologue is the quest, else 0.</summary>
    public int FindIdByPrologue(int prologue) => books.Values.Where(b => b.Prologue == prologue).OrderBy(b => b.Id).Select(b => b.Id).FirstOrDefault();

    /// <summary>GetSkillMap: epilogue quest to (kind, points).</summary>
    public IReadOnlyDictionary<int, (int Kind, int Points)> SkillMap => skill;

    /// <summary>GetStatMap: epilogue quest to points.</summary>
    public IReadOnlyDictionary<int, int> StatMap => stat;
}

using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Ui;

namespace Ms2.Formats.World;

/// <summary>
/// CStoryBookTable (storybooktable.cpp): Table/storybook.xml, the books the story book viewer (UICartoonDialog) shows.
/// Load (@0x14180bd40) takes the available <c>book</c> rows under &lt;ms2&gt; by id (FUN_14028faa0) and files each under its id.
/// </summary>
public sealed class StoryBookTable
{
    public const string File = "storybook.xml";

    /// <summary>CStoryBookData::m_nType: 0 unknown type, 1 book, 2 sketchbook, 3 magazine, 4 adpaper.</summary>
    public const int Book = 1, Sketchbook = 2, Magazine = 3, AdPaper = 4;

    /// <summary>CStoryBookData::BookPage: the image path (IMAGE_PATH + "StoryBook/&lt;dir&gt;/&lt;file&gt;", "" when the row has
    /// none), the text (object words replaced) and the vertical alignment as written.</summary>
    public sealed record Page(int Number, string Image, string Text, string VAlign);

    /// <summary>CStoryBookData: the type, the highest page number read and the pages by number.</summary>
    public sealed record Data(int Id, int Type, int MaxPage, IReadOnlyDictionary<int, Page> Pages);

    readonly Dictionary<int, Data> map = new();

    /// <param name="imageRoot">CommonResource m_strImagePath (+0x68, commonresource.xml IMAGE_PATH), the root JoinResourcePath
    /// (@0x140cc2ad0) puts in front.</param>
    /// <param name="replaceObjectWords">CReservedWordTable::ReplaceObjectWords, run on each page's text.</param>
    public StoryBookTable(PackSet packs, string imageRoot, Func<string, string> replaceObjectWords)
    {
        string entry = TablePath.Resolve(packs, File);
        if (entry == null) return;
        var root = Ms2.Formats.Text.PackXml.Parse(packs.Read("Xml", entry))?.Root;
        if (root is not { Name.LocalName: "ms2" }) return;
        Load(FeatureElements.Collect(packs, root, "book", "id"), imageRoot, replaceObjectWords);
    }

    /// <summary>The rows as FUN_14028faa0 kept them.</summary>
    public StoryBookTable(IEnumerable<XElement> rows, string imageRoot, Func<string, string> replaceObjectWords) =>
        Load(rows, imageRoot, replaceObjectWords);

    /// <summary>
    /// CStoryBookTable::Load (@0x14180bd40, storybooktable.cpp:91): per book the id and the type ("book", "sketchbook",
    /// "magazine", "adpaper", ignoring case; else 0), then every &lt;page&gt;: number, string, valign and image. A non-empty image
    /// is split on "/" (Unk_SplitImplA @0x14015f0b0: CString::Tokenize, so empty parts drop); a count other than 2 skips the
    /// page (the loop's continue, before the page is filed or counted). The text gets ReplaceObjectWords, the page is filed
    /// under its number (a later row with the same number replaces it) and the max page is the highest number seen.
    /// </summary>
    void Load(IEnumerable<XElement> rows, string imageRoot, Func<string, string> replaceObjectWords)
    {
        foreach (var e in rows)
        {
            int id = Atoi(e, "id");
            int type = TypeOf((string)e.Attribute("type") ?? "");
            int maxPage = 0;
            var pages = new Dictionary<int, Page>();
            foreach (var p in e.Elements("page"))
            {
                int number = Atoi(p, "number");
                string text = (string)p.Attribute("string") ?? "";
                string valign = (string)p.Attribute("valign") ?? "";
                string image = (string)p.Attribute("image") ?? "";
                string path = "";
                if (image.Length > 0)
                {
                    var parts = image.Split('/', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length != 2) continue;
                    path = $"{imageRoot}StoryBook/{parts[0]}/{parts[1]}";   // JoinResourcePath("StoryBook/{0}", file): "%s%s/%s"
                }
                if (replaceObjectWords != null) text = replaceObjectWords(text);
                pages[number] = new Page(number, path, text, valign);
                if (number > maxPage) maxPage = number;
            }
            map[id] = new Data(id, type, maxPage, pages);
        }
    }

    static int TypeOf(string s) =>
        s.Equals("book", StringComparison.OrdinalIgnoreCase) ? Book :
        s.Equals("sketchbook", StringComparison.OrdinalIgnoreCase) ? Sketchbook :
        s.Equals("magazine", StringComparison.OrdinalIgnoreCase) ? Magazine :
        s.Equals("adpaper", StringComparison.OrdinalIgnoreCase) ? AdPaper : 0;

    static int Atoi(XElement e, string a) => ReservedWords.Atoi((string)e.Attribute(a) ?? "");

    /// <summary>The ids read, in no set order.</summary>
    public IEnumerable<int> Ids => map.Keys;

    /// <summary>CStoryBookTable::GetData (@0x14180c400): the book, null when the id is unknown.</summary>
    public Data GetData(int id) => map.TryGetValue(id, out var d) ? d : null;

    /// <summary>CStoryBookTable::GetMaxPage (@0x14180c490): the book's highest page number, 0 when the id is unknown.</summary>
    public int GetMaxPage(int id) => map.TryGetValue(id, out var d) ? d.MaxPage : 0;
}

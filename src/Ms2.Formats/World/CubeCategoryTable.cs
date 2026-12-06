using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;

namespace Ms2.Formats.World;

/// <summary>
/// The cube palette's menus, sort orders and category tabs, UGCCubeCategoryTable::LoadMenus
/// (commonfiles/ugccubecategorytable.cpp:224-283): Xml.m2d : table/cubecategory.xml, &lt;ms2&gt; with
/// <list type="bullet">
/// <item>&lt;menus&gt;&lt;menu name category filter delegator&gt;: every available one (IsElementAvailable) in file order,
/// name 0, category 0, filter 0 and delegator 1 when missing. SortMenus only runs when a user box menu is added or removed
/// (AddMenu / RemoveMenu, not ported).</item>
/// <item>&lt;sort&gt;&lt;sort name order&gt;: every one, no availability check.</item>
/// <item>&lt;category&gt;: the n-th one (from 1) holds the tabs of the menu whose category is n (GetTabs(n)); its available
/// &lt;tab name category delegator&gt; children (ReadTab, delegator 1 and category 0 when missing) are the main tabs, and their
/// available children the sub tabs (ReadTabChildren, :313-330). A sub tab's category goes to the owned-item set
/// (<see cref="HasAnyField"/>) when its menu's or its own delegator is 0; the children are only read when a menu has that
/// category.</item>
/// </list>
/// Names are string table 0x32 ids (stringugccubecategory), kept as ids here.
/// </summary>
public sealed class CubeCategoryTable
{
    public const string File = "cubecategory.xml";

    /// <summary>Unk_CubeNewTag as a menu.</summary>
    public sealed record Menu(int Name, int Category, int Filter, int Delegator);
    /// <summary>Unk_CubeNewTag as a sort.</summary>
    public sealed record Sort(int Name, int Order);
    /// <summary>Unk_CubeNewTag as a tab: name, category, delegator and m_children.</summary>
    public sealed class Tab
    {
        public int Name { get; init; }
        public int Category { get; init; }
        public int Delegator { get; init; } = 1;
        public List<Tab> Children { get; } = new();
    }

    readonly List<Menu> menus = new();
    readonly List<Sort> sorts = new();
    readonly Dictionary<int, List<Tab>> tabs = new();
    readonly HashSet<int> tabCategories = new();
    readonly Func<XElement, bool> available;

    /// <param name="available">IsElementAvailable (locale and feature).</param>
    public CubeCategoryTable(PackSet packs, Func<XElement, bool> available)
    {
        this.available = available ?? (_ => true);
        if (HousingTable.EntryOf(packs, File) is { } e) Load(PackXml.Parse(packs.Read("Xml", e)));
    }

    /// <summary>The table from the xml itself (tests).</summary>
    public CubeCategoryTable(XDocument doc, Func<XElement, bool> available = null)
    {
        this.available = available ?? (_ => true);
        Load(doc);
    }

    /// <summary>GetMenus.</summary>
    public IReadOnlyList<Menu> Menus => menus;
    /// <summary>GetSorts.</summary>
    public IReadOnlyList<Sort> Sorts => sorts;

    /// <summary>GetTabs(category): the main tabs, null when the file has no such &lt;category&gt;.</summary>
    public IReadOnlyList<Tab> GetTabs(int category) => tabs.TryGetValue(category, out var t) ? t : null;

    /// <summary>FindMenu(category): the first menu with that category.</summary>
    public Menu FindMenu(int category)
    {
        foreach (var m in menus) if (m.Category == category) return m;
        return null;
    }

    /// <summary>HasAnyField (@0x140886a40): any of the tags is in m_tabCategories.</summary>
    public bool HasAnyField(IReadOnlyList<int> fields)
    {
        if (fields == null) return false;
        for (int i = 0; i < fields.Count; i++) if (tabCategories.Contains(fields[i])) return true;
        return false;
    }

    void Load(XDocument doc)
    {
        if (doc?.Root is not { Name.LocalName: "ms2" } root) return;
        if (root.Element("menus") is { } ms)
            foreach (var m in ms.Elements("menu"))
                if (available(m))
                    menus.Add(new Menu(Num(m, "name", 0), Num(m, "category", 0), Num(m, "filter", 0), Num(m, "delegator", 1)));
        if (root.Element("sort") is { } ss)
            foreach (var s in ss.Elements("sort"))
                sorts.Add(new Sort(Num(s, "name", 0), Num(s, "order", 0)));
        int index = 0;
        foreach (var c in root.Elements("category"))
        {
            index++;
            var list = new List<Tab>();
            foreach (var t in c.Elements("tab"))
            {
                if (ReadTab(t) is not { } tab) continue;
                list.Add(tab);
                ReadChildren(index, t, tab);
            }
            tabs[index] = list;
        }
    }

    void ReadChildren(int category, XElement e, Tab parent)
    {
        if (FindMenu(category) is not { } menu) return;
        foreach (var t in e.Elements("tab"))
        {
            if (ReadTab(t) is not { } child) continue;
            parent.Children.Add(child);
            ReadChildren(category, t, child);
            if (menu.Delegator == 0 || child.Delegator == 0) tabCategories.Add(child.Category);
        }
    }

    Tab ReadTab(XElement e) => !available(e) ? null
        : new Tab { Name = Num(e, "name", 0), Delegator = Num(e, "delegator", 1), Category = Num(e, "category", 0) };

    /// <summary>XmlGetAttr: a missing attribute keeps the default, a present one is read with atoi.</summary>
    static int Num(XElement e, string a, int keep) => (string)e.Attribute(a) is { } s ? HousingTable.Atoi(s) : keep;
}

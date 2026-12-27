using static Ms2.Ui.Items.ItemTooltipLayout;

namespace Ms2.Ui.Hud;

/// <summary>What of the dictionary is other than before.</summary>
[Flags]
public enum DictionaryChange { None = 0, List = 1, Detail = 2, Tab = 4, Search = 8, All = -1 }

/// <summary>What the dictionary tells about an entry: of an npc or a monster a line under its name and a text, of an item its tooltip.</summary>
public sealed record DictionaryDetail(GameDictionaryController.Entry Entry, string Info, string Content, string Icon, IReadOnlyDictionary<string, object> Tip)
{
    /// <summary>What the page of an item says, from its tooltip; null for an npc or a monster.</summary>
    public DictionaryItem Item { get; } = Tip == null ? null : DictionaryItem.Of(Tip);
}

/// <summary>The texts of an item's page: its name and grade, its one great number with what it is, then the facts, what it gives and what is
/// told about it.</summary>
public sealed record DictionaryItem(string Name, int Grade, string Title, string Value, string Facts, string Status, string About, string Guide)
{
    public static DictionaryItem Of(IReadOnlyDictionary<string, object> tip)
    {
        var stat = Map(tip, "statDescription");
        string min = stat == null ? "" : Str(stat, "min"), max = stat == null ? "" : Str(stat, "max");
        bool number = stat != null && Num(stat, "type") == 2;
        return new(Str(tip, "itemName"), (int)Num(tip, "itemGrade"), stat == null ? "" : Str(stat, number ? "title" : "text"), !number ? "" : min == max ? min : min + "~" + max,
            Rows(List(tip, "extraDescription")), CutGauge(Str(tip, "itemStatus")).Shown, Str(tip, "itemDescription"), Str(tip, "itemGuideDescription"));
    }
}

/// <summary>The dictionary's entries of a tab that fit the search, and what is known of the chosen one, for the window with a mouse and the
/// page of the phone alike.</summary>
public sealed class GameDictionaryView : WindowView
{
    public const int Tabs = 4, SearchChars = 40;
    static readonly string[] tabs = ["$s_gamedictionary_tab_all", "$s_gamedictionary_tab_npc", "$s_gamedictionary_tab_monster", "$s_gamedictionary_tab_item"];
    public static string TabLabel(int tab) => tabs[tab];
    /// <summary>The names of an entry's sign by its grade: of a monster and of an item.</summary>
    static readonly string[] mobs = ["mob_normal", "mob_normal", "mob_elite", "mob_boss"], items = ["item_normal", "item_normal", "item_rare", "item_elite", "item_excellent", "item_legendary", "item_artifact"];

    public Action<DictionaryChange> Moved = static _ => { };

    /// <summary>The sign before an entry's name.</summary>
    public static string SignOf(GameDictionaryController.Entry e) => e.Type switch
    {
        1 => "npc",
        2 => mobs[Math.Clamp(e.LevelOrGrade, 0, mobs.Length - 1)],
        _ => items[Math.Clamp(e.LevelOrGrade, 0, items.Length - 1)],
    };

    // ---- the list

    public IReadOnlyList<GameDictionaryController.Entry> Rows { get; private set; } = [];
    /// <summary>Goes up with every new list.</summary>
    public int Filled { get; private set; }
    public int Tab { get; private set; }
    /// <summary>The row that is lit, -1 for none.</summary>
    public int Row { get; private set; } = -1;
    public DictionaryDetail Detail { get; private set; }
    /// <summary>What stands in the place of the details while none show.</summary>
    public string Notice => Rows.Count == 0 && Filled > 0 ? "$s_gamedictionary_notice_no_result" : "$s_gamedictionary_notice_default";

    public void SetRows(int tab, IReadOnlyList<GameDictionaryController.Entry> rows)
    {
        (Tab, Rows, Row, Detail, Sought) = (tab, rows, -1, null, Search);
        Filled++;
        Moved(DictionaryChange.List | DictionaryChange.Detail | DictionaryChange.Tab);
    }

    public void SetDetail(DictionaryDetail detail) { Detail = detail; Moved(DictionaryChange.Detail); }

    /// <summary>A tab lists what fits what stands in the field.</summary>
    public void PickTab(int tab) { if (tab != Tab && (uint)tab < Tabs) Tell("OnChangeTab", tab, Search); }

    public void PickRow(int row)
    {
        if ((uint)row >= (uint)Rows.Count || row == Row) return;
        Row = row;
        var e = Rows[row];
        Moved(DictionaryChange.List);
        Tell("OnItemChange", e.Id, e.Type, e.Name, e.LevelOrGrade);
    }

    /// <summary>Goes where a link in a text leads.</summary>
    public Action<string> Follow = static _ => { };

    // ---- the search

    /// <summary>The line it is written in, once the window has one.</summary>
    public ITextLine Line { get; private set; }
    string before = "";
    public string Search => Line?.Text ?? before;
    /// <summary>The text the list was filled for.</summary>
    public string Sought { get; private set; } = "";
    public void SetSearch(string text)
    {
        before = text ?? "";
        Line?.SetText(before);
        Moved(DictionaryChange.Search);
    }
    public void TakeLine(ITextLine line) { Line = line; line.SetText(before); }
    public void PickSearch() => Tell("OnSearchItem", Search);
}

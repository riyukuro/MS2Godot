using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>What of the trophies changed for the window that shows them.</summary>
[Flags]
public enum AchieveChange { None = 0, Tree = 1, Page = 2, Rows = 4, Kinds = 8, Filter = 16, Tooltip = 32 }

/// <summary>A row of the category tree. Its place in the list is what the controller calls the tab's index.</summary>
public sealed record AchieveNode(int Id, string Label, bool Low)
{
    /// <summary>The label with the number of the rewards that wait in it.</summary>
    public string Title { get; set; } = Label;
}

/// <summary>A grade of a trophy the player reached, on the summary.</summary>
public readonly record struct AchieveClear(int Id, int Grade, string Icon, string Date, string Title, string Desc);

public readonly record struct AchieveCondition(string Text, bool Done);
/// <summary>A trophy another one asks for.</summary>
public readonly record struct AchieveNeed(int Id, string Name, bool Done, int Grade);
/// <summary>A grade of a trophy; <see cref="Marked"/>: its reward is of a kind that is chosen to be seen.</summary>
public readonly record struct AchieveGrade(int Grade, bool Done, bool Marked);
public readonly record struct AchieveColor(uint Color, uint? Second, object Palette);

/// <summary>A trophy as a list shows it (<see cref="AchieveController.Row"/>).</summary>
public sealed class AchieveRow
{
    public int Id, Grade, Waiting;
    public string Name = "", Desc = "", Progress = "", Reward = "", Date = "", Icon = "";
    /// <summary>The description without its markup.</summary>
    public string Plain = "";
    /// <summary>What the description leads to: a map, a dungeon, a quest.</summary>
    public IReadOnlyList<(string Address, string Name)> Links = [];
    public long Count, Goal;
    /// <summary>Nothing of it is left to do: it shows the date in the place of the gauge.</summary>
    public bool Done;
    public bool Marked;
    /// <summary>The item of the reward, for its tooltip; 0 for none.</summary>
    public int Item;
    public readonly List<AchieveCondition> Conditions = new();
    public readonly List<AchieveNeed> Needs = new();
    public readonly List<AchieveGrade> Grades = new();
    public readonly List<AchieveColor> Colors = new();

    /// <summary>The lines over the grades of an opened row.</summary>
    public int Lines => Math.Max(Conditions.Count, Needs.Count);
    public double Part => Goal > 0 ? Math.Clamp((double)Count / Goal, 0, 1) : 0;

    public static AchieveRow Of(IReadOnlyDictionary<string, object> row)
    {
        string S(string key) => row.TryGetValue(key, out var v) && v != null ? Rt.ToString(v) : "";
        long L(string key) => row.TryGetValue(key, out var v) ? Convert.ToInt64(v) : 0;
        var r = new AchieveRow
        {
            Id = (int)L("id"), Grade = (int)L("grade"), Waiting = (int)L("count"), Name = S("name"), Desc = S("desc"), Progress = S("progress"), Reward = S("reward"),
            Date = S("date"), Icon = S("icon"), Count = L("cur"), Goal = L("max"), Done = S("state") == "complete", Marked = L("bookmark") != 0, Item = (int)L("tooltipItem"),
        };
        r.Plain = Ms2.Formats.World.ReservedWords.StripTags(r.Desc);
        if (r.Plain.Length < r.Desc.Length) r.Links = PhoneQuestWindow.Links(r.Desc);
        foreach (var c in List("reqCondition")) r.Conditions.Add(new(Rt.ToString(c["condition"]), Convert.ToInt32(c["complete"]) != 0));
        foreach (var n in List("reqAchieve")) r.Needs.Add(new(Convert.ToInt32(n["id"]), Rt.ToString(n["trophy"]), Convert.ToInt32(n["complete"]) != 0, Convert.ToInt32(n["grade"])));
        foreach (var g in List("clearAchieve")) r.Grades.Add(new(Convert.ToInt32(g["grade"]), Convert.ToInt32(g["complete"]) != 0, g.TryGetValue("checked", out var m) && Convert.ToInt32(m) != 0));
        for (int i = 0; row.TryGetValue("palette" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), out var p) && p is IReadOnlyDictionary<string, object> c; i++)
            r.Colors.Add(new(Convert.ToUInt32(c["visibleColor"]), c.TryGetValue("visibleColor2", out var second) ? Convert.ToUInt32(second) : null, p));
        return r;
        IEnumerable<Dictionary<string, object>> List(string key) => row.TryGetValue(key, out var v) && v is List<object> l ? l.Cast<Dictionary<string, object>>() : [];
    }
}

/// <summary>
/// The trophies as their window holds them: the categories, the summary, the list with its search and filters, which rows are open, and
/// what a press reports. A row's texts are only made when it is shown (<see cref="RowOf"/>), so a list of all trophies costs its page.
/// </summary>
public sealed class AchieveView : WindowView
{
    /// <summary>The four choices of the list, and the one that means the category has none.</summary>
    public const int Filters = 4, NoFilter = 4;
    // the kinds of rewards that can be chosen, by the number the data gives them (AchieveData.RewardTypeName)
    static readonly int[] koreanKinds = [1, 2, 3, 4, 5, 6, 7, 9, 13], globalKinds = [1, 2, 3, 4, 5, 6, 7, 9, 8, 10, 11, 12, 13];
    /// <summary>The global client's window, which lists every kind.</summary>
    public bool Global;
    /// <summary>The kinds of rewards in the order of the box.</summary>
    public int[] KindRows => Global ? globalKinds : koreanKinds;
    public const int SearchChars = 40, MostClears = 13;

    public Action<AchieveChange> Moved = static _ => { };
    /// <summary>The controller's rows and marks.</summary>
    public Func<Achieve, Dictionary<string, object>> Read = static _ => new();
    public Func<int, bool> KindOn = static _ => true;
    public Func<int, bool> Claiming = static _ => false;
    /// <summary>The controller's button over the list that takes many rewards; null in it: none.</summary>
    public Func<AchieveMany> Many = static () => null;
    /// <summary>The tooltips: a trophy's grade, a colour a reward gives, an item; null where there is none.</summary>
    public Func<int, int, IDictionary<string, object>> GradeTip = static (_, _) => null;
    public Func<AchieveColor, IDictionary<string, object>> ColorTip = static _ => null;
    public Func<int, IDictionary<string, object>> ItemTip = static _ => null;
    /// <summary>A link of a description.</summary>
    public Action<string> Follow = static _ => { };

    // ---- the categories

    public IReadOnlyList<AchieveNode> Nodes { get; private set; } = [];
    public int Tab { get; private set; }

    public void SetTree(IReadOnlyList<AchieveNode> nodes) { Nodes = nodes; Moved(AchieveChange.Tree); }
    public void SetTab(int index) { if (index == Tab) return; Tab = index; Moved(AchieveChange.Tree); }
    public void SetTitle(int row, string title)
    {
        if ((uint)row >= (uint)Nodes.Count || Nodes[row].Title == title) return;
        Nodes[row].Title = title;
        Moved(AchieveChange.Tree);
    }

    public void PickTab(int row)
    {
        if ((uint)row >= (uint)Nodes.Count || row == Tab) return;
        SetTab(row);
        Tell("onTabChange", row, Nodes[row].Id);
    }

    // ---- the pages

    public bool OnSummary { get; private set; } = true;
    public IReadOnlyList<AchieveClear> Clears { get; private set; } = [];
    public IReadOnlyList<int> Scores { get; private set; } = [0, 0, 0];
    public int Score => Scores[0] + Scores[1] + Scores[2];

    public void ShowSummary(IReadOnlyList<AchieveClear> clears, IReadOnlyList<int> scores)
    {
        (OnSummary, Clears, Scores) = (true, clears, scores);
        items = [];
        Moved(AchieveChange.Page);
    }

    /// <summary>Goes up when the list is filled anew: it begins at its top again.</summary>
    public int Filled { get; private set; }
    IReadOnlyList<Achieve> items = [];
    readonly HashSet<int> open = new();
    readonly Dictionary<int, AchieveRow> rows = new();
    public int Count => items.Count;
    public int IdOf(int row) => (uint)row < (uint)items.Count ? items[row].Id : 0;
    /// <summary>The category has the choice of what is in progress, done or bookmarked.</summary>
    public bool HasFilter { get; private set; }
    /// <summary>There are trophies, only none that fits.</summary>
    public bool NoneFits { get; private set; }

    /// <param name="opened">The rows that are open from the start.</param>
    public void ShowList(IReadOnlyList<Achieve> list, IEnumerable<int> opened, bool filter, bool noneFits)
    {
        (OnSummary, items, HasFilter, NoneFits, Sought) = (false, list, filter, noneFits, Search);
        rows.Clear();
        open.Clear();
        open.UnionWith(opened);
        Filled++;
        Moved(AchieveChange.Page | AchieveChange.Filter);
    }

    public AchieveRow RowOf(int row)
    {
        var a = items[row];
        if (!rows.TryGetValue(a.Id, out var r)) rows[a.Id] = r = AchieveRow.Of(Read(a));
        return r;
    }

    public bool IsOpen(int row) => open.Contains(IdOf(row));

    /// <summary>The button over the list: shown, with its text, and whether a press would take something.</summary>
    public bool ManyShown => Many() != null && !OnSummary;
    public string ManyText => Many()?.Text ?? "";
    public bool CanMany => Many() is { } m && m.Ready();
    public void PickMany()
    {
        if (CanMany) Many().Press();
    }

    /// <summary>The button came or went, or what it would take changed.</summary>
    public void ManyChanged() => Moved(AchieveChange.Rows);

    /// <summary>A packet changed a trophy.</summary>
    public void RowChanged(int id)
    {
        rows.Remove(id);
        Moved(AchieveChange.Rows);
    }

    int At(int id)
    {
        for (int i = 0; i < items.Count; i++) if (items[i].Id == id) return i;
        return -1;
    }

    public void PickOpen(int row)
    {
        if (IdOf(row) is not (not 0 and var id)) return;
        bool on = open.Add(id);
        if (!on) open.Remove(id);
        Tell("onExpand", id, on);
        Moved(AchieveChange.Page);
    }

    /// <summary>A reward can be taken: one waits, and no request for this trophy is out.</summary>
    public bool CanClaim(int row) => IdOf(row) is not 0 and var id && !Claiming(id) && RowOf(row).Waiting > 0;

    public void PickClaim(int row)
    {
        if (!CanClaim(row)) return;
        Tell("onReward", IdOf(row));
        Moved(AchieveChange.Rows);
    }

    public void PickMark(int row)
    {
        if (IdOf(row) is not (not 0 and var id)) return;
        var r = RowOf(row);
        r.Marked = !r.Marked;
        Tell("onBookmark", id, r.Marked);
        Moved(AchieveChange.Rows);
    }

    public void PickNeed(int row, int need)
    {
        if (IdOf(row) != 0 && RowOf(row).Needs is var needs && (uint)need < (uint)needs.Count) Tell("onClickAchieveDetail", needs[need].Id);
    }

    public void PickClear(int clear) { if ((uint)clear < (uint)Clears.Count) Tell("onClickSummary", Clears[clear].Id); }

    /// <summary>The trophy's name goes to the line the player writes in the chat.</summary>
    public void PickLink(int row, int grade) { if (IdOf(row) is not 0 and var id) Tell("OnUseLink", id, grade); }

    // ---- the filters

    int filter;
    /// <summary>The choice as it stands, also while a category without one shows.</summary>
    public int Chosen => filter;
    public int Filter { get => HasFilter ? filter : NoFilter; set { if (filter == value) return; filter = value; Moved(AchieveChange.Filter); } }
    public void PickFilter(int to)
    {
        if ((uint)to >= Filters || to == filter) return;
        Filter = to;
        Tell("onFilterChange");
    }
    static readonly string[] filterLabels = ["$s_achieve_filter_0", "$s_achieve_filter_1", "$s_achieve_filter_2", "$s_achieve_filter_3"];
    public static string FilterLabel(int filter) => filterLabels[filter];
    static readonly string[] kindLabels = [.. Enumerable.Range(0, 14).Select(k => "$s_achieve_reward_filter_" + AchieveData.RewardTypeName(k))];
    public const string AllLabel = "$s_achieve_reward_filter_all";
    public static string KindLabel(int kind) => kindLabels[kind];
    /// <summary>What an empty list says.</summary>
    public string EmptyText => NoneFits ? "$s_achieve_search_empty" : "$s_achieve_empty";

    /// <summary>The kinds of rewards as they are ticked while the box is open.</summary>
    readonly bool[] ticks = new bool[14];
    public bool KindsOpen { get; private set; }
    public bool Ticked(int kind) => ticks[kind];
    public bool AllTicked { get { foreach (int k in KindRows) if (!ticks[k]) return false; return true; } }
    /// <summary>Without a kind nothing could be shown.</summary>
    public bool CanSetKinds { get { foreach (int k in KindRows) if (ticks[k]) return true; return false; } }

    public void OpenKinds()
    {
        foreach (int k in KindRows) ticks[k] = KindOn(k);
        KindsOpen = true;
        Moved(AchieveChange.Kinds);
    }
    public void CloseKinds() { if (!KindsOpen) return; KindsOpen = false; Moved(AchieveChange.Kinds); }
    public void Tick(int kind) { ticks[kind] = !ticks[kind]; Moved(AchieveChange.Kinds); }
    public void TickAll()
    {
        bool on = !AllTicked;
        foreach (int k in KindRows) ticks[k] = on;
        Moved(AchieveChange.Kinds);
    }
    public void SetKinds()
    {
        if (!CanSetKinds) return;
        string chosen = string.Concat(KindRows.Where(k => ticks[k]).Select(k => AchieveData.RewardTypeName(k) + ","));
        bool all = AllTicked;
        CloseKinds();
        Tell("onFilter", all, chosen);
    }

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
        Moved(AchieveChange.Filter);
    }
    public void TakeLine(ITextLine line) { Line = line; line.SetText(before); }

    /// <summary>An emptied field shows the whole list again.</summary>
    public void PickSearch() { if (Search.Length > 0 || Sought.Length > 0) Tell("onSearch", Search); }
    public void ClearSearch() { SetSearch(""); PickSearch(); }
}

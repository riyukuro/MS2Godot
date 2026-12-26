using Ms2.Avm2.Flash;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// The dictionary laid out for fingers: the tabs and the entries left, what is known of the chosen one right, the search in the title bar.
/// What it shows and what a tap does is <see cref="GameDictionaryView"/>'s, as for the window with a mouse.
/// </summary>
public sealed class PhoneGameDictionaryWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    const double ListWidth = 1180, RowHigh = 130;
    public const string TitlePicture = "component_v1#export_common_mainmanu@299";
    public static readonly string[] Pictures = [TitlePicture];

    readonly PhoneArea list, page;
    public GameDictionaryView View { get; } = new();
    public override WindowView Shown => View;
    public PhoneArea List => list;
    public PhoneArea Page => page;

    public PhoneGameDictionaryWindow(PhoneKit kit) : base(kit)
    {
        int left = M.S(ListWidth);
        list = AddArea("list", Inside.X, left, true);
        page = AddArea("page", Inside.X + left + M.Gap, Inside.W - left - M.Gap, true);
        View.Moved = Changes;
        Take(View);
    }

    public override void Start()
    {
        SetTitle(T("$s_gamedictionary_title"), TitlePicture);
        SearchHint = T("$s_gamedictionary_search");
        SearchEdges = new PhoneRect(page.Box.X, 0, CloseEdges.X - M.Gap - page.Box.X, M.Button);
        ShowSearch(View.Search, false);
        MarkAll();
    }

    int filled;

    void Changes(DictionaryChange what)
    {
        if ((what & (DictionaryChange.List | DictionaryChange.Tab)) != 0)
        {
            if (filled != View.Filled) { filled = View.Filled; list.List.Scroll.Jump(0); }
            Mark(list);
        }
        if ((what & DictionaryChange.Detail) != 0) { page.List.Scroll.Jump(0); Mark(page); }
        if ((what & DictionaryChange.Search) != 0) { ShowSearch(View.Search, View.Line is { Focused: true }); Mark(Bar); }
    }

    // ---- the search

    public int SearchTextSize => M.S(42);
    protected override void SearchTapped() => View.Line?.Focus(true);
    protected override void SearchCleared()
    {
        View.SetSearch("");
        if (View.Line is not { Focused: true }) View.PickSearch();
        sought = "";
    }
    string sought = "";
    /// <summary>The field was left: the list is that of what is written in it.</summary>
    public void SearchLeft() { ShowSearch(View.Search, false); if (View.Search != sought) { sought = View.Search; View.PickSearch(); } }
    public void SearchTyped() => ShowSearch(View.Search, View.Line is { Focused: true });
    protected override bool LeaveSearch()
    {
        if (View.Line is not { Focused: true } line) return false;
        line.Focus(false);
        return true;
    }

    // ---- the areas

    protected override void Build(PhoneArea area)
    {
        if (area == list) BuildList();
        else if (area == page) BuildPage();
    }

    int firstRow, lastRow;
    /// <summary>Only the rows in the view, and as many above and below it, have parts: the dictionary has thousands.</summary>
    (int First, int Last) Near()
    {
        var l = list.List;
        int at = l.Scroll.Offset;
        return (Math.Max(0, (at - l.View.H) / l.Row), Math.Min(View.Rows.Count - 1, (at + 2 * l.View.H) / l.Row));
    }
    protected override void Rolled(PhoneArea area)
    {
        var l = list.List;
        if (area != list || list.Stale || View.Rows.Count == 0 || l.Row == 0) return;
        int at = l.Scroll.Offset, half = l.View.H / 2;
        if ((firstRow == 0 || at - half >= firstRow * l.Row) && (lastRow == View.Rows.Count - 1 || at + l.View.H + half <= (lastRow + 1) * l.Row)) return;
        Mark(list);
    }

    void BuildList()
    {
        var content = ContentOf(list);
        int g = M.Gap;
        var tabs = new PhoneKit.Cell[GameDictionaryView.Tabs];
        for (int i = 0; i < tabs.Length; i++) { int t = i; tabs[i] = new("tab " + Id(i), T(GameDictionaryView.TabLabel(i)), () => View.PickTab(t)); }
        Kit.TabRow(list.Parts, "tabs", new PhoneRect(content.X, content.Y, content.W, M.Foot), tabs, View.Tab, M.S(42));
        int y = content.Y + M.Foot + g + M.Rim;
        var l = list.List;
        int high = Rows(l, new PhoneRect(content.X, y, content.W, FootTop + M.Foot - y), Math.Max(M.S(RowHigh), M.Tap), View.Rows.Count);
        Barred(list);
        if (View.Rows.Count == 0) return;
        (firstRow, lastRow) = Near();
        for (int i = firstRow; i <= lastRow; i++)
        {
            int row = i;
            var e = View.Rows[i];
            var p = Card("entry " + Id(i), new PhoneRect(0, i * l.Row, l.View.W, high), () => View.PickRow(row), i == View.Row ? PhoneLook.CardOn : PhoneLook.Card);
            p.Key = Id(e.Type) + " " + Id(e.Id);
            p.Chosen = i == View.Row;
            int right = p.Box.Right - 2 * g, room = p.Box.W - 4 * g;
            // the list of all says of each what it is
            if (View.Tab == 0) room -= (int)Math.Ceiling(Kit.Put(p, T(GameDictionaryView.TabLabel(e.Type)), M.S(34), Soft, right, p.Box.Y + high / 2, room / 3, align: PhoneAlign.Right)) + g;
            Kit.Put(p, PhoneMarkup.Text(e.Name), M.S(44), e.Type == 3 ? ItemTooltipLayout.RowColor(e.LevelOrGrade) ?? PhoneKit.White : PhoneKit.White, p.Box.X + 2 * g, p.Box.Y + high / 2, room, cut: true);
            l.Parts.Add(p);
        }
    }

    void BuildPage()
    {
        Sheet.Clear();
        page.List.Clear();
        if (View.Detail is not { } d)
        {
            (Sheet.Nothing, Sheet.Empty) = (true, PhoneMarkup.Text(T(View.Notice)));
            BuildSheet(page, Sheet);
            return;
        }
        if (d.Tip != null) ItemSheet.Fill(Sheet, d.Tip, "", "");
        else
        {
            (Sheet.Name, Sheet.Under) = (PhoneMarkup.Text(d.Entry.Name), PhoneMarkup.Text(d.Info));
            Sheet.Lines.AddRange(PhoneMarkup.Plain(d.Content, PhoneKit.White, PhoneLineKind.Main));
        }
        var content = ContentOf(page);
        int g = M.Gap;
        SheetHead(page, Sheet, content with { H = M.Foot });
        page.Parts[0].Icons.Add(new PhoneIcon(d.Icon, page.Parts[0].Box.Less(M.S(8))));
        int top = content.Y + M.Foot + g;
        SheetLines(page, Sheet, new PhoneRect(content.X, top, content.W, FootTop + M.Foot - top));
        if (d.Tip == null) AddLinks(page, d.Content, address => View.Follow(address));
    }
}

/// <summary>The dictionary's page of the phone on the stage, with the line its search is written in.</summary>
public sealed class PhoneGameDictionaryHost : PhoneProgressHost
{
    public readonly PhoneGameDictionaryWindow Window;
    PhoneTextLine search;

    public PhoneGameDictionaryHost(GameDictionaryController controller, PhoneGameDictionaryWindow window) : base(controller, window, () => { if (controller.Native == window.View) controller.Native = null; })
    {
        Window = window;
        controller.Native = window.View;
    }

    protected override void Built(AsMovieClip e)
    {
        search = WrittenLine(e, "m_inputSearch", Window.SearchTextSize, GameDictionaryView.SearchChars);
        Window.View.TakeLine(search);
        search.Changed += () => { Window.SearchTyped(); PlaceAgain(); };
        search.FocusChanged += on => { if (on) Window.SearchTyped(); else Window.SearchLeft(); };
        base.Built(e);
    }

    protected override void Placed(double x, double y, double scale)
    {
        if (search != null && !Window.SearchBox.Empty) PlaceField(search.Field, Window.SearchTextBox, Window.SearchTextSize);
    }
}

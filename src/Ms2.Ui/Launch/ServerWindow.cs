using Ms2.Ui.Hud;

namespace Ms2.Ui.Launch;

/// <summary>A part of the server window that can be pressed.</summary>
public enum ServerSpot { None, Row, Bar, Add, Edit, Remove, Refresh, Single, Connect, Options, Quit, Close, Name, Address, Files, FilesSet, WebForget, PackForget, Also, Yes, No, Discord, Website, Words, WordsBar }

public readonly record struct ServerBox(double X, double Y, double W, double H)
{
    public double Right => X + W;
    public double Bottom => Y + H;
    public bool Has(double x, double y) => x >= X && x < Right && y >= Y && y < Bottom;
    public ServerBox Moved(double dx, double dy) => this with { X = X + dx, Y = Y + dy };
}

/// <summary>
/// The desktop's window of the server list (<see cref="ServerBrowser"/>): where its parts stand, in the units of the client's movies,
/// and what the mouse, the keys and the pad do to them. Its question stands over it. The game draws it.
/// </summary>
public sealed partial class ServerWindow : IDrawn
{
    public const double Width = 760, Height = 606, TitleHeight = 50, Side = 20;
    public const double HeadY = 56, HeadHeight = 26, ListEdge = 5, ListY = 88, RowGap = 2, RowX = Side + ListEdge, RowWidth = Width - 2 * RowX, BarWidth = 24, BarGap = 4;
    /// <summary>The list's panel lies <see cref="ListEdge"/> around its rows.</summary>
    public static ServerBox Panel => PanelOf(Width);
    static ServerBox PanelOf(double width) => new(Side, ListY - ListEdge, width - 2 * Side, ListHeight + 2 * ListEdge);

    /// <summary>The window where a server tells something of itself: the list with one more column, and beside it a panel with the chosen
    /// server's picture, words and links.</summary>
    public const double WideList = 820, WideWidth = 1120, InfoWidth = WideWidth - WideList + Side - InfoGap - Side, InfoGap = 10, InfoX = WideWidth - Side - InfoWidth, PlayersWidth = 92;
    public static ServerBox WidePanel => PanelOf(WideList);
    public static ServerBox InfoPanel => new(InfoX, ListY - ListEdge, InfoWidth, ListHeight + 2 * ListEdge);
    /// <summary>A server's picture is fitted into this box, twice as wide as high.</summary>
    public static ServerBox PictureBox => new(InfoX + ListEdge, ListY, InfoWidth - 2 * ListEdge, (InfoWidth - 2 * ListEdge) / 2);
    /// <summary>The window has the panel beside its list; see <see cref="Resized"/>.</summary>
    public bool Wide { get; private set; }
    public double FullWidth => Wide ? WideWidth : Width;
    public double ListWidth => Wide ? WideList : Width;
    public double FullRowWidth => ListWidth - 2 * RowX;
    public ServerBox ListPanel => PanelOf(ListWidth);
    /// <summary>The window became wider or narrower: the page puts it in the middle again.</summary>
    public Action Resized;
    /// <summary>The rows that show at the texts' own size, and how high one is with its gap.</summary>
    public const int MostRows = 7;
    const double RowStep = 50;
    public const double ListHeight = MostRows * RowStep - RowGap, ButtonY = ListY + ListHeight + ListEdge + 8, ButtonWidth = 106, ButtonHeight = 42, ButtonGap = 8;
    public const double ConnectWidth = 228, ConnectHeight = 79, ConnectY = Height - Side - ConnectHeight, SingleWidth = 186;
    /// <summary>Within a row: where the name begins, the middle of the game's column, the end of the signal.</summary>
    public const double NameX = 16, GameWidth = 130, SignalWidth = 190, RowEnd = 16;
    /// <summary>The corner buttons of the login screen.</summary>
    public const double CornerWidth = 82, CornerHeight = 84, CornerGap = 8, CornerSide = 12;

    public const double AskWidth = 500, FieldX = 146, FieldHeight = 30, FieldStep = 42, FieldTop = 60, ErrorHeight = 44, AskMargin = 7, AskButtonGap = 8, FilesSetWidth = ButtonWidth, FilesGap = 6;
    public const double AskTitle = 37, AskFoot = 58;

    public readonly ServerBrowser List;
    public readonly ListScroll Scroll = new() { MinThumb = 25 };

    public ServerWindow(ServerBrowser list)
    {
        List = list;
        PlaceBar();
        Scroll.Moved = Mark;
        Words.Moved = WordsMoved;
        list.Changed = Followed;
        list.Asked = Asked;
        Focus = list.Count > 0 ? ServerSpot.Row : ServerSpot.Single;
        if (Asking) Asked();        // the page took another look while it asked
        Followed();
    }

    void PlaceBar() => Scroll.Place(ListWidth - RowX - BarWidth, ListY, BarWidth, 25, ListHeight - 2 * 25);

    // ---- what is drawn again

    public Action Changed { get; set; }
    public bool Dirty { get; private set; }
    public void MarkAll() => Mark();
    void Mark()
    {
        if (Dirty) return;
        Dirty = true;
        Changed?.Invoke();
    }
    public void Drawn() => Dirty = false;

    int shownChosen = -1, shownCount = -1;
    void Followed()
    {
        if (Wide != List.HasInfo)
        {
            Wide = List.HasInfo;
            PlaceBar();
            Resized?.Invoke();
        }
        if (Focus is ServerSpot.Discord or ServerSpot.Website && !Shows(Focus)) Focus = List.Count > 0 ? ServerSpot.Row : ServerSpot.Add;
        Scroll.SetRows(List.Count, ShownRows);
        if (List.Chosen != shownChosen || List.Count != shownCount)
        {
            (shownChosen, shownCount) = (List.Chosen, List.Count);
            if (List.Chosen >= 0) ShowRow(List.Chosen);
        }
        if (Focus == ServerSpot.Row && List.Count == 0) Focus = ServerSpot.Add;
        FollowWords();
        FollowEnds();
        FollowTip();
        Mark();
    }

    void ShowRow(int row)
    {
        if (row < Scroll.First) Scroll.MoveTo(row);
        else if (row >= Scroll.First + ShownRows) Scroll.MoveTo(row - ShownRows + 1);
    }

    /// <summary>The question has other parts than the window: the keys begin at its first one.</summary>
    ServerSpot before;
    int countBefore;
    void Asked()
    {
        (Pressed, Hover) = (default, default);
        if (Asking) { if (!askedBefore) (before, countBefore) = (Focus, List.Count); Focus = List.AtFiles ? ServerSpot.FilesSet : List.HasFields ? ServerSpot.Name : ServerSpot.No; }
        // a new server is chosen: Enter connects to it
        else if (askedBefore) Focus = List.Count > countBefore ? ServerSpot.Row : List.Count == 0 && !Enabled(before) || before == ServerSpot.Row && List.Count == 0 ? ServerSpot.Add : before;
        askedBefore = Asking;
        FollowTip();
        FieldsChanged?.Invoke();
        Mark();
    }
    bool askedBefore;
    /// <summary>The two text fields come, go, or take the keys.</summary>
    public Action FieldsChanged;

    /// <summary>How large the texts are, 1 = as in the client's windows. Rows with larger texts are higher, and fewer show.</summary>
    public double TextScale { get; private set; } = 1;
    public int ShownRows { get; private set; } = MostRows;
    public double RowHeight => (ListHeight + RowGap) / ShownRows;

    public void SizeTexts(double scale)
    {
        if (scale == TextScale) return;
        (TextScale, ShownRows) = (scale, Math.Clamp((int)((ListHeight + RowGap) / ((RowStep - RowGap) * scale + RowGap)), 1, MostRows));
        shownChosen = -1;
        Followed();
    }

    // ---- the places

    /// <summary>What of the screen the window is drawn on shows, in its own units from its corner: the corner buttons go by it.</summary>
    public ServerBox Screen { get; private set; } = new(0, 0, Width, Height);
    public void Place(ServerBox screen) { Screen = screen; Mark(); }

    public bool Asking => List.Question != ServerAsk.None;
    /// <summary>The corner buttons stand one over the other where the window leaves no room for both.</summary>
    bool Stacked => Screen.X + CornerSide + 2 * CornerWidth + 2 * CornerGap > 0;
    public bool HasBar => Scroll.Last > 0;
    public double ShownRowWidth => HasBar ? FullRowWidth - BarWidth - BarGap : FullRowWidth;
    public ServerBox RowBox(int shown) => new(RowX, ListY + shown * RowHeight, ShownRowWidth, RowHeight - RowGap);

    public double AskHeight => List.HasFields ? FieldTop + List.Lines * FieldStep + ErrorHeight + AskFoot + 4 : 190 + Math.Max(0, AskLines - 3) * 22;
    /// <summary>About how many lines the question has: one with a long address needs a higher box.</summary>
    int AskLines => List.Question != ServerAsk.Web ? 0 : List.QuestionText.Split('\n').Sum(static s => (s.Sum(static c => c >= 0x1100 ? 2 : 1) + AskLetters - 1) / AskLetters);
    const int AskLetters = 44;
    public ServerBox AskBox
    {
        get { double h = AskHeight; return new(Math.Round((FullWidth - AskWidth) / 2), Math.Round((Height - h) / 2), AskWidth, h); }
    }

    public ServerBox BoxOf(ServerSpot part)
    {
        var ask = AskBox;
        int answers = HasAlso ? 3 : 2;
        double first = ask.X + (ask.W - answers * ButtonWidth - (answers - 1) * AskButtonGap) / 2, yes = first + (answers - 2) * (ButtonWidth + AskButtonGap), y = ask.Bottom - AskFoot + 6;
        return part switch
        {
            ServerSpot.Add or ServerSpot.Edit or ServerSpot.Remove or ServerSpot.Refresh =>
                new(Side + (part - ServerSpot.Add) * (ButtonWidth + ButtonGap), ButtonY, ButtonWidth, ButtonHeight),
            ServerSpot.Connect => new(FullWidth - Side - ConnectWidth, ConnectY, ConnectWidth, ConnectHeight),
            ServerSpot.Discord or ServerSpot.Website => new(LinkX(part), ButtonY, ButtonWidth, ButtonHeight),
            ServerSpot.Single => new(Side, ConnectY + (ConnectHeight - ButtonHeight) / 2, SingleWidth, ButtonHeight),
            ServerSpot.Quit => new(Screen.X + CornerSide, Screen.Bottom - CornerSide - CornerHeight, CornerWidth, CornerHeight),
            ServerSpot.Options => Stacked ? new(Screen.X + CornerSide, Screen.Bottom - CornerSide - 2 * CornerHeight - CornerGap, CornerWidth, CornerHeight)
                : new(Screen.X + CornerSide + CornerWidth + CornerGap, Screen.Bottom - CornerSide - CornerHeight, CornerWidth, CornerHeight),
            ServerSpot.Close => new(FullWidth - 12 - 26, (TitleHeight - 27) / 2, 26, 27),
            ServerSpot.Name or ServerSpot.Address => new(ask.X + FieldX, ask.Y + FieldTop + (part - ServerSpot.Name) * FieldStep, AskWidth - FieldX - 26, FieldHeight),
            ServerSpot.Files => new(ask.X + FieldX, ask.Y + FieldTop + 2 * FieldStep, AskWidth - FieldX - 26 - FilesSetWidth - FilesGap, FieldHeight),
            ServerSpot.FilesSet => new(ask.Right - 26 - FilesSetWidth, ask.Y + FieldTop + 2 * FieldStep + (FieldHeight - ButtonHeight) / 2, FilesSetWidth, ButtonHeight),
            ServerSpot.WebForget or ServerSpot.PackForget => new(ask.Right - 26 - FilesSetWidth,
                ask.Y + FieldTop + (part == ServerSpot.WebForget ? 3 : List.Lines - 1) * FieldStep + (FieldHeight - ButtonHeight) / 2, FilesSetWidth, ButtonHeight),
            ServerSpot.Also => new(first, y, ButtonWidth, ButtonHeight),
            ServerSpot.Yes => new(yes, y, ButtonWidth, ButtonHeight),
            ServerSpot.No => new(yes + ButtonWidth + AskButtonGap, y, ButtonWidth, ButtonHeight),
            ServerSpot.Words => WordsBox,
            ServerSpot.WordsBar => HasWordsBar ? new(Words.X, Words.Y, Words.Width, 2 * Words.Arrow + Words.Track) : default,
            ServerSpot.Row => List.Chosen >= Scroll.First && List.Chosen < Scroll.First + ShownRows ? RowBox(List.Chosen - Scroll.First) : RowBox(0),
            _ => default,
        };
    }

    /// <summary>The links begin at the panel's edge, as the buttons under the list do; a lone one takes the first place.</summary>
    double LinkX(ServerSpot link) => InfoX + (link == ServerSpot.Website && Shows(ServerSpot.Discord) ? ButtonWidth + ButtonGap : 0);

    /// <summary>The chosen server has this link.</summary>
    public bool Shows(ServerSpot link) => Wide && List.Chosen >= 0 && List.InfoOf(List.Chosen) is { } info && (link == ServerSpot.Discord ? info.Discord : info.Web).Length > 0;

    public bool Enabled(ServerSpot part) => part switch
    {
        ServerSpot.Connect or ServerSpot.Edit or ServerSpot.Remove => List.Chosen >= 0,
        ServerSpot.Refresh => List.Count > 0 && List.Pending == 0,
        ServerSpot.WebForget => !List.WebGoes,
        ServerSpot.PackForget => !List.PackGoes,
        ServerSpot.Discord or ServerSpot.Website => Shows(part),
        ServerSpot.Words => HasWordsBar,
        _ => true,
    };

    static readonly ServerSpot[] Page = { ServerSpot.Row, ServerSpot.Connect, ServerSpot.Single, ServerSpot.Add, ServerSpot.Edit, ServerSpot.Remove, ServerSpot.Refresh, ServerSpot.Options, ServerSpot.Quit },
        WidePage = { ServerSpot.Row, ServerSpot.Words, ServerSpot.Discord, ServerSpot.Website, ServerSpot.Connect, ServerSpot.Single, ServerSpot.Add, ServerSpot.Edit, ServerSpot.Remove, ServerSpot.Refresh, ServerSpot.Options, ServerSpot.Quit };
    static readonly ServerSpot[] FieldParts = { ServerSpot.Name, ServerSpot.Address, ServerSpot.Files, ServerSpot.FilesSet, ServerSpot.Yes, ServerSpot.No },
        WebParts = { ServerSpot.Name, ServerSpot.Address, ServerSpot.Files, ServerSpot.FilesSet, ServerSpot.WebForget, ServerSpot.Yes, ServerSpot.No },
        PackParts = { ServerSpot.Name, ServerSpot.Address, ServerSpot.Files, ServerSpot.FilesSet, ServerSpot.PackForget, ServerSpot.Yes, ServerSpot.No },
        BothParts = { ServerSpot.Name, ServerSpot.Address, ServerSpot.Files, ServerSpot.FilesSet, ServerSpot.WebForget, ServerSpot.PackForget, ServerSpot.Yes, ServerSpot.No },
        YesNo = { ServerSpot.Yes, ServerSpot.No }, Three = { ServerSpot.Also, ServerSpot.Yes, ServerSpot.No };
    /// <summary>The question has a third answer.</summary>
    public bool HasAlso => List.AlsoText.Length > 0;
    /// <summary>The parts that take a press now, in the order Tab goes through them.</summary>
    public IReadOnlyList<ServerSpot> Parts => !Asking ? Wide ? WidePage : Page : List.HasFields ? (List.HasWeb, List.HasPack) switch { (true, true) => BothParts, (true, _) => WebParts, (_, true) => PackParts, _ => FieldParts } : HasAlso ? Three : YesNo;

    public (ServerSpot Part, int Row) At(double x, double y)
    {
        if (!Asking && x >= RowX && x < RowX + ShownRowWidth && y >= ListY && y < ListY + ListHeight)
        {
            int row = Scroll.First + (int)((y - ListY) / RowHeight);
            return row < List.Count ? (ServerSpot.Row, row) : default;
        }
        if (!Asking && HasBar && Scroll.PartAt(x, y) is not ScrollPart.None and var bar) return (ServerSpot.Bar, (int)bar);
        if (!Asking && HasWordsBar && Words.PartAt(x, y) is not ScrollPart.None and var words) return (ServerSpot.WordsBar, (int)words);
        if (!Asking && BoxOf(ServerSpot.Close).Has(x, y)) return (ServerSpot.Close, 0);
        foreach (var p in Parts) if (p is not (ServerSpot.Row or ServerSpot.Words) && BoxOf(p).Has(x, y)) return Enabled(p) ? (p, 0) : default;
        return default;
    }

    // ---- the mouse

    public (ServerSpot Part, int Row) Hover { get; private set; }
    public (ServerSpot Part, int Row) Pressed { get; private set; }
    /// <summary>The time of now in seconds, for the second click of two.</summary>
    public Func<double> Clock = () => Environment.TickCount64 / 1000.0;
    public Action<string> Sound = UiSound.PlayName;
    const double DoubleClick = 0.4;
    (int Row, double Time) clicked = (-1, 0);

    public void MouseMove(double x, double y)
    {
        if (Scroll.Dragging) { Scroll.Drag(y); return; }
        if (Words.Dragging) { Words.Drag(y); return; }
        mouse = (x, y);
        FollowTip();
        var now = At(x, y);
        if (now == Hover) return;
        Hover = now;
        Mark();
    }

    public void MouseGone()
    {
        mouse = null;
        FollowTip();
        if (Hover == default) return;
        Hover = default;
        Mark();
    }

    /// <summary>What a press on a part sounds like: a line to write in and the scroll bar's track are silent, as the original's.</summary>
    static bool Clicks(ServerSpot part, ScrollPart bar) => part is not (ServerSpot.Name or ServerSpot.Address) && (part is not (ServerSpot.Bar or ServerSpot.WordsBar) || bar != ScrollPart.Track);

    public void MouseDown(double x, double y)
    {
        MouseMove(x, y);
        Pressed = Hover = At(x, y);
        KeysUsed = false;
        FollowTip();
        if (Pressed.Part == ServerSpot.None) { if (!Asking) return; Mark(); return; }
        // before the press: a step to the end of the list switches the arrow off
        if (Clicks(Pressed.Part, (ScrollPart)Pressed.Row)) Sound(UiSound.ButtonClick);
        if (Pressed.Part == ServerSpot.Bar) Scroll.Press((ScrollPart)Pressed.Row, y);
        if (Pressed.Part == ServerSpot.WordsBar) Words.Press((ScrollPart)Pressed.Row, y);
        if (Counting) Started?.Invoke();
        Mark();
    }

    public void MouseUp(double x, double y)
    {
        Scroll.Release();
        Words.Release();
        var was = Pressed;
        Pressed = default;
        MouseMove(x, y);
        Mark();
        if (was.Part is ServerSpot.None or ServerSpot.Bar or ServerSpot.WordsBar || At(x, y) != was) return;
        if (was.Part == ServerSpot.Row)
        {
            Focus = ServerSpot.Row;
            bool twice = clicked.Row == was.Row && Clock() - clicked.Time < DoubleClick;
            clicked = twice ? (-1, 0) : (was.Row, Clock());
            List.Choose(was.Row);
            if (twice) List.Connect();
            return;
        }
        if (was.Part != ServerSpot.Close) Focus = was.Part;
        Do(was.Part);
    }

    public bool Wheel(double x, double y, int notches)
    {
        if (!Asking && HasWordsBar && InfoPanel.Has(x, y))
        {
            Words.Wheel(notches);
            MouseMove(x, y);
            return true;
        }
        if (Asking || !HasBar || y < ListY || y >= ListY + ListHeight || x < Side || x >= ListWidth - Side) return false;
        Scroll.Wheel(notches);
        MouseMove(x, y);
        return true;
    }

    // ---- the keys and the pad

    /// <summary>Where the keys stand; it shows once one of them is used.</summary>
    public ServerSpot Focus { get; private set; }
    public bool KeysUsed { get; private set; }

    void Used()
    {
        if (KeysUsed) return;
        KeysUsed = true;
        FollowTip();
        Mark();
    }

    void Go(ServerSpot part)
    {
        if (part == Focus) return;
        bool fields = List.HasFields;
        Focus = part;
        FollowTip();
        Mark();
        if (fields) FieldsChanged?.Invoke();
    }

    /// <summary>A text field took the keys by itself (a press on it).</summary>
    public void Took(ServerSpot field) { if (Focus != field) { Focus = field; Mark(); } }

    public void Tab(int by)
    {
        Used();
        var parts = Parts;
        int at = 0;
        for (int i = 0; i < parts.Count; i++) if (parts[i] == Focus) at = i;
        for (int i = 1; i <= parts.Count; i++)
        {
            var to = parts[((at + by * i) % parts.Count + parts.Count) % parts.Count];
            if (to == ServerSpot.Row ? List.Count > 0 : Enabled(to)) { Go(to); return; }
        }
    }

    public void Arrow(int dx, int dy)
    {
        Used();
        if (Focus == ServerSpot.Row && dy != 0 && List.Step(dy)) return;
        // a text longer than its place moves under the keys, and lets them go on at its end
        if (Focus == ServerSpot.Words && dy != 0 && Words.MoveTo(Words.First + dy)) return;
        var from = BoxOf(Focus);
        // from any row the way down goes on under the list
        if (Focus == ServerSpot.Row) from = new ServerBox(RowX, ListY, ShownRowWidth, ListHeight);
        ServerSpot best = ServerSpot.None;
        double least = double.MaxValue;
        foreach (var p in Parts)
        {
            if (p == Focus || (p == ServerSpot.Row ? List.Count == 0 : !Enabled(p))) continue;
            var b = p == ServerSpot.Row ? new ServerBox(RowX, ListY, ShownRowWidth, ListHeight) : BoxOf(p);
            double along = dx > 0 ? b.X - from.Right : dx < 0 ? from.X - b.Right : dy > 0 ? b.Y - from.Bottom : from.Y - b.Bottom;
            if (along < -1) continue;
            double beside = dx != 0 ? Apart(from.Y, from.Bottom, b.Y, b.Bottom) : Apart(from.X, from.Right, b.X, b.Right);
            double off = dx != 0 ? Math.Abs(b.Y + b.H / 2 - from.Y - from.H / 2) : Math.Abs(b.X + b.W / 2 - from.X - from.W / 2);
            double far = along + 4 * beside + off / 1000;
            if (far < least) (least, best) = (far, p);
        }
        if (best != ServerSpot.None) Go(best);
    }

    static double Apart(double a0, double a1, double b0, double b1) => Math.Max(0, Math.Max(b0 - a1, a0 - b1));

    /// <summary>Enter, a pad's A.</summary>
    public void Enter()
    {
        Used();
        if (Focus == ServerSpot.Name) { Go(ServerSpot.Address); return; }
        if (!Enabled(Focus) || Focus == ServerSpot.Words) return;
        Sound(UiSound.ButtonClick);
        Do(Focus == ServerSpot.Address ? ServerSpot.Yes : Focus == ServerSpot.Row ? ServerSpot.Connect : Focus);
    }

    public void Escape() => List.Back();

    void Do(ServerSpot part)
    {
        switch (part)
        {
            case ServerSpot.Add: List.AskAdd(); break;
            case ServerSpot.Edit: List.AskEdit(); break;
            case ServerSpot.Remove: List.AskRemove(); break;
            case ServerSpot.Refresh: List.Refresh(); break;
            case ServerSpot.Single: List.PlaySingle(); break;
            case ServerSpot.Connect: List.Connect(); break;
            case ServerSpot.Discord: List.AskDiscord(); break;
            case ServerSpot.Website: List.AskWebsite(); break;
            case ServerSpot.Options: List.OpenOptions(); break;
            case ServerSpot.Quit or ServerSpot.Close: List.AskQuit(); break;
            case ServerSpot.Files: List.ChooseFiles(); break;
            case ServerSpot.FilesSet: List.PressFiles(); break;
            case ServerSpot.WebForget: List.ForgetWeb(); break;
            case ServerSpot.PackForget: List.ForgetPack(); break;
            case ServerSpot.Also: List.Also(); break;
            case ServerSpot.Yes: List.Yes(); break;
            case ServerSpot.No: List.No(); break;
            case ServerSpot.Name or ServerSpot.Address: FieldsChanged?.Invoke(); break;
        }
    }
}

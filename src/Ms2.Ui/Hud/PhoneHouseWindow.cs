using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// The house on a phone, in place of the home info, the home menu and the housing point window. Three forms, one at a time: the owner's
/// words on a small card, which a guest reads without opening anything; the page a tap on it opens, with the house's tools, its services
/// and its points; and in the build mode a row with what the palette's keys do. What there is, what is grey and what is on comes from the
/// controllers of those windows, which stay open behind it, and a tap calls what the click in their movie calls
/// (<see cref="UiController.OnCallback"/>): there is no rule of its own here.
/// Where none of those windows gives way to it (<see cref="BuildRoom"/>: a Design Lab room, a plot, the full controls of a tablet) there is no page:
/// the card begins the build mode, and the row's first button ends it.
/// </summary>
public sealed class PhoneHouseWindow : PhoneWindow
{
    public const int LayoutWidth = PhonePartySearchWindow.LayoutWidth;
    public const string ToolsKey = "$s_ms2godot_house_tools", HouseKey = "$s_ms2godot_house_home", PointsKey = "$s_ms2godot_house_points", ActionKey = "$s_ms2godot_house_piece";

    const string MenuMovie = "uihomemenudialog#", InfoMovie = "uihomeinfodialog#", PointMovie = "uiugchousingpointdialog#", BuildMovie = "uimainplayerinfo#newholder_img_";
    const string House = PointMovie + "ugchousingpoint_housinglevel@up:all", Check = PointMovie + "ugchousingpoint_btn_small_check:all";
    const string Meso = "export_common_icon_meso", Merat = "export_common_icon_merat", RedMerat = "uimaillistdialog#export_icon_redmerat";
    static string Service(int frame) => InfoMovie + "UIHomeInfoDialog_fla.buff_housefunction_14@" + frame + ":all";
    static readonly string Bank = Service(0), Doctor = Service(5), Book = Service(10), Leave = Service(15), LeavePreview = Service(30);
    const string Vote = InfoMovie + "uihomeinfodialog_btn_recommend:all", Report = InfoMovie + "uihomeinfodialog_btn_houseReport:all", Edit = InfoMovie + "uihomeinfodialog_btn_setting:all";

    /// <summary>What can stand before a name on the tab of the house: all names there begin behind the widest of them.</summary>
    static readonly string[] HousePictures = [Bank, Doctor, Book, Leave, LeavePreview, Vote, Report, Edit, .. HomeMenuDialogController.ToolsOf("other").Select(t => ToolPicture(t, false, false))];

    static readonly HomeMenuDialogController.Tool Craft = HomeMenuDialogController.AllTools[0];

    internal static string ToolPicture(in HomeMenuDialogController.Tool tool, bool on, bool off) => MenuMovie + tool.Picture + (off ? "@disabled:all" : on ? "@selected_up:all" : "@up:all");

    /// <summary>A key of the build palette: its code, its picture without the key it lies on, and its name.</summary>
    readonly record struct BuildKey(int Dik, string Picture, string TextKey);
    static readonly BuildKey[] BuildKeys =
    [
        new(0x39, BuildMovie + "place:key", "$s_construct_slot_place"), new(0x12, BuildMovie + "remove:key", "$s_construct_slot_remove"),
        new(0x13, BuildMovie + "rotate:key", "$s_construct_slot_rotate"), new(0x11, BuildMovie + "up:key", "$s_construct_slot_up"),
        new(0x1f, BuildMovie + "down:key", "$s_construct_slot_down"), new(0x21, BuildMovie + "next:key", "$s_construct_slot_next"),
        new(0x2e, BuildMovie + "mode2:key", ActionKey), new(0x1e, BuildMovie + "help:key", "$s_construct_slot_help"),
    ];

    /// <summary>The pictures it needs.</summary>
    public static readonly string[] Pictures =
    [
        House, Check, RedMerat, Bank, Doctor, Book, Leave, LeavePreview, Vote, Report, Edit,
        .. HomeMenuDialogController.AllTools.SelectMany(t => new[] { ToolPicture(t, false, false), ToolPicture(t, true, false), ToolPicture(t, false, true) }).Distinct(),
        .. BuildKeys.Select(k => k.Picture),
    ];

    public enum Tab { Tools, House, Points }

    readonly PhoneArea card, build, page;
    public PhoneArea Card => card;
    public PhoneArea BuildRow => build;
    public PhoneArea Page => page;

    public PhoneHouseWindow(PhoneKit kit) : base(kit, dims: false)
    {
        card = AddArea("card", 0, 0);
        build = AddArea("build", 0, 0);
        page = AddArea("page", 0, 0, list: true);
        foreach (var a in new[] { card, build, page }) (a.Look, a.Hidden) = (PhoneLook.None, true);
    }

    protected override bool Framed => false;
    protected override PhoneRect Covers => !page.Hidden ? page.Box : !build.Hidden ? build.Box : !card.Hidden ? card.Box : default;

    // ---- what it shows

    HomeMenuDialogController menu;
    HomeInfoDialogController info;
    HomeResizeDialogController size;
    HousingPointDialogController points;

    /// <summary>A text of the client by its key.</summary>
    public Func<string, string> Words = key => key;
    /// <summary>A key of the build mode was tapped.</summary>
    public Action<int> BuildTapped = _ => { };
    /// <summary>The button of the build mode without the page: on or off. One tap asks once: the server's answer changes the form.</summary>
    public Action CraftTapped = () => { };

    /// <summary>So long a tap for the build mode waits for its answer before another one asks again.</summary>
    const double AnswerTime = 1.5;
    /// <summary>A tap so soon after the form changed under the finger was meant for the form before.</summary>
    const double FreshTime = 0.35;
    double craftAsked = double.NegativeInfinity, formSince = double.NegativeInfinity;
    bool Fresh => Clock() - formSince < FreshTime;

    void AskCraft()
    {
        if (Fresh || Clock() - craftAsked < AnswerTime) return;
        craftAsked = Clock();
        CraftTapped();
    }

    void AskBuild(int dik)
    {
        if (buildRoom == null || !Fresh) BuildTapped(dik);
    }

    /// <summary>There is only the build mode: null for a house with its page, else whether the mode is on.</summary>
    public bool? BuildRoom
    {
        get => buildRoom;
        set
        {
            if (buildRoom == value) return;
            if (buildRoom != null && value != null) formSince = Clock();
            buildRoom = value;
            craftAsked = double.NegativeInfinity;
            if (value != null) OpenPage(false);
            Renew();
        }
    }
    bool? buildRoom;

    /// <summary>The page opened or closed.</summary>
    public Action OpenChanged = () => { };

    /// <summary>The windows of the house that are open now; null for one that is not.</summary>
    public void Follow(HomeMenuDialogController menu, HomeInfoDialogController info, HomeResizeDialogController size)
    {
        if (menu == this.menu && info == this.info && size == this.size) return;
        Unfollow();
        (this.menu, this.info, this.size, points) = (menu, info, size, size as HousingPointDialogController);
        if (menu != null) menu.Changed += Renew;
        if (info != null) info.Changed += Renew;
        if (size != null) size.Changed += Renew;
        Renew();
    }

    public void Unfollow()
    {
        if (menu != null) menu.Changed -= Renew;
        if (info != null) info.Changed -= Renew;
        if (size != null) size.Changed -= Renew;
        (menu, info, size, points) = (null, null, null, null);
    }

    /// <summary>Something it shows is new.</summary>
    public void Renew()
    {
        waited = Waits();
        unplaced = true;
        MarkAll();
    }

    public bool Open { get; private set; }
    bool away;
    /// <summary>The card and the row give way to something else that is open.</summary>
    public bool Away { get => away; set { if (away == value) return; away = value; Renew(); } }

    Tab wanted;
    readonly List<Tab> tabs = new();
    public IReadOnlyList<Tab> Tabs => tabs;
    /// <summary>The open tab: the chosen one, where the house has it now.</summary>
    public Tab Shown => tabs.Contains(wanted) ? wanted : tabs.Count > 0 ? tabs[0] : Tab.House;

    bool InfoLive => info is { Live: true };
    HomeInfoDialogController.Form Form => InfoLive ? info.Shown : HomeInfoDialogController.Form.Other;
    bool Building => buildRoom ?? InfoLive && info.Building || menu?.IsCraftMode() == true;
    /// <summary>One's own house has tabs. A guest has one page: the owner's words, what a guest can do, and the menu's two tools.</summary>
    bool Tabbed => size != null || menu != null && HomeMenuDialogController.ToolsOf(menu.GetStateFrameName()).Count > 2;

    public void OpenPage(bool open)
    {
        if (Open == open) return;
        Open = open;
        if (!open) Hush();
        page.List.Scroll.Jump(0);
        Renew();
        OpenChanged();
    }

    public void Choose(Tab tab)
    {
        if (Shown == tab && wanted == tab) return;
        wanted = tab;
        page.List.Scroll.Jump(0);
        Hush();
        Mark(page);
    }

    protected override void AskClose() => OpenPage(false);

    // ---- where it stands

    readonly List<PhoneRect> taken = new();
    int needed;
    PhoneRect cardRoom, pageRoom;
    bool unplaced = true;

    /// <summary>The screen's room for the card and the row with what stands in it, and the page's.</summary>
    /// <param name="needed">So many of <paramref name="taken"/> are never covered, all of them without it; the others are where nothing
    /// else is free: without the row nothing can be placed or taken up.</param>
    public void Place(PhoneRect cardRoom, IReadOnlyList<PhoneRect> taken, PhoneRect pageRoom, int needed = int.MaxValue)
    {
        this.needed = needed;
        (this.cardRoom, this.pageRoom) = (cardRoom, pageRoom);
        this.taken.Clear();
        this.taken.AddRange(taken);
        Renew();
    }

    int CardLetters => M.Text(38);
    int CardLine => PhoneKit.LinePitch(CardLetters);
    int CardMost => (int)Math.Round(44 / PhoneMetrics.TapMm * M.Tap);
    int CardHeight => Math.Max(M.Button, 2 * CardLine + 2 * M.TextMargin);
    int CardIcon => Math.Min(M.S(104), CardHeight - 2 * M.Gap);
    int CardText => 3 * M.Gap + (int)Math.Ceiling(CardIcon * Math.Max(Kit.Font.Shape(CardPicture), 1));
    string CardPicture => buildRoom != null ? ToolPicture(Craft, false, false) : House;

    /// <summary>What the card says: the owner's words, or the name of the blueprint that is looked at.</summary>
    public string CardWords => buildRoom != null ? First(Craft.TextKey) : !InfoLive ? Words(HouseKey)
        : Form == HomeInfoDialogController.Form.Construct ? Words(HouseKey)
        : Form == HomeInfoDialogController.Form.Preview ? info.PreviewLines.Name is { Length: > 0 } name ? name : Words(HouseKey)
        : (info.NoticeText() ?? "").ReplaceLineEndings(" ").Trim() is { Length: > 0 } words ? words : Words(HouseKey);

    protected override void BeforeSettle() => Arrange();

    /// <summary>Puts the form that shows into its place, once after each change.</summary>
    public void Arrange()
    {
        if (!unplaced) return;
        unplaced = false;
        ListTabs();
        var before = Touched;
        bool row = !Open && !Away && Building;
        PhoneRect rowBox = default, cardBox = default;
        if (row)
        {
            int b = M.Button, g = M.Gap, n = BuildKeys.Length + 1;
            // the row that ends nearest to the top: two short ones up there before a long one across the middle
            for (int keep = taken.Count; ; keep = needed)
            {
                for (int rows = 1; rows <= 3; rows++)
                {
                    int wide = (n + rows - 1) / rows * (b + g) + g;
                    var box = PhoneHouseRoom.Free(cardRoom, Kept(keep), rows * (b + g) + g, wide, wide, g);
                    if (!box.Empty && (rowBox.Empty || box.Bottom < rowBox.Bottom)) rowBox = box;
                }
                if (!rowBox.Empty || keep <= needed) break;
            }
        }
        else if (!Open && !Away)
        {
            int letters = (int)Math.Ceiling(Kit.Width(CardWords, CardLetters));
            // an owner's words may be long and are cut, a button's are not; two lines are as wide as half of the words and the longest word that may fall between them
            int most = Math.Min(buildRoom != null ? int.MaxValue : CardMost, CardText + 2 * M.Gap + (letters <= M.S(480) ? letters + M.Gap : Math.Max(Math.Max(M.S(480), letters * 5 / 8), Halves() + M.Gap)));
            int least = Math.Min(most, CardHeight + CardText);
            cardBox = PhoneHouseRoom.Free(cardRoom, taken, CardHeight, least, most, M.Gap);
            if (cardBox.Empty && needed < taken.Count) cardBox = PhoneHouseRoom.Free(cardRoom, Kept(needed), CardHeight, least, most, M.Gap);
            if (!cardBox.Empty)
            {
                // no wider than its lines are
                int beside = CardText + 2 * M.Gap;
                double used = 1;
                cardLines = CardLines(cardBox.W - beside);
                foreach (string line in cardLines) used = Math.Max(used, Kit.Width(line, CardLetters));
                int wide = Math.Min(cardBox.W, beside + (int)Math.Ceiling(used));
                cardBox = new PhoneRect(Math.Clamp(cardRoom.X + cardRoom.W / 2 - wide / 2, cardBox.X, cardBox.Right - wide), cardBox.Y, wide, cardBox.H);
            }
        }
        Put(card, cardBox);
        Put(build, rowBox);
        Put(page, Open ? pageRoom : default);
        if (Touched != before) TouchedChanged?.Invoke();

        // the width of the better pair of lines the words can be parted into
        int Halves()
        {
            string s = CardWords.Trim();
            double best = double.MaxValue;
            for (int at = s.IndexOf(' '); at > 0; at = s.IndexOf(' ', at + 1))
                best = Math.Min(best, Math.Max(Kit.Width(s[..at], CardLetters), Kit.Width(s[(at + 1)..], CardLetters)));
            return best == double.MaxValue ? 0 : (int)Math.Ceiling(best);
        }

        IReadOnlyList<PhoneRect> Kept(int count) => count < taken.Count ? taken.GetRange(0, count) : taken;

        void Put(PhoneArea a, PhoneRect box)
        {
            a.Hidden = box.Empty;
            a.Box = box;
        }
    }

    void ListTabs()
    {
        tabs.Clear();
        if (Tabbed)
        {
            if (menu != null) tabs.Add(Tab.Tools);
            // the build mode and the planner have only the part with the money, and not every house has that
            if (InfoLive && (Form != HomeInfoDialogController.Form.Construct || info.BuildPartShown)) tabs.Add(Tab.House);
            if (size != null) tabs.Add(Tab.Points);
        }
        else tabs.Add(Tab.House);
    }

    // ---- the parts

    protected override void Build(PhoneArea a)
    {
        a.List?.Clear();
        if (a.Hidden) return;
        if (a == card) BuildCard();
        else if (a == build) BuildKeysRow();
        else BuildPage();
    }

    void BuildCard()
    {
        var b = card.Box;
        var p = new PhonePart { Name = "card", Kind = PhoneKind.Button, Look = PhoneLook.Clear, Box = b, Tap = () => { if (buildRoom != null) AskCraft(); else OpenPage(true); } };
        int high = CardIcon, wide = (int)Math.Round(high * Math.Max(Kit.Font.Shape(CardPicture), .1)), x = b.X + 2 * M.Gap, text = b.X + CardText, size = CardLetters;
        p.Icons.Add(new PhoneIcon(CardPicture, new PhoneRect(x, b.Y + (b.H - high) / 2, wide, high)));
        var lines = cardLines;
        int step = CardLine, middle = b.Y + b.H / 2 - (lines.Count - 1) * step / 2;
        for (int i = 0; i < lines.Count; i++) p.Texts.Add(new PhoneText(lines[i], size, PhoneKit.White, text, middle + i * step));
        (p.Label, p.LabelSize) = (CardWords, size);
        card.Parts.Add(p);
    }

    List<string> cardLines = [];
    /// <summary>The card's words in one or two lines; what does not fit ends in dots.</summary>
    List<string> CardLines(double room)
    {
        var lines = Kit.Wrap([new PhoneRun(CardWords, PhoneKit.White)], CardLetters, room).Select(l => string.Concat(l.Select(r => r.Text)).Trim()).ToList();
        if (lines.Count <= 2) return lines;
        return [lines[0], Kit.Cut(lines[1] + " " + lines[2], CardLetters, room)];
    }

    void BuildKeysRow()
    {
        var b = build.Box;
        int g = M.Gap, side = M.Button, n = BuildKeys.Length + 1, across = (b.W - g) / (side + g);
        build.Parts.Add(new PhonePart { Name = "ground", Kind = PhoneKind.Panel, Look = PhoneLook.Clear, Box = b });
        for (int i = 0; i < n; i++)
        {
            var box = new PhoneRect(b.X + g + i % across * (side + g), b.Y + g + i / across * (side + g), side, side);
            string row = "build " + i / across;
            if (i == 0 && buildRoom != null)
            {
                var end = Kit.Button("craft", box, null, AskCraft, PhoneLook.CellOn, icon: ToolPicture(Craft, true, false), iconHeight: M.S(96), row: row);
                end.Hold = () => Say(First(Craft.TextKey));
                build.Parts.Add(end);
                continue;
            }
            if (i == 0) { build.Parts.Add(Kit.Button("house", box, null, () => OpenPage(true), PhoneLook.Cell, icon: House, iconHeight: M.S(96), row: row)); continue; }
            var key = BuildKeys[i - 1];
            var p = Kit.Button(key.TextKey, box, null, () => AskBuild(key.Dik), PhoneLook.Cell, icon: key.Picture, iconHeight: M.S(72), row: row);
            p.Icons[0] = p.Icons[0] with { Color = PhoneKit.Gold };
            p.Hold = () => Say(First(key.TextKey));
            // each tap of a step counts
            p.Again = key.Dik is 0x11 or 0x1f or 0x13 or 0x21;
            build.Parts.Add(p);
        }
    }

    // ---- the page

    int Edge => PhoneHouseRoom.Edge(M);
    int Letters => M.Text(40);
    int LineHigh => PhoneKit.LinePitch(Letters);
    int CellIcon => M.S(92);
    int IconWide(string icon) => icon == null ? 0 : (int)Math.Round(CellIcon * Math.Max(Kit.Font.Shape(icon), .1));

    void BuildPage()
    {
        var b = pageRoom;
        int g = M.Gap, h = M.Button, y = b.Y + M.S(15) + g, left = b.X + Edge, right = b.Right - Edge;
        var ground = new PhonePart { Name = "window", Kind = PhoneKind.Panel, Look = PhoneLook.Window };
        page.Parts.Add(ground);
        var close = new PhoneRect(right - h, y, h, h);
        if (tabs.Count > 1)
        {
            var cells = new List<PhoneKit.Cell>();
            foreach (var t in tabs) { var to = t; cells.Add(new("tab " + t, TabWords(t), () => Choose(to))); }
            Kit.TabRow(page.Parts, "title bar", new PhoneRect(left, y, close.X - g - left, h), cells, tabs.IndexOf(Shown), M.S(42));
        }
        else page.Parts.Add(Kit.Text("title", TabWords(tabs[0]), M.S(56), PhoneKit.White, left, y + h / 2, width: close.X - g - left));
        page.Parts.Add(Kit.Button("close", close, null, AskClose, icon: "close", iconHeight: M.S(56)));

        int top = b.Y + PhoneHouseRoom.HeadHeight(M);
        var list = page.List;
        list.Rim = M.Rim;
        var into = new Column(this, list.Parts, right - left);
        int row = 0, room = Math.Max(1, b.Bottom - Edge - top);
        switch (Shown)
        {
            case Tab.Tools: row = AddTools(ref into, room); break;
            case Tab.House: AddHouse(ref into); break;
            default: AddPoints(ref into); break;
        }
        PhoneKit.LineUp(list.Parts.FindAll(p => p.Kind == PhoneKind.Button && p.Texts.Count > 0));
        list.Content = into.End;
        // a page without tabs is no higher than what it has
        if (tabs.Count == 1) b = b with { H = Math.Min(b.H, top + list.Content + Edge - b.Y) };
        page.Box = ground.Box = b;
        list.View = new PhoneRect(left, top, right - left, Math.Max(1, b.Bottom - Edge - top));
        if (row > 0) list.View = list.View with { H = Math.Min(list.View.H, (list.View.H + g) / row * row - g) };
        list.Row = row;
        list.Sized();
        list.Bar = list.Content > list.View.H ? new PhoneRect(b.Right - M.S(20), list.View.Y, M.S(6), list.View.H) : default;
    }

    string TabWords(Tab t) => t switch
    {
        Tab.Tools => Words(ToolsKey), Tab.House => Words(HouseKey), _ => points == null ? First("$s_homeresize_dialog_title") : Words(PointsKey),
    };

    /// <summary>A text of the client without its signs: its first line, without the key in brackets behind it.</summary>
    string First(string key)
    {
        string all = Tip(key);
        int end = all.IndexOf('\n');
        if (end >= 0) all = all[..end];
        if (all.EndsWith(')') && all.LastIndexOf('(') is > 0 and var open && all.Length - open <= 4) all = all[..open];
        return all.Trim();
    }
    string Tip(string key) => PhoneMarkup.Lines(Words(key) ?? "").Trim();

    /// <summary>The list's content from top to bottom.</summary>
    ref struct Column(PhoneHouseWindow w, List<PhonePart> into, int wide)
    {
        int y, n;
        public readonly List<PhonePart> Parts => into;
        public readonly int Wide => wide;
        public readonly int Y => y;
        public readonly int End => Math.Max(0, y - w.M.Gap);

        public int Take(int high) { int at = y; y += high + w.M.Gap; return at; }
        public void Rule() { if (y > 0) into.Add(w.Kit.Divider(0, Take(w.M.S(3)), wide)); }

        public void Say(string text, uint color, int size)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            foreach (string part in text.ReplaceLineEndings("\n").Split('\n'))
                if (part.Trim().Length > 0) y = w.Kit.Paragraph(into, "text " + n++, [new PhoneRun(part.Trim(), color)], size, 0, y, wide);
            y += w.M.Gap;
        }

        /// <summary>Buttons with a picture and a name, in as many columns as have room; all names have one size and begin at one place.</summary>
        public void Cells(string row, List<PhoneKit.Cell> cells, int high = 0)
        {
            if (cells.Count == 0) return;
            var of = w;
            if (high == 0) high = w.M.Button;
            int g = w.M.Gap, columns = PhoneHouseRoom.Columns(w.M, wide), each = (wide - (columns - 1) * g) / columns, first = into.Count, widest = cells.Max(c => of.IconWide(c.Icon));
            foreach (string icon in of.Shown == Tab.House ? HousePictures : []) widest = Math.Max(widest, of.IconWide(icon));
            for (int round = 0, least = w.M.S(42), seen = least; round < 2; round++)
            {
                into.RemoveRange(first, into.Count - first);
                for (int i = 0; i < cells.Count; i++)
                {
                    var c = cells[i];
                    var box = new PhoneRect(i % columns * (each + g), y + i / columns * (high + g), each, high);
                    // the names begin behind the widest picture
                    int narrower = widest - w.IconWide(c.Icon);
                    var p = w.Kit.Button(c.Name, box with { W = each - narrower }, c.Label, c.Tap, c.Look, c.Why, least, c.Icon, w.CellIcon, row: row + " " + i / columns);
                    p.Box = box;
                    for (int t = 0; t < p.Texts.Count; t++) p.Texts[t] = p.Texts[t] with { X = p.Texts[t].X + narrower };
                    (p.Hold, p.Key) = (c.Hold, c.Key);
                    into.Add(p);
                    if (p.LabelSize > 0) seen = Math.Min(seen, p.LabelSize);
                }
                if (seen == least) break;
                least = seen;
            }
            y += (cells.Count + columns - 1) / columns * (high + g);
        }
    }

    PhoneKit.Cell Cell(string name, string label, string icon, string tip, Action tap, string why = null, PhoneLook look = PhoneLook.Cell) =>
        new(name, label, tap, why, icon, look, Hold: tip == null ? null : () => Say(Tip(tip)));

    static void Call(UiController of, string name, params object[] args) => of.OnCallback(name, args);

    Action undrawn;                     // runs once the closed page is off the picture
    int undrawnFrames;

    /// <summary>A tool of the menu. The page gets out of the way of the ones that need the view: the build mode (its row and its list
    /// come), the free camera, and the screenshot, which waits for a picture without the page.</summary>
    void Use(HomeMenuDialogController of, string tool, string call, bool on)
    {
        bool picture = tool == "m_screenshot";
        if (picture || !on && tool is ("m_craftMode" or "m_freeCamera")) OpenPage(false);
        if (picture) (undrawn, undrawnFrames) = (() => { if (menu == of) Call(of, call); }, 2);
        else Call(of, call);
    }

    /// <param name="room">The height they have to themselves: where not all of them show at once, the rows that do share it, and the list rests at whole rows.</param>
    /// <returns>From one row to the next, 0 where the list rests anywhere.</returns>
    int AddTools(ref Column into, int room = 0)
    {
        var cells = new List<PhoneKit.Cell>();
        if (menu is { } m)
            foreach (var tool in m.TouchTools)
            {
                var (selected, enabled) = m.StateOf(tool.Button);
                bool on = selected == true, off = enabled == false;
                var t = tool;
                cells.Add(Cell(tool.Button, First(NameOf(tool, on)), ToolPicture(tool, on, off), tool.TextKey, () => Use(m, t.Button, t.Call, on), off ? Tip(tool.TextKey) : null, on ? PhoneLook.CellOn : PhoneLook.Cell));
            }
        int g = M.Gap, columns = PhoneHouseRoom.Columns(M, into.Wide), rows = (cells.Count + columns - 1) / columns, shown = (room + g) / (M.Button + g);
        bool share = shown > 0 && rows > shown;
        int high = share ? (room + g) / shown - g : M.Button;
        into.Cells("tools", cells, high);
        return share ? high + g : 0;
    }

    /// <summary>The two modes say what the tap does now; the client has those words from its older house window.</summary>
    static string NameOf(in HomeMenuDialogController.Tool tool, bool on) => tool.Button switch
    {
        "m_craftMode" => on ? "$s_home_info_construct_exit" : "$s_home_info_construct_enter",
        "m_designMode" => on ? "$s_home_info_housing_mode_exit" : "$s_home_info_housing_mode_enter",
        _ => tool.TextKey,
    };

    void AddHouse(ref Column into)
    {
        if (InfoLive)
        {
            var c = info;
            var cells = new List<PhoneKit.Cell>();
            void Add(string name, string label, string icon, string tip, string call, string why = null) => cells.Add(Cell(name, label, icon, tip, () => Call(c, call), why));
            void AddBook() { if (c.BookShown) Add("book", First("$s_home_info_visitors_book"), Book, "$s_home_info_tooltip_btn_visitors_book", "OnVisitorsBook"); }
            void AddLeave(string icon) => Add("leave", First("$s_home_info_homeleave"), icon, "$s_home_info_tooltip_btn_homeleave", "OnHomeLeave");
            switch (Form)
            {
                case HomeInfoDialogController.Form.Preview:
                    var (name, creator, area, height) = c.PreviewLines;
                    into.Say(name, PhoneKit.Gold, M.Text(48));
                    into.Say(creator, PhoneKit.White, Letters);
                    into.Say(area + "\n" + height, PhoneKit.White, Letters);
                    AddLeave(LeavePreview);
                    into.Cells("house", cells);
                    break;
                case HomeInfoDialogController.Form.Self or HomeInfoDialogController.Form.Other:
                    into.Say(First("$s_home_info_notice"), PhoneKit.Gold, Letters);
                    into.Say(c.NoticeText(), PhoneKit.White, Letters);
                    into.Rule();
                    into.Say(c.AddressLine + "\n" + PhoneMarkup.Text(c.ScoreLine), PhoneKit.OnCell, Letters);
                    if (Form == HomeInfoDialogController.Form.Self)
                    {
                        Add("edit", First("$s_home_info_notice_modify"), Edit, "$s_home_info_tooltip_btn_notice_modify", "OnNoticeModify");
                        AddBook();
                        Add("bank", Waiting(First("$s_gamemenu_btn_homebank_tooltip"), waited.Bank), Bank, "$s_gamemenu_btn_homebank_tooltip", "OnBank", waited.Bank == null ? null : Tip("$s_gamemenu_btn_homebank_tooltip"));
                        Add("doctor", Waiting(First("$s_gamemenu_btn_homedoctor_tooltip"), waited.Doctor), Doctor, "$s_gamemenu_btn_homedoctor_tooltip", "OnDoctor", waited.Doctor == null ? null : Tip("$s_gamemenu_btn_homedoctor_tooltip"));
                    }
                    else
                    {
                        Add("vote", First("$s_home_info_recommend"), Vote, "$s_home_info_tooltip_btn_recommend", "OnRecommend", c.VoteOn ? null : Tip("$s_home_info_tooltip_btn_recommend"));
                        AddBook();
                        Add("report", First("$s_home_info_report"), Report, "$s_home_info_tooltip_btn_report", "OnReport");
                    }
                    AddLeave(Leave);
                    into.Cells("house", cells);
                    break;
            }
            if (c.BuildPartShown) AddBudget(ref into, c);
        }
        if (!Tabbed && menu != null) { into.Rule(); AddTools(ref into); }
    }

    static string Waiting(string name, string left) => left == null ? name : name + "\n" + left;

    /// <summary>The money for building and who may build.</summary>
    void AddBudget(ref Column into, HomeInfoDialogController c)
    {
        into.Rule();
        into.Say(First("$s_home_info_construct_balance_desc"), PhoneKit.Gold, Letters);
        var (meso, merat) = c.BalanceLines;
        int high = Math.Max(LineHigh, M.S(56)), y = into.Take(high), at = 0;
        Amount("meso", Meso, meso, into.Parts);
        Amount("merat", c.RedMerat ? RedMerat : Merat, merat, into.Parts);
        if (c.OwnHouse) into.Cells("budget", [Cell("budget", First("$s_home_info_construct_balance"), Edit, "$s_home_info_tooltip_btn_housing_balance", () => Call(c, "OnBalance"))]);
        var names = c.HelperNames.ToList();
        if (names.Count == 0) return;
        into.Say(First("$s_home_info_construct_authority_title"), PhoneKit.Gold, Letters);
        foreach (string name in names)
        {
            int top = into.Take(M.Button), side = M.Button;
            into.Parts.Add(Kit.Text("helper " + name, name, Letters, PhoneKit.White, 0, top + side / 2, width: into.Wide - (c.OwnHouse ? side + M.Gap : 0)));
            if (!c.OwnHouse) continue;
            string who = name;
            var p = Kit.Button("remove " + name, new PhoneRect(into.Wide - side, top, side, side), null, () => Call(c, "OnRemoveUser", who), PhoneLook.Grey, icon: "close", iconHeight: M.S(48));
            p.Key = name;
            into.Parts.Add(p);
        }

        void Amount(string name, string icon, string amount, List<PhonePart> parts)
        {
            int size = M.S(56), wide = (int)Math.Round(size * (Kit.Font.Shape(icon) is > 0 and var s ? s : 1));
            var box = new PhoneRect(at, y + (high - size) / 2, wide, size);
            var p = new PhonePart { Name = name + " sign", Kind = PhoneKind.Picture, Box = box };
            p.Icons.Add(new PhoneIcon(icon, box));
            parts.Add(p);
            var t = Kit.Text(name, amount, Letters, PhoneKit.White, at + wide + M.Gap, y + high / 2);
            parts.Add(t);
            at = t.Box.Right + 3 * M.Gap;
        }
    }

    /// <summary>What the day's reward shows, for the canvas; empty without one.</summary>
    public readonly BagSlotLook Gift = new();
    public const string GiftSlot = "gift";

    void AddPoints(ref Column into)
    {
        if (points is { } c)
        {
            var m = new Dictionary<string, object>();
            foreach (var (key, value) in c.InfoMembers()) m[key] = value;
            long Number(string key) => m.TryGetValue(key, out var v) ? Convert.ToInt64(v) : 0;
            string Group(long v) => AchieveTexts.Group(v);
            int g = M.Gap, wide = into.Wide, h = M.Button;

            // the grade with its experience: a tap opens the skills of a house builder
            int gauge = M.S(56), high = Math.Max(h, LineHigh + gauge + 3 * g), y = into.Take(high), icon = high - 2 * g;
            var level = new PhonePart { Name = "level", Kind = PhoneKind.Field, Clicks = true, Look = PhoneLook.Cell, Box = new PhoneRect(0, y, wide, high), Tap = () => Call(c, "OnOpenLeisureGroup") };
            int iw = (int)Math.Round(icon * Math.Max(Kit.Font.Shape(House), .1)), text = g + iw + g;
            level.Icons.Add(new PhoneIcon(House, new PhoneRect(g, y + g, iw, icon)));
            level.Texts.Add(new PhoneText(Number("interiorLevel").ToString(), M.S(48), PhoneKit.Ink, g + iw / 2, y + g + icon * 5 / 8, PhoneAlign.Middle));
            Kit.Put(level, PhoneMarkup.Text((string)m["interiorTitle"]), Letters, PhoneKit.White, text, y + g + LineHigh / 2, wide - text - g);
            into.Parts.Add(level);
            bool most = m["interiorMaster"] is true;
            long exp = Number("interiorExp"), need = Number("interiorMaxExp");
            var bar = new PhoneRect(text, y + high - g - gauge, wide - text - g, gauge);
            into.Parts.Add(new PhonePart { Name = "gauge", Kind = PhoneKind.Line, Look = PhoneLook.Field, Box = bar });
            int full = most ? bar.W : need > 0 ? (int)(bar.W * Math.Clamp((double)exp / need, 0, 1)) : 0;
            if (full > M.S(28)) into.Parts.Add(new PhonePart { Name = "gauge full", Kind = PhoneKind.Line, Look = PhoneLook.CardOn, Box = bar with { W = full } });
            into.Parts.Add(Kit.Text("experience", most ? First("$s_ugc_housepoint_max") : Group(exp) + " / " + Group(need), M.S(38), PhoneKit.White, bar.X + bar.W / 2, bar.Y + bar.H / 2, PhoneAlign.Middle, bar.W - 2 * g));

            // the points, and what they give today
            bool gift = m["receiveItem"] is true;
            y = into.Take(h);
            Gift.Clear();
            int slot = 0;
            if (m.TryGetValue("iconPath", out var path) && path is string { Length: > 0 } picture)
            {
                (Gift.Icon, Gift.Empty) = (picture, false);
                slot = h + g;
                string desc = PhoneMarkup.Lines((string)m.GetValueOrDefault("itemDesc") ?? "");
                var p = Kit.SlotAt(GiftSlot, 0, new PhoneRect(wide - h - g - h, y, h, h), () => Say(desc));
                p.Key = picture;
                into.Parts.Add(p);
            }
            var take = Kit.Button("take gift", new PhoneRect(wide - h, y, h, h), null, () => Call(c, "OnRewardItem"), PhoneLook.Yellow, gift ? null : Tip("$s_ugc_housepoint_reward"), icon: Check, iconHeight: M.S(64));
            take.Hold = () => Say(Tip("$s_ugc_housepoint_reward"));
            into.Parts.Add(take);
            int left = wide - h - g - slot;
            var score = new PhonePart { Name = "score", Kind = PhoneKind.Field, Look = PhoneLook.None, Box = new PhoneRect(0, y, left, h), Tap = () => Say(Tip("$s_ugc_housepoint_help")), Clicks = true };
            Kit.Put(score, First("$s_ugc_housepoint"), Letters, PhoneKit.Gold, 0, y + h / 2 - LineHigh / 2, left);
            Kit.Put(score, Group(Number("interiorPoint")) + " / " + Group(Number("interiorMaxPoint")), M.Text(46), PhoneKit.White, 0, y + h / 2 + LineHigh / 2, left);
            into.Parts.Add(score);
            into.Rule();
        }
        if (size is { } s)
        {
            Step(ref into, "area", "$s_home_info_area", s.AreaLine, "OnShrinkArea", "OnExtensionArea", "$s_ugc_home_extensionarea");
            Step(ref into, "height", "$s_home_info_height", s.HeightLine, "OnShrinkHeight", "OnExtensionHeight", "$s_ugc_home_extensionheight");
        }
        if (points is not { } house) return;
        into.Rule();
        into.Say(PhoneMarkup.Lines(house.PlaceText()), PhoneKit.OnCell, Letters);
        var rows = house.ListRows();
        if (rows.Count == 0) return;
        into.Rule();
        foreach (var (name, count, point, active) in rows)
        {
            int y = into.Take(LineHigh), middle = y + LineHigh / 2, at = into.Wide;
            var gain = Kit.Text("bonus " + name, point, Letters, active ? PhoneKit.Good : PhoneKit.Quiet, at, middle, PhoneAlign.Right);
            var got = Kit.Text("count " + name, count, Letters, active ? PhoneKit.White : PhoneKit.Quiet, at - 4 * Letters, middle, PhoneAlign.Right);
            into.Parts.Add(gain);
            into.Parts.Add(got);
            into.Parts.Add(Kit.Text("name " + name, PhoneMarkup.Text(name), Letters, active ? PhoneKit.White : PhoneKit.Quiet, 0, middle, width: got.Box.X - M.Gap));
        }
    }

    /// <summary>The house's area or height, and the two buttons that ask for a smaller and a larger one.</summary>
    void Step(ref Column into, string name, string label, string value, string less, string more, string tip)
    {
        var s = size;
        int h = M.Button, g = M.Gap, y = into.Take(h), middle = y + h / 2, plus = into.Wide - h, minus = plus - g - h;
        value = PhoneMarkup.Text(value);
        string words = First(label);
        // the size window's text has the word in it in some languages
        string line = value.Contains(words, StringComparison.OrdinalIgnoreCase) ? value : words + "  " + value;
        into.Parts.Add(Kit.Text(name, line, Letters, PhoneKit.White, 0, middle, width: minus - 2 * g));
        into.Parts.Add(Kit.Button(name + " less", new PhoneRect(minus, y, h, h), "\u2212", () => Call(s, less), why: s.ShrinkEnabled ? null : "", size: M.S(64), row: name));
        var grow = Kit.Button(name + " more", new PhoneRect(plus, y, h, h), "+", () => Call(s, more), size: M.S(64), row: name);
        grow.Hold = () => Say(Tip(tip));
        into.Parts.Add(grow);
    }

    // ---- the time until the bank and the doctor come again

    (string Bank, string Doctor) waited;
    double second;

    (string, string) Waits()
    {
        if (!InfoLive || Form != HomeInfoDialogController.Form.Self) return default;
        var (bank, doctor) = info.CallsWait;
        return (bank > 0 ? Left(bank) : null, doctor > 0 ? Left(doctor) : null);
    }

    /// <summary>In the largest unit that is over, rounded up, with the client's words for them (common 0x5ce, 0x5cc, 0x5ca, 0x5cb).</summary>
    string Left(uint ms)
    {
        long s = (ms + 999) / 1000;
        var (n, unit) = s <= 60 ? (s, 0x5ce) : s <= 3600 ? ((s + 59) / 60, 0x5cc) : s <= 86400 ? ((s + 3599) / 3600, 0x5ca) : ((s + 86399) / 86400, 0x5cb);
        return Ms2.Quest.ClientFormat.Format(info.Common(unit) ?? "", n) is { } text && text.Any(char.IsDigit) ? text : n + " " + info.Common(unit);
    }

    /// <summary>Once a frame from the scene: takes the picture asked for, and looks at the times once a second while they run and show. Nothing otherwise.</summary>
    public void Tick(double delta)
    {
        if (undrawn is { } go && --undrawnFrames < 0) { undrawn = null; go(); }
        if (!Open || waited == default || (second += delta) < 1) return;
        second = 0;
        var now = Waits();
        if (now == waited) return;
        waited = now;
        Mark(page);
    }
}

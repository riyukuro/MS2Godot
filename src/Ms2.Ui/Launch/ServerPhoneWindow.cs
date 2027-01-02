using Ms2.Ui.Phone;

namespace Ms2.Ui.Launch;

/// <summary>
/// The server list (<see cref="ServerBrowser"/>) as a page for fingers, in the form of the phone windows: the servers as large rows,
/// the buttons that work on them below, and beside them what the chosen one is, with the one big button. A tap chooses, a second tap
/// on the chosen row connects. What is asked opens as the window's popup, near the top so that the screen's keyboard leaves it free.
/// </summary>
public sealed class ServerPhoneWindow : PhoneWindow
{
    /// <summary>The width it needs at the reference height.</summary>
    public const int Width = 2320;
    public const string TitlePicture = "component_v1#export_common_menu_worldmap";
    public static readonly string[] Pictures = { TitlePicture };
    const uint Lit = 0x7be04a, Unlit = 0x5a616b, Faint = 0x7f8894;

    public readonly ServerBrowser Servers;
    readonly PhoneArea list, side;

    public ServerPhoneWindow(ServerBrowser servers, PhoneKit kit) : base(kit)
    {
        Servers = servers;
        int beside = M.S(720);
        list = AddArea("servers", Inside.X, Inside.W - beside - M.Gap, list: true);
        side = AddArea("chosen", Inside.Right - beside, beside, list: true);
        int close = M.S(248);
        CloseEdges = new PhoneRect(Inside.Right - close, Inside.Y, close, Inside.H);
        servers.Changed = Followed;
        endsIn = servers.NextEnd() ?? 0;
        servers.Asked = Asked;
        SetTitle(servers.Text(LaunchText.Title), TitlePicture);
        if (servers.Question != ServerAsk.None) Asked();
    }

    void Followed()
    {
        Mark(list); Mark(side);
        endsIn = Servers.NextEnd() ?? 0;
        if (endsIn > 0) Wake();
        if (PopupName == Tip && TipRow < 0) ClosePopup();
        if (!Popup.Hidden) Mark(Popup);
    }

    // ---- the page

    protected override void Build(PhoneArea area)
    {
        if (area == list) BuildList(); else BuildSide();
        ShowFocus(area);
    }

    string T(string key) => Servers.Text(key);

    void BuildList()
    {
        var view = ContentOf(list);
        list.List.Clear();
        list.List.Bar = default;
        list.List.View = view;
        list.List.Content = 0;
        if (Servers.Count == 0)
        {
            int size = M.Text(56), middle = view.Y + view.H / 2;
            list.Parts.Add(Kit.Text("empty", T(LaunchText.Empty), size, PhoneKit.White, view.X + view.W / 2, middle - M.S(50), PhoneAlign.Middle, view.W - 4 * M.Gap));
            list.Parts.Add(Kit.Text("empty hint", T(LaunchText.EmptyHint), M.Text(44), PhoneKit.Quiet, view.X + view.W / 2, middle + M.S(50), PhoneAlign.Middle, view.W - 4 * M.Gap));
        }
        else BuildRows(view);
        string none = Servers.Chosen < 0 ? T(LaunchText.Choose) : null;
        Kit.ButtonRow(list.Parts, "list", FootOf(list), new PhoneKit.Cell[]
        {
            new("add", T(LaunchText.Add), Servers.AskAdd), new("edit", T(LaunchText.Edit), Servers.AskEdit, none), new("remove", T(LaunchText.Remove), Servers.AskRemove, none),
            new("refresh", T(LaunchText.Refresh), Servers.Refresh, Servers.Count == 0 ? T(LaunchText.Empty) : null),
        }, M.Big);
    }

    int shownChosen = -1;

    void BuildRows(PhoneRect view)
    {
        var l = list.List;
        // as many whole rows as there is room for, a little higher than they must be when the list goes on
        int high = M.Hit(184), fit = Math.Max(1, (view.H + M.Gap) / (high + M.Gap));
        bool bar = Servers.Count > fit;
        if (bar) { high = (view.H + M.Gap) / fit - M.Gap; list.List.View = view = view with { H = fit * (high + M.Gap) - M.Gap }; }
        int pitch = high + M.Gap;
        int w = view.W - (bar ? M.S(6) + M.Gap : 0);
        marked = false;
        for (int i = 0; i < Servers.Count; i++) marked |= Servers.RatesOf(i) != null;
        for (int i = 0; i < Servers.Count; i++)
        {
            var row = new PhoneRect(0, i * pitch, w, high);
            l.Parts.Add(RowOf(i, row));
            if (Servers.RatesPicture(i) is { } picture) l.Parts.Add(MarkOf(i, picture, MarkBox(row)));
        }
        l.Row = pitch;
        l.Rim = M.Rim;
        l.Content = Servers.Count * pitch - M.Gap;
        if (bar) l.Bar = new PhoneRect(view.Right - M.S(6), view.Y, M.S(6), view.H);
        l.Sized();
        if (shownChosen == Servers.Chosen) return;
        shownChosen = Servers.Chosen;
        if (shownChosen >= 0) l.Show(l.Find(RowName + shownChosen));
    }

    const string RowName = "server ", MarkName = "rates ";
    /// <summary>The name of a picture of the game's own for the page that draws: this and its entry.</summary>
    public const string IconName = "server icon/";
    /// <summary>A server in the list has other rates than 1x: every row then leaves the same place for the picture.</summary>
    bool marked;

    int Bars(PhoneRect row) => row.Right - 2 * M.Gap - 3 * M.S(26) - M.S(18);
    int WordsWide => M.S(420);

    /// <summary>What a finger hits of the picture: as high as the row, and as wide as the other small buttons. It stands before the words of the signal.</summary>
    PhoneRect MarkBox(PhoneRect row) => new(Bars(row) - 2 * M.Gap - WordsWide - M.Gap - M.Button, row.Y, M.Button, row.H);

    PhonePart MarkOf(int row, string picture, PhoneRect box)
    {
        int size = M.S(88), id = Servers.IdOf(row);
        var p = new PhonePart { Name = MarkName + row, Kind = PhoneKind.Field, Look = PhoneLook.None, Box = box, Key = Servers.NameOf(row), Clicks = true, Tap = () => OpenTip(id) };
        p.Icons.Add(new PhoneIcon(IconName + picture, new PhoneRect(box.X + (box.W - size) / 2, box.Y + (box.H - size) / 2, size, size)));
        return p;
    }

    PhonePart RowOf(int row, PhoneRect box)
    {
        bool on = row == Servers.Chosen, off = Servers.StateOf(row) == ServerState.Down && !on;
        var p = new PhonePart
        {
            Name = RowName + row, Kind = PhoneKind.Field, Look = on ? PhoneLook.CardOn : PhoneLook.Card, Box = box, Key = Servers.NameOf(row), Row = null, Again = true, Clicks = true,
            Tap = () => Tapped(row),
        };
        int left = box.X + 2 * M.Gap;
        // the signal at the end, the words before it, the name with its address in front
        int bar = M.S(18), step = M.S(26), tall = M.S(76), bars = Bars(box), middle = box.Y + box.H / 2;
        for (int i = 0; i < ServerBrowser.Bars; i++)
            p.Icons.Add(new PhoneIcon(PhoneIcon.Fill, new PhoneRect(bars + i * step, middle - tall / 2, bar, tall), i < Servers.BarsOf(row) ? Lit : Unlit));
        int upper = middle - M.S(34), lower = middle + M.S(38), words = WordsWide, sub = M.Text(38), size = M.Text(54);
        uint main = off ? PhoneKit.Quiet : PhoneKit.White, second = off ? Faint : PhoneKit.Quiet;
        int end = bars - 2 * M.Gap;
        string ms = Servers.MsText(row), kind = Servers.KindText(row);
        Put(p, Servers.StateText(row), M.Text(44), main, end, ms.Length > 0 ? upper : middle, words, PhoneAlign.Right);
        if (ms.Length > 0) Put(p, ms, sub, second, end, lower, words, PhoneAlign.Right);
        int room = (marked ? MarkBox(box).X - M.Gap : end - words - 2 * M.Gap) - left;
        Put(p, Servers.NameOf(row), size, main, left, upper, room);
        string under = Servers.AddressOf(row);
        double after = Put(p, under, sub, second, left, lower, room);
        foreach (string more in new[] { kind, Servers.PlayersLine(row), Servers.FilesOf(row) })
            if (more.Length > 0 && room - after - 3 * M.Gap > M.S(120)) after += Put(p, more, sub, second, left + (int)after + 3 * M.Gap, lower, room - after - 3 * M.Gap) + 3 * M.Gap;
        if (Servers.IsLast(row) && room - after - 3 * M.Gap > M.S(120))
            Put(p, T(LaunchText.LastPlayed), sub, PhoneKit.Gold, left + (int)after + 3 * M.Gap, lower, room - after - 3 * M.Gap);
        p.Label = Servers.NameOf(row);
        return p;
    }

    /// <summary>The server of the last tap; another one can stand in its row since.</summary>
    int tapped = -1;
    /// <summary>The first tap on a row chooses it, also on the one that is chosen from the start; the second one connects.</summary>
    void Tapped(int row)
    {
        int server = Servers.IdOf(row);
        bool again = tapped == server && row == Servers.Chosen;
        tapped = server;
        if (again) Servers.Connect(); else Servers.Choose(row);
    }

    // ---- the tip of the rates

    const string Tip = "rates";
    /// <summary>The server whose tip is open; its row can change.</summary>
    int tipOf;
    int? tipLeft;
    double endsIn;

    /// <summary>The row of the open tip, -1 when there is none or its server has the rates no more.</summary>
    public int TipRow
    {
        get
        {
            if (PopupName != Tip) return -1;
            for (int i = 0; i < Servers.Count; i++) if (Servers.IdOf(i) == tipOf) return Servers.RatesOf(i) == null ? -1 : i;
            return -1;
        }
    }

    void OpenTip(int server)
    {
        // no tap on a row that a next one would follow with a connect
        tapped = -1;
        tipOf = server;
        OpenPopup(Tip, default, BuildTip);
        Wake();
    }

    /// <summary>A line for each of the rates, the name at the left and the value at the right, and under them until when they count
    /// and how long that is. It stands beside the picture that opened it, inside the screen.</summary>
    void BuildTip()
    {
        int row = TipRow, size = M.Text(44), pitch = PhoneKit.LinePitch(size) + M.S(12), g = M.Gap, apart = M.S(56);
        if (row < 0) return;
        var rows = Servers.RatesRows(row);
        string[] parts = Servers.RatesUntilParts(row);
        string until = string.Concat(parts), leftName = T(LaunchText.RatesEndsIn);
        tipLeft = Servers.RatesLeft(row);
        string left = tipLeft is { } seconds ? RestartWords.Clock(seconds) : "";
        double wide = 0;
        foreach (var (name, value) in rows) wide = Math.Max(wide, Kit.Width(name, size) + apart + Kit.Width(value, size));
        if (until.Length > 0)
        {
            // as wide as its widest digits: it does not change with every second
            double digits = 0;
            for (char c = '0'; c <= '9'; c++) digits = Math.Max(digits, Kit.Width(string.Concat(left.Select(x => char.IsAsciiDigit(x) ? c : x)), size));
            wide = Math.Max(wide, Math.Max(Kit.Width(until, size), Kit.Width(leftName, size) + apart + digits));
        }
        int inner = Math.Min((int)Math.Ceiling(wide) + 2, Inside.W - 4 * g), w = inner + 4 * g, h = rows.Count * pitch + (until.Length > 0 ? 2 * pitch + g : 0) + 4 * g;
        PhoneRect mark = default;
        if (list.List.Find(MarkName + row) is { } at) mark = at.Box.Moved(list.List.View.X, list.List.View.Y - list.List.Scroll.Offset);
        int x = Math.Clamp(mark.X + (mark.W - w) / 2, Inside.X, Math.Max(Inside.X, Inside.Right - w));
        int y = mark.Y - g - h >= Inside.Y ? mark.Y - g - h : mark.Bottom + g;
        PopupPanel(x, Math.Clamp(y, Inside.Y, Math.Max(Inside.Y, Inside.Bottom - h)), w, h);
        int from = x + 2 * g, line = Popup.Box.Y + 2 * g + pitch / 2;
        void Line(string name, string s, string value)
        {
            double room = Kit.Width(value, size);
            Popup.Parts.Add(Kit.Text(name, s, size, PhoneKit.White, from, line, width: inner - room - g));
            Popup.Parts.Add(Kit.Text(name + " value", value, size, PhoneKit.Gold, from + inner, line, PhoneAlign.Right, room + 1));
            line += pitch;
        }
        for (int i = 0; i < rows.Count; i++) Line("rate " + i, rows[i].Name, rows[i].Value);
        if (until.Length == 0) return;
        line += g;
        foreach (var (s, start, value) in ServerBrowser.Placed(parts, s => Kit.Width(s, size)))
            Popup.Parts.Add(Kit.Text(value ? "until value" : "until", s, size, value ? PhoneKit.Gold : PhoneKit.White, from + PhoneKit.Round(start), line, width: inner - start));
        line += pitch;
        Line("left", leftName, left);
    }

    protected override void Tapped(PhoneArea area, double x, double y)
    {
        if (area == Popup && PopupName == Tip) ClosePopup();
    }

    /// <summary>Back with an open tip closes it and does nothing else.</summary>
    public bool CloseTip()
    {
        if (PopupName != Tip) return false;
        ClosePopup();
        return true;
    }

    public override bool Counting => base.Counting || endsIn > 0 || PopupName == Tip && tipLeft != null;

    public override void Advance(double dt)
    {
        base.Advance(dt);
        if (endsIn > 0 && (endsIn -= dt) <= 0) { Followed(); return; }
        if (PopupName != Tip || tipLeft == null) return;
        int row = TipRow;
        if (row < 0) ClosePopup();
        else if (Servers.RatesLeft(row) != tipLeft) Mark(Popup);
    }

    /// <summary>A text in a row, made smaller or cut to its room; how wide it is.</summary>
    double Put(PhonePart p, string s, int size, uint color, int x, int middle, double width, PhoneAlign align = PhoneAlign.Left)
    {
        if (s.Length == 0 || width <= 0) return 0;
        var (lines, z) = Kit.Fit(s, size, width, double.MaxValue, 1);
        p.Texts.Add(new PhoneText(lines[0], z, color, x, middle, align));
        return Kit.Width(lines[0], z);
    }

    /// <summary>The name of a server's picture for the page that draws: this and its hash. With a slash: a name without one is the phone's own art.</summary>
    public const string PictureName = "server picture/";
    const double PictureHeight = 300, LeastPicture = 120;
    /// <summary>So many lines of the server's own words show at once, or all of them: with large letters the picture goes for them, then the lines above scroll with them.</summary>
    const int LeastLines = 3;

    void BuildSide()
    {
        var content = ContentOf(side);
        side.List.Clear();
        side.List.View = side.List.Bar = default;
        side.List.Content = 0;
        int b = M.Button, g = M.Gap;
        var foot = FootOf(side);
        bool any = Servers.Chosen >= 0;
        side.Parts.Add(Kit.Button("connect", foot, T(LaunchText.Connect), Servers.Connect, PhoneLook.Yellow, any ? null : T(LaunchText.Choose), M.S(56)));
        // where servers tell something of themselves the two share a row: their picture and words need the room
        bool wide = Servers.HasInfo;
        int half = (foot.W - g) / 2;
        var single = new PhoneRect(foot.X, foot.Y - g - b, wide ? half : foot.W, b);
        side.Parts.Add(Kit.Button("single", single, T(LaunchText.Single), Servers.PlaySingle, size: M.Big));
        var options = wide ? new PhoneRect(foot.Right - half, single.Y, half, b) : new PhoneRect(foot.X, single.Y - g - b, foot.W, b);
        side.Parts.Add(Kit.Button("options", options, T(LaunchText.Options), Servers.OpenOptions, size: M.Big));
        int y = content.Y + g, x = content.X + g, w = content.W - 2 * g, bottom = options.Y - g;
        void Line(string name, string s, int size, uint color)
        {
            int pitch = PhoneKit.LinePitch(size) + M.S(8);
            if (s.Length == 0) return;
            foreach (var l in Kit.Wrap(new[] { new PhoneRun(s, color) }, size, w))
            {
                if (y + pitch > bottom) return;
                side.Parts.Add(Kit.Line(name, l, size, x, y, pitch));
                y += pitch;
            }
        }
        if (!any) return;
        int row = Servers.Chosen;
        var info = Servers.InfoOf(row);
        if (info != null && (info.Discord.Length > 0 || info.Web.Length > 0))
        {
            var left = new PhoneRect(foot.X, options.Y - g - b, half, b);
            if (info.Discord.Length > 0) side.Parts.Add(Kit.Button("discord", left, T(LaunchText.Discord), Servers.AskDiscord, size: M.Big));
            if (info.Web.Length > 0) side.Parts.Add(Kit.Button("website", left with { X = foot.Right - half }, T(LaunchText.Website), Servers.AskWebsite, size: M.Big));
            bottom = left.Y - g;
        }
        int High(string s, int size) => s.Length == 0 ? 0 : Kit.Wrap(new[] { new PhoneRun(s, 0) }, size, w).Count * (PhoneKit.LinePitch(size) + M.S(8));
        // the note stands at the end, and the words leave it its place
        int note = Servers.Note.Length > 0 ? g + High(Servers.Note, M.Text(40)) : 0;
        int rest = 0, own = 0, least = 0;
        if (info != null)
        {
            rest = bottom - y - note - High(Servers.NameOf(row), M.Text(60)) - High(Servers.PlayersLine(row), M.Text(44)) - 2 * g;
            own = High(info.Text, M.Text(40));
            if (own > 0) rest -= High(T(LaunchText.InfoFrom), M.Text(36));
            least = Math.Min(own, LeastLines * (PhoneKit.LinePitch(M.Text(40)) + M.S(8)));
        }
        if (info is { Picture.Length: > 0, PictureWidth: > 0, PictureHeight: > 0 } && rest - least - g >= M.S(LeastPicture))
        {
            // fitted into the room its words leave, never stretched
            double k = Math.Min((double)w / info.PictureWidth, (double)Math.Clamp(rest - own - g, M.S(LeastPicture), M.S(PictureHeight)) / info.PictureHeight);
            int pw = (int)Math.Round(info.PictureWidth * k), ph = (int)Math.Round(info.PictureHeight * k);
            var at = new PhoneRect(x + (w - pw) / 2, y, pw, ph);
            var picture = new PhonePart { Name = "picture", Kind = PhoneKind.Picture, Box = at };
            picture.Icons.Add(new PhoneIcon(PictureName + info.Picture, at));
            side.Parts.Add(picture);
            y += ph + g;
        }
        if (rest < least)
        {
            y = Words(info.Text, new PhoneRect(x, y, w, bottom - note - y), ("chosen name", Servers.NameOf(row), M.Text(60), PhoneKit.White),
                ("players", Servers.PlayersLine(row), M.Text(44), PhoneKit.Gold), ("info from", own > 0 ? T(LaunchText.InfoFrom) : "", M.Text(36), PhoneKit.Quiet));
            Note();
            return;
        }
        Line("chosen name", Servers.NameOf(row), M.Text(60), PhoneKit.White);
        y += g;
        if (info == null)       // its row says the same: where the server has words of its own they get the room
        {
            Line("game", Servers.KindText(row), M.Text(44), PhoneKit.OnCell);
            Line("chosen address", Servers.AddressOf(row), M.Text(44), PhoneKit.Quiet);
            Line("files", Servers.FilesOf(row), M.Text(44), PhoneKit.Quiet);
            var state = Servers.StateOf(row);
            string ms = Servers.MsText(row), said = Servers.StateText(row);
            Line("state", ms.Length > 0 ? said + "  " + ms : said, M.Text(44), state == ServerState.Up ? PhoneKit.Good : state == ServerState.Down ? PhoneKit.Bad : PhoneKit.Quiet);
        }
        Line("players", Servers.PlayersLine(row), M.Text(44), PhoneKit.Gold);
        if (Servers.HasInfo && (info != null || Servers.InfoMissing(row) != Servers.StateText(row)))      // the state stands above already
        {
            y += g;
            string words = info?.Text ?? Servers.InfoMissing(row);
            if (words.Length > 0 && info != null) Line("info from", T(LaunchText.InfoFrom), M.Text(36), PhoneKit.Quiet);
            if (info == null) Line("info", words, M.Text(40), PhoneKit.Quiet);
            else y = Words(words, new PhoneRect(x, y, w, bottom - note - y));
        }
        Note();

        void Note()
        {
            if (Servers.Note.Length == 0) return;
            y += g;
            Line("note", Servers.Note, M.Text(40), Servers.NoteInforms ? PhoneKit.Quiet : PhoneKit.Bad);
        }
    }

    int wordsOf = -1;

    /// <summary>The server's own words have one size: what does not fit is scrolled, by whole lines. The lines above that scroll with them take whole lines too. Where they end.</summary>
    int Words(string words, PhoneRect room, params (string Name, string Text, int Size, uint Color)[] above)
    {
        int size = M.Text(40), pitch = PhoneKit.LinePitch(size) + M.S(8), fit = room.H / pitch;
        if (words.Length == 0 && above.Length == 0 || fit < 1) return room.Y;
        var l = side.List;
        int count = Fill(room.W);
        if (count > fit)
        {
            int bar = M.S(6);
            count = Fill(room.W - bar - M.Gap);
            l.Bar = new PhoneRect(room.Right - bar, room.Y, bar, fit * pitch);
        }
        l.View = room with { H = Math.Min(fit, count) * pitch };
        (l.Row, l.Content) = (pitch, count * pitch);
        l.Sized();
        // another server's words begin at their top
        int server = Servers.IdOf(Servers.Chosen);
        if (wordsOf != server) l.Scroll.Jump(0);
        wordsOf = server;
        return l.View.Bottom;

        int Fill(int width)
        {
            int n = 0;
            l.Parts.Clear();
            void Add(string name, string s, int z, uint color, int rows)
            {
                if (s.Length == 0) return;
                foreach (var line in Kit.Wrap(new[] { new PhoneRun(s, color) }, z, width))
                {
                    l.Parts.Add(Kit.Line(name, line, z, 0, n * pitch, rows * pitch));
                    n += rows;
                }
            }
            foreach (var (name, s, z, color) in above) Add(name, s, z, color, (PhoneKit.LinePitch(z) + pitch - 1) / pitch);
            Add("info", words, size, PhoneKit.OnCell, 1);
            return n;
        }
    }

    // ---- what is asked

    const string Ask = "ask";
    /// <summary>Where the two texts are written, for the text fields; empty while none are asked for.</summary>
    public PhoneRect NameField { get; private set; }
    public PhoneRect AddressField { get; private set; }
    /// <summary>The fields come, go or stand elsewhere.</summary>
    public Action FieldsChanged;
    /// <summary>The keys go into the field of the name (0) or the address (1).</summary>
    public Action<int> FieldWanted;
    static readonly string[] FieldNames = { "name", "address" };

    void Asked()
    {
        focus = null;
        if (Servers.Question == ServerAsk.None) ClosePopup(); else OpenPopup(Ask, new PhoneRect(0, 0, M.Screen.Width, M.Screen.Height), BuildAsk);
        if (!Servers.HasFields) (NameField, AddressField) = (default, default);
        FieldsChanged?.Invoke();
    }

    /// <summary>A tap beside the popup, or the back gesture, closed it: the question got its no.</summary>
    protected override void BeforeSettle()
    {
        if (Popup.Hidden && Servers.Question != ServerAsk.None) Servers.No();
    }

    protected override void AskClose() => Servers.AskQuit();

    void BuildAsk()
    {
        int g = M.Gap, b = M.Button, w = Math.Min(M.S(1560), Inside.W), size = M.Text(44), pitch = PhoneKit.LinePitch(size);
        bool fields = Servers.HasFields;
        int head = fields ? M.S(96) : 0, inner = w - 2 * g;
        bool hint = fields && Servers.Error.Length == 0;
        string text = !fields ? Servers.QuestionText : hint ? Servers.Hint : Servers.Error;
        var lines = new List<PhoneRun[]>();
        if (text.Length > 0) foreach (string part in text.Split('\n')) lines.AddRange(Kit.Wrap(new[] { new PhoneRun(part, !fields ? PhoneKit.White : hint ? PhoneKit.Quiet : PhoneKit.Bad) }, size, inner - 4 * g));
        // the room for the errors is there from the start: nothing jumps when one comes
        int said = Math.Max(fields ? 2 : 3, lines.Count) * pitch + 2 * g;
        int h = 2 * g + head + (fields ? Servers.Lines * (b + g) : 0) + said + M.Foot;
        var inside = PopupPanel((M.Screen.Width - w) / 2, fields ? TitleBar.Y : TitleBar.Y + (Inside.Bottom - TitleBar.Y - h) / 2, w, h);
        int y = inside.Y;
        if (fields)
        {
            Popup.Parts.Add(Kit.Text("title", Servers.QuestionTitle, M.S(56), PhoneKit.Gold, inside.X + inside.W / 2, y + head / 2, PhoneAlign.Middle, inside.W - 2 * g));
            y += head;
            int label = M.S(360);
            PhoneRect Field(string name, string key)
            {
                Popup.Parts.Add(Kit.Text(name + " label", T(key), M.Big, PhoneKit.OnCell, inside.X + g, y + b / 2, width: label - 2 * g));
                var box = new PhoneRect(inside.X + label, y, inside.W - label, b);
                int n = name == FieldNames[0] ? 0 : 1;
                Popup.Parts.Add(new PhonePart { Name = name, Kind = PhoneKind.Field, Look = PhoneLook.Field, Box = box, Tap = () => FieldWanted?.Invoke(n) });
                y += b + g;
                return box;
            }
            var was = (NameField, AddressField);
            (NameField, AddressField) = (Field(FieldNames[0], LaunchText.Name), Field(FieldNames[1], LaunchText.Address));
            if (was != (NameField, AddressField)) FieldsChanged?.Invoke();
            // the folder of the game files, and the button that chooses one or takes it back
            Popup.Parts.Add(Kit.Text("files label", T(LaunchText.Files), M.Big, PhoneKit.OnCell, inside.X + g, y + b / 2, width: label - 2 * g));
            int set = M.S(300);
            var files = new PhonePart { Name = "files", Kind = PhoneKind.Field, Clicks = true, Look = PhoneLook.Field, Box = new PhoneRect(inside.X + label, y, inside.W - label - set - g, b), Tap = Servers.ChooseFiles };
            Put(files, Servers.FilesText, M.Text(48), PhoneKit.White, files.Box.X + 2 * M.TextMargin, y + b / 2, files.Box.W - 4 * M.TextMargin);
            Popup.Parts.Add(files);
            Popup.Parts.Add(Kit.Button("files set", new PhoneRect(inside.Right - set, y, set, b), Servers.FilesButton, Servers.PressFiles, size: M.Big));
            y += b + g;
            void Line(string name, string key, string text, string button, Action press, bool done)
            {
                Popup.Parts.Add(Kit.Text(name + " label", T(key), M.Big, PhoneKit.OnCell, inside.X + g, y + b / 2, width: label - 2 * g));
                Popup.Parts.Add(Kit.Text(name, text, M.Text(48), PhoneKit.White, files.Box.X + 2 * M.TextMargin, y + b / 2, width: files.Box.W - 4 * M.TextMargin));
                Popup.Parts.Add(Kit.Button(name + " forget", new PhoneRect(inside.Right - set, y, set, b), button, press, why: done ? text : null, size: M.Big));
                y += b + g;
            }
            if (Servers.HasWeb) Line("web", LaunchText.Web, Servers.WebText, T(LaunchText.WebForget), Servers.ForgetWeb, Servers.WebGoes);
            if (Servers.HasPack) Line("pack", LaunchText.Pack, Servers.PackText, Servers.PackButton, Servers.ForgetPack, Servers.PackGoes);
        }
        int top = y + (said - lines.Count * pitch) / 2;
        for (int i = 0; i < lines.Count; i++)
            Popup.Parts.Add(Kit.Text((fields ? "error " : "line ") + i, lines[i][0].Text, size, lines[i][0].Color, inside.X + inside.W / 2, top + i * pitch + pitch / 2, PhoneAlign.Middle));
        bool also = Servers.AlsoText.Length > 0;
        int bw = also ? (inside.W - 2 * g) / 3 : (inside.W - 2 * g) / 5 * 2;
        y = inside.Bottom - M.Foot;
        if (also) Popup.Parts.Add(Kit.Button("also", new PhoneRect(inside.X + bw + g, y, inside.W - 2 * (bw + g), M.Foot), Servers.AlsoText, Servers.Also, size: M.Big, row: "answers"));
        Popup.Parts.Add(Kit.Button("no", new PhoneRect(inside.X, y, bw, M.Foot), Servers.NoText, Servers.No, PhoneLook.Grey, size: M.Big, row: "answers"));
        Popup.Parts.Add(Kit.Button("yes", new PhoneRect(inside.Right - bw, y, bw, M.Foot), Servers.YesText, Servers.Yes, PhoneLook.Yellow, size: M.Big, row: "answers"));
        ShowFocus(Popup);
    }

    // ---- the keys and the pad

    /// <summary>The part the keys stand on, by its name; null until one is used.</summary>
    string focus;
    public string Focus => focus;

    void ShowFocus(PhoneArea a)
    {
        foreach (var p in a.Parts) p.Chosen = p.Name == focus;
        if (a.List != null) foreach (var p in a.List.Parts) p.Chosen = p.Name == focus;
    }

    void Go(string name)
    {
        focus = name;
        foreach (var a in Areas) { ShowFocus(a); Reframe(a); }
    }

    public void Unfocus() { if (focus != null) Go(null); }

    /// <summary>The parts the keys reach, with their places on the screen.</summary>
    IEnumerable<(PhonePart Part, PhoneRect Box)> Reached()
    {
        foreach (var a in Popup.Hidden ? new[] { Bar, list, side } : new[] { Popup })
        {
            foreach (var p in a.Parts) if (p.Tap != null && !p.Off) yield return (p, p.Box);
            if (a.List == null) continue;
            foreach (var p in a.List.Parts) if (p.Tap != null) yield return (p, p.Box.Moved(a.List.View.X, a.List.View.Y - a.List.Scroll.Offset));
        }
    }

    public void Arrow(int dx, int dy)
    {
        Settle();
        // on an open tip there is nothing to go to
        if (CloseTip()) return;
        // the picture of the rates lies in its row: the keys go into the row and out of it again
        string mark = MarkName + Servers.Chosen;
        if (Popup.Hidden && focus == RowName + Servers.Chosen && dx > 0 && list.List.Find(mark) != null) { Go(mark); return; }
        if (Popup.Hidden && focus != null && focus.StartsWith(MarkName, StringComparison.Ordinal))
        {
            if (dx < 0 || focus != mark || list.List.Find(mark) == null) { Go(RowName + Servers.Chosen); return; }
            if (dy != 0) focus = RowName + Servers.Chosen;
        }
        // in the list the keys choose, and leave it at its end
        bool onRow = Popup.Hidden && (focus == null ? Servers.Count > 0 : focus.StartsWith(RowName, StringComparison.Ordinal));
        if (onRow && dy != 0)
        {
            if (focus == null) { Go(RowName + Servers.Chosen); return; }
            if (Servers.Step(dy)) { Settle(); Go(RowName + Servers.Chosen); return; }
        }
        if (focus == null) { Go(!Popup.Hidden ? "no" : Servers.Count > 0 ? RowName + Servers.Chosen : "single"); return; }
        PhoneRect from = default;
        foreach (var (p, box) in Reached()) if (p.Name == focus) from = box;
        string best = null;
        double least = double.MaxValue;
        foreach (var (p, box) in Reached())
        {
            bool server = p.Name.StartsWith(RowName, StringComparison.Ordinal);
            if (p.Name == focus || server && (onRow || p.Name != RowName + Servers.Chosen)) continue;
            if (p.Name.StartsWith(MarkName, StringComparison.Ordinal)) continue;
            double along = dx > 0 ? box.X - from.Right : dx < 0 ? from.X - box.Right : dy > 0 ? box.Y - from.Bottom : from.Y - box.Bottom;
            if (along < 0) continue;
            double beside = dx != 0 ? Apart(from.Y, from.Bottom, box.Y, box.Bottom) : Apart(from.X, from.Right, box.X, box.Right);
            double off = dx != 0 ? Math.Abs(box.Y + box.H / 2.0 - from.Y - from.H / 2.0) : Math.Abs(box.X + box.W / 2.0 - from.X - from.W / 2.0);
            // what stands in the way itself goes before what is only near it
            double far = along + (beside > 0 ? M.Screen.Width + 4 * beside : 0) + off / 1000;
            if (far < least) (least, best) = (far, p.Name);
        }
        if (best == null) return;
        int field = Popup.Hidden ? -1 : Array.IndexOf(FieldNames, best);
        Go(field < 0 ? best : null);
        if (field >= 0) FieldWanted?.Invoke(field);
    }

    static double Apart(int a0, int a1, int b0, int b1) => Math.Max(0, Math.Max(b0 - a1, a0 - b1));

    public void Enter()
    {
        Settle();
        if (CloseTip()) return;
        if (focus == null) { if (!Popup.Hidden) return; Click?.Invoke(); if (Servers.Count > 0) Servers.Connect(); else Servers.PlaySingle(); return; }
        foreach (var (p, _) in Reached())
        {
            if (p.Name != focus) continue;
            Click?.Invoke();
            // the keys chose the row when they came to it: no second press
            if (!focus.StartsWith(RowName, StringComparison.Ordinal)) { p.Tap(); return; }
            Servers.Choose(int.Parse(focus.AsSpan(RowName.Length), System.Globalization.CultureInfo.InvariantCulture));
            Servers.Connect();
            return;
        }
    }
}

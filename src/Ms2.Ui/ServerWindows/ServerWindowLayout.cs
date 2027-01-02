namespace Ms2.Ui.ServerWindows;

/// <summary>The ways a text of a server's window is written.</summary>
public enum ServerInk : byte { Normal, Heading, Small, Title, Button }

public enum ServerPieceKind : byte { Text, Picture, Slot, Bar, Time, Button, Field, Option, Less, More, Value, Track }

public enum ServerSide : byte { Left, Middle, Right }

/// <summary>One thing to draw in a block, at its place in it. It is compared by what it says: a change of the server draws only the
/// blocks anew that look different.</summary>
public sealed record ServerPiece(ServerPieceKind Kind, double X, double Y, double W, double H)
{
    public string Text { get; init; } = "";
    public ServerInk Ink { get; init; }
    public ServerSide Side { get; init; }
    /// <summary>One line, cut where it ends; else the text wraps and has its room.</summary>
    public bool Cut { get; init; }
    public ServerPicture Picture { get; init; }
    public ServerItem Item { get; init; }
    /// <summary>How full a bar is, or where the knob of a number stands: 0 to 1.</summary>
    public double Share { get; init; }
    /// <summary>The seconds of a countdown as the server sent them.</summary>
    public long Seconds { get; init; }
    /// <summary>The part it belongs to where the block has two of them; null: the block's.</summary>
    public string Part { get; init; }
    /// <summary>The button's id, or the place of an option or an item cell.</summary>
    public string Button { get; init; }
    public int Index { get; init; }
    /// <summary>Drawn off: it takes no press now.</summary>
    public bool Off { get; init; }
    /// <summary>The option chosen now, or a choice that is open.</summary>
    public bool Chosen { get; init; }
}

/// <summary>A part of a window, or one row of it: what scrolls as one piece.</summary>
/// <param name="Part">The id of the part, or null.</param>
/// <param name="Row">The id of the row, or "".</param>
/// <param name="Ground">It stands on a ground of its own, as the row of a list does.</param>
/// <param name="Gap">The room to the next block.</param>
public sealed record ServerBlock(string Part, string Row, bool Ground, bool Mark, double Height, double Gap, IReadOnlyList<ServerPiece> Pieces)
{
    /// <summary>Where it begins in the column, and its width. Its pieces' places are from its own edge.</summary>
    public double X { get; init; }
    public double W { get; init; }
    /// <summary>The next block stands right of it, not under it.</summary>
    public bool Beside { get; init; }
    /// <summary>From its top to the next block's.</summary>
    public double Step => Beside ? 0 : Height + Gap;

    /// <summary>Whether what stands after it keeps its place when this block takes the other's.</summary>
    public bool Fills(ServerBlock other) => Height == other.Height && Gap == other.Gap && X == other.X && W == other.W && Beside == other.Beside;

    public bool Looks(ServerBlock other) => Part == other.Part && Row == other.Row && Ground == other.Ground && Mark == other.Mark && Height == other.Height && W == other.W &&
        Pieces.SequenceEqual(other.Pieces);
}

/// <summary>The sizes one surface draws a server's window with.</summary>
public sealed record ServerWindowSizes
{
    /// <summary>Between two parts, between two rows of a part, and between two things in a row.</summary>
    public double Gap { get; init; } = 10;
    public double RowGap { get; init; } = 4;
    public double Space { get; init; } = 8;
    /// <summary>Between a column of a table that ends right and the next, which begins left: nothing else parts their texts.</summary>
    public double Apart { get; init; } = 24;
    /// <summary>From the edge of a row's ground to what stands on it.</summary>
    public double Pad { get; init; } = 7;
    /// <summary>From the column's edge to what stands on no ground, so that its text and those of the rows begin at one place; 0: it uses the whole column.</summary>
    public double Edge { get; init; }
    /// <summary>From an option's side to its text.</summary>
    public double Inset { get; init; } = 7;
    /// <summary>The least width of an option that stands beside others.</summary>
    public double OptionLeast { get; init; }
    public double Line { get; init; } = 3;
    public double Picture { get; init; } = 44;
    public double BigPicture { get; init; } = 88;
    public double Slot { get; init; } = 44;
    public double Bar { get; init; } = 18;
    public double Button { get; init; } = 32;
    public double ButtonLeast { get; init; } = 84;
    public double ButtonMost { get; init; } = 190;
    /// <summary>From a button's side to its text.</summary>
    public double ButtonPad { get; init; } = 14;
    /// <summary>The widths of buttons go by this much, so that few pictures serve all texts.</summary>
    public double ButtonStep { get; init; } = 8;
    /// <summary>The height of a choice's line, of an option and of a number.</summary>
    public double Entry { get; init; } = 30;
    public double Arrow { get; init; } = 26;
    public double Value { get; init; } = 84;
    public double Track { get; init; } = 22;
    /// <summary>The least height of a table's row.</summary>
    public double TableRow { get; init; }
    /// <summary>A table of more columns shows its rows as cards.</summary>
    public int Columns { get; init; } = WindowLimits.Columns;
    /// <summary>Rows stand two by two where each has at least this width; 0: they never do.</summary>
    public double RowLeast { get; init; }
    /// <summary>The widest a text gets that is no row, and what is chosen or counted; 0: as wide as the column.</summary>
    public double Read { get; init; }
}

/// <summary>What a surface knows of its letters.</summary>
public interface IServerWindowInk
{
    /// <summary>The width of a text in one line.</summary>
    double Width(string text, ServerInk ink);
    /// <summary>The height of a text wrapped at <paramref name="width"/>.</summary>
    double Height(string text, ServerInk ink, double width);
}

/// <summary>
/// Places what a description says in one column of a given width (docs/server-windows.md, "How it is laid out"): the same rules for the
/// window on a PC and the page on a phone, which differ in their sizes and letters and draw the pieces their own way.
/// </summary>
public sealed class ServerWindowLayout(ServerWindowSizes sizes, IServerWindowInk ink)
{
    public ServerWindowSizes Sizes => sizes;

    readonly Dictionary<(string, ServerInk, double), double> heights = [];
    readonly Dictionary<(string, ServerInk), double> widths = [];
    readonly List<ServerPiece> pieces = [];
    HeldWindow held;
    IServerWindowNames names;
    Func<string, bool> open;
    double width, now;

    /// <summary>Forgets what was measured: the letters have another size.</summary>
    public void Forget()
    {
        heights.Clear();
        widths.Clear();
    }

    double HeightOf(string text, ServerInk how, double wide)
    {
        if (text.Length == 0) return 0;
        if (heights.TryGetValue((text, how, wide), out double h)) return h;
        if (heights.Count > 2000) heights.Clear();
        return heights[(text, how, wide)] = Math.Ceiling(ink.Height(text, how, Math.Max(1, wide)));
    }

    double WidthOf(string text, ServerInk how)
    {
        if (text.Length == 0) return 0;
        if (widths.TryGetValue((text, how), out double w)) return w;
        if (widths.Count > 2000) widths.Clear();
        return widths[(text, how)] = Math.Ceiling(ink.Width(text, how));
    }

    // the widest digit is another one in each typeface
    double WidestClock(double left)
    {
        string text = Clock(left);
        double most = 0;
        for (char digit = '0'; digit <= '9'; digit++) most = Math.Max(most, WidthOf(string.Concat(text.Select(c => char.IsAsciiDigit(c) ? digit : c)), ServerInk.Title));
        return most;
    }

    /// <summary>The height of a text that stands outside the column: the client's own line, or the server's answer.</summary>
    public double TextHeight(string text, ServerInk how, double wide) => HeightOf(text, how, wide);

    /// <summary>Whether a text of one line shows whole.</summary>
    public bool Fits(string text, ServerInk how, double wide) => WidthOf(text, how) <= wide;
    public bool Fits(ServerPiece p) => !p.Cut || Fits(p.Text, p.Ink, p.W - p.Kind switch
    {
        ServerPieceKind.Button => 2 * Inset,
        ServerPieceKind.Field => sizes.Pad + sizes.Entry,
        _ => 0,
    });
    /// <summary>The least room between a button's side and its text.</summary>
    public const double Inset = 6;

    /// <summary>The blocks of the parts above the tabs and of the shown tab.</summary>
    /// <param name="isOpen">Whether the choice with this id shows its options.</param>
    /// <param name="newer">The client's line in place of the parts it does not draw.</param>
    public List<ServerBlock> Place(HeldWindow window, IServerWindowNames texts, double wide, double at, Func<string, bool> isOpen, string newer)
    {
        (held, names, width, now, open) = (window, texts, wide, at, isOpen);
        var into = new List<ServerBlock>();
        AddAll(into, window.Now.Parts);
        if (window.Now.Tabs.Count > 0) AddAll(into, window.Now.Tabs[window.Tab].Parts);
        if (window.Now.Unknown && !string.IsNullOrEmpty(newer)) Note(into, null, newer);
        return into;
    }

    /// <summary>Places the foot's buttons, or those of a part, side by side in the middle: as wide as the longest text needs.</summary>
    public IReadOnlyList<ServerPiece> Buttons(HeldWindow window, IServerWindowNames texts, string part, IReadOnlyList<ServerButton> buttons, double wide)
    {
        var line = new ServerPiece[buttons.Count];
        if (line.Length == 0) return line;
        double most = (wide - (line.Length - 1) * sizes.Space) / line.Length, each = sizes.ButtonLeast;
        foreach (var b in buttons) each = Math.Max(each, WidthOf(b.Text.Line(texts, WindowLimits.ShortText), ServerInk.Button) + 2 * sizes.ButtonPad);
        each = Stepped(each, most);
        double x = (wide - line.Length * each - (line.Length - 1) * sizes.Space) / 2;
        for (int i = 0; i < line.Length; i++, x += each + sizes.Space) line[i] = ButtonAt(window, texts, part, "", buttons[i], x, 0, each);
        return line;
    }

    double Stepped(double width, double most)
    {
        double up = Math.Ceiling(width / sizes.ButtonStep) * sizes.ButtonStep;
        return up <= most ? up : Math.Floor(most / sizes.ButtonStep) * sizes.ButtonStep;
    }

    ServerPiece ButtonAt(HeldWindow window, IServerWindowNames texts, string part, string row, ServerButton b, double x, double y, double w) =>
        new(ServerPieceKind.Button, x, y, w, sizes.Button)
        {
            Text = b.Text.Line(texts, WindowLimits.ShortText), Ink = ServerInk.Button, Side = ServerSide.Middle, Cut = true, Button = b.Id, Off = !window.Takes(part, row, b),
        };

    ServerBlock Block(string part, string row, double height, double gap, bool ground = false, bool mark = false)
    {
        var all = pieces.ToArray();
        pieces.Clear();
        return new(part, row, ground, mark, height, gap, all) { W = width };
    }

    /// <summary>The width of a row that stands beside another one in a column, or 0 where they have no room for it.</summary>
    double Half(double wide)
    {
        double each = Math.Floor((wide - sizes.RowGap) / 2);
        return sizes.RowLeast > 0 && each >= sizes.RowLeast ? each : 0;
    }

    /// <summary>Whether a window has rows that share a column of this width by two, on any of its tabs.</summary>
    public bool Pairs(HeldWindow window, double wide) => Half(wide) > 0 && window.Now.All.Any(p => p is ServerPart.List || p is ServerPart.Table t && Cards(t));
    bool Cards(ServerPart.Table t) => t.Columns.Count > sizes.Columns;

    /// <summary>Places the rows <paramref name="rows"/> adds: two by two in a column that is wide enough, left to right and then down.</summary>
    void Rows(List<ServerBlock> into, Action rows)
    {
        double whole = width, half = Half(whole);
        int first = into.Count;
        if (half > 0) width = half;
        rows();
        width = whole;
        if (half == 0) return;
        for (int i = first; i + 1 < into.Count; i += 2)
        {
            double high = Math.Max(into[i].Height, into[i + 1].Height);
            into[i] = Stretched(into[i], high) with { Beside = true };
            into[i + 1] = Stretched(into[i + 1], high) with { X = whole - half };
        }
    }

    // the texts stay where the row beside it has its own; the button stands in the middle of the row's height, or at its end under the texts
    static ServerBlock Stretched(ServerBlock b, double high)
    {
        double more = high - b.Height;
        if (more <= 0) return b;
        var all = b.Pieces.ToArray();
        int at = Array.FindIndex(all, p => p.Kind == ServerPieceKind.Button);
        if (at >= 0)
        {
            bool under = all.Length > 1 && all.Where((_, i) => i != at).All(p => p.Y + p.H <= all[at].Y);
            all[at] = all[at] with { Y = all[at].Y + (under ? more : more / 2) };
        }
        return b with { Height = high, Pieces = all };
    }

    void AddAll(List<ServerBlock> into, IReadOnlyList<ServerPart> parts)
    {
        for (int i = 0; i < parts.Count; i++)
            if (parts[i] is ServerPart.Choice first && i + 1 < parts.Count && parts[i + 1] is ServerPart.Choice { Beside: true } second)
            {
                AddPair(into, first, second);
                i++;
            }
            else Add(into, parts[i]);
    }

    void Add(List<ServerBlock> into, ServerPart part)
    {
        double whole = width;
        if (sizes.Read > 0 && part is (ServerPart.Words or ServerPart.Bar or ServerPart.Countdown or ServerPart.Choice or ServerPart.Number)) width = Math.Min(width, sizes.Read);
        AddPart(into, part);
        width = whole;
    }

    void AddPart(List<ServerBlock> into, ServerPart part)
    {
        switch (part)
        {
            case ServerPart.Words w:
                Stack(into, w.Id, "", w.Text, w.Style switch { ServerPart.TextStyle.Heading => ServerInk.Heading, ServerPart.TextStyle.Small => ServerInk.Small, _ => ServerInk.Normal });
                break;
            case ServerPart.Image i: AddImage(into, i); break;
            case ServerPart.Items i: Stack(into, i.Id, "", items: i.Cells); break;
            case ServerPart.Bar b: Stack(into, b.Id, "", b.Text, value: b.Value, of: b.Of); break;
            case ServerPart.Countdown c: Stack(into, c.Id, "", c.Text, seconds: c.Seconds, over: c.Over); break;
            case ServerPart.Buttons b:
                pieces.AddRange(Buttons(held, names, b.Id, b.Each, width));
                into.Add(Block(b.Id, "", sizes.Button, sizes.Gap));
                break;
            case ServerPart.List l:
                Rows(into, () =>
                {
                    foreach (var r in l.Rows)
                        Stack(into, l.Id, r.Id, r.Text, ServerInk.Normal, r.Title, r.Picture, r.Items, r.Value, r.Of, r.Seconds, null, r.Button, true, r.Mark);
                });
                if (l.Rows.Count == 0) Note(into, l.Id, l.Empty?.In(names));
                else Last(into);
                break;
            case ServerPart.Table t: AddTable(into, t); break;
            case ServerPart.Choice c: AddChoice(into, c); break;
            case ServerPart.Number n: AddNumber(into, n); break;
        }
    }

    // the last row of a part has the room of a part after it
    void Last(List<ServerBlock> into) => into[^1] = into[^1] with { Gap = sizes.Gap };

    void Note(List<ServerBlock> into, string part, string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        double room = width - 2 * sizes.Edge, h = HeightOf(text, ServerInk.Small, room);
        pieces.Add(new(ServerPieceKind.Text, sizes.Edge, 0, room, h) { Text = text, Ink = ServerInk.Small, Side = ServerSide.Middle });
        into.Add(Block(part, "", h, sizes.Gap));
    }

    void AddImage(List<ServerBlock> into, ServerPart.Image i)
    {
        double y = sizes.BigPicture;
        pieces.Add(new(ServerPieceKind.Picture, (width - y) / 2, 0, y, y) { Picture = i.Picture });
        if (i.Text?.In(names) is { Length: > 0 } s)
        {
            double room = width - 2 * sizes.Edge, h = HeightOf(s, ServerInk.Normal, room);
            pieces.Add(new(ServerPieceKind.Text, sizes.Edge, y + sizes.Line, room, h) { Text = s, Side = ServerSide.Middle });
            y += sizes.Line + h;
        }
        into.Add(Block(i.Id, "", y, sizes.Gap));
    }

    /// <summary>A row of a list, and every part that is a piece of one: the picture left; title, text, bar, countdown and items under each
    /// other; the button right, or under them where it would leave them less than half of the width.</summary>
    void Stack(List<ServerBlock> into, string part, string row, ServerText text = null, ServerInk how = ServerInk.Normal, ServerText title = null, ServerPicture picture = null,
        IReadOnlyList<ServerItem> items = null, long value = 0, long of = 0, long seconds = -1, ServerText over = null, ServerButton button = null, bool ground = false, bool mark = false)
    {
        double pad = ground ? sizes.Pad : 0, side = ground ? pad : sizes.Edge, left = side, room = width - 2 * side, beside = 0;
        if (picture != null)
        {
            left += sizes.Picture + sizes.Space;
            room -= sizes.Picture + sizes.Space;
        }
        bool under = false;
        if (button != null)
        {
            beside = Stepped(Math.Max(WidthOf(button.Text.Line(names, WindowLimits.ShortText), ServerInk.Button) + 2 * sizes.ButtonPad, sizes.ButtonLeast), sizes.ButtonMost);
            under = room - sizes.Space - beside < width / 2;
            if (under) beside = Stepped(beside, room); else room -= sizes.Space + beside;
        }
        double y = 0;
        double Next() => y == 0 ? 0 : y += sizes.Line;
        void Write(string s, ServerInk ink)
        {
            if (string.IsNullOrEmpty(s)) return;
            double h = HeightOf(s, ink, room);
            pieces.Add(new(ServerPieceKind.Text, left, Next(), room, h) { Text = s, Ink = ink });
            y += h;
        }

        if (title != null) Write(title.In(names), ServerInk.Title);
        bool counts = seconds >= 0 && (held.Left(part, row.Length == 0 ? null : row, seconds, now) > 0 || over == null);
        string words = seconds >= 0 && !counts ? over.In(names) : text?.In(names) ?? "";
        if (counts)
        {
            // a clock beside the text keeps the room of its longest time, so nothing moves while it runs
            double clock = WidestClock(seconds), before = WidthOf(words, how);
            double line = HeightOf("0", ServerInk.Title, room);
            if (row.Length == 0 && words.Length > 0 && !words.Contains('\n') && before + sizes.Space + clock <= room)
            {
                double own = HeightOf(words, how, room);
                double at = Next(), h = Math.Max(line, own);
                pieces.Add(new(ServerPieceKind.Text, left, at + (h - own) / 2, before, own) { Text = words, Ink = how });
                pieces.Add(new(ServerPieceKind.Time, left + before + sizes.Space, at + (h - line) / 2, clock, line) { Ink = ServerInk.Title, Seconds = seconds });
                y += h;
            }
            else
            {
                Write(words, how);
                Bar();
                pieces.Add(new(ServerPieceKind.Time, left, Next(), Math.Min(clock, room), line) { Ink = ServerInk.Title, Seconds = seconds });
                y += line;
            }
        }
        else
        {
            Write(words, how);
            Bar();
        }
        void Bar()
        {
            if (of <= 0) return;
            pieces.Add(new(ServerPieceKind.Bar, left, Next(), room, sizes.Bar)
            {
                Text = $"{Number(value)} / {Number(of)}", Ink = ServerInk.Small, Side = ServerSide.Middle, Cut = true, Share = Math.Clamp((double) value / of, 0, 1),
            });
            y += sizes.Bar;
        }
        if (items is { Count: > 0 })
        {
            int across = Math.Max(1, (int) ((room + sizes.Line) / (sizes.Slot + sizes.Line)));
            double top = Next();
            for (int i = 0; i < items.Count; i++)
                pieces.Add(new(ServerPieceKind.Slot, left + i % across * (sizes.Slot + sizes.Line), top + i / across * (sizes.Slot + sizes.Line), sizes.Slot, sizes.Slot) { Item = items[i], Index = i });
            y += (items.Count + across - 1) / across * (sizes.Slot + sizes.Line) - sizes.Line;
        }
        double high = Math.Max(y, picture != null ? sizes.Picture : 0);
        if (button != null && !under) high = Math.Max(high, sizes.Button);
        double low = pad + (high - y) / 2;
        for (int i = 0; i < pieces.Count; i++) pieces[i] = pieces[i] with { Y = pieces[i].Y + low };
        if (picture != null) pieces.Add(new(ServerPieceKind.Picture, side, pad, sizes.Picture, sizes.Picture) { Picture = picture });
        if (button != null)
        {
            if (under)
            {
                if (high > 0) high += sizes.Space;
                pieces.Add(ButtonAt(held, names, part, row, button, width - side - beside, pad + high, beside));
                high += sizes.Button;
            }
            else pieces.Add(ButtonAt(held, names, part, row, button, width - side - beside, pad + (high - sizes.Button) / 2, beside));
        }
        into.Add(Block(part, row, high + 2 * pad, ground ? sizes.RowGap : sizes.Gap, ground, mark));
    }

    string Number(long value) => names.Number(value) ?? value.ToString();

    void AddTable(List<ServerBlock> into, ServerPart.Table t)
    {
        double line = HeightOf("0", ServerInk.Normal, width), pad = sizes.Pad;
        if (Cards(t)) Rows(into, () =>
        {
            foreach (var r in t.Rows)
            {
                double y = pad, room = width - 2 * pad;
                for (int i = 0; i < r.Cells.Count; i++)
                {
                    string cell = r.Cells[i].Line(names), head = t.Columns[i].Title.Line(names, WindowLimits.ShortText);
                    if (i > 0 && cell.Length == 0) continue;
                    string s = i == 0 || head.Length == 0 ? cell : head + ": " + cell;
                    if (s.Length == 0) continue;
                    var how = i == 0 ? ServerInk.Title : ServerInk.Normal;
                    if (y > pad) y += sizes.Line;
                    double h = HeightOf(s, how, room);
                    pieces.Add(new(ServerPieceKind.Text, pad, y, room, h) { Text = s, Ink = how });
                    y += h;
                }
                into.Add(Block(t.Id, r.Id, y + pad, sizes.RowGap, true, r.Mark));
            }
        });
        else
        {
            double small = HeightOf("0", ServerInk.Small, width), all = t.Columns.Sum(c => c.Wide), across = width - 2 * pad - Enumerable.Range(1, t.Columns.Count - 1).Sum(After);
            double After(int i) => t.Columns[i - 1].Right && !t.Columns[i].Right ? sizes.Apart : sizes.Space;
            void Cells(Func<int, string> of, ServerInk how, double top, double h)
            {
                double x = pad;
                for (int i = 0; i < t.Columns.Count; i++)
                {
                    if (i > 0) x += After(i);
                    double w = across * t.Columns[i].Wide / all;
                    if (of(i) is { Length: > 0 } s) pieces.Add(new(ServerPieceKind.Text, x, top, w, h) { Text = s, Ink = how, Cut = true, Side = t.Columns[i].Right ? ServerSide.Right : ServerSide.Left });
                    x += w;
                }
            }
            Cells(i => t.Columns[i].Title.Line(names, WindowLimits.ShortText), ServerInk.Small, 0, small);
            if (pieces.Count > 0) into.Add(Block(t.Id, "", small, sizes.RowGap));
            double high = Math.Max(sizes.TableRow, line + 2 * Math.Min(pad, 4));
            foreach (var r in t.Rows)
            {
                Cells(i => i < r.Cells.Count ? r.Cells[i].Line(names) : "", ServerInk.Normal, (high - line) / 2, line);
                into.Add(Block(t.Id, r.Id, high, 2, true, r.Mark));
            }
        }
        if (t.Rows.Count == 0) Note(into, t.Id, t.Empty?.In(names));
        else Last(into);
    }

    // the words before a choice or a number stand left of it, or over it where they would have less than half of the width
    double Before(ServerText text, double own, out double x, out double wide)
    {
        string s = text?.In(names) ?? "";
        double edge = sizes.Edge, room = width - edge - sizes.Space - own;
        if (s.Length == 0 || room >= width / 2 - edge || WidthOf(s, ServerInk.Normal) <= room && !s.Contains('\n'))
        {
            (x, wide) = s.Length == 0 ? (0, Math.Max(own, width / 2)) : (width - own, own);
            if (s.Length == 0) return 0;
            double h = HeightOf(s, ServerInk.Normal, room);
            pieces.Add(new(ServerPieceKind.Text, edge, Math.Max(0, (sizes.Entry - h) / 2), room, h) { Text = s });
            return 0;
        }
        (x, wide) = (0, width);
        double high = HeightOf(s, ServerInk.Normal, width - 2 * edge);
        pieces.Add(new(ServerPieceKind.Text, edge, 0, width - 2 * edge, high) { Text = s });
        return high + sizes.Line;
    }

    double Low() => pieces.Count == 0 ? 0 : pieces.Max(p => p.Y + p.H);

    void AddChoice(List<ServerBlock> into, ServerPart.Choice c)
    {
        int chosen = held.ValueOf(c);
        bool shows = open(c.Id);
        double y = Before(c.Text, width / 2 - sizes.Space, out double x, out double wide);
        pieces.Add(new(ServerPieceKind.Field, x, y, wide, sizes.Entry) { Text = c.Options[chosen].Text.Line(names), Cut = true, Chosen = shows });
        into.Add(Block(c.Id, "", Low(), shows ? sizes.RowGap : sizes.Gap));
        if (!shows) return;
        for (int i = 0; i < c.Options.Count; i++)
        {
            string s = c.Options[i].Text.In(names);
            double h = Math.Max(sizes.Entry, HeightOf(s, ServerInk.Normal, wide - 2 * sizes.Inset) + 2 * sizes.Line);
            pieces.Add(new(ServerPieceKind.Option, x, 0, wide, h) { Text = s, Index = i, Chosen = i == chosen });
            // the option's own id keeps a finger's press on the option it began on
            into.Add(Block(c.Id, c.Options[i].Id, h, 2));
        }
        Last(into);
    }

    // how much of the line the two choices of a pair have, and how much of that the second
    const double PairShare = .64, SecondShare = .38;

    /// <summary>Two choices in one line, as a day and its hour: the name of the first stands before both. The options of the open one come
    /// under the line, as many beside each other as have room.</summary>
    void AddPair(List<ServerBlock> into, ServerPart.Choice first, ServerPart.Choice second)
    {
        double whole = width;
        if (sizes.Read > 0) width = Math.Min(width, sizes.Read);
        double y = Before(first.Text, Math.Floor(width * PairShare), out double x, out double wide);
        double Needs(ServerPart.Choice c) => c.Options.Max(o => WidthOf(o.Text.Line(names), ServerInk.Normal)) + sizes.Pad + sizes.Entry;
        double room = wide - sizes.Space, small = Math.Floor(room * SecondShare), least = Math.Max(Needs(second), WidthOf(second.Rest, ServerInk.Normal) + sizes.Pad + sizes.Entry);
        // the second gives what the first lacks, and has what it needs itself before that
        small = Math.Max(Math.Min(small, room - Needs(first)), Math.Min(least, room / 2));
        int chosen = held.ValueOf(first);
        bool rests = HeldWindow.Rests(second, chosen);
        pieces.Add(FieldOf(first, chosen, x, y, room - small));
        pieces.Add(FieldOf(second, held.ValueOf(second), x + wide - small, y, small) with { Index = 1 });
        if (rests) pieces[^1] = pieces[^1] with { Text = second.Rest, Off = true, Chosen = false };
        var shown = open(first.Id) ? first : open(second.Id) && !rests ? second : null;
        into.Add(Block(first.Id, "", Low(), shown != null ? sizes.RowGap : sizes.Gap));
        if (shown != null) AddGrid(into, shown);
        width = whole;
    }

    ServerPiece FieldOf(ServerPart.Choice c, int chosen, double x, double y, double wide) =>
        new(ServerPieceKind.Field, x, y, wide, sizes.Entry) { Text = c.Options[chosen].Text.Line(names), Cut = true, Chosen = open(c.Id), Part = c.Id };

    void AddGrid(List<ServerBlock> into, ServerPart.Choice c)
    {
        const double Between = 2;
        double each = Math.Min(width, Math.Max(sizes.OptionLeast, c.Options.Max(o => WidthOf(o.Text.In(names), ServerInk.Normal)) + 2 * sizes.Inset + 1));
        int across = Math.Max(1, (int) ((width + Between) / (each + Between))), chosen = held.ValueOf(c);
        each = (width - (across - 1) * Between) / across;
        for (int i = 0; i < c.Options.Count; i += across)
        {
            double h = sizes.Entry;
            for (int j = i; j < Math.Min(i + across, c.Options.Count); j++) h = Math.Max(h, HeightOf(c.Options[j].Text.In(names), ServerInk.Normal, each - 2 * sizes.Inset) + 2 * sizes.Line);
            for (int j = i; j < Math.Min(i + across, c.Options.Count); j++)
                pieces.Add(new(ServerPieceKind.Option, (j - i) * (each + Between), 0, each, h) { Text = c.Options[j].Text.In(names), Index = j, Chosen = j == chosen, Side = ServerSide.Middle });
            into.Add(Block(c.Id, c.Options[i].Id, h, Between));
        }
        Last(into);
    }

    /// <summary>A number has a track to slide on when its arrows alone would take long.</summary>
    const int TrackFrom = 10;

    void AddNumber(List<ServerBlock> into, ServerPart.Number n)
    {
        int value = held.ValueOf(n);
        double own = 2 * sizes.Arrow + sizes.Value, y = Before(n.Text, own, out double x, out double wide), side = (sizes.Entry - sizes.Arrow) / 2;
        int most = n.Near(n.Max);
        pieces.Add(new(ServerPieceKind.Less, x, y + side, sizes.Arrow, sizes.Arrow) { Off = value <= n.Min });
        pieces.Add(new(ServerPieceKind.Value, x + sizes.Arrow, y, wide - 2 * sizes.Arrow, sizes.Entry) { Text = Number(value), Side = ServerSide.Middle, Cut = true });
        pieces.Add(new(ServerPieceKind.More, x + wide - sizes.Arrow, y + side, sizes.Arrow, sizes.Arrow) { Off = value >= most });
        double low = Low();
        if ((most - (long) n.Min) / n.Step > TrackFrom)
        {
            pieces.Add(new(ServerPieceKind.Track, 0, low + sizes.Line, width, sizes.Track) { Share = (value - (double) n.Min) / ((double) most - n.Min) });
            low += sizes.Line + sizes.Track;
        }
        into.Add(Block(n.Id, "", low, sizes.Gap));
    }

    /// <summary>The number a place on the track stands for.</summary>
    public static int At(ServerPart.Number n, double share)
    {
        long most = n.Near(n.Max), steps = (most - n.Min) / n.Step;
        return (int) (n.Min + (long) Math.Round(Math.Clamp(share, 0, 1) * steps) * n.Step);
    }

    /// <summary>A time left as the windows write it: hours, minutes and seconds, the hours only where there are some.</summary>
    /// <param name="widest">The same length with the widest digits, to measure it.</param>
    public static string Clock(double left)
    {
        long s = (long) Math.Ceiling(Math.Max(0, left)), h = s / 3600;
        return h > 0 ? $"{h}:{s / 60 % 60:00}:{s % 60:00}" : $"{s / 60}:{s % 60:00}";
    }
}

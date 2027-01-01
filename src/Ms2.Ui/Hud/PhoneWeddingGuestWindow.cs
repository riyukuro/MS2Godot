using Ms2.Avm2.Flash;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// The guests to invite to a wedding laid out for fingers: friends and guild members as cards, each picked by a tap anywhere on it, and the
/// page for a name written by hand. What it shows and reports is <see cref="WeddingGuestView"/>'s, as for the window with a mouse.
/// </summary>
public sealed class PhoneWeddingGuestWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    const double CardLeast = 660, CardHigh = 150;
    public static readonly string[] Pictures = [PhoneWeddingWindow.TitlePicture];

    readonly PhoneArea list;
    int turn = -1, firstRow, lastRow, columns = 1, lines;
    public PhoneArea List => list;
    public WeddingGuestView View { get; } = new();
    public override WindowView Shown => View;
    /// <summary>The field for the name is elsewhere.</summary>
    public Action PlacesChanged = static () => { };

    public PhoneWeddingGuestWindow(PhoneKit kit) : base(kit)
    {
        list = AddArea("guests", Inside.X, Inside.W, true);
        View.Moved = () => Mark(list);
        Take(View);
    }

    public override void Start()
    {
        SetTitle(T(WeddingGuestView.Title), PhoneWeddingWindow.TitlePicture);
        MarkAll();
        PlacesChanged();
    }

    protected override bool LeaveSearch()
    {
        if (View.Line is not { Focused: true } line) return false;
        line.Focus(false);
        return true;
    }

    // ---- the name written by hand

    public int NameSize => M.S(46);
    PhoneRect NameLine => ContentOf(list) is var c ? new PhoneRect(c.X, c.Y + M.Foot + M.Gap, c.W, M.Foot) : default;
    int FindWidth => Math.Max(M.S(360), (int)Math.Ceiling(Kit.Width(T(WeddingGuestView.FindLabel), M.S(46))) + 6 * M.Gap);
    PhoneRect NameBox => NameLine is var b ? b with { W = b.W - FindWidth - M.Gap } : default;
    /// <summary>Where the name is written: high on the page, above the keyboard.</summary>
    public PhoneRect NameTextBox => NameBox is var b ? new PhoneRect(b.X + 2 * M.Gap, b.Y, b.W - 4 * M.Gap, b.H) : default;

    void BuildName()
    {
        bool writes = View.Line is { Focused: true };
        var field = new PhonePart { Name = "name", Kind = PhoneKind.Field, Look = PhoneLook.Field, Box = NameBox, Chosen = writes, Tap = () => View.Line?.Focus(true) };
        if (!writes)
        {       // a text being written is drawn by its field
            var t = NameTextBox;
            if (View.Line?.Text is { Length: > 0 } text)
            {
                string s = Kit.Cut(text, NameSize, t.W);
                field.Texts.Add(new PhoneText(s, NameSize, PhoneKit.White, t.X + Kit.Written(s, NameSize) - Kit.Written("H", NameSize), t.Y + t.H / 2));
            }
            else Kit.Put(field, T(WeddingGuestView.StrangerHead), M.S(40), Hint, t.X, t.Y + t.H / 2, t.W);
        }
        list.Parts.Add(field);
        list.Parts.Add(Kit.Button("find", new PhoneRect(NameBox.Right + M.Gap, NameLine.Y, FindWidth, NameLine.H), T(WeddingGuestView.FindLabel), View.Find, why: View.Waits() ? T(WaitLabel) : null, size: M.S(46)));
    }
    const uint Hint = 0xaaaaaa;

    // ---- the page

    protected override void Build(PhoneArea area)
    {
        int g = M.Gap;
        var c = ContentOf(area);
        var tabs = new PhoneKit.Cell[WeddingGuestView.Tabs];
        for (int i = 0; i < tabs.Length; i++)
        {
            int tab = i;
            tabs[i] = new("tab " + Id(i), View.Labels[i], () => View.PickTab(tab));
        }
        Kit.TabRow(area.Parts, "tabs", new PhoneRect(c.X, c.Y, c.W, M.Foot), tabs, View.Tab, M.S(42));
        bool byName = View.Tab == WeddingGuestView.Stranger;
        if (byName) BuildName();

        // the frame of the name being written reaches into the gap
        int top = byName ? NameLine.Bottom + 2 * g : c.Y + M.Foot + g;
        BuildCards(new PhoneRect(c.X, top, c.W, FootTop - g - top));
        Barred(area);

        var foot = FootOf(area);
        int button = Math.Min(M.S(620), (foot.W - 2 * g) / 3), text = foot.W - 2 * (button + g);
        area.Parts.Add(Kit.Text("count", View.Counter, M.S(42), PhoneKit.White, foot.X + g, foot.Y + foot.H / 2, width: text - 2 * g));
        if (!byName) area.Parts.Add(Tick("all", new PhoneRect(foot.X + text + g, foot.Y, button, foot.H), WeddingGuestView.SelectAll, View.AllOn(), () => View.AllPicked()));
        area.Parts.Add(Kit.Button("add", new PhoneRect(foot.Right - button, foot.Y, button, foot.H), T(WeddingGuestView.AddLabel), () => View.AddAsked(), PhoneLook.Yellow, size: M.S(46)));
    }

    void BuildCards(PhoneRect room)
    {
        var l = list.List;
        int g = M.Gap, count = View.Rows.Count;
        columns = Math.Max(1, (room.W + g) / (M.S(CardLeast) + g));
        lines = (count + columns - 1) / columns;
        int wide = (room.W - (columns - 1) * g) / columns, high = Rows(l, room, Math.Max(M.S(CardHigh), M.Tap), lines);
        l.Scroll.Size(l.Content, l.View.H, l.Row);
        if (turn != View.Turn) { turn = View.Turn; l.Scroll.Jump(0); }
        if (View.TakeRow() is >= 0 and var shown)
        {       // no further than it takes to see the card
            int y = shown / columns * l.Row, at = l.Scroll.Offset;
            if (y < at) l.Scroll.Jump(y);
            else if (y + high > at + l.View.H) l.Scroll.Jump(y + high - l.View.H);
        }
        (firstRow, lastRow) = Near();
        for (int i = firstRow * columns; i < Math.Min(count, (lastRow + 1) * columns); i++)
            BuildCard(l, i, new PhoneRect(i % columns * (wide + g), i / columns * l.Row, wide, high));
    }

    void BuildCard(PhoneList l, int i, PhoneRect box)
    {
        var row = View.Rows[i];
        string name = row.Guest.Name;
        bool on = View.IsPicked(name);
        int g = M.Gap, face = box.H - 2 * M.S(12), tick = M.S(56), x = box.X + 2 * g, middle = box.Y + box.H / 2;
        var p = Card("guest " + Id(i), box, () =>
        {       // the list may have changed under the finger
            for (int n = 0; n < View.Rows.Count; n++) if (View.Rows[n].Guest.Name == name) { View.PickRow(n); return; }
        }, on ? PhoneLook.CardOn : PhoneLook.Card);
        p.Key = name;
        p.Chosen = on;
        p.Icons.Add(new PhoneIcon(on ? PhoneOptionWindow.BoxOn : PhoneOptionWindow.BoxOff, new PhoneRect(x, middle - tick / 2, tick, tick)));
        x += tick + 2 * g;
        bool person = View.Tab != WeddingGuestView.Stranger;
        if (person)
        {
            p.Icons.Add(new PhoneIcon(row.Picture, new PhoneRect(x, box.Y + M.S(12), face, face)) { Cut = true });
            x += face + 2 * g;
        }
        int width = box.Right - 2 * g - x;
        Kit.Put(p, row.Shown, M.S(44), PhoneKit.White, x, person ? middle - M.S(30) : middle, width);
        if (person) Kit.Put(p, row.Extra, M.S(36), Soft, x, middle + M.S(32), width);
        l.Parts.Add(p);
    }

    /// <summary>Only the cards in the view, and as many above and below it, have parts: a guild has many members.</summary>
    (int First, int Last) Near()
    {
        var l = list.List;
        int at = l.Scroll.Offset;
        return (Math.Max(0, (at - l.View.H) / l.Row), Math.Min(lines - 1, (at + 2 * l.View.H) / l.Row));
    }

    /// <summary>The list moved: the next cards are laid out before the last of them comes into the view.</summary>
    protected override void Rolled(PhoneArea area)
    {
        if (area != list || list.Stale || lines == 0) return;
        var l = list.List;
        int at = l.Scroll.Offset, half = l.View.H / 2;
        if ((firstRow == 0 || at - half >= firstRow * l.Row) && (lastRow == lines - 1 || at + l.View.H + half <= (lastRow + 1) * l.Row)) return;
        Mark(list);
    }
}

/// <summary>The page on the stage of the dialogs, with the field for a name.</summary>
public sealed class PhoneWeddingGuestHost : PhoneProgressHost
{
    public readonly PhoneWeddingGuestWindow Window;
    PhoneTextLine name;

    public PhoneWeddingGuestHost(WeddingGuestDialogController c, PhoneWeddingGuestWindow page) : base(c, page, () => { if (c.Native == page.View) c.Native = null; })
    {
        Window = page;
        c.Native = page.View;
    }

    protected override void Built(AsMovieClip e)
    {
        name = WrittenLine(e, "m_input", Window.NameSize, WeddingGuestView.NameChars);
        Window.View.TakeLine(name);
        Window.PlacesChanged = PlaceAgain;
        name.FocusChanged += _ => Window.Mark(Window.List);
        base.Built(e);
    }

    protected override void Placed(double x, double y, double scale)
    {
        if (name != null) PlaceField(name.Field, Window.NameTextBox, Window.NameSize);
    }
}

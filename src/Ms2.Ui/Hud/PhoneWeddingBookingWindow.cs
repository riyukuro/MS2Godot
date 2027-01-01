using Ms2.Ui.Phone;
using Ms2.Ui.Shop;

namespace Ms2.Ui.Hud;

/// <summary>
/// The booking of a wedding hall laid out for fingers: the steps above left, and below them the halls, the hours of a day or the couple;
/// right what goes with it - the film and the gifts of the hall, who can come, the booking in words - with the two buttons between the steps
/// at its foot. What it shows and reports is <see cref="WeddingBookingView"/>'s, as for the window with a mouse.
/// </summary>
public sealed class PhoneWeddingBookingWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    const int Columns = 6;
    public static readonly string[] Pictures = [PhoneWeddingWindow.TitlePicture, PhoneWeddingWindow.NoPicture];

    readonly PhoneArea choice, about;
    public PhoneArea Choice => choice;
    public PhoneArea About => about;
    public WeddingBookingView View { get; } = new();
    public override WindowView Shown => View;

    public PhoneWeddingBookingWindow(PhoneKit kit) : base(kit)
    {
        int wide = (Inside.W - M.Gap) / 2;
        choice = AddArea("choice", Inside.X, wide, true);
        about = AddArea("about", Inside.X + wide + M.Gap, Inside.W - wide - M.Gap, true);
        View.Moved = Changes;
        Take(View);
    }

    public override void Start() { SetTitle(T(WeddingBookingView.Title), PhoneWeddingWindow.TitlePicture); MarkAll(); }

    public override bool Counting => View.Counting || base.Counting;
    public override void Advance(double dt) { base.Advance(dt); View.Run(dt); }

    IReadOnlyList<WeddingHallRow> listed;
    WeddingHallCard told;
    WeddingBookingPage open;
    void Changes()
    {
        if (open != View.Page || !ReferenceEquals(listed, View.Halls))
        {
            if (PopupName != null) ClosePopup();
            choice.List.Scroll.Jump(0);
            about.List.Scroll.Jump(0);
        }
        else if (!ReferenceEquals(told, View.Hall)) about.List.Scroll.Jump(0);
        (open, listed, told) = (View.Page, View.Halls, View.Hall);
        MarkAll();
    }

    protected override void Build(PhoneArea area) { if (area == choice) BuildChoice(); else BuildAbout(); }

    // ---- left

    void BuildChoice()
    {
        var c = ContentOf(choice);
        var steps = new PhoneKit.Cell[View.Tabs.Count];
        for (int i = 0; i < steps.Length; i++)
        {
            int tab = i;
            steps[i] = new("step " + Id(i), View.Tabs[i], () => View.PickTab(tab), i == View.Tab || View.CanOpen(i) ? null : View.Tabs[View.Tab]);
        }
        Kit.TabRow(choice.Parts, "steps", new PhoneRect(c.X, c.Y, c.W, M.Foot), steps, View.Tab, M.S(38));
        var room = new PhoneRect(c.X, c.Y + M.Foot + M.Gap, c.W, FootTop - c.Y - M.Gap);     // no buttons at the foot of this side
        switch (View.Page)
        {
            case WeddingBookingPage.Halls: BuildHalls(room); break;
            case WeddingBookingPage.Day: BuildDay(room); break;
            default: BuildCouple(room); break;
        }
    }

    void BuildHalls(PhoneRect room)
    {
        var l = choice.List;
        int high = Rows(l, room, Math.Max(M.Tap, M.S(124)), View.Halls.Count);
        for (int i = 0; i < View.Halls.Count; i++)
        {
            var hall = View.Halls[i];
            bool on = View.Hall?.Id == hall.Id;
            var p = Card("hall " + Id(hall.Id), new PhoneRect(0, i * l.Row, l.View.W, high), hall.Enabled ? () => View.PickHall(hall.Id) : null, on ? PhoneLook.CardOn : PhoneLook.Card);
            p.Chosen = on;
            Kit.Put(p, PhoneMarkup.Text(hall.Name), M.S(44), hall.Enabled ? PhoneKit.White : PhoneKit.Quiet, 2 * M.Gap, p.Box.Y + high / 2, l.View.W - 4 * M.Gap);
            l.Parts.Add(p);
        }
        Barred(choice);
    }

    /// <summary>The day with a button either side, and its hours: those of the morning above those of the afternoon.</summary>
    void BuildDay(PhoneRect room)
    {
        int g = M.Gap;
        var l = choice.List;
        l.Clear();
        choice.Parts.Add(Kit.Button("earlier", new PhoneRect(room.X, room.Y, M.S(220), M.Foot), "<", () => View.PickDay(-1), why: View.Day.Earlier ? null : T(WeddingBookingView.DayTip), size: M.S(56)));
        choice.Parts.Add(Kit.Text("day", View.Day.Date, M.S(52), PhoneKit.Gold, room.X + room.W / 2, room.Y + M.Foot / 2, PhoneAlign.Middle, room.W - 2 * M.S(220) - 2 * g));
        choice.Parts.Add(Kit.Button("later", new PhoneRect(room.Right - M.S(220), room.Y, M.S(220), M.Foot), ">", () => View.PickDay(1), why: View.Day.Later ? null : T(WeddingBookingView.DayTip), size: M.S(56)));
        l.View = new PhoneRect(room.X, room.Y + M.Foot + g, room.W, room.Bottom - room.Y - M.Foot - g);
        int half = WeddingBookingView.Hours / 2, lines = half / Columns, head = M.S(64);
        int high = Math.Max(M.Tap, (l.View.H - 2 * head - 2 * lines * g) / (2 * lines)), wide = (l.View.W - (Columns - 1) * g) / Columns, y = 0;
        for (int part = 0; part < 2; part++)
        {
            l.Parts.Add(Kit.Text(part == 0 ? "am" : "pm", T(part == 0 ? WeddingBookingView.Morning : WeddingBookingView.Afternoon), M.S(44), Soft, g, y + head / 2, width: l.View.W - 2 * g));
            y += head;
            for (int i = 0; i < half; i++)
            {
                int hour = part * half + i;
                bool on = View.Hour == hour;
                var p = Kit.Button("hour " + Id(hour), new PhoneRect(i % Columns * (wide + g), y + i / Columns * (high + g), wide, high), WeddingBookingView.Clock(hour),
                    () => View.PickHour(hour), on ? PhoneLook.CellOn : PhoneLook.Cell, View.Day.Open(hour) ? null : T(WeddingBookingView.DayTip), M.S(44));
                p.Chosen = on;
                l.Parts.Add(p);
            }
            y += lines * (high + g);
        }
        (l.Content, l.Row, l.Rim) = (y - g, high + g, M.Rim);
        Barred(choice);
    }

    void BuildCouple(PhoneRect room)
    {
        choice.List.Clear();
        if (View.Summary is not { } s) return;
        int g = M.Gap, wide = (room.W - g) / 2, name = M.S(110);
        for (int i = 0; i < 2; i++)
        {
            var card = new PhonePart { Name = i == 0 ? "groom" : "bride", Kind = PhoneKind.Panel, Look = PhoneLook.Card, Box = new PhoneRect(room.X + i * (wide + g), room.Y, wide, room.H) };
            int face = Math.Min(wide - 4 * g, room.H - name - 3 * g), x = card.Box.X + (wide - face) / 2, y = room.Y + (room.H - name - face) / 2;
            card.Icons.Add(new PhoneIcon((i == 0 ? s.GroomPicture : s.BridePicture) is { Length: > 0 } own ? own : PhoneWeddingWindow.NoPicture, new PhoneRect(x, y, face, face)) { Cut = true });
            Kit.Put(card, i == 0 ? s.Groom : s.Bride, M.S(46), PhoneKit.White, card.Box.X + wide / 2, y + face + name / 2, wide - 2 * g, align: PhoneAlign.Middle);
            choice.Parts.Add(card);
        }
        Barred(choice);
    }

    // ---- right

    PhoneRect film;
    public override (PhoneArea Area, PhoneRect Box, string Movie)? Film => View.Page == WeddingBookingPage.Halls && View.Hall is { Film.Length: > 0 } h ? (about, film, h.Film) : null;

    void BuildAbout()
    {
        var c = ContentOf(about);
        about.List.Clear();
        switch (View.Page)
        {
            case WeddingBookingPage.Halls: if (View.Hall != null) BuildHall(View.Hall, c); break;
            case WeddingBookingPage.Day: BuildPublic(c); break;
            default: if (View.Summary != null) BuildSummary(View.Summary, c); break;
        }
        Barred(about);
        bool left = View.Waits(WeddingBookingSpot.Left), right = View.Waits(WeddingBookingSpot.Right);
        Kit.ButtonRow(about.Parts, "foot", FootOf(about),
        [
            new("left", View.Left, View.PickLeft, View.LeftOn ? null : View.Tabs.Count > 0 ? View.Tabs[View.Tab] : "", Look: left ? PhoneLook.Off : PhoneLook.Grey, Key: left ? "late" : null, Again: left),
            new("right", View.Right, View.PickRight, Look: right ? PhoneLook.Off : PhoneLook.Yellow, Key: right ? "late" : null, Again: right),
        ], M.S(46));
    }

    void BuildHall(WeddingHallCard hall, PhoneRect c)
    {
        int g = M.Gap, price = M.S(84), slot = Math.Max(M.S(128), M.Tap);
        about.Parts.Add(Kit.Text("name", PhoneMarkup.Text(hall.Name), M.S(46), PhoneKit.Gold, c.X + g, c.Y + M.S(30), width: c.W * 2 / 3 - g));
        if (hall.Grade >= 1 && hall.Grade <= WeddingBookingView.Grades.Length)
            about.Parts.Add(Kit.Text("class", PhoneMarkup.Text(T(WeddingBookingView.Grades[hall.Grade - 1])), M.S(42), PhoneKit.White, c.Right - g, c.Y + M.S(30), PhoneAlign.Right, c.W / 3 - g));

        // the film stays, the words and the gifts below it move
        int y = c.Y + M.S(72), bottom = FootTop - g - price, room = bottom - y;
        var l = about.List;
        int down = Kit.Paragraph(l.Parts, "words", [new PhoneRun(PhoneMarkup.Text(hall.Text), PhoneKit.White)], M.Text(38), g, 0, c.W - 2 * g) + g;
        if (hall.Gifts.Count > 0)
        {
            down = Kit.Paragraph(l.Parts, "gifts", [new PhoneRun(PhoneMarkup.Text(T(WeddingBookingView.GiftLabel)), Soft)], M.Text(36), g, down, c.W - 2 * g) + g / 2;
            int columns = Math.Max(1, (c.W - g) / (slot + g));
            for (int i = 0; i < hall.Gifts.Count; i++)
                l.Parts.Add(ItemAt("gift " + Id(i), new PhoneRect(g + i % columns * (slot + g), down + i / columns * (slot + g), slot, slot), hall.Gifts[i], about, "gifts"));
            down += (hall.Gifts.Count + columns - 1) / columns * (slot + g);
        }
        // larger letters take a little of the film's height where that shows the gifts whole
        int tall = Math.Min(c.W * 9 / 16, Math.Max(room / 2, room - slot - M.S(220))), left = room - g - down;
        if (left < tall && left >= room / 3) tall = left;
        int wide = tall * 16 / 9;
        film = new PhoneRect(c.X + (c.W - wide) / 2, y, wide, tall);
        about.Parts.Add(new PhonePart { Name = "movie", Kind = PhoneKind.Picture, Look = PhoneLook.Field, Box = film });
        l.View = new PhoneRect(c.X, film.Bottom + g, c.W, bottom - film.Bottom - g);
        (l.Content, l.Row, l.Rim) = (down, slot + g, M.Rim);

        PriceLine(about.Parts, WeddingBookingView.PriceLabel, hall.Price, new PhoneRect(c.X, bottom, c.W, price));
    }

    void PriceLine(List<PhonePart> into, string label, string price, PhoneRect box)
    {
        int g = M.Gap, middle = box.Y + box.H / 2;
        var p = new PhonePart { Name = "price", Kind = PhoneKind.Text, Box = box };
        int from = PhonePrice.Put(Kit, p, price, M.S(48), PhoneKit.Gold, box.Right - g, middle, box.W * 0.5);
        Kit.Put(p, PhoneMarkup.Text(T(label)), M.S(40), Soft, box.X + g, middle, from - box.X - 2 * g);
        into.Add(p);
    }

    /// <summary>Who can come: a card for each answer, and the note the original keeps behind its sign.</summary>
    void BuildPublic(PhoneRect c)
    {
        int g = M.Gap;
        int y = Kit.Paragraph(about.Parts, "heading", [new PhoneRun(PhoneMarkup.Text(T(WeddingBookingView.PublicLabel)), PhoneKit.Gold)], M.Text(46), c.X + g, c.Y, c.W - 2 * g) + g;
        for (int i = 0; i < 2; i++)
        {
            bool open = i == 0, on = View.Public == open;
            var p = Tick(open ? "public" : "private", new PhoneRect(c.X, y, c.W, M.Foot), open ? WeddingBookingView.PublicChoice : WeddingBookingView.PrivateChoice, on, () => View.PickPublic(open),
                look: on ? PhoneLook.CellOn : PhoneLook.Cell);
            p.Chosen = on;
            about.Parts.Add(p);
            y += M.Foot + g;
        }
        Note(WeddingBookingView.DayTip, c, y + g);
    }

    void Note(string key, PhoneRect c, int y)
    {
        var l = about.List;
        l.View = new PhoneRect(c.X, y, c.W, FootTop - M.Gap - y);
        l.Content = Kit.Paragraph(l.Parts, "note", [new PhoneRun(PhoneMarkup.Text(T(key)), Soft)], M.Text(38), M.Gap, 0, l.View.W - 2 * M.Gap);
        (l.Row, l.Rim) = (0, M.Rim);
    }

    void BuildSummary(WeddingSummary s, PhoneRect c)
    {
        int g = M.Gap, price = M.S(84), bottom = FootTop - g - price;
        var l = about.List;
        l.View = new PhoneRect(c.X, c.Y, c.W, bottom - c.Y);
        int y = Line(l, "hall", WeddingBookingView.HallLine, s.Hall, 0);
        y = Line(l, "date", WeddingBookingView.DateLine, s.Date, y);
        y = Line(l, "guests", WeddingBookingView.PublicLine, T(s.Public ? WeddingBookingView.PublicValue : WeddingBookingView.PrivateValue), y) + g;
        y = Kit.Paragraph(l.Parts, "note", [new PhoneRun(PhoneMarkup.Text(T(WeddingBookingView.SummaryTip)), Soft)], M.Text(36), g, y, l.View.W - 2 * g);
        (l.Content, l.Row, l.Rim) = (y, 0, M.Rim);
        PriceLine(about.Parts, WeddingBookingView.PriceLine, s.Price, new PhoneRect(c.X, bottom, c.W, price));
    }

    int Line(PhoneList l, string name, string label, string value, int y)
    {
        int g = M.Gap, wide = l.View.W - 2 * g;
        y = Kit.Paragraph(l.Parts, name + " label", [new PhoneRun(PhoneMarkup.Text(T(label)), Soft)], M.Text(36), g, y, wide);
        return Kit.Paragraph(l.Parts, name, [new PhoneRun(PhoneMarkup.Text(value), PhoneKit.White)], M.Text(44), g, y, wide) + g;
    }
}

/// <summary>The page on the stage of the dialogs.</summary>
public sealed class PhoneWeddingBookingHost : PhoneProgressHost
{
    public PhoneWeddingBookingHost(WeddingHallReservationDialogController c, PhoneWeddingBookingWindow page) : base(c, page, () => { if (c.Native == page.View) c.Native = null; }) =>
        c.Native = page.View;
}

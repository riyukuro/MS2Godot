using Ms2.Net.Extended;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Extended;

/// <summary>
/// The window beside the damage meters of an extended server laid out for fingers: the members, or the choices without a list, left; the
/// breakdown, or the figures that can be columns, right. What it shows and what a tap does is <see cref="DamageCountView"/>'s, as for the
/// window with a mouse.
/// </summary>
public sealed class PhoneDamageCountWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    const double SideWidth = 620, LineHigh = 104, OrderWidth = 560;

    readonly PhoneArea side, main;
    public DamageCountView View { get; } = new();
    public override WindowView Shown => View;
    public PhoneArea Side => side;
    public PhoneArea Main => main;

    public PhoneDamageCountWindow(PhoneKit kit) : base(kit)
    {
        int left = M.S(SideWidth);
        side = AddArea("side", Inside.X, left, true);
        main = AddArea("main", Inside.X + left + M.Gap, Inside.W - left - M.Gap, true);
        View.Moved = Moved;
        Take(View);
    }

    public override void Start() { SetTitle(View.TitleText, null); MarkAll(); }

    int opened = -1;
    void Moved(DamageCountMarks what)
    {
        Mark(main);
        if ((what & DamageCountMarks.Choice) != 0) Mark(side);
        if (opened == View.Opened) return;
        opened = View.Opened;
        main.List.Scroll.Jump(0);
    }

    protected override void Build(PhoneArea area)
    {
        if (area == side) BuildSide();
        else if (area == main) { if (View.OnColumns) BuildColumns(); else BuildBreakdown(); }
    }

    /// <summary>The two pages over the members or the order of the columns, and under them what holds for both.</summary>
    void BuildSide()
    {
        var c = ContentOf(side);
        int g = M.Gap, tap = M.Tap;
        Kit.TabRow(side.Parts, "pages", new PhoneRect(c.X, c.Y, c.W, tap),
            [new("breakdown", T(DamageCountView.BreakdownLabel), () => View.PickPage(false)), new("columns", T(DamageCountView.ColumnsLabel), () => View.PickPage(true))], View.OnColumns ? 1 : 0, M.S(42));
        var foot = FootOf(side);
        side.Parts.Add(Tick("boss", new PhoneRect(c.X, foot.Y - tap - g, c.W, tap), DamageCountView.BossOnlyLabel, View.Side.BossOnly, View.SwitchBossOnly));
        Kit.ButtonRow(side.Parts, "foot", foot, [new("reset", View.Say(DamageCountView.ResetLabel), () => View.ResetAsked())], M.S(46));
        var room = new PhoneRect(c.X, c.Y + tap + g, c.W, foot.Y - tap - 2 * g - (c.Y + tap + g));
        var l = side.List;
        if (View.OnColumns)
        {
            int rows = Rows(l, room, tap, 2);
            for (int i = 0; i < 2; i++)
            {
                var theme = (SnapshotTheme)i;
                l.Parts.Add(Tick("theme " + Id(i), new PhoneRect(0, i * l.Row, l.View.W, rows), i == 0 ? DamageCountView.DarkLabel : DamageCountView.YellowLabel, View.Choices.Theme == theme,
                    () => View.PickTheme(theme), PhoneOptionWindow.DotOn, PhoneOptionWindow.DotOff));
            }
            Barred(side);
            return;
        }
        int high = Rows(l, room, tap, View.Members.Count);
        for (int i = 0; i < View.Members.Count; i++)
        {
            long id = View.Members[i].Id;
            var b = Card("member " + Id(i), new PhoneRect(0, i * l.Row, l.View.W, high), () => View.PickMember(id), id == View.Member ? PhoneLook.CardOn : PhoneLook.Card);
            b.Key = id.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Kit.Put(b, PhoneMarkup.Text(View.Members[i].Name), M.S(42), PhoneKit.White, 2 * g, b.Box.Y + high / 2, l.View.W - 4 * g, cut: true);
            l.Parts.Add(b);
        }
        Barred(side);
    }

    void BuildBreakdown()
    {
        var c = ContentOf(main);
        int g = M.Gap, tap = M.Tap, sum = M.S(84);
        var topics = new PhoneKit.Cell[DamageCountView.Topics.Count];
        for (int i = 0; i < topics.Length; i++)
        {
            var topic = DamageCountView.Topics[i];
            topics[i] = new("topic " + Id(i), View.NameOf(topic), () => View.PickTopic(topic));
        }
        Kit.TabRow(main.Parts, "topics", new PhoneRect(c.X, c.Y, c.W, tap), topics, IndexOf(View.Topic), M.S(42));
        int y = c.Y + tap + g, bottom = FootTop + M.Foot;
        var l = main.List;
        if (View.Lines.Count == 0)
        {
            l.Clear();
            l.Content = 0;
            Barred(main);
            main.Parts.Add(Kit.Text("none", View.NoneText, M.S(46), Soft, c.X + c.W / 2, (y + bottom) / 2, PhoneAlign.Middle, width: c.W - 8 * g));
            return;
        }
        int third = c.W / 3;
        main.Parts.Add(Kit.Text("total", View.TotalText, M.S(50), PhoneKit.Gold, c.X + g, y + sum / 2, width: third - 2 * g));
        main.Parts.Add(Kit.Text("rate", View.PerSecondText, M.S(42), PhoneKit.White, c.X + c.W / 2, y + sum / 2, PhoneAlign.Middle, width: third - 2 * g));
        main.Parts.Add(Kit.Text("time", View.TimeText, M.S(42), PhoneKit.White, c.X + c.W - g, y + sum / 2, PhoneAlign.Right, width: third - 2 * g));
        y += sum;
        int high = Rows(l, new PhoneRect(c.X, y, c.W, bottom - y), M.S(LineHigh), View.Lines.Count);
        for (int i = 0; i < View.Lines.Count; i++) BuildLine(l, View.Lines[i], i, high);
        Barred(main);
    }

    static int IndexOf(MeterTopic topic)
    {
        for (int i = 0; i < DamageCountView.Topics.Count; i++) if (DamageCountView.Topics[i] == topic) return i;
        return 0;
    }

    void BuildLine(PhoneList l, DamageCountLine line, int row, int high)
    {
        int g = M.Gap, y = row * l.Row, middle = y + high / 2, wide = l.View.W, rate = M.S(200), amount = M.S(420), icon = high - g;
        string name = "line " + Id(row);
        var p = Card(name, new PhoneRect(0, y, wide, high), null, line.Head ? PhoneLook.CardHead : PhoneLook.Card);
        l.Parts.Add(p);
        uint ink = line.Head ? PhoneKit.Gold : PhoneKit.White;
        int x = line.Head ? 2 * g : 2 * g + icon + g;
        if (line.Icon.Length > 0) p.Icons.Add(new PhoneIcon(line.Icon, new PhoneRect(2 * g, y + (high - icon) / 2, icon, icon), 0xffffff) { WhenRead = true });
        Kit.Put(p, PhoneMarkup.Text(line.Name), M.S(42), ink, x, middle, wide - rate - amount - 2 * g - x, cut: true);
        Kit.Put(p, line.AmountText, M.S(42), ink, wide - rate - 2 * g, middle, amount - g, align: PhoneAlign.Right);
        Kit.Put(p, line.RateText, M.S(38), line.Head ? PhoneKit.Gold : Soft, wide - 2 * g, middle, rate - g, align: PhoneAlign.Right);
    }

    /// <summary>The figures to tick, and beside them the chosen ones in their order, each with an arrow for either way.</summary>
    void BuildColumns()
    {
        var c = ContentOf(main);
        int g = M.Gap, tap = M.Tap, order = M.S(OrderWidth) + 2 * tap, x = c.X + c.W - order, head = M.S(84), bottom = FootTop + M.Foot, row = M.Foot;
        var figures = View.Figures;
        var l = main.List;
        int high = Rows(l, new PhoneRect(c.X, c.Y, c.W - order - 2 * g, bottom - c.Y), tap, (figures.Count + 1) / 2), wide = (l.View.W - g) / 2;
        for (int i = 0; i < figures.Count; i++)
        {
            var f = figures[i];
            l.Parts.Add(Tick("figure " + Id((int)f), new PhoneRect(i % 2 * (wide + g), i / 2 * l.Row, wide, high), View.NameOf(f), View.IsColumn(f), () => View.Switch(f),
                why: View.CanSwitch(f) ? null : View.MostText));
        }
        Barred(main);
        main.Parts.Add(Kit.Text("most", View.MostText, M.S(42), Soft, x, c.Y + head / 2, width: order));
        var columns = View.Side.Columns;
        // the places of all that can be chosen, the free ones with their number
        for (int i = 0; i < SnapshotMeterChoices.MostColumns; i++)
        {
            bool free = i >= columns.Count;
            var f = free ? default : columns[i];
            int y = c.Y + head + i * (row + g);
            var p = Card("column " + Id(i), new PhoneRect(x, y, order - 2 * (tap + g), row), null);
            Kit.Put(p, free ? Id(i + 1) : View.NameOf(f), M.S(42), free ? PhoneKit.OffInk : PhoneKit.White, x + 2 * g, y + row / 2, p.Box.W - 4 * g);
            main.Parts.Add(p);
            Arrow("up ", "\u25b2", x + order - 2 * tap - g, !free && i > 0, -1);
            Arrow("down ", "\u25bc", x + order - tap, i < columns.Count - 1, 1);

            void Arrow(string name, string sign, int at, bool can, int by)
            {
                var b = Kit.Button(name + Id(i), new PhoneRect(at, y, tap, row), sign, () => { if (can) View.Shift(f, by); }, can ? PhoneLook.Grey : PhoneLook.Off, size: M.S(42));
                if (!free) b.Key = Id((int)f);
                main.Parts.Add(b);
            }
        }
    }
}

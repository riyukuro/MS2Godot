using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// The window of the intimacy's history laid out for fingers: the two tabs, and under them how the intimacy grows or what it has grown by.
/// What it shows is <see cref="WeddingHistoryView"/>'s, as for the window with a mouse.
/// </summary>
public sealed class PhoneWeddingHistoryWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    const double LineHigh = 104;
    public static readonly string[] Pictures = [PhoneWeddingWindow.TitlePicture];

    readonly PhoneArea page;
    public WeddingHistoryView View { get; } = new();
    public override WindowView Shown => View;
    public PhoneArea Page => page;

    public PhoneWeddingHistoryWindow(PhoneKit kit) : base(kit)
    {
        page = AddArea("page", Inside.X, Inside.W, true);
        View.Moved = Changes;
        Take(View);
    }

    public override void Start() { SetTitle(T(WeddingHistoryView.Title), PhoneWeddingWindow.TitlePicture); MarkAll(); }

    IReadOnlyList<string> lines;
    int tab, read;
    bool turned;

    /// <summary>The history stays where it was read while the other page is looked at.</summary>
    void Changes()
    {
        if (tab == 1 && !turned) read = page.List.Scroll.Offset;
        if (lines != View.Lines) (lines, read) = (View.Lines, 0);
        (tab, turned) = (View.Tab, true);
        Mark(page);
    }

    protected override void Build(PhoneArea area)
    {
        var c = ContentOf(area);
        var cells = new PhoneKit.Cell[WeddingHistoryView.Tabs.Length];
        for (int i = 0; i < cells.Length; i++)
        {
            int n = i;
            cells[i] = new("tab " + Id(i), PhoneMarkup.Text(T(WeddingHistoryView.Tabs[i])), () => View.Pick(n));
        }
        Kit.TabRow(area.Parts, "tabs", new PhoneRect(c.X, c.Y, c.W, M.Foot), cells, View.Tab, M.S(42));
        int y = c.Y + M.Foot + M.Gap;
        var room = new PhoneRect(c.X, y, c.W, FootTop + M.Foot - y);
        var l = page.List;
        if (View.Tab == 1) BuildLines(room); else BuildInfo(room);
        if (turned)
        {
            turned = false;
            l.Scroll.Size(l.Content, l.View.H, l.Row);
            l.Scroll.Jump(tab == 1 ? read : 0);
        }
        Barred(area);
    }

    void BuildInfo(PhoneRect room)
    {
        var l = page.List;
        l.Clear();
        l.Rim = M.Rim;
        l.View = room;
        int g = M.Gap, size = M.Text(42), y = Kit.Paragraph(l.Parts, "heading", [new PhoneRun(PhoneMarkup.Text(T(WeddingHistoryView.Heading)), PhoneKit.Gold)], M.Text(48), 2 * g, g, room.W - 4 * g) + g;
        y = Say("first", WeddingHistoryView.First, PhoneKit.White, y);
        y = Say("ways", WeddingHistoryView.Ways, PhoneKit.White, y);
        y = Say("foot", WeddingHistoryView.Foot, Soft, y);
        l.Row = PhoneKit.LinePitch(size);
        l.Content = y;

        int Say(string name, string key, uint color, int top)
        {
            int n = 0;
            foreach (var runs in PhoneMarkup.Paragraphs(T(key), color)) top = Kit.Paragraph(l.Parts, name + " " + Id(n++), runs, size, 2 * g, top, room.W - 4 * g);
            return top + g;
        }
    }

    void BuildLines(PhoneRect room)
    {
        var l = page.List;
        int g = M.Gap, high = Rows(l, room, M.S(LineHigh), View.Lines.Count);
        for (int i = 0; i < View.Lines.Count; i++)
        {
            var p = Card("line " + Id(i), new PhoneRect(0, i * l.Row, l.View.W, high), null);
            var (lines, size) = Kit.Fit(View.Lines[i], M.S(42), l.View.W - 4 * g, high, 2);
            for (int k = 0; k < lines.Length; k++)
                Kit.Put(p, lines[k], size, PhoneKit.White, 2 * g, p.Box.Y + high / 2 + (2 * k - lines.Length + 1) * PhoneKit.LinePitch(size) / 2, l.View.W - 4 * g);
            l.Parts.Add(p);
        }
    }
}

/// <summary>The page on the stage of the dialogs.</summary>
public sealed class PhoneWeddingHistoryHost : PhoneProgressHost
{
    public PhoneWeddingHistoryHost(WeddingAffinityDialogController c, PhoneWeddingHistoryWindow page) : base(c, page, () => { if (c.Native == page.View) c.Native = null; }) => c.Native = page.View;
}

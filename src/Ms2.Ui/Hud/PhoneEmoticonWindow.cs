using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The chat's emoticons laid out for fingers: the tabs in a column and the emoticons of the open one. A tap hands an emoticon to the
/// chat and the panel stays; a held finger, or a tap on one that has run out, tells until when it can be used.</summary>
public sealed class PhoneEmoticonWindow : PhonePickPanel
{
    const double TileWidth = 190, Picture = 150, LeastPicture = 110, TabsWide = 190;

    readonly PhoneArea tabs, grid;
    public PhoneArea Tabs => tabs;
    public PhoneArea Grid => grid;
    public EmoticonView View { get; }
    public override WindowView Shown => View;

    public PhoneEmoticonWindow(PhoneKit kit, EmoticonView view, bool left, int? chat) : base(kit, left, chat)
    {
        View = view;
        int wide = Math.Max(M.S(TabsWide), M.Tap + 2 * M.CellGap);
        tabs = AddArea("tabs", Inside.X, wide, true);
        grid = AddArea("emoticons", Inside.X + wide + M.Gap, Inside.W - wide - M.Gap, true);
        view.Moved = Changes;
        Take(view);
    }

    public override void Start()
    {
        SetTitle(T("$s_chat_emoticon_title"), null);
        MarkAll();
    }

    int shown;
    void Changes(bool all)
    {
        if (View.Tab != shown) grid.List.Scroll.Jump(0);
        shown = View.Tab;
        Mark(tabs);
        Mark(grid);
    }

    protected override void Build(PhoneArea area)
    {
        if (area == tabs) BuildTabs(); else if (area == grid) BuildGrid();
    }

    void BuildTabs()
    {
        var cells = new PhoneKit.Cell[View.Tabs.Count];
        for (int i = 0; i < cells.Length; i++)
        {
            int id = View.Tabs[i].Id;
            cells[i] = new("tab " + Id(id), "", () => View.PickTab(id));
        }
        Kit.Column(tabs, "tabs", tabs.Box.Less(M.CellGap), Math.Max(M.S(170), M.Tap + M.RowGap), cells, View.TabIndex);
        for (int i = 0; i < cells.Length; i++)
        {
            // the pictures are files that come after the page: their place does not wait for them
            var p = tabs.List.Parts[i];
            int size = Math.Min(M.S(104), Math.Min(p.Box.W, p.Box.H) - M.Gap);
            p.Icons.Add(new PhoneIcon(View.Tabs[i].Icon, new PhoneRect(p.Box.X + (p.Box.W - size) / 2, p.Box.Y + (p.Box.H - size) / 2, size, size), PhoneKit.White));
            p.Dot = View.Tabs[i].IsNew;
        }
    }

    void BuildGrid()
    {
        int g = M.Gap;
        var content = grid.Box.Less(g);
        var l = grid.List;
        if (View.Emoticons.Count == 0)
        {
            l.Clear();
            (l.View, l.Content) = (content, 0);
            l.Sized();
            int size = M.S(42), y = content.Y + content.H / 2 - M.Tap;
            foreach (string line in Kit.Fit(PhoneMarkup.Text(T("$s_chat_emoticon_empty_message")), size, content.W, 3 * PhoneKit.LinePitch(size), 3).Lines)
            {
                grid.Parts.Add(Kit.Text("empty " + Id(y), line, size, PhoneKit.Quiet, content.X + content.W / 2, y, PhoneAlign.Middle, content.W));
                y += PhoneKit.LinePitch(size);
            }
            return;
        }
        int columns = Math.Max(3, (content.W + g) / (M.S(TileWidth) + g)), wide = (content.W - (columns - 1) * g) / columns, count = View.Emoticons.Count, rows = (count + columns - 1) / columns;
        int high = Rows(l, content, Math.Max(M.Tap, Math.Min(M.S(Picture), wide - 2 * g) + 2 * g), rows), pic = Math.Min(Math.Max(M.S(LeastPicture), high - 2 * g), wide - 2 * g);
        l.Sized();
        Near(l, rows, row =>
        {
            for (int c = 0, i = row * columns; c < columns && i < count; c++, i++)
            {
                var e = View.Emoticons[i];
                var p = Card("emoticon " + e.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), new PhoneRect(c * (wide + g), row * l.Row, wide, high), () => { if (e.Enabled) View.Pick(e); else About(e); });
                (p.Hold, p.Dot, p.Key) = (() => About(e), e.IsNew, e.Enabled ? "" : "out");
                p.Icons.Add(new PhoneIcon(e.Icon, new PhoneRect(p.Box.X + (wide - pic) / 2, p.Box.Y + (high - pic) / 2, pic, pic), e.Enabled ? PhoneKit.White : 0x5a5a5au));
                l.Parts.Add(p);
            }
        });
        Barred(grid);
    }

    void About(Emoticon e) => ShowText(View.Tip(e.Id), grid, e.Icon);
}

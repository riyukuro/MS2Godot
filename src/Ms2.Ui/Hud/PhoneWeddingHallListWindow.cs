using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// The list of weddings laid out for fingers: the weddings to come on the left, those under way on the right, each with a button to go there.
/// What it shows and reports is <see cref="WeddingHallListView"/>'s, as for the window with a mouse.
/// </summary>
public sealed class PhoneWeddingHallListWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    const double RowHigh = 176, ButtonWidth = 250;
    public static readonly string[] Pictures = [PhoneWeddingWindow.TitlePicture];

    readonly PhoneArea[] lists = new PhoneArea[2];
    public WeddingHallListView View { get; } = new();
    public override WindowView Shown => View;
    /// <summary>The list of the weddings to come (0) and of those under way (1).</summary>
    public PhoneArea List(int list) => lists[list];

    public PhoneWeddingHallListWindow(PhoneKit kit) : base(kit)
    {
        int wide = (Inside.W - M.Gap) / 2;
        lists[0] = AddArea("coming", Inside.X, wide, true);
        lists[1] = AddArea("running", Inside.X + wide + M.Gap, Inside.W - wide - M.Gap, true);
        View.Moved = () => { foreach (var a in lists) Mark(a); };
        Take(View);
    }

    public override void Start() { SetTitle(T(WeddingHallListView.Title), PhoneWeddingWindow.TitlePicture); MarkAll(); }

    protected override void Build(PhoneArea area)
    {
        int list = area == lists[0] ? 0 : 1, g = M.Gap;
        var c = ContentOf(area);
        int y = Kit.Paragraph(area.Parts, "heading", [new PhoneRun(PhoneMarkup.Text(T(WeddingHallListView.Heads[list])), PhoneKit.Gold)], M.Text(46), c.X + g, c.Y, c.W - 2 * g);
        if (list == 0) y = Kit.Paragraph(area.Parts, "how", [new PhoneRun(PhoneMarkup.Text(T(WeddingHallListView.Foot)), Soft)], M.Text(36), c.X + g, y, c.W - 2 * g);
        y += g;
        BuildRows(area, list, new PhoneRect(c.X, y, c.W, FootTop + M.Foot - y));
        Barred(area);
    }

    void BuildRows(PhoneArea area, int list, PhoneRect room)
    {
        var l = area.List;
        var rows = View.Of(list);
        int g = M.Gap, button = Math.Max(M.S(ButtonWidth), M.Tap), high = Rows(l, room, Math.Max(M.S(RowHigh), M.Tap + 2 * g), rows.Count);
        bool waits = View.Waits();
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            string key = row.Sn.ToString(System.Globalization.CultureInfo.InvariantCulture);
            int y = i * l.Row, wide = l.View.W - button - 4 * g;
            var p = Card("wedding " + key, new PhoneRect(0, y, l.View.W, high), null);
            Kit.Put(p, row.Name, M.S(44), PhoneKit.White, 2 * g, y + high / 2 - M.S(34), wide);
            Kit.Put(p, row.Hall, M.S(38), Soft, 2 * g, y + high / 2 + M.S(36), wide);
            l.Parts.Add(p);
            l.Parts.Add(Kit.Button("enter " + key, new PhoneRect(l.View.W - g - button, y + (high - M.Tap) / 2, button, M.Tap), T(WeddingHallListView.EnterLabel), () =>
            {
                var now = View.Of(list);
                for (int n = 0; n < now.Count; n++) if (now[n].Sn == row.Sn) { View.Enter(list, n); return; }
            }, PhoneLook.Yellow, waits ? T(WaitLabel) : null, M.S(40)));
        }
    }
}

/// <summary>The page on the stage of the dialogs.</summary>
public sealed class PhoneWeddingHallListHost : PhoneProgressHost
{
    public PhoneWeddingHallListHost(WeddingHallListDialogController c, PhoneWeddingHallListWindow page) : base(c, page, () => { if (c.Native == page.View) c.Native = null; }) => c.Native = page.View;
}

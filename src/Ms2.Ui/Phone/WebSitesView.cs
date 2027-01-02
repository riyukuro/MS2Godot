using Ms2.Formats.World;
using Ms2.Ui.Hud;

namespace Ms2.Ui.Phone;

/// <summary>
/// The sites the player lets open without a question (<see cref="WebSites"/>): choose one to take it off the list, or take off all.
/// The list is kept for each server, but a server's address is not shown (it could be seen on a stream); a site that is
/// remembered for several is one line here and goes for all of them.
/// </summary>
public sealed class WebSitesView : SmallWindow
{
    public const int Rows = 5;
    const int Gap = 16, NoteHeight = 190, GridHeight = Rows * Cell + (Rows + 1) * Gap;

    readonly WebSites sites;
    string[] list;
    string chosen;
    int page;
    bool asking;
    (string Text, uint Color) note;

    public WebSitesView(WebSites sites) { this.sites = sites; Read(); }

    public static string Heading => OwnWords.Of("Sites that open without a question");
    public static string Empty => OwnWords.Of("No site yet: every address asks first.");
    public static string NoChoice => OwnWords.Of("Choose a site first.");
    public static string Hint => OwnWords.Of("Choose a site to take it off the list.");

    public override int ReferenceWidth => 1700;
    public override int ReferenceHeight => TitleBar + Gap + GridHeight + 2 * Gap + Cell + NoteHeight + Gap + Edge;
    protected override string Title => Heading;
    protected override int CellRows => Rows + 1;
    protected override int Spare => NoteHeight - 130;
    protected override string FirstFocus => list.Length > 0 ? "site 0" : "close";
    public string Note => note.Text ?? "";
    public int Pages => Math.Max(1, (list.Length + Rows - 1) / Rows);

    void Read()
    {
        list = sites.All.Select(s => s.Site).Distinct(StringComparer.Ordinal).ToArray();
        page = Math.Clamp(page, 0, Pages - 1);
        if (!list.Contains(chosen)) chosen = null;
    }

    protected override void Build()
    {
        int cell = CellHeight, gap = M.Gap;
        var grid = Grid(Rows, cell);
        Parts.Add(new PhonePart { Name = "list", Kind = PhoneKind.Panel, Look = PhoneLook.Panel, Box = grid });
        if (list.Length == 0)
            Parts.Add(Kit.Text("empty", Empty, M.Text(NoteSize), PhoneKit.Quiet, grid.X + grid.W / 2, grid.Y + grid.H / 2, PhoneAlign.Middle, grid.W - 2 * M.TextMargin));
        for (int i = 0; i < Rows && page * Rows + i < list.Length; i++)
            Parts.Add(Site("site " + i, list[page * Rows + i], new PhoneRect(grid.X + gap, grid.Y + gap + i * (cell + gap), grid.W - 2 * gap, cell)));
        var buttons = Below(grid, cell);
        int size = M.Text(LabelSize);
        if (asking)
            Kit.ButtonRow(Parts, "buttons", buttons, new PhoneKit.Cell[]
            {
                new("yes", OwnWords.Of("Forget all"), () => { asking = false; sites.Clear(); Read(); Say(OwnWords.Of("Removed.")); }, Look: PhoneLook.Yellow),
                new("no", OwnWords.Of("Cancel"), () => { asking = false; Say(""); }),
            }, size);
        else
        {
            string none = list.Length == 0 ? Empty : null;
            var cells = new List<PhoneKit.Cell>
            {
                new("remove", OwnWords.Of("Remove"), Remove, none ?? (chosen == null ? NoChoice : null), Look: PhoneLook.Yellow),
                new("all", OwnWords.Of("Forget all"), () => { asking = true; Say(""); }, none),
            };
            if (Pages > 1) cells.Add(new("next", OwnWords.Of("Next") + $" ({page + 1}/{Pages})", () => { page = (page + 1) % Pages; chosen = null; Say(""); }));
            Kit.ButtonRow(Parts, "buttons", buttons, cells, size);
        }
        var (text, color) = asking ? (OwnWords.Of("Every address asks first again. Forget all sites?"), PhoneKit.White)
            : Note.Length > 0 ? note : chosen != null ? (chosen, PhoneKit.White) : (list.Length > 0 ? Hint : "", PhoneKit.Quiet);
        if (text.Length == 0) return;
        var foot = new PhonePart { Name = "note", Kind = PhoneKind.Text, Look = PhoneLook.None, Box = Rest(buttons) };
        Parts.Add(Kit.Face(foot, text, M.Text(NoteSize), color));
    }

    PhonePart Site(string name, string site, PhoneRect box)
    {
        bool on = site == chosen;
        var part = new PhonePart
        {
            Name = name, Kind = PhoneKind.Slot, Look = on ? PhoneLook.CellOn : PhoneLook.Cell, Box = box, Row = "sites", Label = site,
            Tap = () => { if (asking) return; chosen = site; Say(""); },
        };
        int size = M.Text(LabelSize), room = box.W - 4 * M.TextMargin;
        var text = Kit.Text("", Short(site, size, room), size, on ? PhoneKit.Ink : PhoneKit.OnCell, box.X + 2 * M.TextMargin, box.Y + box.H / 2, width: room);
        part.Texts.AddRange(text.Texts);
        part.LabelSize = text.LabelSize;
        return part;
    }

    /// <summary>A name too long for its row keeps its end, which says whose site it is; the whole name stands below once it is chosen.</summary>
    string Short(string site, int size, int room)
    {
        if (Kit.Width(site, size) <= room) return site;
        int from = 1;
        while (from < site.Length - 1 && Kit.Width("..." + site[from..], size) > room) from++;
        return "..." + site[from..];
    }

    void Say(string text, uint color = PhoneKit.Good) { note = (text, color); Mark(); }
    protected override void Refused(string why) => Say(why, PhoneKit.Gold);

    void Remove()
    {
        if (chosen == null) return;
        foreach (var (server, site) in sites.All) if (site == chosen) sites.Remove(server, site);
        Read();
        Say(OwnWords.Of("Removed."));
    }

    public override void Back()
    {
        if (!asking) { Close(); return; }
        asking = false;
        Say("");
    }
}

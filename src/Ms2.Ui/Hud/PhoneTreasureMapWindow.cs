using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The appraise of a treasure map laid out for fingers: the maps left, the board with the picked one and the button below it right.
/// What it shows and what a tap does is <see cref="ItemTreasureMapView"/>'s, as for the window with a mouse.</summary>
public sealed class PhoneTreasureMapWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    const double Slot = 150, Shown0 = 220;

    readonly PhoneArea maps, board;
    public PhoneArea Maps => maps;
    public PhoneArea Board => board;
    public ItemTreasureMapView View { get; } = new();
    public override WindowView Shown => View;

    public PhoneTreasureMapWindow(PhoneKit kit) : base(kit)
    {
        int half = (Inside.W - M.Gap) / 2;
        maps = AddArea("maps", Inside.X, half, true);
        board = AddArea("board", Inside.X + half + M.Gap, Inside.W - half - M.Gap, true);
        View.Moved = MarkAll;
        Take(View);
    }

    public override void Start() { ComesByItself(); SetTitle(PhoneMarkup.Text(View.Heading), null); MarkAll(); }

    protected override void Build(PhoneArea area) { if (area == maps) BuildMaps(); else if (area == board) BuildBoard(); }

    void BuildMaps()
    {
        int g = M.Gap, slot = Math.Max(M.S(Slot), M.Tap);
        var view = maps.Box.Less(g);
        int columns = Math.Max(1, (view.W + g) / (slot + g)), count = View.Items.Count;
        // the slots fill the width
        slot = (view.W - (columns - 1) * g) / columns;
        Rows(maps.List, view, slot, (count + columns - 1) / columns);
        for (int i = 0; i < count; i++)
        {
            int n = i;
            var item = View.Items[i];
            var p = Kit.SlotAt("map " + Id(i), 0, new PhoneRect(i % columns * (slot + g), i / columns * maps.List.Row, slot, slot), () => View.Pick(n), Id(i / columns));
            (p.Shows, p.Chosen, p.Key, p.Hold) = (item, i == View.Picked, i == View.Picked ? "on" : "", () => ShowItem(item, maps));
            maps.List.Parts.Add(p);
        }
        Barred(maps);
    }

    void BuildBoard()
    {
        SetTitle(PhoneMarkup.Text(View.Heading), null);
        int g = M.Gap, slot = Math.Max(M.S(Shown0), M.Tap), name = M.S(46), size = M.S(40);
        var content = ContentOf(board);
        int y = content.Y + g;
        var box = new PhoneRect(content.X + (content.W - slot) / 2, y, slot, slot);
        if (View.Shown is { } item) board.Parts.Add(ItemAt("shown", box, item, board)); else board.Parts.Add(Kit.SlotAt("shown", 0, box, null));
        y = box.Bottom + g;
        int middle = content.X + content.W / 2;
        board.Parts.Add(Kit.Text("name", PhoneMarkup.Text(View.Title), name, PhoneKit.Gold, middle, y + PhoneKit.LinePitch(name) / 2, PhoneAlign.Middle, content.W - 2 * g));
        y += PhoneKit.LinePitch(name);
        board.Parts.Add(Kit.Text("price", PhoneMarkup.Text(View.Price), size, PhoneKit.White, middle, y + PhoneKit.LinePitch(size) / 2, PhoneAlign.Middle, content.W - 2 * g));
        y += PhoneKit.LinePitch(size) + g;
        Sheet.Clear();
        Sheet.Lines.AddRange(PhoneMarkup.Plain(View.Note, PhoneKit.White, PhoneLineKind.Main));
        board.List.Clear();
        SheetLines(board, Sheet, content with { Y = y, H = content.Bottom - y });
        string why = View.Ready ? null : View.Waits ? T(WaitLabel) : "";
        board.Parts.Add(Kit.Button("submit", FootOf(board), PhoneMarkup.Text(View.Label), View.Press, PhoneLook.Yellow, why, M.Big));
    }
}

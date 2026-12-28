using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>What the pet uses by itself laid out for fingers: a card for each of the two items with the health it is used below, and beside
/// them what the pet and the player carry, of which a tap puts one into the chosen card.</summary>
public sealed class PhonePetUseWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    const double ItemLeast = 560;

    readonly PhoneArea rows, items;
    public PhoneArea Cards => rows;
    public PhoneArea Items => items;
    public PetUseView View { get; }
    public override WindowView Shown => View;
    /// <summary>The card the next item goes into.</summary>
    public int Row { get; private set; }
    bool chose;     // by a tap; until then it is the free one

    public PhonePetUseWindow(PhoneKit kit, PetUseView view) : base(kit)
    {
        View = view;
        int wide = (Inside.W - M.Gap) * 9 / 20;
        rows = AddArea("rows", Inside.X, wide, true);
        items = AddArea("items", Inside.X + wide + M.Gap, Inside.W - wide - M.Gap, true);
        view.Moved = () => { if (!chose) Row = Free() ?? 0; Mark(rows); Mark(items); };
        Take(view);
    }

    public override void Start()
    {
        SetTitle(T(PetUseView.TitleLabel), null);
        MarkAll();
    }

    void Choose(int row)
    {
        chose = true;
        if (Row == row) return;
        Row = row;
        Mark(rows);
    }

    protected override void Build(PhoneArea area)
    {
        if (area == rows) BuildRows(); else if (area == items) BuildItems();
    }

    void BuildRows()
    {
        int g = M.Gap, slot = M.Foot;
        var content = ContentOf(rows);
        var l = rows.List;
        int high = Rows(l, content, slot + M.Tap + 4 * g, PetUseView.Rows);
        for (int i = 0; i < PetUseView.Rows; i++)
        {
            int row = i, y = i * l.Row, line = y + g;
            var item = View.Item(i);
            string key = Id(i);
            var p = Card("row " + key, new PhoneRect(0, y, content.W, high), () => Choose(row));
            p.Chosen = Row == i;
            int left = 2 * g + slot, take = item != null ? 5 * M.Tap / 2 : 0;
            Kit.Put(p, item != null ? View.NameOf(item) : View.Caption, M.S(40), item != null && View.Enabled(i) ? PhoneKit.White : Soft, left + g, line + slot / 2, content.W - left - take - 3 * g, cut: true);
            l.Parts.Add(p);
            if (item != null)
            {
                l.Parts.Add(ItemAt("item " + key, new PhoneRect(g, line, slot, slot), item, rows));
                l.Parts.Add(Kit.Button("take " + key, new PhoneRect(content.W - g - take, line + (slot - M.Tap) / 2, take, M.Tap), T(PetUseView.TakeLabel), () => View.Take(row), size: M.S(36)));
            }
            int foot = y + high - g - M.Tap;
            bool can = View.Enabled(i);
            l.Parts.Add(Quick(Kit.Button("less " + key, new PhoneRect(g, foot, M.Tap, M.Tap), "-", () => View.Pick(row, View.Picked(row) + 1), why: can && View.Picked(i) < PetUseView.Whens - 1 ? null : "", size: M.S(60))));
            l.Parts.Add(Quick(Kit.Button("more " + key, new PhoneRect(content.W - g - M.Tap, foot, M.Tap, M.Tap), "+", () => View.Pick(row, View.Picked(row) - 1), why: can && View.Picked(i) > 0 ? null : "", size: M.S(60))));
            l.Parts.Add(Kit.Text("when " + key, View.WhenLabels.ElementAtOrDefault(View.Picked(i)) ?? "", M.S(38), can ? PhoneKit.Gold : Soft, content.W / 2, foot + M.Tap / 2, PhoneAlign.Middle, content.W - 2 * M.Tap - 4 * g));
        }
        Barred(rows);
        Kit.ButtonRow(rows.Parts, "foot", FootOf(rows), [new("cancel", T(LootOptionView.CancelLabel), CloseAsked), new("accept", T(LootOptionView.OkLabel), View.Ok, Look: PhoneLook.Yellow)], M.S(46));
    }

    void BuildItems()
    {
        int g = M.Gap;
        var content = ContentOf(items);
        var l = items.List;
        var all = View.Usable();
        int columns = Math.Max(1, (content.W + g) / (M.S(ItemLeast) + g)), wide = (content.W - (columns - 1) * g) / columns, slot = M.Foot, high = Rows(l, content, slot + 2 * g, (all.Count + columns - 1) / columns);
        if (all.Count == 0) items.Parts.Add(Kit.Text("none", T(PetUseView.NoneLabel), M.S(40), Soft, content.X + content.W / 2, content.Y + content.H / 2, PhoneAlign.Middle, content.W));
        for (int i = 0; i < all.Count; i++)
        {
            var item = all[i];
            int x = i % columns * (wide + g), y = i / columns * l.Row;
            string key = Id(item.Item.ItemId);
            bool used = false;
            for (int r = 0; r < PetUseView.Rows; r++) used |= View.Enabled(r) && View.Item(r)?.Item.ItemId == item.Item.ItemId;
            var p = Card("put " + key, new PhoneRect(x, y, wide, high), () => PutIn(item.Item.ItemId));
            p.Chosen = used;
            Kit.Put(p, View.NameOf(item), M.S(38), PhoneKit.White, x + 3 * g + slot, y + high / 2, wide - slot - 4 * g, cut: true);
            l.Parts.Add(p);
            l.Parts.Add(ItemAt("about " + key, new PhoneRect(x + g, y + (high - slot) / 2, slot, slot), item, items));
        }
        Barred(items);
    }

    /// <summary>After one went in, the next goes into the card that is free. One that was refused leaves the card chosen.</summary>
    void PutIn(int id)
    {
        View.Put(Row, id);
        if (View.Item(Row)?.Item.ItemId == id && Free() is { } next) Choose(next);
    }

    /// <summary>The card the original fills next (FUN_140f4fc40): the first without an item, else the first whose item is gone.</summary>
    int? Free()
    {
        for (int i = 0; i < PetUseView.Rows; i++) if (View.Item(i) == null) return i;
        for (int i = 0; i < PetUseView.Rows; i++) if (!View.Enabled(i)) return i;
        return null;
    }
}

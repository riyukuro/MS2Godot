using Ms2.Ui.Items;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The items for the world chat laid out for fingers: cards with their names. A tap chooses one or lets it go, a held finger tells
/// about it.</summary>
public sealed class PhoneSuperChatWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    const double LeastWidth = 900, Slot = 130;

    readonly PhoneArea list;
    public PhoneArea List => list;
    public SuperChatView View { get; }
    public override WindowView Shown => View;

    public PhoneSuperChatWindow(PhoneKit kit, SuperChatView view) : base(kit)
    {
        View = view;
        list = AddArea("items", Inside.X, Inside.W, true);
        view.Moved = () => Mark(list);
        Take(view);
    }

    public override void Start()
    {
        SetTitle(T("$s_selectsuperworldchat_title"), null);
        MarkAll();
    }

    protected override void Build(PhoneArea area)
    {
        if (area != list) return;
        int g = M.Gap, size = M.S(38), line = PhoneKit.LinePitch(size), slot = Math.Max(M.S(Slot), M.Tap);
        var content = ContentOf(list);
        var l = list.List;
        var note = Kit.Fit(PhoneMarkup.Text(T("$s_selectsuperworldchat_use_coupon")).Replace('\n', ' '), size, content.W - 2 * g, 2 * line + M.S(8), 2).Lines;
        int noteHigh = note.Length * line + g;
        var view = content with { H = content.H - noteHigh };
        int columns = Math.Max(1, (view.W + g) / (M.S(LeastWidth) + g)), wide = (view.W - (columns - 1) * g) / columns, count = View.Items.Count, high = Rows(l, view, slot + 2 * g, (count + columns - 1) / columns);
        for (int i = 0; i < count; i++)
        {
            int n = i;
            var item = View.Items[i];
            var p = Card("card " + Id(i), new PhoneRect(i % columns * (wide + g), i / columns * l.Row, wide, high), () => View.Choose(n), i == View.Chosen ? PhoneLook.CardOn : PhoneLook.Card);
            (p.Hold, p.Key) = (() => ShowItem(item, list), i == View.Chosen ? "on" : "");
            int x = p.Box.X + 2 * g + slot;
            Kit.Put(p, item.Item is { } it ? PhoneMarkup.Text(ItemTooltip.FormatName(View.Model.Tables, it)) : "", M.S(42), PhoneKit.White, x, p.Box.Y + high / 2, wide - 3 * g - slot, cut: true);
            l.Parts.Add(p);
            l.Parts.Add(ItemAt("item " + Id(i), new PhoneRect(p.Box.X + g, p.Box.Y + (high - slot) / 2, slot, slot), item, list));
        }
        Barred(list);
        for (int i = 0; i < note.Length; i++) list.Parts.Add(Kit.Text("note " + Id(i), note[i], size, PhoneKit.Quiet, content.X + content.W / 2, content.Bottom - noteHigh + g + i * line + line / 2, PhoneAlign.Middle, content.W));
        Kit.ButtonRow(list.Parts, "foot", FootOf(list), [new("accept", T("$s_selectsuperworldchat_select_button"), View.Accept, Look: PhoneLook.Yellow)], M.S(46));
    }
}

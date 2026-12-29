using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// The premium club laid out for fingers: what the club gives and the button that buys it left, the day's items right, each with its button
/// at the thumb. What it shows and what a tap does is <see cref="VipView"/>'s, as for the window with a mouse.
/// </summary>
public sealed class PhoneVipWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    const double AboutPart = 0.5, CardHigh = 200, ButtonWidth = 300;
    public static readonly string[] Pictures = [];

    readonly PhoneArea about, items;
    public PhoneArea About => about;
    public PhoneArea Items => items;
    public VipView View { get; } = new();
    public override WindowView Shown => View;

    public PhoneVipWindow(PhoneKit kit) : base(kit)
    {
        int left = (int)((Inside.W - M.Gap) * AboutPart);
        about = AddArea("club", Inside.X, left, true);
        items = AddArea("items", Inside.X + left + M.Gap, Inside.W - left - M.Gap, true);
        View.Moved = () => { Mark(about); Mark(items); };
        Take(View);
    }

    public override void Start() { SetTitle(T("$s_vip_dialog_title"), null); MarkAll(); }

    protected override void Build(PhoneArea area)
    {
        if (area == about) BuildAbout(); else if (area == items) BuildItems();
    }

    void BuildAbout()
    {
        var content = ContentOf(about);
        int g = M.Gap, icon = Math.Max(M.S(130), M.Tap), x = content.X + g;
        var head = new PhonePart { Name = "time", Kind = PhoneKind.Panel, Look = PhoneLook.Card, Box = new PhoneRect(content.X, content.Y, content.W, icon + 2 * g) };
        about.Parts.Add(head);
        if (View.EffectIcon.Length > 0)
        {
            var effect = Card("effect", new PhoneRect(x, content.Y + g, icon, icon), () => ShowText(View.EffectTip(), about, View.EffectIcon), PhoneLook.Slot);
            effect.Icons.Add(new PhoneIcon(View.EffectIcon, effect.Box.Less(M.S(10))));
            about.Parts.Add(effect);
            x = effect.Box.Right + 2 * g;
        }
        int room = head.Box.Right - 2 * g - x;
        Kit.Put(head, PhoneMarkup.Text(T("$s_vip_dialog_title_desc")), M.S(42), PhoneKit.White, x, head.Box.Y + head.Box.H * 3 / 10, room);
        Kit.Put(head, PhoneMarkup.Text(View.Remains), M.S(46), PhoneKit.Gold, x, head.Box.Y + head.Box.H * 7 / 10, room);
        about.Parts.Add(Kit.Button("buy", FootOf(about), T("$s_vip_dialog_buy_button"), View.Buy, PhoneLook.Yellow, size: M.Big));

        Sheet.Clear();
        Sheet.Lines.AddRange(PhoneMarkup.Plain(T("$s_vip_dialog_benefit_desc"), PhoneKit.White, PhoneLineKind.Main));
        about.List.Clear();
        int top = head.Box.Bottom + g;
        SheetLines(about, Sheet, new PhoneRect(content.X, top, content.W, FootTop - g - top));
    }

    void BuildItems()
    {
        var content = ContentOf(items);
        var l = items.List;
        int g = M.Gap, slot = Math.Max(M.S(150), M.Tap), button = Math.Max(M.S(ButtonWidth), M.Tap);
        int high = Rows(l, new PhoneRect(content.X, content.Y, content.W, FootTop - g - content.Y), Math.Max(M.S(CardHigh), slot + 2 * g), View.Rows.Count);
        for (int i = 0; i < View.Rows.Count; i++)
        {
            int n = i;
            var r = View.Rows[i];
            int y = i * l.Row, x = 2 * g + slot, room = l.View.W - button - 2 * g - x;
            void Tell() => ShowItem(r.Item, items, View.ItemTip(r.Id));
            var p = Card("card " + Id(r.Id), new PhoneRect(0, y, l.View.W, high), Tell, View.CanTake(i) ? PhoneLook.CardOn : PhoneLook.Card);
            var (lines, size) = Kit.Fit(PhoneMarkup.Text(r.Name), M.S(42), room, high - 2 * g, 2);
            for (int k = 0; k < lines.Length; k++) Kit.Put(p, lines[k], size, PhoneKit.White, x, y + high / 2 + (2 * k - lines.Length + 1) * PhoneKit.LinePitch(size) / 2, room, cut: true);
            l.Parts.Add(p);
            var at = Kit.SlotAt("item " + Id(r.Id), 0, new PhoneRect(g, y + (high - slot) / 2, slot, slot), Tell);
            at.Shows = r.Item;
            l.Parts.Add(at);
            string why = View.CanTake(i) ? null : r.Free ? T(WaitLabel) : PhoneMarkup.Text(View.Remains);
            l.Parts.Add(Kit.Button("take " + Id(r.Id), new PhoneRect(l.View.W - g - button, y + (high - M.Tap) / 2, button, M.Tap), T("$s_vip_dialog_benefit_item_get_button"),
                () => { if (n < View.Rows.Count && View.Rows[n].Id == r.Id) View.Take(n); }, PhoneLook.Yellow, why, M.S(42)));
        }
        Barred(items);
        var (note, letters) = Kit.Fit(PhoneMarkup.Text(T("$s_vip_dialog_desc")), M.S(36), content.W - 2 * g, M.Foot, 3);
        for (int i = 0; i < note.Length; i++)
            items.Parts.Add(Kit.Text("note " + Id(i), note[i], letters, Soft, content.X + g, FootTop + M.Foot / 2 + (2 * i - note.Length + 1) * PhoneKit.LinePitch(letters) / 2, width: content.W - 2 * g));
    }
}

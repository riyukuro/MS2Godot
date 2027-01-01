using Ms2.Ui.Phone;
using Ms2.Ui.Shop;

namespace Ms2.Ui.Hud;

/// <summary>
/// The premium club's shop laid out for fingers: what the club gives left, all memberships right in one list, each with what comes with it
/// and its price on the button at the thumb. What it shows and what a tap does is <see cref="VipGoodsView"/>'s, as for the window with a mouse.
/// </summary>
public sealed class PhoneVipGoodsShopWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    const double AboutPart = 0.36, CardHigh = 300, ButtonWidth = 340;
    public static readonly string[] Pictures = [];
    static readonly string[] tags = ["", "new", "hot", "event", "sale"];

    readonly PhoneArea about, goods;
    public PhoneArea About => about;
    public PhoneArea Goods => goods;
    public VipGoodsView View { get; } = new();
    public override WindowView Shown => View;

    public PhoneVipGoodsShopWindow(PhoneKit kit) : base(kit)
    {
        int left = (int)((Inside.W - M.Gap) * AboutPart);
        about = AddArea("club", Inside.X, left, true);
        goods = AddArea("goods", Inside.X + left + M.Gap, Inside.W - left - M.Gap, true);
        View.Moved = () => { Mark(about); Mark(goods); };
        Take(View);
    }

    public override void Start() { SetTitle(T("$s_vip_goods_dialog_title"), null); MarkAll(); }

    protected override void Build(PhoneArea area)
    {
        if (area == about) BuildAbout(); else if (area == goods) BuildGoods();
    }

    void BuildAbout()
    {
        var c = ContentOf(about);
        int g = M.Gap, icon = Math.Max(M.S(130), M.Tap), x = c.X + g;
        var head = new PhonePart { Name = "head", Kind = PhoneKind.Panel, Look = PhoneLook.Card, Box = new PhoneRect(c.X, c.Y, c.W, icon + 2 * g) };
        about.Parts.Add(head);
        if (View.EffectIcon.Length > 0)
        {
            var effect = Card("effect", new PhoneRect(x, c.Y + g, icon, icon), () => ShowText(View.EffectTip(), about, View.EffectIcon), PhoneLook.Slot);
            effect.Icons.Add(new PhoneIcon(View.EffectIcon, effect.Box.Less(M.S(10))));
            about.Parts.Add(effect);
            x = effect.Box.Right + 2 * g;
        }
        Lines(head, T("$s_vip_dialog_benefit_title"), M.S(42), PhoneKit.White, x, head.Box.Y + head.Box.H / 2, head.Box.Right - 2 * g - x, head.Box.H - g, 2);
        Sheet.Clear();
        Sheet.Lines.AddRange(PhoneMarkup.Plain(T("$s_vip_dialog_benefit_desc"), PhoneKit.White, PhoneLineKind.Main));
        about.List.Clear();
        int top = head.Box.Bottom + g;
        SheetLines(about, Sheet, new PhoneRect(c.X, top, c.W, c.Bottom - top));
    }

    void BuildGoods()
    {
        var c = ContentOf(goods);
        var l = goods.List;
        int g = M.Gap, slot = Math.Max(M.S(150), M.Tap), button = Math.Max(M.S(ButtonWidth), M.Tap), small = M.S(34), pitch = PhoneKit.LinePitch(small);
        int high = Rows(l, new PhoneRect(c.X, c.Y, c.W, FootTop - g - c.Y), Math.Max(M.S(CardHigh), slot + 2 * (pitch + g)), View.Rows.Count);
        for (int i = 0; i < View.Rows.Count; i++)
        {
            int n = i;
            var r = View.Rows[i];
            var box = new PhoneRect(0, i * l.Row, l.View.W, high);
            var card = new PhonePart { Name = "card " + Id(r.Id), Kind = PhoneKind.Field, Look = PhoneLook.Card, Box = box };
            l.Parts.Add(card);
            int right = box.Right - g - button, middle = box.Y + high / 2;
            // the button, and over it what it cost before
            var (coin, text) = PhonePrice.Of(r.PriceText, Kit);
            string why = View.CanBuy(i) ? null : r.Later ? PhoneMarkup.Text(r.Period) : T(WaitLabel);
            l.Parts.Add(Kit.Button("buy " + Id(r.Id), new PhoneRect(right, middle - M.Tap / 2, button, M.Tap), text, () => { if (n < View.Rows.Count && View.Rows[n].Id == r.Id) View.Buy(n); },
                PhoneLook.Yellow, why, M.S(46), coin));
            if (r.OldPrice > 0) PhonePrice.Put(Kit, card, Number(r.OldPrice), M.S(36), PhoneKit.Quiet, box.Right - g - M.TextMargin, (box.Y + middle - M.Tap / 2) / 2 + M.S(4), button - 2 * M.TextMargin, struck: true);
            // what comes with it
            for (int k = r.Items.Count - 1; k >= 0; k--)
            {
                var item = r.Items[k];
                right -= g + slot;
                var at = Kit.SlotAt("item " + Id(r.Id) + " " + Id(item.Place), 0, new PhoneRect(right, middle - slot / 2, slot, slot), () => ShowItem(item.Slot, goods, View.ItemTip(r.Id, item.Place)));
                at.Shows = item.Slot;
                l.Parts.Add(at);
            }
            // the tag and the days of the sale over the items, how often it can be bought under them, the name beside them
            int x = box.X + 2 * g, free = box.Right - 2 * g - button - x, top = box.Y + g / 2, end = box.Bottom - g / 2, from = x;
            string tag = r.SaleTag > 0 && r.SaleTag < tags.Length ? PhoneMarkup.Text(T("$s_saletag_" + tags[r.SaleTag])) : "";
            if (tag.Length > 0) from += (int)Math.Ceiling(Kit.Put(card, tag, small, PhoneKit.Yellow, x, top + pitch / 2, free)) + 2 * g;
            if (r.Period.Length > 0) Lines(card, r.Period, small, Soft, from, top + pitch / 2, x + free - from, pitch, 1);
            if (r.Limit.Length > 0) Lines(card, r.Limit, small, Soft, x, end - pitch / 2, free, pitch, 1);
            Lines(card, r.Name, M.S(46), PhoneKit.Gold, x, middle, right - 2 * g - x, high - 2 * pitch - g, 2);
        }
        Barred(goods);
        Lines(null, T("$s_vip_goods_dialog_desc"), M.S(36), Soft, c.X + g, FootTop + M.Foot / 2, c.W - 2 * g, M.Foot, 3);
    }

    /// <summary>A text in as many lines as it needs, around <paramref name="middle"/>; without a part of its own it stands under the goods.</summary>
    void Lines(PhonePart into, string text, int size, uint color, int x, int middle, int room, int high, int most)
    {
        var (lines, letters) = Kit.Fit(PhoneMarkup.Text(text), size, room, high, most);
        for (int i = 0; i < lines.Length; i++)
        {
            int y = middle + (2 * i - lines.Length + 1) * PhoneKit.LinePitch(letters) / 2;
            if (into != null) Kit.Put(into, lines[i], letters, color, x, y, room, cut: true);
            else goods.Parts.Add(Kit.Text("note " + Id(i), lines[i], letters, color, x, y, width: room));
        }
    }
}

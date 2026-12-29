using Ms2.Ui.Hud;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Shop;

/// <summary>
/// The small window beside someone who fishes or plays, as a card for fingers: in one row where there is room for that, else in two. Nothing
/// is dragged there: a tap on the bait's place lists the baits of the bag.
/// </summary>
public sealed class PhoneSystemShopWindow : PhoneCardWindow
{
    public const int LayoutWidth = 2300;
    const int TextWide = 430, ButtonWide = 340, ListWide = 800, Listed = 4;
    const string Clock = "uisystemshopdialog#UISystemShopDialog/m_icon@0:all";
    public static readonly string[] Pictures = [Clock];

    public SystemShopView View { get; }
    public override WindowView Shown => View;

    public PhoneSystemShopWindow(PhoneKit kit, SystemShopView view) : base(kit)
    {
        View = view;
        Take(View);
        View.Moved = Renew;
    }

    public override void Start() => Renew();

    int Buttons => (View.HasButton(SystemShopView.Shop) ? 1 : 0) + (View.HasButton(SystemShopView.Longer) ? 1 : 0);
    int Slot => View.HasBait ? M.Button + M.Gap : 0;
    int Row => Buttons * (M.S(ButtonWide) + M.Gap) + Slot;

    protected override int Shapes => 2;
    protected override (int W, int H) SizeOf(int shape)
    {
        int g = M.Gap, text = Math.Max(M.S(TextWide), M.Text(TextWide * 0.8));
        return shape == 0 ? (text + g + Row + g, M.Button + 2 * g) : (Math.Max(text, Row - g) + 2 * g, 2 * M.Button + 3 * g);
    }

    protected override void BuildCard(PhoneRect box)
    {
        int g = M.Gap, wide = Shape == 0 ? box.W - Row : box.W, y = Shape == 0 ? box.Y : box.Y + M.Button + g, x = box.Right - Row + g;
        var said = new PhoneRect(box.X, box.Y, wide, M.Button);
        int size = M.Text(36);
        string text = PhoneMarkup.Text(View.Text);
        while (size > M.Least && Kit.Wrap([new PhoneRun(text, PhoneKit.White)], size, wide - 2 * g).Count * PhoneKit.LinePitch(size) > said.H) size--;
        Kit.Said(Area.Parts, "says", text, size, PhoneKit.White, said, wide - 2 * g);
        if (Shape != 0) x = box.X + (box.W - Row + g) / 2;
        for (int i = 0; i < 2; i++)
        {
            if (!View.HasButton(i)) continue;
            int button = i;
            bool goes = View.Goes && i == (View.Fishing ? SystemShopView.Longer : SystemShopView.Shop);
            Area.Parts.Add(Kit.Button(i == SystemShopView.Shop ? "shop" : "longer", new PhoneRect(x, y, M.S(ButtonWide), M.Button), PhoneMarkup.Text(View.Label(i)), () => View.Press(button),
                i == SystemShopView.Longer ? PhoneLook.Yellow : PhoneLook.Grey, size: M.S(40), icon: goes ? Clock : null, iconHeight: M.S(56)));
            x += M.S(ButtonWide) + g;
        }
        if (!View.HasBait) return;
        var slot = Kit.SlotAt("bait", 0, new PhoneRect(x, y, M.Button, M.Button), PickBait);
        slot.Shows = View.Bait;
        Area.Parts.Add(slot);
    }

    // ---- the baits of the bag

    void PickBait()
    {
        var all = View.Baits();
        int own = View.Bait?.Item.ItemId ?? 0, count = all.Count + (own != 0 ? 1 : 0);
        OpenPopup("baits", Stands, () =>
        {
            int g = M.Gap, slot = M.Button, pitch = slot + g, w = Math.Min(M.S(ListWide), M.SafeRight - M.SafeLeft - 2 * g), shown = Math.Clamp(count, 1, Listed);
            int over = Stands.Y - M.SafeTop - 2 * g, under = M.SafeBottom - Stands.Bottom - 2 * g;
            while (shown > 1 && shown * pitch + g > Math.Max(over, under)) shown--;
            int h = shown * pitch + g, x = Math.Clamp(Stands.Right - w, M.SafeLeft + g, M.SafeRight - g - w);
            var inside = PopupPanel(x, h <= under || under >= over ? Stands.Bottom + g : Stands.Y - g - h, w, h);
            if (count == 0)
            {
                Kit.Said(Popup.Parts, "no baits", PhoneMarkup.Text(T(PetUseView.NoneLabel)), M.S(40), Soft, inside, inside.W - 2 * g);
                return;
            }
            var l = Popup.List;
            l.Rim = M.Rim;
            (l.View, l.Row, l.Content) = (inside, pitch, count * pitch - g);
            if (count > shown) l.Bar = new PhoneRect(Popup.Box.Right - M.S(11), inside.Y, M.S(6), inside.H);
            for (int i = 0; i < count; i++)
            {
                var bait = i < all.Count ? all[i] : null;
                int id = bait?.Item.ItemId ?? 0, y = i * pitch;
                var box = new PhoneRect(0, y, inside.W, slot);
                void Chosen() { ClosePopup(); View.Choose(id); }
                if (bait == null) { l.Parts.Add(Kit.Button("take out", box, PhoneMarkup.Text(T(PetUseView.TakeLabel)), Chosen, size: M.Big)); continue; }
                var p = Card("bait " + Id(i), box, Chosen, id == own ? PhoneLook.CardOn : PhoneLook.Card);
                p.Chosen = id == own;
                Kit.Put(p, PhoneMarkup.Text(View.NameOf(bait)), M.S(40), PhoneKit.White, slot + 2 * g, y + slot / 2, inside.W - slot - 3 * g);
                l.Parts.Add(p);
                var at = Kit.SlotAt("item " + Id(i), 0, new PhoneRect(0, y, slot, slot), Chosen);
                at.Shows = bait;
                l.Parts.Add(at);
            }
        });
    }
}

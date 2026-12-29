using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The offer on a phone: a card at the right edge over the buttons of the game, which go on working. Where it stands the HUD says.</summary>
public sealed class PhoneOfferWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    public const double Wide = 960;

    readonly PhoneArea card;
    public PhoneArea Offer => card;
    public OfferView View { get; } = new() { Still = true };
    public override WindowView Shown => View;
    public int High { get; }

    public PhoneOfferWindow(PhoneKit kit) : base(kit, dims: false)
    {
        card = AddArea("offer", 0, 0);
        card.Look = PhoneLook.None;
        High = Math.Max(M.S(170), M.Tap) + M.Button + 3 * M.Gap;
        View.Changed = () => { Mark(card); TouchedChanged?.Invoke(); };
        Take(View);
        PutAt(Inside.Bottom);
    }

    /// <summary>Its lower edge, in pixels.</summary>
    public void PutAt(int bottom)
    {
        int wide = Math.Min(M.S(Wide), Inside.W);
        var box = new PhoneRect(Inside.Right - wide, Math.Max(M.SafeTop + M.Gap, bottom - High), wide, High);
        if (box == card.Box) return;
        card.Box = box;
        Mark(card);
        TouchedChanged?.Invoke();
    }

    protected override bool Framed => false;
    protected override PhoneRect Covers => View.Open ? card.Box : default;

    public override void Start() => MarkAll();

    protected override void Build(PhoneArea area)
    {
        if (area != card || !View.Open) return;
        int g = M.Gap, slot = Math.Max(M.S(170), M.Tap), x = card.Box.X, y = card.Box.Y, wide = card.Box.W;
        area.Parts.Add(new PhonePart { Name = "ground", Kind = PhoneKind.Panel, Look = PhoneLook.Panel, Box = card.Box });
        var words = new PhonePart { Name = "words", Kind = PhoneKind.Text, Look = PhoneLook.None, Box = new PhoneRect(x + 2 * g + slot, y + g, wide - 3 * g - slot, slot) };
        var (lines, size) = Kit.Fit(PhoneMarkup.Text(View.Words), M.S(44), words.Box.W, slot, 3);
        for (int i = 0; i < lines.Length; i++) Kit.Put(words, lines[i], size, PhoneKit.White, words.Box.X, words.Box.Y + slot / 2 + (2 * i - lines.Length + 1) * PhoneKit.LinePitch(size) / 2, words.Box.W);
        area.Parts.Add(words);
        if (View.Item != null) area.Parts.Add(ItemAt("item", new PhoneRect(x + g, y + g, slot, slot), View.Item, card));
        int half = (wide - 3 * g) / 2, foot = y + 2 * g + slot;
        area.Parts.Add(Kit.Button("next", new PhoneRect(x + g, foot, half, M.Button), T("$s_smart_recommend_close"), View.Hide, size: M.S(42)));
        area.Parts.Add(Kit.Button("buy", new PhoneRect(x + 2 * g + half, foot, wide - 3 * g - half, M.Button), PhoneMarkup.Text(View.BuyLabel), View.Buy, PhoneLook.Yellow, size: M.S(42)));
    }
}

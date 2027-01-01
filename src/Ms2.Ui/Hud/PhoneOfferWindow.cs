using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The offer on a phone: a card over the game, whose buttons go on working. Where it stands the HUD says.</summary>
public sealed class PhoneOfferWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    public const double Wide = 960, Narrow = 720;

    readonly PhoneArea card;
    public PhoneArea Offer => card;
    public OfferView View { get; } = new() { Still = true };
    public override WindowView Shown => View;
    public int High { get; }

    public PhoneOfferWindow(PhoneKit kit) : base(kit, dims: false)
    {
        card = AddArea("offer", 0, 0);
        card.Look = PhoneLook.None;
        High = SizeOn(M, false).High;
        View.Changed = () => { Mark(card); TouchedChanged?.Invoke(); };
        Take(View);
        PutAtFoot(Inside.Bottom);
    }

    /// <summary>Its size on a screen, in pixels; the narrow one is for a place that has no room for the other.</summary>
    public static (int Wide, int High) SizeOn(PhoneMetrics m, bool narrow) =>
        (Math.Min(m.S(narrow ? Narrow : Wide), m.SafeRight - m.SafeLeft - 2 * m.Gap), Math.Max(m.S(170), m.Tap) + m.Button + 3 * m.Gap);

    /// <summary>At the right edge of a screen without controls for fingers, <paramref name="bottom"/> is its lower edge in pixels, where the screen
    /// is free that far down.</summary>
    public void PutAtFoot(int bottom)
    {
        int wide = SizeOn(M, false).Wide;
        PutAt(new PhoneRect(Inside.Right - wide, Math.Max(M.SafeTop + M.Gap, Math.Min(bottom, Inside.Bottom) - High), wide, High));
    }

    public void PutAt(PhoneRect box)
    {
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
        var words = new PhonePart { Name = "words", Kind = PhoneKind.Text, Look = PhoneLook.None, Box = new PhoneRect(x + 2 * g + slot, y + g, wide - 4 * g - slot, slot) };
        var (lines, size) = Kit.Fit(PhoneMarkup.Text(View.Words), M.S(44), words.Box.W, slot, 3);
        for (int i = 0; i < lines.Length; i++) Kit.Put(words, lines[i], size, PhoneKit.White, words.Box.X, words.Box.Y + slot / 2 + (2 * i - lines.Length + 1) * PhoneKit.LinePitch(size) / 2, words.Box.W);
        area.Parts.Add(words);
        if (View.Item != null) area.Parts.Add(ItemAt("item", new PhoneRect(x + g, y + g, slot, slot), View.Item, card));
        int half = (wide - 3 * g) / 2, foot = y + 2 * g + slot;
        area.Parts.Add(Kit.Button("next", new PhoneRect(x + g, foot, half, M.Button), T("$s_smart_recommend_close"), View.Hide, size: M.S(42)));
        area.Parts.Add(Kit.Button("buy", new PhoneRect(x + 2 * g + half, foot, wide - 3 * g - half, M.Button), PhoneMarkup.Text(View.BuyLabel), View.Buy, PhoneLook.Yellow, size: M.S(42)));
    }
}

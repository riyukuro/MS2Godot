using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The list of the salons for fingers: a small panel in the middle of the darkened screen with a button for each. A tap beside it, its
/// cross and Back close it.</summary>
public sealed class PhoneSalonsWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    const double Wide = 1500, High = 300;
    const string Form = "salons", Icon = "uibeautylistdialog#UIBeautyListDialog_fla.beauty_icon_5@";
    static readonly string[] icons = [Icon + "0", Icon + "10", Icon + "20"];
    public static readonly string[] Pictures = icons;

    public SalonsView View { get; } = new();
    public override WindowView Shown => View;

    public PhoneSalonsWindow(PhoneKit kit) : base(kit) => Take(View);

    protected override bool Framed => false;
    protected override void Build(PhoneArea area) { }
    public override void Start() { OpenPopup(Form, new PhoneRect(0, 0, M.Screen.Width, M.Screen.Height), Lay); MarkAll(); }
    protected override void PopupClosed() { if (!Gone) CloseAsked?.Invoke(); }

    void Lay()
    {
        int g = M.Gap, n = SalonsView.Salons.Length, head = M.Foot, free = M.SafeRight - M.SafeLeft - 2 * g, tall = M.SafeBottom - M.SafeTop - 2 * g;
        int wide = Math.Min(Math.Max(M.S(Wide), n * 2 * M.Tap + (n + 3) * g), free), button = Math.Max(M.S(High), 2 * M.Tap), high = Math.Min(head + button + 4 * g, tall);
        var inside = PopupPanel(M.SafeLeft + g + (free - wide) / 2, M.SafeTop + g + (tall - high) / 2, wide, high);
        Popup.Parts.Add(Kit.Text("title", T(SalonsView.Title), M.Big, PhoneKit.Gold, inside.X + inside.W / 2, inside.Y + head / 2, PhoneAlign.Middle, inside.W - 2 * (head + g)));
        Popup.Parts.Add(Kit.Button("close", new PhoneRect(inside.Right - head, inside.Y, head, head), null, ClosePopup, icon: "close", iconHeight: M.S(56)));
        int top = inside.Y + head + g;
        Popup.Parts.Add(Kit.Divider(inside.X, top, inside.W));
        top += g;
        for (int i = 0; i < n; i++)
        {
            int at = i, x = Start(i);
            Popup.Parts.Add(Kit.Button("salon " + Id(i), new PhoneRect(x, top, Start(i + 1) - g - x, inside.Bottom - top), T(SalonsView.Salons[i].Label), () => View.Go(at), size: M.S(44), icon: icons[i], iconHeight: M.S(110), column: true, row: "salons"));
        }
        int Start(int button) => inside.X + button * (inside.W + g) / n;
    }
}

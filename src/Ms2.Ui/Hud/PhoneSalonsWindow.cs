using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The list of the salons for fingers: three large buttons side by side.</summary>
public sealed class PhoneSalonsWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    const string Icon = "uibeautylistdialog#UIBeautyListDialog_fla.beauty_icon_5@";
    static readonly string[] icons = [Icon + "0", Icon + "10", Icon + "20"];
    public static readonly string[] Pictures = icons;

    readonly PhoneArea salons;
    public PhoneArea Salons => salons;
    public SalonsView View { get; } = new();
    public override WindowView Shown => View;

    public PhoneSalonsWindow(PhoneKit kit) : base(kit)
    {
        salons = AddArea("salons", Inside.X, Inside.W);
        Take(View);
    }

    public override void Start() { SetTitle(T(SalonsView.Title), null); MarkAll(); }

    protected override void Build(PhoneArea area)
    {
        if (area != salons) return;
        int g = 2 * M.Gap, n = SalonsView.Salons.Length, high = salons.Box.H - 2 * g;
        for (int i = 0; i < n; i++)
        {
            int at = i, x = Start(i), wide = Start(i + 1) - g - x;
            area.Parts.Add(Kit.Button("salon " + Id(i), new PhoneRect(x, salons.Box.Y + g, wide, high), T(SalonsView.Salons[i].Label), () => View.Go(at),
                size: M.S(60), icon: icons[i], iconHeight: M.S(150), column: true));
        }
        int Start(int button) => salons.Box.X + g + button * (salons.Box.W - g) / n;
    }
}

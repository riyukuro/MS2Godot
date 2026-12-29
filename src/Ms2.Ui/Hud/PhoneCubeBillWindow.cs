using Ms2.Ui.Phone;
using Ms2.Ui.Shop;

namespace Ms2.Ui.Hud;

/// <summary>The bill of a piece or a blueprint laid out for fingers: what is bought, each amount in a line of its own, and the two answers.</summary>
public sealed class PhoneCubeBillWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 1700;

    readonly PhoneArea sheet;
    public CubeBillView View { get; }
    public override WindowView Shown => View;
    public PhoneArea Bill => sheet;

    public PhoneCubeBillWindow(PhoneKit kit, CubeBillView view) : base(kit)
    {
        View = view;
        sheet = AddArea("bill", Inside.X, Inside.W, true);
        view.Moved = all => { if (all) Head(); Mark(sheet); };
        Take(view);
    }

    public override void Start() { Head(); MarkAll(); }
    void Head() => SetTitle(T(View.Title), null);

    public override bool Counting => View.Waits || base.Counting;
    public override void Advance(double dt) { base.Advance(dt); View.Run(dt); }

    protected override void Build(PhoneArea area)
    {
        if (area != sheet) return;
        int g = M.Gap, size = M.Text(46), high = Math.Max(PhoneKit.LinePitch(size) + g, M.S(84)), y = 0;
        var view = ContentOf(sheet);
        var l = sheet.List;
        l.Clear();
        (l.Bar, l.View, l.Rim) = (default, view, M.Rim);
        foreach (var line in PhoneMarkup.Paragraphs(View.Words, PhoneKit.OnCell)) y = Kit.Paragraph(l.Parts, "words", line, M.Text(42), g, y, view.W - 2 * g);
        y += 2 * g;
        for (int i = 0; i < View.Lines.Count; i++)
        {
            var line = View.Lines[i];
            int left = line.Part ? 6 * g : 2 * g, letters = line.Part ? M.Text(40) : size;
            var p = Card("amount " + Id(i), new PhoneRect(0, y, view.W, high), null);
            int from = PhonePrice.Put(Kit, p, line.Money, letters, PhoneKit.White, view.W - 2 * g, y + high / 2, view.W * 0.5);
            Kit.Put(p, PhoneMarkup.Text(T(line.Name)), letters, line.Part ? Soft : PhoneKit.White, left, y + high / 2, from - g - left);
            l.Parts.Add(p);
            y += high + (i + 1 < View.Lines.Count ? g / 2 : 0);
        }
        l.Content = y;
        l.Row = high + g / 2;
        Barred(sheet);
        var yes = new PhoneKit.Cell("buy", T(View.Button), View.Buy, Look: View.Waits ? PhoneLook.Off : PhoneLook.Yellow, Key: View.Key);
        Kit.ButtonRow(sheet.Parts, "answers", FootOf(sheet), View.Preview ? [yes] : [new("cancel", T("$s_common_cancel"), CloseAsked), yes], M.Big);
    }
}

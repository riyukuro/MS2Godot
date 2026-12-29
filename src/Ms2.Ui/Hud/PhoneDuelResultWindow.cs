using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>A ranked fight's end, for fingers: the two who fought beside each other, the reward and the button that leaves below them.</summary>
public sealed class PhoneDuelResultWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2200;
    const double PageWide = 1900, SignShape = 70 / 228.0, SideHigh = 540;
    const string Sign = "commonimage#battle_result@";
    public static readonly string[] Pictures = [Sign + "win", Sign + "lose"];

    readonly PhoneArea page;
    public DuelResultView View { get; }
    public override WindowView Shown => View;

    public PhoneDuelResultWindow(PhoneKit kit, DuelResultView view) : base(kit)
    {
        View = view;
        int wide = Math.Min(Inside.W, M.S(PageWide));
        page = AddArea("result", Inside.X + (Inside.W - wide) / 2, wide);
        Take(view);
        view.Moved = MarkAll;
    }

    public override void Start() { SetTitle(PhoneMarkup.Text(T(DuelResultView.TitleKey)), null); MarkAll(); }

    protected override void Build(PhoneArea area)
    {
        if (area != page) return;
        var c = ContentOf(page);
        var foot = FootOf(page);
        int g = M.Gap, half = (c.W - g) / 2, icon = M.Button, bottom = foot.Y - g, leave = Math.Min(foot.W, M.S(700));
        page.Parts.Add(Kit.Button("leave", foot with { X = foot.X + (foot.W - leave) / 2, W = leave }, PhoneMarkup.Text(T(DuelResultView.CloseKey)), () => View.Leave(), PhoneLook.Yellow, size: M.Big));
        if (View.Reward.Length > 0)
        {
            bottom -= icon;
            int size = M.Text(42);
            double said = Math.Min(Kit.Width(PhoneMarkup.Text(View.Reward), size), c.W - icon - 3 * g);
            int x = c.X + (int)(c.W - icon - g - said) / 2;
            if (View.RewardIcon.Length > 0)
            {
                var p = new PhonePart { Name = "reward icon", Kind = PhoneKind.Picture, Box = new PhoneRect(x, bottom, icon, icon), Key = View.RewardIcon };
                p.Icons.Add(new PhoneIcon(View.RewardIcon, p.Box));
                page.Parts.Add(p);
            }
            page.Parts.Add(Kit.Text("reward", PhoneMarkup.Text(View.Reward), size, PhoneKit.White, x + icon + g, bottom + icon / 2, width: said + 2));
            bottom -= g;
        }
        int high = Math.Min(M.S(SideHigh), bottom - c.Y), top = c.Y + (bottom - c.Y - high) / 2;
        for (int i = 0; i < 2; i++) if (View.Side(i) is { } s) BuildSide(i, s, new PhoneRect(c.X + i * (half + g), top, half, high));
    }

    void BuildSide(int side, DuelSideView s, PhoneRect box)
    {
        int g = M.Gap, name = M.Text(46), line = PhoneKit.LinePitch(name), middle = box.X + box.W / 2;
        var p = Card("side " + Id(side), box, null, s.Won ? PhoneLook.CardOn : PhoneLook.Card);
        uint color = s.Own ? PhoneKit.Gold : PhoneKit.White;
        int sign = Math.Min(M.S(90), box.H / 5), y = box.Y + g, wide = (int)(sign / SignShape);
        p.Icons.Add(new PhoneIcon(Sign + (s.Won ? "win" : "lose"), new PhoneRect(middle - wide / 2, y, wide, sign)));
        y += sign + g;
        int low = box.Bottom - g - 2 * line, face = Math.Min(low - g - y, box.W / 2 - 3 * g);
        // the picture beside the rounds that were won
        if (face > 0)
        {
            var at = new PhoneRect(side == 0 ? box.X + 2 * g : box.Right - 2 * g - face, y, face, face);
            p.Icons.Add(new PhoneIcon(PhoneIcon.Fill, at, 0x202830));
            if (s.Picture.Length > 0) p.Icons.Add(new PhoneIcon(s.Picture, at));
            int score = Math.Min(M.S(200), face);
            Kit.Put(p, Id(s.Score), score, color, side == 0 ? (at.Right + box.Right) / 2 : (at.X + box.X) / 2, y + face / 2, box.W / 3, align: PhoneAlign.Middle);
        }
        Kit.Put(p, PhoneMarkup.Text(s.Name), name, color, middle, low + line / 2, box.W - 4 * g, align: PhoneAlign.Middle);
        Kit.Put(p, PhoneMarkup.Text(T(DuelResultView.RatingKey)) + "  " + PhoneMarkup.Text(s.Rating), M.Text(40), Soft, middle, low + line + line / 2, box.W - 4 * g, align: PhoneAlign.Middle);
        page.Parts.Add(p);
    }
}

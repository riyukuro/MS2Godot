using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The arenas for one player, for fingers: the arenas to choose from left, the chosen one with its picture, its rewards and the button
/// right. What it shows and what a tap does is <see cref="ArenaView"/>'s, as for the window with a mouse.</summary>
public sealed class PhoneArenaWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2200;
    const double ListWide = 760, CardHigh = 210, BannerShape = 162 / 500.0, BannerPart = 0.36;
    const string Seal = "uiindividualpvpdialog#tab_pvparena/m_effect@69:still";
    public static readonly string[] Pictures = [Seal];

    readonly PhoneArea list, chosen;
    public ArenaView View { get; }
    public override WindowView Shown => View;

    public PhoneArenaWindow(PhoneKit kit, ArenaView view) : base(kit)
    {
        View = view;
        int left = M.S(ListWide);
        list = AddArea("arenas", Inside.X, left, true);
        chosen = AddArea("arena", Inside.X + left + M.Gap, Inside.W - left - M.Gap, true);
        Take(view);
        view.Moved = MarkAll;
    }

    public override void Start() { SetTitle(PhoneMarkup.Text(T(ArenaView.TitleKey)), null); MarkAll(); }

    protected override void Build(PhoneArea area) { if (area == list) BuildList(); else if (area == chosen) BuildArena(); }

    static readonly int[] order = [1, 3, 2];        // as they stand in the window with a mouse

    void BuildList()
    {
        var c = ContentOf(list);
        var l = list.List;
        int g = M.Gap, n = 0;
        // a long wait takes a second line, and every card is as high then
        (string[] Lines, int Size) Wait(int arena, double width) => Kit.Fit(PhoneMarkup.Text(View.WaitOf(arena)), M.S(38), width, double.MaxValue);
        int more = order.Any(a => View.Has(a) && Wait(a, c.W - 4 * g).Lines.Length > 1) ? PhoneKit.LinePitch(M.S(38)) : 0;
        int high = Rows(l, c with { H = Inside.Bottom - g - c.Y }, Math.Max(M.S(CardHigh) + more, M.Tap), order.Count(View.Has));
        foreach (int arena in order)
        {
            if (!View.Has(arena)) continue;
            bool shut = View.IsShut(arena);
            var box = new PhoneRect(0, n++ * l.Row, l.View.W, high);
            var p = Card("arena " + Id(arena), box, () => View.Choose(arena), arena == View.Chosen ? PhoneLook.CardOn : PhoneLook.Card);
            p.Chosen = arena == View.Chosen;
            if (shut) p.Why = PhoneMarkup.Text(View.WaitOf(arena));
            p.Key = View.Signed == arena ? "signed" : "";
            // the seal stands beside the name: how long is waited there stays whole
            int stamp = View.Signed == arena ? Math.Min(M.S(102), high / 2 + M.S(14)) : 0, seal = stamp * 46 / 36, room = box.W - 4 * g;
            var (wait, size) = Wait(arena, room);
            int first = box.Y + high / 2 + M.S(38) - (wait.Length - 1) * PhoneKit.LinePitch(size) / 2;
            Kit.Put(p, PhoneMarkup.Text(View.NameOf(arena)), M.S(46), shut ? PhoneKit.OffInk : PhoneKit.White, 2 * g, first - 2 * M.S(38), room - seal);
            for (int i = 0; i < wait.Length; i++) Kit.Put(p, wait[i], size, shut ? PhoneKit.OffInk : Soft, 2 * g, first + i * PhoneKit.LinePitch(size), room);
            if (stamp > 0) p.Icons.Add(new PhoneIcon(Seal, new PhoneRect(box.Right - 2 * g - seal, box.Y + g, seal, stamp)));
            l.Parts.Add(p);
        }
        Barred(list);
    }

    void BuildArena()
    {
        chosen.List.Clear();
        if (View.Chosen == 0) return;
        var c = ContentOf(chosen);
        var foot = FootOf(chosen);
        int g = M.Gap, y = c.Y;
        if (View.Banner.Length > 0)
        {
            int high = (int)Math.Min(c.W * BannerShape, c.H * BannerPart), wide = (int)(high / BannerShape);
            var banner = new PhonePart { Name = "banner", Kind = PhoneKind.Picture, Key = View.Banner, Box = new PhoneRect(c.X + (c.W - wide) / 2, y, wide, high) };
            banner.Icons.Add(new PhoneIcon(View.Banner, banner.Box));
            chosen.Parts.Add(banner);
            y += high + g;
        }
        int name = M.Text(50), line = PhoneKit.LinePitch(name);
        chosen.Parts.Add(Kit.Text("name", PhoneMarkup.Text(View.Name), name, PhoneKit.Gold, c.X + g, y + line / 2, width: c.W - 2 * g));
        y += line;

        var act = View.Act;
        if (act != ArenaAct.None)
            chosen.Parts.Add(Kit.Button("act", foot, PhoneMarkup.Text(T(ArenaView.LabelOf(act))), () => { if (View.Act == act) View.Press(); }, act == ArenaAct.Unregister ? PhoneLook.Grey : PhoneLook.Yellow, size: M.Big));

        int slot = Math.Max(M.S(150), M.Tap), top = foot.Y - g - slot, x = c.Right - View.Rewards.Count(r => r != null) * (slot + g);
        Kit.Said(chosen.Parts, "rewards", PhoneMarkup.Text(T(ArenaView.RewardKey)), M.Text(38), Soft, new PhoneRect(c.X + g, top, x - c.X - g, slot), x - c.X - g, left: true);
        for (int i = 0; i < View.Rewards.Count; i++)
            if (View.Rewards[i] is { } item) { chosen.Parts.Add(ItemAt("reward " + Id(i), new PhoneRect(x + g, top, slot, slot), item, chosen)); x += slot + g; }

        Sheet.Clear();
        foreach (var text in PhoneMarkup.Plain(View.Detail, PhoneKit.White)) Sheet.Lines.Add(text);
        SheetLines(chosen, Sheet, new PhoneRect(c.X, y, c.W, top - g - y));
    }
}

using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// The fishing book laid out for fingers: the fisher and the habitats above all fish of one, the chosen fish right. What it shows and what
/// a tap does is <see cref="FishingBookView"/>'s, as for the window with a mouse.
/// </summary>
public sealed class PhoneFishingBookWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    const double ListWidth = 1300;
    /// <summary>The ground of a fish of each rank; an unknown one is a shadow on a trace of it.</summary>
    static readonly uint[] grounds = [0x9d7e4c, 0x9d7e4c, 0x5c7c2e, 0x246975, 0x613994, 0x9a6a1e, 0x9a4a1e];
    static uint Ground(int rank, bool known)
    {
        uint own = grounds[Math.Clamp(rank, 0, grounds.Length - 1)], plain = grounds[0];
        if (known) return own;
        uint Mix(int at) => ((plain >> at & 255) * 4 + (own >> at & 255)) / 5 << at;
        return Mix(16) | Mix(8) | Mix(0);
    }
    public static readonly string[] Pictures = [];

    readonly PhoneArea list, page;
    public FishingBookView View { get; } = new();
    public override WindowView Shown => View;
    public PhoneArea List => list;
    public PhoneArea Page => page;

    public PhoneFishingBookWindow(PhoneKit kit) : base(kit)
    {
        int left = M.S(ListWidth);
        list = AddArea("fish", Inside.X, left, true);
        page = AddArea("page", Inside.X + left + M.Gap, Inside.W - left - M.Gap, true);
        View.Moved = Changes;
        Take(View);
        told = View.Detail?.Id;
    }

    public override void Start() { SetTitle(T("$s_fishingbook_title"), null); MarkAll(); }

    int tab;
    uint? told;
    void Changes(FishingChange what)
    {
        if ((what & FishingChange.List) != 0 && tab != View.Tab) { tab = View.Tab; list.List.Scroll.Jump(0); }
        // the chosen fish is lit in the list
        Mark(list);
        if ((what & FishingChange.Detail) == 0) return;
        // new counts of the same fish leave its text where it is
        if (told != View.Detail?.Id) page.List.Scroll.Jump(0);
        told = View.Detail?.Id;
        Mark(page);
    }

    protected override void Build(PhoneArea area)
    {
        if (area == list) BuildList();
        else if (area == page) BuildPage();
    }

    void BuildList()
    {
        var content = ContentOf(list);
        int g = M.Gap, head = M.S(64);
        var f = View.Fisher;
        list.Parts.Add(Kit.Text("fisher", PhoneMarkup.Text(f.Title), M.S(44), PhoneKit.Gold, content.X + g, content.Y + head / 2, width: content.W / 2));
        var bar = new PhoneRect(content.X + content.W / 2 + g, content.Y + M.S(8), content.W - content.W / 2 - g, M.S(50));
        // a finger has no tooltip that tells the numbers
        Gauge(list.Parts, "mastery", bar, f.Part, PhoneMarkup.Text(f.Grade) + (f.Last || f.Whole == 0 ? "" : "   " + f.Now + " / " + f.Whole));
        int y = content.Y + head + g;
        var tabs = new PhoneKit.Cell[FishingBookView.Tabs];
        for (int i = 0; i < tabs.Length; i++) { int t = i; tabs[i] = new("tab " + Id(i), T(FishingBookView.TabLabel(i)) + (View.News[i] ? " \u25cf" : ""), () => View.PickTab(t)); }
        Kit.TabRow(list.Parts, "tabs", new PhoneRect(content.X, y, content.W, M.Foot), tabs, View.Tab, M.S(42));
        y += M.Foot + g + M.Rim;
        int least = Math.Max(M.S(170), M.Tap), across = Math.Max(1, (content.W + g) / (least + g)), wide = (content.W + g) / across - g;
        var l = list.List;
        int high = Rows(l, new PhoneRect(content.X, y, content.W, FootTop + M.Foot - y), wide, (View.Fish.Count + across - 1) / across);
        Barred(list);
        for (int i = 0; i < View.Fish.Count; i++)
        {
            var fish = View.Fish[i];
            int x = i % across * (l.View.W + g) / across, right = (i % across + 1) * (l.View.W + g) / across - g;
            bool on = fish.Id == View.Detail?.Id;
            var p = Card("fish " + Id((int)fish.Id), new PhoneRect(x, i / across * l.Row, right - x, high), () => View.PickFish(fish.Id), on ? PhoneLook.CardOn : PhoneLook.Card);
            (p.Key, p.Chosen) = (Id((int)fish.Id), on);
            Picture(p, fish.Icon, fish.Rank, fish.Known, p.Box.Less(M.S(10)));
            if (fish.Known && fish.Medal > 0)
            {
                // the stars stand on a dark strip over the fish: gold and bronze are not seen on every ground
                var strip = p.Box.Less(M.S(16));
                strip = strip with { Y = strip.Bottom - M.S(44), H = M.S(44) };
                p.Icons.Add(new PhoneIcon(PhoneIcon.Fill, strip, 0x1b1d20));
                Kit.Put(p, Medal(fish.Medal), M.S(38), MedalColor(fish.Medal), strip.Right - M.S(8), strip.Y + strip.H / 2, wide, align: PhoneAlign.Right);
            }
            if (fish.New) Kit.Put(p, "\u25cf", M.S(38), PhoneKit.Gold, p.Box.X + M.S(18), p.Box.Y + M.S(34), wide);
            l.Parts.Add(p);
        }
    }

    static void Picture(PhonePart p, string icon, int rank, bool known, PhoneRect box)
    {
        p.Icons.Add(new PhoneIcon(PhoneIcon.Fill, box, Ground(rank, known)));
        p.Icons.Add(new PhoneIcon(icon, box, known ? 0xffffffu : 0));
    }

    static string Medal(int medal) => new('\u2605', Math.Clamp(medal, 0, 3));
    static uint MedalColor(int medal) => medal switch { 1 => 0xd08a4a, 2 => 0xd5dbe3, _ => PhoneKit.Gold };

    void BuildPage()
    {
        var l = page.List;
        l.Clear();
        l.View = default;
        Barred(page);
        if (View.Detail is not { } d) return;
        var content = ContentOf(page);
        int g = M.Gap;
        Sheet.Clear();
        (Sheet.Name, Sheet.Under) = (PhoneMarkup.Text(d.Name), PhoneMarkup.Text(d.Area) + "   " + PhoneMarkup.Text(d.Grade) + (d.Medal > 0 ? "   " + Medal(d.Medal) : ""));
        SheetHead(page, Sheet, content with { H = M.Foot });
        Picture(page.Parts[0], d.Icon, d.Rank, d.Known, page.Parts[0].Box.Less(M.S(8)));
        foreach (var line in PhoneMarkup.Plain(d.About, PhoneKit.White, PhoneLineKind.Main)) Sheet.Lines.Add(line);
        if (d.Known)
            foreach (var (label, value) in new[] { ("$s_fishingbook_count", d.Total), ("$s_fishingbook_bigfish_count", d.Big), ("$s_fishingbook_big_size", d.Best) })
                Sheet.Lines.Add(new PhoneLine(PhoneLineKind.Main, PhoneMarkup.Text(T(label)), Soft) { Right = PhoneMarkup.Text(value), RightColor = PhoneKit.Gold });
        int top = content.Y + M.Foot + g;
        SheetWithLinks(page, new PhoneRect(content.X, top, content.W, FootTop + M.Foot - top), d.About, address => View.Follow(address));
    }
}

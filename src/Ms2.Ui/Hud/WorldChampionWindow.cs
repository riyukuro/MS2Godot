using System.Globalization;
using Ms2.Ui.Items;
using Ms2.Ui.Pad;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>What the rewards of the world champion's season show (0x4f68): ten steps a page, the reward of the chosen one, and what the
/// season is about.</summary>
public sealed class WorldChampionView : WindowView
{
    public const string TitleKey = "$s_world_champion_title", GoKey = "$s_world_champion_move_field", GuideKey = "$s_common_web_guide";
    public static readonly string[] Explained = ["$s_world_champion_explain1", "$s_world_champion_explain2", "$s_world_champion_explain3", "$s_world_champion_explain4"];
    public const int Steps = WorldChampionRewardDialogController.StepsPerPage;

    public Action Moved = static () => { };
    public Action Leave = static () => { }, PageBack = static () => { }, PageOn = static () => { }, Go = static () => { }, GuideAsked = static () => { };
    /// <summary>A step of the page is chosen, the first one is 1.</summary>
    public Action<int> Pick = static _ => { };

    public IReadOnlyList<string> Labels { get; private set; } = [];
    public int Page { get; private set; }
    public int MaxPage { get; private set; }
    public int MaxStep { get; private set; }
    /// <summary>The step the season is at: those below it are done.</summary>
    public int Step { get; private set; }
    public int Selected { get; private set; }
    public string Reward { get; private set; } = "";
    /// <summary>Every step is done: a sign stands where the items stood.</summary>
    public bool Clear { get; private set; }
    public IReadOnlyList<ItemInfoSlot> Items { get; private set; } = [];
    public string Season { get; private set; } = "";
    public bool Guide { get; private set; }

    /// <summary>How many steps the page has.</summary>
    public int Shown => Math.Clamp(MaxStep - Page * Steps, 0, Labels.Count);
    public int StepOf(int index) => Page * Steps + index + 1;
    public bool Chosen(int index) => StepOf(index) == Selected;
    /// <summary>The label of a step's sign: done, the current one, or still to come.</summary>
    public string SignOf(int index) => StepOf(index) < Step ? "finish" : StepOf(index) == Step ? "process" : "hold";

    public void ShowSteps(IReadOnlyList<string> labels, int page, int maxPage, int maxStep, int step, int selected)
    {
        if ((page, maxPage, maxStep, step, selected) == (Page, MaxPage, MaxStep, Step, Selected) && labels.SequenceEqual(Labels)) return;
        (Labels, Page, MaxPage, MaxStep, Step, Selected) = (labels, page, maxPage, maxStep, step, selected);
        Moved();
    }

    public void ShowReward(string title, bool clear, IReadOnlyList<ItemInfoSlot> items)
    {
        (Reward, Clear, Items) = (title, clear, items);
        Moved();
    }

    public void ShowSeason(string text) { if (text == Season) return; Season = text; Moved(); }
    public void ShowGuide(bool guide) { if (guide == Guide) return; Guide = guide; Moved(); }
}

public enum WorldChampionSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Step, PageBack, PageOn, Go, Guide, Item }

/// <summary>The rewards of the world champion's season as a window with a mouse draws them (the movie uiworldchampionrewarddialog).</summary>
public sealed class WorldChampionWindow : PlacedWindow
{
    public const double Wide = 885, High = 612, StepX = 57, StepY = 72, StepStep = 78, ButtonY = 68, StepWide = 70, StepHigh = 24,
        BackX = 15, OnX = 834, PageY = 133, PageWide = 32, PageHigh = 32, GoX = 349.5, GoY = 557.95, GoWide = 186, GoHigh = 42,
        CloseX = 848, CloseY = 10, CloseWide = 26, CloseHigh = 27,
        GuideX = 772, GuideY = 8, GuideWide = 52, GuideHigh = 29, ItemY = 237, ItemStep = 70, ItemSize = 60;
    static readonly PressSounds sounds = PressSounds.Of((WorldChampionSpot.None, "nothing"), (WorldChampionSpot.Body, "the panel"),
        (WorldChampionSpot.Bar, "the title bar"), (WorldChampionSpot.Item, "an item's tooltip"));

    public WorldChampionView View { get; }

    public WorldChampionWindow(WorldChampionView view) : base(0)
    {
        View = view;
        view.CentredSize = (Wide, High);
        view.Moved = () => Relay(PlacedMarks.All & ~PlacedMarks.Own);
    }

    public override double Width => Wide;
    public override double Height => High;
    public override double BarHeight => 43;
    public override PressSounds Sounds => sounds;

    public static double StepLeft(int index) => StepX + index * StepStep;
    /// <summary>The items stand in the window's middle together.</summary>
    public double ItemX(int index) => Math.Floor((Wide - ((View.Items.Count - 1) * ItemStep + ItemSize)) / 2) + index * ItemStep;

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        if (View.Guide) into.Add((int)WorldChampionSpot.Guide, 0, GuideX, GuideY, GuideWide, GuideHigh);
        into.Add((int)WorldChampionSpot.PageBack, 0, BackX, PageY, PageWide, PageHigh);
        for (int i = 0; i < View.Shown; i++) into.Add((int)WorldChampionSpot.Step, i, StepLeft(i), StepY + ButtonY, StepWide, StepHigh);
        into.Add((int)WorldChampionSpot.PageOn, 0, OnX, PageY, PageWide, PageHigh);
        for (int i = 0; i < View.Items.Count; i++) into.Add((int)WorldChampionSpot.Item, i, ItemX(i), ItemY, ItemSize, ItemSize, View.Items[i].Item.ItemId);
        into.Add((int)WorldChampionSpot.Go, 0, GoX, GoY, GoWide, GoHigh);
        into.Add((int)WorldChampionSpot.Close, 0, CloseX, CloseY, CloseWide, CloseHigh, pad: false);
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((WorldChampionSpot)hit.Part)
        {
            case WorldChampionSpot.Guide: View.GuideAsked(); break;
            case WorldChampionSpot.PageBack: View.PageBack(); break;
            case WorldChampionSpot.PageOn: View.PageOn(); break;
            case WorldChampionSpot.Step: View.Pick(hit.Index + 1); break;
            case WorldChampionSpot.Go: View.Go(); break;
        }
    }

    public override string PadWord(PlaceHit hit) => (WorldChampionSpot)hit.Part == WorldChampionSpot.Item ? null : "ok";
    public override (int Part, int Index) PadFirst => ((int)WorldChampionSpot.Go, 0);
}

public sealed class WorldChampionWindowHost : PlacedWindowHost
{
    public readonly WorldChampionWindow Window;
    protected override bool Fits => true;
    public WorldChampionWindowHost(WorldChampionRewardDialogController c, WorldChampionView view, Action released) : this(c, new WorldChampionWindow(view), released) { }
    WorldChampionWindowHost(WorldChampionRewardDialogController c, WorldChampionWindow window, Action released) : base(c.Movie, window)
    {
        Window = window;
        Join(window.View, released);
    }

    protected override void ShowTooltip(in Place at)
    {
        var items = Window.View.Items;
        if ((WorldChampionSpot)at.Part == WorldChampionSpot.Item && at.Index < items.Count && Window.View.TipOf(items[at.Index]) is { } tip)
            Tooltip(Host.ToAs(tip), at.X, at.Y, at.Width, at.Height);
    }
}

/// <summary>The rewards of the world champion's season on a phone: the steps and the reward of the chosen one left, what the season is
/// about and the way there right.</summary>
public sealed class PhoneWorldChampionWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2400;
    const int StepLetters = 40, SignWide = 26, SignHigh = 55, WordLetters = 40, InRow = 5, GiftWide = 24, GiftHigh = 28;
    const string Slot = "uiworldchampionrewarddialog#UIWorldChampionRewardDialog_fla.StepSlot_5@", ClearSign = "uiworldchampionrewarddialog#UIWorldChampionRewardDialog/m_clearIcon",
        Gift = "uiworldchampionrewarddialog#UIWorldChampionRewardItemTitle/icon", Whole = ":still";
    public static readonly string[] Pictures = [Slot + "finish" + Whole, Slot + "process" + Whole, Slot + "hold" + Whole, ClearSign, Gift, PageBack, PageOn];

    readonly PhoneArea steps, about;
    public WorldChampionView View { get; }
    public override WindowView Shown => View;

    public PhoneWorldChampionWindow(PhoneKit kit, WorldChampionView view) : base(kit)
    {
        View = view;
        int right = (Inside.W - M.Gap) * 38 / 100, left = Inside.W - M.Gap - right;
        steps = AddArea("steps", Inside.X, left, false);
        about = AddArea("about", Inside.Right - right, right, true);
        Take(view);
        view.Moved = MarkAll;
    }

    public override void Start() { SetTitle(PhoneMarkup.Text(T(WorldChampionView.TitleKey)), null); MarkAll(); }

    protected override void Build(PhoneArea area)
    {
        if (area == steps) BuildSteps(ContentOf(area), FootOf(area)); else BuildAbout(ContentOf(area), FootOf(area));
    }

    void BuildSteps(PhoneRect c, PhoneRect foot)
    {
        int g = M.Gap, title = M.Text(48), line = PhoneKit.LinePitch(title), slot = M.Hit(150);
        int cellW = (c.W - (InRow - 1) * g) / InRow, rows = WorldChampionView.Steps / InRow;
        // the reward keeps its height; the steps have the rest, up to what looks well
        int cellH = Math.Clamp((c.H - line - slot - (rows + 2) * g) / rows, M.Button, M.S(250));
        for (int i = 0; i < View.Shown; i++) steps.Parts.Add(Step(i, new PhoneRect(c.X + i % InRow * (cellW + g), c.Y + i / InRow * (cellH + g), cellW, cellH)));
        int y = c.Y + rows * (cellH + g) + g, rest = c.Bottom - y - line - g;
        // the present stands before the letters, which stand in the middle
        string word = PhoneMarkup.Text(View.Reward);
        int giftH = line, giftW = giftH * GiftWide / GiftHigh, most = c.W - 2 * (giftW + 3 * g);
        steps.Parts.Add(Kit.Text("reward", word, title, PhoneKit.Gold, c.X + c.W / 2, y + line / 2, PhoneAlign.Middle, most));
        if (word.Length > 0)
        {
            var gift = new PhonePart { Name = "gift", Kind = PhoneKind.Picture, Box = new PhoneRect(c.X + c.W / 2 - (int)Math.Ceiling(Math.Min(Kit.Width(word, title), most) / 2) - g - giftW, y, giftW, giftH) };
            gift.Icons.Add(new PhoneIcon(Gift, gift.Box));
            steps.Parts.Add(gift);
        }
        y += line + g;
        if (View.Clear)
        {
            int size = Math.Min(rest, M.S(220));
            var p = new PhonePart { Name = "clear", Kind = PhoneKind.Picture, Box = new PhoneRect(c.X + (c.W - size) / 2, y + (rest - size) / 2, size, size) };
            p.Icons.Add(new PhoneIcon(ClearSign, p.Box));
            steps.Parts.Add(p);
        }
        else if (View.Items.Count is > 0 and var n)
        {
            int each = Math.Min(Math.Min(rest, M.Hit(200)), (c.W - (n - 1) * g) / n), x = c.X + (c.W - n * each - (n - 1) * g) / 2;
            for (int i = 0; i < n; i++) steps.Parts.Add(ItemAt("item " + Id(i), new PhoneRect(x + i * (each + g), y + (rest - each) / 2, each, each), View.Items[i], steps));
        }
        if (View.Guide)
            steps.Parts.Add(Kit.Button("guide", foot with { W = Math.Min(foot.W - TurnWidth - g, M.S(420)) }, PhoneMarkup.Text(T(WorldChampionView.GuideKey)), () => View.GuideAsked(), row: "foot"));
        if (View.MaxPage > 0)
            // at the end of the line that the guide begins, else in the middle
            BuildTurn(steps, View.Guide ? foot : foot with { X = foot.X + (foot.W - TurnWidth) / 2, W = TurnWidth }, View.Page + 1, View.Page > 0, View.Page < View.MaxPage, on => { if (on) View.PageOn(); else View.PageBack(); },
                T("$s_ms2godot_mail_first_page"), T("$s_ms2godot_mail_last_page"));
    }

    PhonePart Step(int index, PhoneRect box)
    {
        var p = Card("step " + Id(index), box, () => View.Pick(index + 1), View.Chosen(index) ? PhoneLook.CardOn : PhoneLook.Card);
        p.Key = Number(View.StepOf(index));
        int g = M.Gap, size = M.Text(StepLetters), line = PhoneKit.LinePitch(size), high = Math.Min(box.H - line - 3 * g, 3 * M.S(SignHigh)), wide = high * SignWide / SignHigh;
        p.Icons.Add(new PhoneIcon(Slot + View.SignOf(index) + Whole, new PhoneRect(box.X + (box.W - wide) / 2, box.Y + g, wide, high)));
        Kit.Put(p, PhoneMarkup.Text(View.Labels[index]), size, View.Chosen(index) ? PhoneKit.Gold : PhoneKit.White, box.X + box.W / 2, box.Bottom - g - line / 2, box.W - 2 * g, align: PhoneAlign.Middle);
        return p;
    }

    void BuildAbout(PhoneRect c, PhoneRect foot)
    {
        var l = about.List;
        l.Clear();
        int g = M.Gap, size = M.Text(WordLetters), y = 0, n = 0;
        l.Rim = 0;
        l.View = new PhoneRect(c.X + g, c.Y + g, c.W - 2 * g, c.H - 2 * g);
        void Say(string html)
        {
            foreach (var runs in PhoneMarkup.Paragraphs(html, PhoneKit.White)) y = Kit.Paragraph(l.Parts, "words " + (n++).ToString(CultureInfo.InvariantCulture), runs, size, 0, y, l.View.W);
            y += g;
        }
        Say(View.Season);
        foreach (string key in WorldChampionView.Explained) Say(T(key));
        l.Row = PhoneKit.LinePitch(size);
        l.Content = Math.Max(0, y - g);
        Barred(about);
        about.Parts.Add(Kit.Button("go", foot, PhoneMarkup.Text(T(WorldChampionView.GoKey)), () => View.Go(), PhoneLook.Yellow, size: M.Big));
    }
}

using System.Globalization;
using Ms2.Net.Extended;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Extended;

/// <summary>
/// The wanted board laid out for fingers: how many notices are held and when new ones come left, the notices right, each with who is wanted,
/// what is to be done, its reward and its button. A tap on a notice tells the rest of it. What it shows and what a tap does is
/// <see cref="WantedBoardView"/>'s, as for the window with a mouse.
/// </summary>
public sealed class PhoneWantedBoardWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    const double SideWidth = 520, CardHigh = 280, ButtonWidth = 300;
    const uint Danger = 0xff9d7a;
    const string Movie = WantedBoardDialogController.MovieName;
    public const string TitlePicture = "component_v1#export_common_mainmanu@490";
    static readonly string[] signs = [.. Enumerable.Range(1, WantedBoardTable.Signs).Select(static i => string.Create(CultureInfo.InvariantCulture, $"{Movie}#UIWantedBoardCard/m_icon{i}"))];
    public static readonly string[] Pictures = [TitlePicture, "export_common_icon_meso", .. signs];

    readonly PhoneArea side, list;
    public WantedBoardView View { get; } = new();
    public override WindowView Shown => View;
    public PhoneArea List => list;

    public PhoneWantedBoardWindow(PhoneKit kit) : base(kit)
    {
        int left = M.S(SideWidth);
        side = AddArea("board", Inside.X, left);
        list = AddArea("notices", Inside.X + left + M.Gap, Inside.W - left - M.Gap, true);
        View.Moved = Changes;
        Take(View);
    }

    public override void Start() { SetTitle(T("$s_wanted_board_title"), TitlePicture); MarkAll(); }

    int opened = -1, told;      // told: the notice the sheet tells of, 0 while none or an item's is open
    protected override void PopupClosed() => told = 0;

    void Changes(WantedMarks what)
    {
        Mark(side);
        bool runs = what == WantedMarks.Clock, anew = opened != View.Opened;
        if (!runs) Mark(list);      // its notices show no time
        if (PopupName != null && anew) ClosePopup();
        else if (told != 0)
        {
            if (View.IndexOf(told) is not (>= 0 and var i)) ClosePopup();
            else if (!runs || View.Ran(i)) { FillSheet(View.Cards[i]); SheetOk(); Mark(Popup); }
        }
        if (!anew) return;
        opened = View.Opened;
        list.List.Scroll.Jump(0);
    }

    protected override void Build(PhoneArea area)
    {
        if (area == side) BuildSide(); else if (area == list) BuildNotices();
    }

    void BuildSide()
    {
        var c = ContentOf(side);
        int g = M.Gap, y = c.Y;
        Say("held", View.HeldText, PhoneKit.White);
        if (View.Full) Say("full", View.FullText, Danger);
        Say("next", View.NextText, PhoneKit.Gold);

        void Say(string name, string text, uint color)
        {
            var (lines, size) = Kit.Fit(PhoneMarkup.Text(text), M.S(44), c.W - 4 * g, M.S(400), 7);
            int pitch = PhoneKit.LinePitch(size);
            var p = new PhonePart { Name = name, Kind = PhoneKind.Panel, Look = PhoneLook.Card, Box = new PhoneRect(c.X, y, c.W, lines.Length * pitch + 4 * g) };
            for (int i = 0; i < lines.Length; i++) Kit.Put(p, lines[i], size, color, c.X + 2 * g, y + 2 * g + i * pitch + pitch / 2, c.W - 4 * g);
            side.Parts.Add(p);
            y += p.Box.H + g;
        }
    }

    void BuildNotices()
    {
        var c = ContentOf(list);
        if (View.Cards.Count == 0)
        {
            list.List.Clear();
            list.List.Content = 0;
            Barred(list);
            var (lines, size) = Kit.Fit(PhoneMarkup.Text(T("$s_wanted_board_empty")), M.S(46), c.W - 8 * M.Gap, M.S(300), 3);
            int pitch = PhoneKit.LinePitch(size), top = c.Y + (FootTop + M.Foot - c.Y - lines.Length * pitch) / 2;
            for (int i = 0; i < lines.Length; i++) list.Parts.Add(Kit.Text("empty " + Id(i), lines[i], size, Soft, c.X + c.W / 2, top + i * pitch + pitch / 2, PhoneAlign.Middle));
            return;
        }
        int high = Rows(list.List, new PhoneRect(c.X, c.Y, c.W, FootTop + M.Foot - c.Y), Math.Max(M.S(CardHigh), M.Tap + 2 * M.Gap), View.Cards.Count);
        for (int i = 0; i < View.Cards.Count; i++) BuildNotice(list.List, View.Cards[i], i, high);
        Barred(list);
    }

    void BuildNotice(PhoneList l, WantedCard c, int row, int high)
    {
        int g = M.Gap, y = row * l.Row, slot = Math.Max(M.S(150), M.Tap), button = Math.Max(M.S(ButtonWidth), M.Tap), right = l.View.W - g, face = high - 2 * g;
        string key = Id(c.Quest);
        bool done = c.State == WantedState.Claimed;
        var p = Card("notice " + key, new PhoneRect(0, y, l.View.W, high), () => Tell(c.Quest), c.State is WantedState.Ready or WantedState.InProgress ? PhoneLook.CardOn : PhoneLook.Card);
        p.Key = key;
        l.Parts.Add(p);     // under what lies on it
        var box = new PhoneRect(g, y + g, face, face);
        if (c.Poster.Icon > 0) p.Icons.Add(new PhoneIcon(signs[c.Poster.Icon - 1], box.Less(face / 6), done ? 0x707070u : 0xffffff));
        else if (c.Picture.Length > 0) p.Icons.Add(new PhoneIcon(c.Picture, box, done ? 0x707070u : 0xffffff) { WhenRead = true });

        int x = box.Right + 2 * g, items = right - button - g - WantedBoardDialogController.ItemsOnCard * (slot + g), room = items - x - g;
        uint ink = done ? PhoneKit.OffInk : PhoneKit.White;
        // the kind, the name, what is to be done, what it gives: a line each, at equal shares of the card
        Line(0, KindOf(c), 36, done ? PhoneKit.OffInk : Danger);
        Line(1, c.Name, 46, ink);
        Line(2, c.Objective, 38, done ? PhoneKit.OffInk : Soft);
        if (c.State == WantedState.InProgress && c.Notice.Goal > 0)
            Gauge(l.Parts, key, new PhoneRect(x, Middle(3) - M.S(22), room, M.S(44)), Math.Clamp((double)c.Notice.Progress / c.Notice.Goal, 0, 1), WantedBoardView.ProgressText(c));
        else Line(3, done ? T("$s_wanted_board_claimed") : View.GainsText(c), 36, done ? PhoneKit.OffInk : Good);
        for (int i = 0; i < c.Items.Count; i++)
            l.Parts.Add(ItemAt("item " + key + " " + Id(i), new PhoneRect(right - button - (c.Items.Count - i) * (slot + g), y + (high - slot) / 2, slot, slot), c.Items[i], list));
        var place = new PhoneRect(right - button, y + (high - M.Tap) / 2, button, M.Tap);
        if (View.ActKey(c) is not { } act) { Kit.Put(p, T("$s_wanted_board_done"), M.S(46), PhoneKit.OffInk, place.X + button / 2, place.Y + place.H / 2, button, align: PhoneAlign.Middle); return; }
        if (c.State == WantedState.InProgress) { Kit.Put(p, T(act), M.S(42), PhoneKit.Gold, place.X + button / 2, place.Y + place.H / 2, button, align: PhoneAlign.Middle); return; }
        var b = Kit.Button("act " + key, place, T(act), () => View.Act(c.Quest), c.State == WantedState.Ready ? PhoneLook.Yellow : PhoneLook.Grey, WhyNot(c), M.S(40));
        b.Key = key + " " + Id((int)c.State);      // a finger that rests on Start does not claim
        l.Parts.Add(b);

        int Middle(int line) => y + (2 * line + 1) * high / 8;
        void Line(int line, string text, int size, uint color) => Kit.Put(p, PhoneMarkup.Text(text ?? "").ReplaceLineEndings(" "), M.S(size), color, x, Middle(line), room, cut: true);
    }

    string KindOf(WantedCard c) => WantedBoardView.Stars(c) is { Length: > 0 } stars ? T(c.Kind ?? c.Head) + "  " + stars : T(c.Kind ?? c.Head);

    /// <summary>Why the button is off, null when it is not.</summary>
    string WhyNot(WantedCard c) => View.CanAct(c) ? null : View.Busy() || View.Waits(c.Quest) || !View.Full ? T(WaitLabel) : View.FullText;

    /// <summary>All of a notice in the sheet, with its line and where a field boss is.</summary>
    void Tell(int quest)
    {
        if (View.IndexOf(quest) is not (>= 0 and var i)) return;
        var c = View.Cards[i];
        FillSheet(c);
        ShowSheet(list, p =>
        {
            if (c.Poster.Icon > 0) p.Icons.Add(new PhoneIcon(signs[c.Poster.Icon - 1], p.Box.Less(M.S(14))));
            else if (c.Picture.Length > 0) p.Icons.Add(new PhoneIcon(c.Picture, p.Box.Less(M.S(6))) { WhenRead = true });
        });
        told = quest;
    }

    void FillSheet(WantedCard c)
    {
        Sheet.Clear();
        (Sheet.Slot, Sheet.Name, Sheet.Under, Sheet.UnderColor) = (0, PhoneMarkup.Text(c.Name), KindOf(c), Danger);
        Add(c.Objective, PhoneKit.White);
        if (c.Notice.Goal > 0) Add(WantedBoardView.ProgressText(c), PhoneKit.Gold);
        Add(c.BossMap, PhoneKit.Gold);
        Add(View.SpawnText(c), PhoneKit.Gold);
        Add(View.GainsText(c), Good);
        Add(c.Line, Soft);

        void Add(string text, uint color) { if (PhoneMarkup.Text(text ?? "") is { Length: > 0 } s) Sheet.Lines.Add(new PhoneLine(PhoneLineKind.Main, s, color)); }
    }
}

using System.Globalization;
using Ms2.Avm2.Flash;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// The character list on a phone: one panel at the right, the picked character stands free at the left of it. A tap on a row picks it and
/// the big button at the foot starts, so no quick second tap enters the game. The three pages of health advice of one country's
/// client are the desktop's only.
/// </summary>
public sealed class PhoneCharacterListWindow : PhoneWindow
{
    public const int LayoutWidth = 2200;
    const string Movie = "component_v1#", ExitIcon = Movie + "export_lobbyicon_exit:alpha", DeleteIcon = "uicharacterlistdialog#charlist_btn_del:key", Up = "up", Down = "down", LockIcon = "lock";
    public static readonly string[] Pictures = [ExitIcon, DeleteIcon, Up];
    const uint Soft = 0xccd2da, Waits = 0xffb08a;

    /// <summary>The page and its host, joined to the list's controller.</summary>
    public static (PhoneWindowHost Host, PhoneWindow Page) For(CharacterListController controller, PhoneKit kit)
    {
        var page = new PhoneCharacterListWindow(kit, new CharacterListView());
        return (new PhoneCharacterListHost(controller, page), page);
    }

    public readonly CharacterListView View;
    readonly PhoneArea panel, list;
    public PhoneArea Panel => panel;
    public PhoneArea List => list;
    /// <summary>Gives the text of a "$key" in the player's language.</summary>
    public Func<string, string> Translate = static k => k;
    string T(string key) => Translate(key);

    public PhoneCharacterListWindow(PhoneKit kit, CharacterListView view) : base(kit, dims: false)
    {
        View = view;
        int wide = M.S(1180);
        panel = AddArea("panel", 0, 0);
        list = AddArea("characters", 0, 0, list: true);
        panel.Look = list.Look = PhoneLook.None;
        panel.Box = new PhoneRect(M.SafeRight - wide, M.SafeTop, wide, M.SafeBottom - M.SafeTop);
        view.CentredSize = (M.Screen.Width, M.Screen.Height);
        view.CoversStage = true;
        view.Back = StepBack;
        view.Moved = Moved;
    }

    protected override bool Framed => false;
    protected override PhoneRect Covers => panel.Box;
    protected override void AskClose() => View.Exit();

    /// <summary>The words that wait for the translator.</summary>
    public void Start() { follow = true; MarkAll(); }
    public void Closed() => Rest();

    /// <summary>The picked row is brought into the view: it was picked by a key, or is another one.</summary>
    bool follow;

    void Moved(CharacterListChange what, int row)
    {
        if ((what & (CharacterListChange.List | CharacterListChange.Picked)) != 0) follow = true;
        if ((what & ~CharacterListChange.Stage) == 0) return;
        Mark(list);
        if (what != CharacterListChange.Row) Mark(panel);
    }

    /// <summary>The point of a row in the middle of its card, for scripted taps; null while it is scrolled out.</summary>
    public (int X, int Y)? PointOf(int row)
    {
        Settle();
        var l = list.List;
        if (l.Find(RowName(row)) is not { } p) return null;
        int y = l.View.Y + p.Box.Y + p.Box.H / 2 - l.Scroll.Offset;
        return y >= l.View.Y && y < l.View.Bottom ? (l.View.X + M.S(100), y) : null;
    }

    static string RowName(int row) => "row " + row.ToString(CultureInfo.InvariantCulture);

    /// <summary>The list lies between the buttons and never over them: the area on top takes every touch in its box.</summary>
    protected override void BeforeSettle() => list.Box = new PhoneRect(panel.Box.X, ListTop - M.Gap, panel.Box.W, FootY - ListTop + M.Gap);

    protected override void Build(PhoneArea area)
    {
        if (area == panel) BuildPanel();
        else if (area == list) BuildList();
    }

    int Edge => M.S(28);
    int HeadTop => panel.Box.Y + Edge;
    int BurningTop => HeadTop + M.Button + M.Gap;
    int ListTop => View.Burning ? BurningTop + M.Button + M.Gap : BurningTop;
    int FootY => panel.Box.Bottom - Edge - M.Foot;

    void BuildPanel()
    {
        var b = panel.Box;
        int g = M.Gap, h = M.Button, left = b.X + Edge, right = b.Right - Edge, y = HeadTop;
        panel.Parts.Add(new PhonePart { Name = "window", Kind = PhoneKind.Panel, Look = PhoneLook.Window, Box = b });

        panel.Parts.Add(Kit.Button("exit", new PhoneRect(right - h, y, h, h), null, View.Exit, icon: ExitIcon, iconHeight: M.S(64), row: "head"));
        panel.Parts.Add(Kit.Button("options", new PhoneRect(right - 2 * h - g, y, h, h), null, View.Options, icon: "gear", iconHeight: M.S(64), row: "head"));
        int room = right - 2 * h - 2 * g - left;
        // the name of the server is the button for another one, where there is a choice
        if (View.ServerList || View.RegionList)
        {
            Action pick = View.ServerList ? View.PickServers : View.PickRegions;
            panel.Parts.Add(Kit.Button("servers", new PhoneRect(left, y, room, h), View.ServerPlain.Length > 0 ? View.ServerPlain : T("$s_charselect_select_server"), pick, size: M.S(44), icon: Down, iconHeight: M.S(40), row: "head"));
        }
        else
        {
            panel.Parts.Add(Kit.Text("title", T("$s_charselect_title"), M.S(48), PhoneKit.White, left, y + h * 3 / 10, width: room));
            panel.Parts.Add(Kit.Text("server", View.ServerPlain, M.S(38), Soft, left, y + h * 3 / 4, width: room));
        }
        if (View.Burning)
            panel.Parts.Add(Kit.Button("burning", new PhoneRect(left, BurningTop, right - left, h), T("$s_burning_levelup_event_desc_btn"), View.PickBurning, size: M.S(42)));

        int f = M.Foot, x = left;
        Small("delete", DeleteIcon, View.CanDelete, View.Delete, false);
        Small("up", Up, View.CanMove(-1), () => View.Move(-1), true);
        Small("down", Down, View.CanMove(1), () => View.Move(1), true);
        panel.Parts.Add(Kit.Button("start", new PhoneRect(x, FootY, right - x, f), T(View.Creates ? "$s_charselect_create_char" : "$s_charselect_start_game"), View.Start, PhoneLook.Yellow, size: M.S(56), row: "foot"));

        void Small(string name, string icon, bool can, Action tap, bool again)
        {
            var p = Kit.Button(name, new PhoneRect(x, FootY, f, f), null, tap, why: can ? null : "", icon: icon, iconHeight: M.S(60), row: "foot");
            p.Again = again;
            p.Key = View.Character?.Sn;
            panel.Parts.Add(p);
            x += f + M.Gap;
        }
    }

    void BuildList()
    {
        var l = list.List;
        var b = list.Box;
        int g = M.Gap, count = View.Count, top = ListTop, space = FootY - g - top, least = Math.Max(M.S(184), Math.Max(M.Text(148), M.Tap) + 2 * g);
        l.Clear();
        l.Rim = M.Rim;
        // whole rows fill the view: none is cut while the list rests
        int fit = Math.Max(1, (space + g) / (least + g)), high = count > fit ? (space + g) / fit - g : least;
        l.Row = high + g;
        l.View = new PhoneRect(b.X + Edge, top, b.W - 2 * Edge, count > fit ? fit * l.Row - g : space);
        l.Content = Math.Max(0, count * l.Row - g);
        for (int i = 0; i < count; i++) AddRow(l, i, new PhoneRect(0, i * l.Row, l.View.W, high));
        l.Bar = l.Content > l.View.H ? new PhoneRect(b.Right - M.S(17), l.View.Y, M.S(6), l.View.H) : default;
        l.Sized();
        if (!follow) return;
        follow = false;
        if (View.Picked >= 0 && l.Find(RowName(View.Picked)) is { } picked) l.Show(picked);
    }

    void AddRow(PhoneList l, int row, PhoneRect box)
    {
        bool picked = View.Picked == row;
        int g = M.Gap, face = Math.Min(box.H - 2 * g, M.S(200)), left = box.X + 2 * g + face, middle = box.Y + box.H / 2;
        var card = new PhonePart { Name = RowName(row), Kind = PhoneKind.Field, Look = picked ? PhoneLook.CardOn : PhoneLook.Card, Box = box, Clicks = true, Tap = () => View.Pick(row), Chosen = picked };
        l.Parts.Add(card);
        if (!View.IsCharacter(row))
        {
            if (View.IsLocked(row))
            {
                card.Why = T("$s_charselect_lock_tooltip");
                int size = M.S(64), wide = (int)Math.Round(size * Kit.Shape(LockIcon));
                card.Icons.Add(new PhoneIcon(LockIcon, new PhoneRect(box.X + (box.W - wide) / 2, middle - size / 2, wide, size), PhoneKit.OffInk));
            }
            else Kit.Put(card, T("$s_charselect_create_newchar"), M.Text(42), picked ? PhoneKit.Gold : Soft, box.X + box.W / 2, middle, box.W - 4 * g, align: PhoneAlign.Middle);
            return;
        }
        var r = View.Rows[row];
        card.Key = r.Sn;
        bool waits = r.Delete != CharacterDelete.None;
        var portrait = new PhoneRect(box.X + g, middle - face / 2, face, face);
        if (!string.IsNullOrEmpty(r.Picture)) card.Icons.Add(new PhoneIcon(r.Picture, portrait, waits ? 0x707070u : 0xffffff) { WhenRead = true });
        int right = box.Right - g, big = M.Text(46), small = M.Text(36);
        if (waits)
        {
            card.Tap = null;
            card.Clicks = false;
            int h = Math.Max(M.Tap, M.S(120)), w = Math.Max(M.Tap, M.S(230)), y = middle - h / 2;
            if (r.Delete == CharacterDelete.Ready)
            {
                Button("delete ", "$s_charselect_final_delete", () => View.FinalDelete(row));
                Button("restore ", "$s_charselect_revival_char", () => View.Restore(row));
            }
            else Button("cancel ", "$s_charselect_cancle_delete", () => View.CancelDelete(row));
            int room = right - left;
            Kit.Put(card, r.Name, big, Soft, left, box.Y + box.H * 27 / 100, room);
            string state = r.Delete == CharacterDelete.Ready ? T("$s_charselect_enable_delete") : PhoneMarkup.Text(r.Wait);
            var (lines, size) = Kit.Fit(state, small, room, box.H * 0.5);
            for (int i = 0; i < lines.Length; i++)
                card.Texts.Add(new PhoneText(lines[i], size, Waits, left, box.Y + box.H * 66 / 100 + (int)Math.Round((i - (lines.Length - 1) / 2.0) * PhoneKit.LinePitch(size))));
            return;

            void Button(string name, string label, Action tap)
            {
                var p = Kit.Button(name + r.Sn, new PhoneRect(right - w, y, w, h), T(label), tap, size: M.S(38), row: RowName(row) + " buttons");
                p.Key = r.Sn;
                l.Parts.Add(p);
                right -= w + g;
            }
        }
        int half = (right - left) / 2;
        Kit.Put(card, r.Name, big, picked ? PhoneKit.Gold : PhoneKit.White, left, box.Y + box.H * 27 / 100, right - left);
        Kit.Put(card, r.LevelJob, small, PhoneKit.White, left, box.Y + box.H * 54 / 100, right - left);
        Kit.Put(card, r.Place, small, Soft, left, box.Y + box.H * 79 / 100, half * 5 / 4 - g);
        Kit.Put(card, r.Date, small, Soft, right, box.Y + box.H * 79 / 100, half * 3 / 4, align: PhoneAlign.Right);
    }
}

/// <summary>The phone's character list on the stage of the lobby. What it reports reaches the list's controller as the movie's callbacks do.</summary>
sealed class PhoneCharacterListHost : PhoneWindowHost
{
    readonly CharacterListController controller;
    readonly PhoneCharacterListWindow page;

    public PhoneCharacterListHost(CharacterListController controller, PhoneCharacterListWindow page) : base(controller.Movie, page, StoreWindowHost.StageWidth, StoreWindowHost.StageHeight)
    {
        (this.controller, this.page) = (controller, page);
        page.View.Opening = Build;
        page.View.Report = (name, args) => Send(name, args);
        page.Translate = Localize;
        controller.Native = page.View;
    }

    protected override (double Open, double Close)? FadeOnly => (0.25, 0.2);
    protected override void Built(AsMovieClip e) => page.Start();

    public override void Release()
    {
        if (controller.Native == page.View) controller.Native = null;
        page.Closed();
    }
}

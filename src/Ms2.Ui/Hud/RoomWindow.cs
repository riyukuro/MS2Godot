using System;
using System.Collections.Generic;
using Ms2.Ui.Pad;

namespace Ms2.Ui.Hud;

public enum RoomPart
{
    None, Panel, Bar, Close, ScrollUp, ScrollDown, ScrollThumb, ScrollTrack, Combo, MenuRow, Away, Room, Tab, Favourite, Cooldown, Summary,
    Reset, Extra, Expert, FindHelper, FindMember, Solo, Search, Party, Marks, Reward1, Reward2, Condition, Label, Preview, Season,
}

/// <summary>The texts whose height places what comes below them.</summary>
public enum RoomText { Description, Limits, Label }

/// <summary>A section of the scrolled text: its bar and, unless folded, the panel under it. The heights count from the text's top.</summary>
public readonly record struct RoomSection(int Tab, double Y, double PanelY, double Height)
{
    public bool Open => Height > 0;
}

/// <summary>
/// The dungeon room window as the engine draws it: the groups and their rooms on the left, the chosen room with its sections, its rewards
/// and the buttons on the right. The places are those of the original's window (uidungeonroomdialog), the sections below each other as
/// LayoutSubPanels has them.
/// </summary>
public sealed class RoomWindow : PlainWindow<RoomModel>
{
    public const double Width = 800, Height = 979, RowHeight = 41, MenuRowHeight = 26, TabHeight = 0x22;
    public const int RowsShown = 21;
    public static readonly ChatRect ListBox = new(12, 97, 254, RowHeight * RowsShown), View = new(286, 268, 470, 479),
        ComboBox = new(15, 54, 263, 30), CloseBox = new(763, 10, 26, 27);
    /// <summary>The place of the scrolled text's top left corner, unscrolled.</summary>
    public const double ContentX = 286, ContentY = 267;
    public const double ListBarX = 270, ListBarY = 90, ListBarWidth = 8, ListBarHeight = 876;
    public const double ContentBarX = 758, ContentBarY = 271, ContentBarWidth = 24, ContentBarArrow = 25, ContentBarTrack = 425;
    public const double DescriptionWidth = 448, LimitsWidth = 453, PreviewHeight = 255, SeasonHeight = 160, MissionStep = 0x18, ConditionHeight = 48;
    public static readonly SlotGrid PreviewCells = new(15, 3, 63, 7, DungeonRoomInfoPanel.RewardItemCount);

    static readonly RoomPart[] Fixed =
    {
        RoomPart.Favourite, RoomPart.Cooldown, RoomPart.Summary, RoomPart.Expert, RoomPart.Extra, RoomPart.Reset, RoomPart.FindHelper,
        RoomPart.FindMember, RoomPart.Reward1, RoomPart.Reward2, RoomPart.Marks, RoomPart.Solo, RoomPart.Search, RoomPart.Party,
    };

    readonly List<RoomSection> sections = new();
    readonly List<double> labels = new();
    (int List, int Room) shown = (-1, -1);

    public RoomWindow(RoomModel model = null) : base(model, new ListScroll(), new ListScroll { Unit = 20 })
    {
        Model.StepBack = CloseMenu;
        Scroll.Place(ListBarX, ListBarY, ListBarWidth, 0, ListBarHeight);
        Second.Place(ContentBarX, ContentBarY, ContentBarWidth, ContentBarArrow, ContentBarTrack);
        LayOut();
    }

    public override (double Width, double Height) Extent => (Width, Height);
    public override (double Width, double Height) BarExtent => (Width, 50);

    RoomBoard Board => Model.Board;

    // ---- the sections of the scrolled text

    /// <summary>The height of a text in its field. The canvas knows it; without one it is told from the text's length.</summary>
    public Func<RoomText, string, double> Measure = Estimate;

    static double Estimate(RoomText what, string text)
    {
        int width = what == RoomText.Limits ? 56 : 55, lines = 0;
        foreach (string line in text.TrimEnd('\n').Split('\n')) lines += what == RoomText.Label ? 1 : 1 + PlainLength(line) / width;
        return lines * 19 + 4;
    }

    /// <summary>The length of a line without its markup.</summary>
    static int PlainLength(string line)
    {
        int n = 0;
        bool tag = false;
        foreach (char c in line)
        {
            if (c == '<') tag = true;
            else if (c == '>') tag = false;
            else if (!tag) n++;
        }
        return n;
    }

    /// <summary>What the movie writes on its own buttons.</summary>
    public const string ResetLabel = "$s_dungeon_room_reset", ChangeExpertLabel = "$s_dungeon_room_change_expert_button", FindMemberLabel = "$s_dungeon_room_findMember_button";

    public IReadOnlyList<RoomSection> Sections => sections;
    /// <summary>The place of each line under the entry conditions, in its panel.</summary>
    public IReadOnlyList<double> Labels => labels;
    /// <summary>The text of one of those lines, in its colour.</summary>
    public string LabelText(int i) => DungeonRoomInfoPanel.Colored(Board.Labels[i].Text, Board.Labels[i].Color);
    /// <summary>What the room asks for, in the colour that says whether it is met.</summary>
    public string ConditionText => Board.Condition is not { } c ? "" : c.Met is { } met ? DungeonRoomInfoPanel.Colored(c.Text, met ? DungeonRoomInfoPanel.Met : DungeonRoomInfoPanel.NotMet) : c.Text;
    public double ConditionY { get; private set; }
    public double ContentHeight { get; private set; }

    /// <summary>LayoutSubPanels: a bar and the panel under it unless it is folded; a section that is not shown leaves the place of its bar.</summary>
    public void LayOut()
    {
        sections.Clear();
        labels.Clear();
        double y = 0, end = 0;
        for (int tab = 0; Board != null && tab < DungeonRoomInfoPanel.SubCount; tab++)
        {
            double top = y;
            y += TabHeight;
            if (!Board.Tabs[tab]) continue;
            double height = Board.Folded[tab] ? 0 : Math.Ceiling(PanelHeight(tab));
            sections.Add(new(tab, top, y, height));
            end = y += height;
        }
        ContentHeight = end;
        double over = Math.Max(0, end - View.H);
        Second.MinThumb = Second.MaxThumb = 212.5 * (1 + 332.5 / (over + 332.5));
        Second.SetRows((int)Math.Ceiling(end), (int)View.H);
        Scroll.SetRows(Model.Rooms.Count, RowsShown);

        if (shown == (Model.List, Model.Room)) return;
        if (shown.List != Model.List) Scroll.MoveTo(Math.Max(0, Model.Room - RowsShown + 1));
        shown = (Model.List, Model.Room);
        Second.MoveTo(0);
    }

    double PanelHeight(int tab) => tab switch
    {
        0 => Measure(RoomText.Description, Board.Description) + 0x14,
        1 => LimitsHeight(),
        2 => PreviewHeight,
        3 => Math.Max(151, MissionsHeight + 58.8 + 2),
        _ => SeasonHeight,
    };

    /// <summary>The top of the two scores, below the mission lines.</summary>
    public double MissionsHeight => 5 + MissionStep * Math.Max(1, Board.Missions.Count);

    /// <summary>RefreshLimits: the conditions, a line for each limit, then what the room asks for.</summary>
    double LimitsHeight()
    {
        double text = Measure(RoomText.Limits, Board.Limits) + 10, y = text;
        foreach (var l in Board.Labels)
        {
            labels.Add(y);
            y += Math.Ceiling(Measure(RoomText.Label, l.Text));
        }
        if (Board.Condition == null) return Math.Max(54, Math.Max(5 + text, y));
        ConditionY = y + 10;
        return Math.Max(54, Math.Max(5 + text, ConditionY + ConditionHeight));
    }

    protected override void Refreshed(PlainDirty what)
    {
        if ((what & (PlainDirty.Rows | PlainDirty.Content)) != 0) LayOut();
        if ((what & (PlainDirty.Rows | PlainDirty.Content | PlainDirty.Values)) != 0) HoverAgain();
    }

    // ---- the groups' menu

    public bool Menu { get; private set; }
    public ChatRect MenuBox => new(ComboBox.X, ComboBox.Y + ComboBox.H, ComboBox.W, Model.Groups.Count * MenuRowHeight + 2);
    public ChatRect MenuRowBox(int row) => new(MenuBox.X + 1, MenuBox.Y + 1 + row * MenuRowHeight, MenuBox.W - 2, MenuRowHeight);

    bool CloseMenu()
    {
        if (!Menu) return false;
        Menu = false;
        Mark(PlainDirty.Look);
        return true;
    }

    public override void PressedOutside() { base.PressedOutside(); CloseMenu(); }

    // ---- the places

    /// <summary>The buttons that enter the room, side by side: the original's three places overlap where a room has all three buttons.</summary>
    ChatRect EnterBox(RoomPart part)
    {
        int count = 1 + (Board.Solo ? 1 : 0) + (Board.Search ? 1 : 0);
        int at = part switch { RoomPart.Solo => 0, RoomPart.Search => Board.Solo ? 1 : 0, _ => count - 1 };
        return count switch { 1 => new(412, 900, 240, 60), 2 => new(at == 0 ? 294 : 538, 900, 240, 60), _ => new(294 + 164 * at, 900, 156, 60) };
    }

    public bool Shows(RoomPart part) => Board is { } b && part switch
    {
        RoomPart.Cooldown => b.Cooldown,
        RoomPart.Summary => b.Summary,
        RoomPart.Reset => b.Reset,
        RoomPart.Extra => b.Extra != null,
        RoomPart.Expert => b.ChangeExpert,
        RoomPart.FindHelper => b.FindHelper,
        RoomPart.FindMember => b.FindMember,
        RoomPart.Solo => b.Solo,
        RoomPart.Search => b.Search,
        RoomPart.Reward1 => b.Reward1.Length > 0,
        RoomPart.Reward2 => b.SecondReward && b.Reward2.Length > 0,
        RoomPart.Marks => MarksShown > 0,
        _ => true,
    };

    /// <summary>The marks in a row up to the last one that is shown.</summary>
    public int MarksShown
    {
        get
        {
            int n = Board.Marks.Length;
            while (n > 0 && Board.Marks[n - 1] == null) n--;
            return n;
        }
    }

    /// <summary>The place of a part in the window; of a part in the text, where the scrolling has it now.</summary>
    public ChatRect BoxOf(PlainHit hit)
    {
        switch ((RoomPart)hit.Part)
        {
            case RoomPart.Close: return CloseBox;
            case RoomPart.Combo: return ComboBox;
            case RoomPart.MenuRow: return MenuRowBox(hit.Index);
            case RoomPart.Room: return new(ListBox.X, ListBox.Y + (hit.Index - Scroll.First) * RowHeight, ListBox.W, RowHeight);
            case RoomPart.Favourite: return new(750, 98, 28, 26);
            case RoomPart.Cooldown: return new(611, 796, 40, 40);
            case RoomPart.Summary: return new(288, 56, 497, 34);
            case RoomPart.Reset: return new(657, 855, 118, 31);
            case RoomPart.Extra: return new(657, 792, 118, 50);
            case RoomPart.Expert: return new(601, 222, 183, 31);
            case RoomPart.FindHelper or RoomPart.FindMember: return new(657, 755, 118, 31);
            case RoomPart.Solo or RoomPart.Search or RoomPart.Party: return EnterBox((RoomPart)hit.Part);
            case RoomPart.Marks: return new(300, 871, 20 * MarksShown, 21);
            case RoomPart.Reward1: return new(289.5, 792, 22, 22);
            case RoomPart.Reward2: return new(290, 815, 22, 22);
        }
        var b = ContentBoxOf(hit);
        return new(ContentX + b.X, ContentY + b.Y - Second.First, b.W, b.H);
    }

    /// <summary>The place of a part of the scrolled text in it.</summary>
    public ChatRect ContentBoxOf(PlainHit hit)
    {
        int i = hit.Index;
        var part = (RoomPart)hit.Part;
        int tab = part switch { RoomPart.Tab => i, RoomPart.Condition or RoomPart.Label => 1, RoomPart.Preview => 2, _ => 4 };
        RoomSection s = default;
        foreach (var one in sections) if (one.Tab == tab) s = one;
        switch (part)
        {
            case RoomPart.Tab: return new(0, s.Y, 469, TabHeight);
            case RoomPart.Condition: return new(14, s.PanelY + ConditionY, 445, ConditionHeight);
            case RoomPart.Label: return i < labels.Count ? new(14, s.PanelY + labels[i], 400, (i + 1 < labels.Count ? labels[i + 1] - labels[i] : 23)) : default;
            case RoomPart.Preview: { var b = PreviewCells.Box(i); return b with { Y = b.Y + s.PanelY }; }
            case RoomPart.Season: return new(SeasonX(i), s.PanelY + 8, 60, 60);
        }
        return default;
    }

    public double SeasonX(int i)
    {
        var (left, step) = DungeonRoomInfoPanel.SeasonPlaces(Board.SeasonRewards.Count);
        return left + step * i;
    }

    static PlainHit At(RoomPart part, int index = 0) => new((int)part, index);

    readonly List<PlainHit> contentParts = new();

    /// <summary>The parts of the open sections that can be pointed at, from the top; the same list each time.</summary>
    List<PlainHit> ContentParts()
    {
        var into = contentParts;
        into.Clear();
        foreach (var s in sections)
        {
            into.Add(At(RoomPart.Tab, s.Tab));
            if (!s.Open) continue;
            switch (s.Tab)
            {
                case 1:
                    for (int i = 0; i < Board.Labels.Count; i++) if (!string.IsNullOrEmpty(Board.Labels[i].Tip)) into.Add(At(RoomPart.Label, i));
                    if (Board.Condition != null) into.Add(At(RoomPart.Condition));
                    break;
                case 2:
                    for (int i = 0; i < Board.Preview.Length; i++) if (Board.Preview[i].Length > 0) into.Add(At(RoomPart.Preview, i));
                    break;
                case 4:
                    for (int i = 0; i < Board.SeasonRewards.Count; i++) into.Add(At(RoomPart.Season, i));
                    break;
            }
        }
        return into;
    }

    public override PlainHit HitTest(double x, double y)
    {
        if (Menu)
        {
            for (int i = 0; i < Model.Groups.Count; i++) if (MenuRowBox(i).Has(x, y)) return At(RoomPart.MenuRow, i);
            if (MenuBox.Has(x, y)) return At(RoomPart.Panel);
        }
        if (x < 0 || y < 0 || x >= Width || y >= Height) return default;
        if (CloseBox.Has(x, y)) return At(RoomPart.Close);
        if (Menu) return At(RoomPart.Away);
        if (y < BarExtent.Height) return At(RoomPart.Bar);
        if (ComboBox.Has(x, y)) return At(RoomPart.Combo);
        if (BarPartAt(Scroll, x, y) is var list && list != 0) return new(list, 0);
        if (BarPartAt(Second, x, y) is var text && text != 0) return new(text, 1);
        if (ListBox.Has(x, y))
        {
            int row = Scroll.First + (int)((y - ListBox.Y) / RowHeight);
            return row < Model.Rooms.Count ? At(RoomPart.Room, row) : At(RoomPart.Panel);
        }
        foreach (var part in Fixed) if (Shows(part) && BoxOf(At(part)).Has(x, y)) return At(part);
        if (View.Has(x, y)) foreach (var hit in ContentParts()) if (BoxOf(hit).Has(x, y)) return hit;
        return At(RoomPart.Panel);
    }

    // ---- what a press does

    bool Free(RoomAsk ask) => (Model.Asked & ask) == 0;

    protected override bool TakesOwn(PlainHit hit) => (RoomPart)hit.Part switch
    {
        RoomPart.Solo => Board.SoloOn && Free(RoomAsk.Enter),
        RoomPart.Party => Board.PartyOn && Free(RoomAsk.Enter),
        RoomPart.Reset => Free(RoomAsk.Enter),
        RoomPart.Search => Free(RoomAsk.Search),
        RoomPart.Favourite => Free(RoomAsk.Favourite),
        RoomPart.FindHelper or RoomPart.FindMember => Free(RoomAsk.Help),
        RoomPart.Expert => Free(RoomAsk.Expert),
        RoomPart.Extra => Free(RoomAsk.Extra),
        _ => true,
    };

    protected override bool Chosen(PlainHit hit) => (RoomPart)hit.Part switch
    {
        RoomPart.Room => hit.Index == Model.Room,
        RoomPart.MenuRow => hit.Index == Model.Group,
        RoomPart.Tab => Board.Folded[hit.Index],
        RoomPart.Favourite => Board.Favourite,
        RoomPart.Search => Board.Searching,
        RoomPart.Combo => Menu,
        _ => false,
    };

    /// <summary>A press that began on another room or list does nothing.</summary>
    protected override object For(PlainHit hit) => (RoomPart)hit.Part switch
    {
        RoomPart.MenuRow => hit.Index < Model.Groups.Count ? Model.Groups[hit.Index] : null,
        RoomPart.Room => Model.List,
        _ => (Model.List, Model.Room),
    };

    protected override void Click(PlainHit hit)
    {
        switch ((RoomPart)hit.Part)
        {
            case RoomPart.Combo: if (Model.Groups.Count > 0 || Menu) { Menu = !Menu; Mark(PlainDirty.Look); } break;
            case RoomPart.Away: CloseMenu(); break;
            case RoomPart.MenuRow: CloseMenu(); if (hit.Index != Model.Group) Model.AskGroup(hit.Index); break;
            case RoomPart.Room: if (hit.Index != Model.Room) Model.AskRoom(hit.Index); break;
            case RoomPart.Tab: Model.Fold(hit.Index); break;
            case RoomPart.Favourite: Model.Favourite(); break;
            case RoomPart.Reset: Model.Reset(); break;
            case RoomPart.Extra: Model.Extra(); break;
            case RoomPart.Expert: Model.Expert(); break;
            case RoomPart.FindHelper: Model.FindHelper(); break;
            case RoomPart.FindMember: Model.FindMember(); break;
            case RoomPart.Solo: Model.Solo(); break;
            case RoomPart.Search: Model.Search(); break;
            case RoomPart.Party: Model.Party(); break;
            case RoomPart.Condition: Model.Condition(); break;
        }
    }

    protected override (ListScroll Scroll, double Row) RowsAt(double x, double y) =>
        Menu ? default : ListBox.Has(x, y) || BarPartAt(Scroll, x, y) != 0 ? (Scroll, RowHeight) : View.Has(x, y) || BarPartAt(Second, x, y) != 0 ? (Second, 1) : default;

    public override string SlotOf(PlainHit hit) => (RoomPart)hit.Part switch
    {
        RoomPart.Preview => Board.Preview[hit.Index] is { Length: > 0 } slot ? slot : null,
        RoomPart.Season => DungeonRoomDialogController.SeasonSlot + hit.Index,
        _ => null,
    };

    static readonly PressSounds PartSounds = PressSounds.Of((RoomPart.None, "no part"), (RoomPart.Panel, "the window's picture"),
        (RoomPart.Bar, "the window follows the mouse"), (RoomPart.ScrollUp, "scroll bar"), (RoomPart.ScrollDown, "scroll bar"),
        (RoomPart.ScrollThumb, "scroll bar"), (RoomPart.ScrollTrack, "scroll bar"), (RoomPart.Away, "closes the menu only"),
        (RoomPart.Cooldown, "shows its tooltip only"), (RoomPart.Summary, "shows its tooltip only"), (RoomPart.Marks, "shows its tooltip only"),
        (RoomPart.Reward1, "shows its tooltip only"), (RoomPart.Reward2, "shows its tooltip only"), (RoomPart.Label, "shows its tooltip only"),
        (RoomPart.Preview, "shows its item only"), (RoomPart.Season, "shows its item only"));
    public override PressSounds Sounds => PartSounds;

    // ---- the pad

    public const int PadRow = 60;

    public override void PadPlaces(PadParts into)
    {
        void Add(PlainHit hit) { var b = BoxOf(hit); into.Add(hit.Part, hit.Index, b.X, b.Y, b.W, b.H); }
        if (Menu)
        {
            into.Begin();
            for (int i = 0; i < Model.Groups.Count; i++) Add(At(RoomPart.MenuRow, i));
            return;
        }
        into.Begin(Scroll.First > 0, Scroll.First < Scroll.Last);
        for (int i = Scroll.First; i < Math.Min(Model.Rooms.Count, Scroll.First + RowsShown); i++) Add(At(RoomPart.Room, i));
        into.Begin(Second.First > 0, Second.First < Second.Last);
        foreach (var hit in ContentParts())
        {
            var b = BoxOf(hit);
            double middle = b.Y + b.H / 2;
            if (middle > View.Y && middle < View.Y + View.H) Add(hit);
        }
        into.Begin();
        Add(At(RoomPart.Combo));
        foreach (var part in Fixed) if (Shows(part)) Add(At(part));
    }

    public override PlainHit PadFirst => Menu ? At(RoomPart.MenuRow, Math.Max(0, Model.Group)) : Model.Room >= 0 ? At(RoomPart.Room, Model.Room) : At(RoomPart.Combo);

    /// <summary>Whether a part stands in the scrolled text, which the pad scrolls then.</summary>
    public static bool InText(int part) => (RoomPart)part is RoomPart.Tab or RoomPart.Condition or RoomPart.Label or RoomPart.Preview or RoomPart.Season;
}

public sealed class RoomWindowHost(DungeonRoomDialogController controller, RoomModel model = null)
    : PlainWindowHost<RoomWindow, RoomModel>(controller, new(model))
{
    protected override ChatRect SlotBox(PlainHit hit) => Window.BoxOf(hit);

    protected override (IDictionary<string, object> Data, ChatRect Box)? TipDataOf(PlainHit hit)
    {
        string name = (RoomPart)hit.Part switch
        {
            RoomPart.Summary => "m_seasonSummary", RoomPart.Marks => "m_partyMembers", RoomPart.Condition => "m_requireCondition",
            RoomPart.Cooldown => "m_cooldownIcon", _ => null,
        };
        return name != null && Controller.GetTooltip(new object[] { name }) is { } data ? (data, Window.BoxOf(hit)) : null;
    }

    protected override (string Text, ChatRect Box, int Align)? TipOf(PlainHit hit)
    {
        var b = Window.Model.Board;
        string text = (RoomPart)hit.Part switch
        {
            RoomPart.Reward1 => b.RewardTip1, RoomPart.Reward2 => b.RewardTip2, RoomPart.FindHelper => b.FindHelperTip,
            RoomPart.FindMember => b.FindMemberTip, RoomPart.Label => b.Labels[hit.Index].Tip,
            RoomPart.Tab => hit.Index switch { 3 => b.MissionTip, 4 => b.SeasonTip, _ => null }, _ => null,
        };
        if (string.IsNullOrEmpty(text)) return null;
        var box = Window.BoxOf(hit);
        // m_subTabButtons[3]->SetTooltipOffset(300, 0)
        return (text, hit == new PlainHit((int)RoomPart.Tab, 3) ? box with { X = box.X + 300 } : box, 1);
    }

    /// <summary>What asks the server for something, some of it for coins or vouchers.</summary>
    protected override bool Risky(PlainHit hit) => (RoomPart)hit.Part is RoomPart.Solo or RoomPart.Party or RoomPart.Search or RoomPart.Extra
        or RoomPart.Expert or RoomPart.Reset or RoomPart.FindHelper or RoomPart.FindMember;

    protected override bool PadScroll(in PadPart place, int rows) =>
        RoomWindow.InText(place.Kind) ? Window.Second is { Last: > 0 } s && s.MoveTo(s.First + rows * RoomWindow.PadRow) : base.PadScroll(place, rows);
}

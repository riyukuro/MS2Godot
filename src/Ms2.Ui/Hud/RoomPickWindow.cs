using Ms2.Ui.Pad;

namespace Ms2.Ui.Hud;

public enum RoomPickPart { None, Body, Bar, Close, Up, Down, Thumb, Track, Row, Group, GroupRow, All, Ok }

/// <summary>
/// The pickers of dungeon rooms: a title, the group list or the "recommended" button, the rooms with their check boxes, OK and
/// Cancel. The places are those of UIDungeonSearchSettingDialog and UIDungeonSearchSelectDialog, which are the same but for that
/// one line.
/// </summary>
public sealed class RoomPickWindow : PlainWindow<RoomPickModel>
{
    public const double W = 420, H = 486, RowHeight = 30, RowBox = 31;
    public const int Shown = 11;
    public static readonly ChatRect Rows = new(18, 97, 365, Shown * RowHeight), GroupBox = new(210.05, 51, 200, 30), AllBox = new(18, 54, 116, 27),
        AllWideBox = new(18, 54, 365, 27),
        OkButton = new(104, 435, 106, 42), CancelButton = new(210, 435, 106, 42);
    public const double ScrollX = 384, ScrollY = 93, ScrollWidth = 22, ScrollArrow = 25, ScrollTrack = 281, ChoiceHeight = 26;

    static readonly PressSounds sounds = PressSounds.Of((RoomPickPart.None, "no part"), (RoomPickPart.Body, "the window's picture"), (RoomPickPart.Bar, "the title bar"),
        (RoomPickPart.Up, "the list moves"), (RoomPickPart.Down, "the list moves"), (RoomPickPart.Track, "the bar's groove"));

    bool groupsOpen;

    public RoomPickWindow(RoomPickModel model = null) : base(model, bars: 1)
    {
        List.Place(Rows.X, Rows.Y, Rows.W, Rows.H);
        List.Bar.Place(ScrollX, ScrollY, ScrollWidth, ScrollArrow, ScrollTrack);
        Refreshed(PlainDirty.All);
    }

    public RowList List => Lists[0];
    /// <summary>The movie's place is as long as its own word; other words take the whole line.</summary>
    public ChatRect AllPlace => Model.AllText == RoomPickModel.Recommended ? AllBox : AllWideBox;
    public bool GroupsOpen => groupsOpen;
    public static double ChoicesY => GroupBox.Y + GroupBox.H + 1;
    public override double Width => W;
    public override double Height => H;
    public override double BarHeight => 42;
    public override PressSounds Sounds => sounds;
    public static PressSounds PartSounds => sounds;

    protected override void Refreshed(PlainDirty what)
    {
        if ((what & PlainDirty.Rows) != 0) List.SetRows(Model.Rows.Count, RowHeight);
        if ((what & (PlainDirty.Rows | PlainDirty.Look)) != 0) List.MarkAll();
    }

    protected override void Lay(PlaceList into)
    {
        if (Model.HasGroups) Put(into, (int)RoomPickPart.Group, 0, GroupBox);
        else Put(into, (int)RoomPickPart.All, 0, AllPlace);
        into.Begin(0);
        for (int row = List.First; row < List.End; row++)
        {
            into.In(row);
            into.Add((int)RoomPickPart.Row, row, Rows.X, List.YOf(row), Rows.W, RowHeight, Model.Rows[row].Id);
        }
        into.Begin();
        Put(into, (int)RoomPickPart.Ok, 0, OkButton);
        Put(into, (int)RoomPickPart.Close, 0, CancelButton);
        if (!groupsOpen) return;
        into.Above(false);
        for (int i = 0; i < Model.Groups.Count; i++)
            into.Add((int)RoomPickPart.GroupRow, i, GroupBox.X + 1, ChoicesY + 1 + i * ChoiceHeight, GroupBox.W - 2, ChoiceHeight);
    }

    public override bool Chosen(PlaceHit hit) => (RoomPickPart)hit.Part switch
    {
        RoomPickPart.Row => Model.IsTicked(hit.Index),
        RoomPickPart.Group => groupsOpen,
        RoomPickPart.GroupRow => hit.Index == Model.Group,
        RoomPickPart.All => Model.All,
        _ => false,
    };

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((RoomPickPart)hit.Part)
        {
            case RoomPickPart.Row: Model.TickAsked(hit.Index); break;
            case RoomPickPart.Group: groupsOpen = !groupsOpen; Relay(); break;
            case RoomPickPart.GroupRow: groupsOpen = false; Relay(); Model.GroupAsked(hit.Index); break;
            case RoomPickPart.All: Model.AllAsked(); break;
            case RoomPickPart.Ok: Model.OkAsked(); break;
        }
    }

    protected override bool CloseOver()
    {
        if (!groupsOpen) return false;
        groupsOpen = false;
        Relay();
        return true;
    }

    /// <summary>The pad begins at the rooms, or at OK while there are none.</summary>
    public override (int Part, int Index) PadFirst => Model.Rows.Count > 0 ? ((int)RoomPickPart.Row, List.First) : ((int)RoomPickPart.Ok, 0);
}

public sealed class RoomPickWindowHost(IPlainOwner<RoomPickModel> controller, RoomPickModel model = null) : PlainWindowHost<RoomPickWindow, RoomPickModel>(controller, new(model))
{
    protected override string TipOf(PlaceHit hit) => (RoomPickPart)hit.Part == RoomPickPart.Row && hit.Index < Window.Model.Rows.Count ? Window.Model.Rows[hit.Index].Tip : null;
}

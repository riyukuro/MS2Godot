using Ms2.Ui.Pad;

namespace Ms2.Ui.Hud;

public enum FieldRewardsPart { None, Body, Bar, Close, Up, Down, Thumb, Track, Tab, Field, Slot, Info }

/// <summary>The field rewards window for a mouse, in the places of the original's movie.</summary>
public sealed class FieldRewardsWindow : PlainWindow<FieldRewardsModel>
{
    public const double W = 760, H = 560;
    /// <summary>The icon reaches over the window's top edge; the movie stands in the middle with it.</summary>
    public const double IconAbove = 10;
    public const double TabX = 12, TabY = 60, TabStep = 171, TabWidth = 170, TabHeight = 32;
    public const double ListX = 18, ListY = 98, RowWidth = 176, RowHeight = 31, ListHeight = 403;
    public const double BarX = 200, BarY = 102, BarWidth = 10, BarTrack = 395, ThumbLeast = 10, ThumbMost = 30;
    public const double SlotX = 254, SlotY = 196, SlotStepX = 80, SlotStepY = 82, SlotSize = 60, InfoSize = 20;
    public const int Columns = 6, Slots = 18, Tabs = 3;

    static readonly PressSounds sounds = PressSounds.Of(
        (FieldRewardsPart.None, "no part"), (FieldRewardsPart.Body, "the window's picture"), (FieldRewardsPart.Bar, "the title bar"),
        (FieldRewardsPart.Up, "the bar has no arrows"), (FieldRewardsPart.Down, "the bar has no arrows"), (FieldRewardsPart.Track, "the bar's groove"),
        (FieldRewardsPart.Slot, "an item that is only looked at"), (FieldRewardsPart.Info, "a mark that is only looked at"));

    ChatRect? info;
    /// <summary>The movie's info mark; movies before the refills have none.</summary>
    public void PlaceInfo(double x, double y) { info = new(x, y, InfoSize, InfoSize); Relay(); }

    public FieldRewardsWindow(FieldRewardsModel model = null) : base(model, bars: 1)
    {
        List.Place(ListX, ListY, RowWidth, ListHeight);
        List.Bar.Place(BarX, BarY, BarWidth, 0, BarTrack);
        (List.Bar.MinThumb, List.Bar.MaxThumb) = (ThumbLeast, ThumbMost);
        Model.Above = IconAbove;
        Refreshed(PlainDirty.All);
    }

    public RowList List => Lists[0];
    public override double Width => W;
    public override double Height => H;
    public override double BarHeight => 55;
    public override PressSounds Sounds => sounds;
    public static PressSounds PartSounds => sounds;

    public int SlotCount => Math.Min(Model.Slots.Count, Slots);
    public static ChatRect SlotBox(int i) => new(SlotX + i % Columns * SlotStepX, SlotY + i / Columns * SlotStepY, SlotSize, SlotSize);

    protected override void Refreshed(PlainDirty what)
    {
        if ((what & PlainDirty.Rows) != 0) List.SetRows(Model.Rows.Count, RowHeight);
        if ((what & (PlainDirty.Rows | PlainDirty.Look)) != 0) List.MarkAll();
    }

    protected override void Lay(PlaceList into)
    {
        for (int i = 0; i < Tabs; i++) into.Add((int)FieldRewardsPart.Tab, i, TabX + i * TabStep, TabY, TabWidth, TabHeight, off: i > 0);
        for (int i = 0; i < SlotCount; i++) Put(into, (int)FieldRewardsPart.Slot, i, SlotBox(i));
        if (info is { } mark && Model.Shown) Put(into, (int)FieldRewardsPart.Info, 0, mark, pad: false);
        into.Begin(0);
        for (int row = List.First; row < List.End; row++)
        {
            into.In(row);
            var r = Model.Rows[row];
            into.Add((int)FieldRewardsPart.Field, row, ListX, List.YOf(row), RowWidth, RowHeight, r.MapId, r.Head, pad: !r.Head);
        }
        into.Begin();
        into.Add((int)FieldRewardsPart.Close, 0, 719, 16, 26, 27);
    }

    public override bool Chosen(PlaceHit hit) => (FieldRewardsPart)hit.Part switch
    {
        FieldRewardsPart.Tab => hit.Index == 0,
        FieldRewardsPart.Field => hit.Index < Model.Rows.Count && !Model.Rows[hit.Index].Head && Model.Rows[hit.Index].MapId == Model.Selected,
        _ => false,
    };

    protected override void Click(PlaceHit hit, bool shift)
    {
        if ((FieldRewardsPart)hit.Part == FieldRewardsPart.Field) Model.Pick(hit.Index);
    }

    public override string SlotOf(PlaceHit hit) =>
        (FieldRewardsPart)hit.Part == FieldRewardsPart.Slot && hit.Index < SlotCount ? Model.Slots[hit.Index] : null;

    public override (int Part, int Index) PadFirst
    {
        get
        {
            int at = Model.Rows.FindIndex(r => !r.Head && r.MapId == Model.Selected);
            return at >= 0 ? ((int)FieldRewardsPart.Field, at) : (WindowPart.Close, 0);
        }
    }
}

/// <summary>The part of the movie's stage the window for a mouse takes.</summary>
public sealed class FieldRewardsWindowHost(RewardDashboardDialogController controller, FieldRewardsModel model = null)
    : PlainWindowHost<FieldRewardsWindow, FieldRewardsModel>(controller, new(model))
{
    protected override string TipOf(PlaceHit hit) => (FieldRewardsPart)hit.Part == FieldRewardsPart.Info ? Window.Model.GuideTip(Localize) : base.TipOf(hit);
}

using Ms2.Ui.Pad;

namespace Ms2.Ui.Hud;

/// <summary>What the rewards of a field boss show, for the desktop's and the phone's window alike. <see cref="BossRewardPreviewDialogController"/>
/// fills it in the movie's place.</summary>
public sealed class BossRewardModel : PlainModel
{
    readonly List<string> slots = new();
    public string Portrait { get; private set; } = "";
    public string Title { get; private set; } = "";
    /// <summary>The names of the item slots, as the controller's.</summary>
    public IReadOnlyList<string> Slots => slots;

    public void SetPortrait(string path) { Portrait = path ?? ""; Changed(PlainDirty.Content); }
    public void SetTitle(string text) { Title = text ?? ""; Changed(PlainDirty.Content); }

    public void SetSlots(IReadOnlyList<string> names)
    {
        slots.Clear();
        slots.AddRange(names);
        Changed(PlainDirty.Rows);
    }
}

public enum BossRewardPart { None, Body, Bar, Close, Up, Down, Thumb, Track, Info, Slot }

/// <summary>The rewards of a field boss as the desktop shows them, in the place of UIBossRewardPreviewDialog's movie: the boss, its
/// title and up to 18 items in rows of six.</summary>
public sealed class BossRewardWindow(BossRewardModel model = null) : PlainWindow<BossRewardModel>(model)
{
    public const double W = 422, H = 451;
    public static readonly ChatRect CloseBox = new(386, 10, 26, 27);
    /// <summary>What the preview is placed at, and its first slot in it.</summary>
    public static readonly (double X, double Y) Preview = (9.4, 173.5);
    static readonly SlotGrid Grid = new(23.4, 238.8, 63, 6, 18);

    /// <summary>The info sign's place, which the two versions' pictures have elsewhere.</summary>
    ChatRect info = new(378.4, 211.5, 22, 22);
    public void PlaceInfo(double x, double y) { info = info with { X = x, Y = y }; Relay(); }

    public override double Width => W;
    public override double Height => H;
    public override double BarHeight => 40;
    public int SlotCount => Math.Min(Model.Slots.Count, Grid.Count);
    public static ChatRect SlotBox(int i) => Grid.Box(i);

    protected override void Lay(PlaceList into)
    {
        Put(into, (int)BossRewardPart.Info, 0, info, pad: false);
        for (int i = 0; i < SlotCount; i++) Put(into, (int)BossRewardPart.Slot, i, SlotBox(i));
        Put(into, (int)BossRewardPart.Close, 0, CloseBox);
    }

    protected override void Click(PlaceHit hit, bool shift) { }
    public override string SlotOf(PlaceHit hit) => hit.Part == (int)BossRewardPart.Slot && hit.Index < SlotCount ? Model.Slots[hit.Index] : null;

    static readonly PressSounds sounds = PressSounds.Of(
        (BossRewardPart.None, "no part"), (BossRewardPart.Body, "the window's picture"), (BossRewardPart.Bar, "the title bar"),
        (BossRewardPart.Up, "no list"), (BossRewardPart.Down, "no list"), (BossRewardPart.Thumb, "no list"),
        (BossRewardPart.Track, "no list"), (BossRewardPart.Slot, "an item that is only looked at"));
    public override PressSounds Sounds => sounds;

    public override (int Part, int Index) PadFirst => (SlotCount > 0 ? (int)BossRewardPart.Slot : WindowPart.Close, 0);
}

/// <summary>The desktop's window of a boss's rewards over its controller.</summary>
public sealed class BossRewardWindowHost(BossRewardPreviewDialogController controller, BossRewardModel model = null)
    : PlainWindowHost<BossRewardWindow, BossRewardModel>(controller, new(model));

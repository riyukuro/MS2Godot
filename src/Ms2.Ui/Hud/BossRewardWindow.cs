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

public enum BossRewardPart { None, Panel, Bar, Close, ScrollUp, ScrollDown, ScrollThumb, ScrollTrack, Info, Slot }

/// <summary>The rewards of a field boss as the desktop shows them, in the place of UIBossRewardPreviewDialog's movie: the boss, its
/// title and up to 18 items in rows of six.</summary>
public sealed class BossRewardWindow(BossRewardModel model = null) : PlainWindow<BossRewardModel>(model)
{
    public const double Width = 422, Height = 451;
    public static readonly ChatRect CloseBox = new(386, 10, 26, 27);
    /// <summary>What the preview is placed at, and its first slot in it.</summary>
    public static readonly (double X, double Y) Preview = (9.4, 173.5);
    static readonly SlotGrid Grid = new(23.4, 238.8, 63, 6, 18);

    /// <summary>The info sign's place, which the two versions' pictures have elsewhere.</summary>
    public ChatRect InfoBox { get; private set; } = new(378.4, 211.5, 22, 22);
    public void PlaceInfo(double x, double y) { InfoBox = InfoBox with { X = x, Y = y }; Mark(PlainDirty.Look); }

    public override (double Width, double Height) Extent => (Width, Height);
    public override (double Width, double Height) BarExtent => (420, 40);
    public int SlotCount => Math.Min(Model.Slots.Count, Grid.Count);
    public static ChatRect SlotBox(int i) => Grid.Box(i);

    public override PlainHit HitTest(double x, double y)
    {
        if (x < 0 || y < 0 || x >= Width || y >= Height) return default;
        if (CloseBox.Has(x, y)) return new(Close);
        if (y < BarExtent.Height) return new(Bar);
        if (InfoBox.Has(x, y)) return new((int)BossRewardPart.Info);
        return Grid.At(x, y, SlotCount) is >= 0 and var i ? new((int)BossRewardPart.Slot, i) : new(Panel);
    }

    protected override bool TakesOwn(PlainHit hit) => hit.Part == (int)BossRewardPart.Info;
    protected override void Click(PlainHit hit) { }
    public override string SlotOf(PlainHit hit) => hit.Part == (int)BossRewardPart.Slot && hit.Index < SlotCount ? Model.Slots[hit.Index] : null;
    protected override void Refreshed(PlainDirty what) { if ((what & PlainDirty.Rows) != 0) HoverAgain(); }

    static readonly PressSounds PartSounds = PressSounds.Of(
        (BossRewardPart.None, "no part"), (BossRewardPart.Panel, "the window's picture"), (BossRewardPart.Bar, "the title bar"),
        (BossRewardPart.ScrollUp, "no list"), (BossRewardPart.ScrollDown, "no list"), (BossRewardPart.ScrollThumb, "no list"),
        (BossRewardPart.ScrollTrack, "no list"), (BossRewardPart.Slot, "an item that is only looked at"));
    public override PressSounds Sounds => PartSounds;

    public override void PadPlaces(PadParts into)
    {
        into.Begin();
        into.Add(BossRewardPart.Close, 0, CloseBox.X, CloseBox.Y, CloseBox.W, CloseBox.H);
        for (int i = 0; i < SlotCount; i++) into.Add(BossRewardPart.Slot, i, SlotBox(i).X, SlotBox(i).Y, SlotBox(i).W, SlotBox(i).H);
    }
    public override PlainHit PadFirst => SlotCount > 0 ? new((int)BossRewardPart.Slot) : new(Close);
}

/// <summary>The desktop's window of a boss's rewards over its controller.</summary>
public sealed class BossRewardWindowHost(BossRewardPreviewDialogController controller, BossRewardModel model = null)
    : PlainWindowHost<BossRewardWindow, BossRewardModel>(controller, new(model))
{
    protected override ChatRect SlotBox(PlainHit hit) => BossRewardWindow.SlotBox(hit.Index);
}

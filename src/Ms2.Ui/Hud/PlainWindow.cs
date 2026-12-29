using Ms2.Avm2;
using Ms2.Ui.Items;
using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

/// <summary>What of a <see cref="PlainModel"/> is other now.</summary>
[Flags]
public enum PlainDirty { None = 0, Look = 1, Content = 2, Rows = 4, Values = 8, All = 15 }

/// <summary>Item slots in rows: the first one's place, from one to the next both ways, how many stand in a row and how many there are.</summary>
public readonly record struct SlotGrid(double X, double Y, double Step, int Columns, int Count)
{
    public const double Slot = 60;
    public ChatRect Box(int i) => new(X + i % Columns * Step, Y + i / Columns * Step, Slot, Slot);
}

/// <summary>What a window of a few parts shows, for the desktop's and the phone's window alike. Its controller fills it in the movie's
/// place.</summary>
public abstract class PlainModel : WindowView
{
    public Action<PlainDirty> Changed = static _ => { };
}

/// <summary>A controller whose window is drawn by the engine while <see cref="Native"/> is set, else by its movie.</summary>
public abstract class PlainController<TModel> : UiController, IPlainOwner<TModel> where TModel : PlainModel
{
    /// <summary>What the drawn window shows; null while the movie is the window.</summary>
    public TModel Native { get; set; }

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true } || base.CoversStage;
    /// <summary>The back key first undoes the last step inside a phone's page.</summary>
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();

    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);

    protected override void FitTo(double stageW, double stageH) => Native?.FitTo(stageW, stageH);

    public override void Layout(double stageW, double stageH)
    {
        if (Native is { } n) n.Layout(this, base.Layout, stageW, stageH); else base.Layout(stageW, stageH);
    }

    /// <summary>A slot's picture, for the drawn window.</summary>
    public virtual bool SlotMembers(string binding, List<(string Name, object Value)> members) =>
        Model != null && Model.ItemSlots.TryGetValue(binding, out var slot) && slot is ItemInfoSlot { Item: { } item } info &&
        ItemSlot.Build(members, item, Model.HasLocalPlayer, info.IconType, Model, Model.ItemSlotSources);
}

/// <summary>A <see cref="PlacedWindow"/> over a <see cref="PlainModel"/>: what the model says is other is laid out and drawn again.</summary>
public abstract class PlainWindow<TModel> : PlacedWindow where TModel : PlainModel, new()
{
    public readonly TModel Model;

    protected PlainWindow(TModel model = null, int bars = 0) : base(bars)
    {
        Model = model ?? new();
        Model.CentredSize = (Width, Height);
        Model.Back = Back;
        Model.Changed = what =>
        {
            Refreshed(what);
            Relay(what == PlainDirty.Look ? PlacedMarks.States : PlacedMarks.States | PlacedMarks.Content | PlacedMarks.Scrolled);
            // what is under the mouse may say something else now: its tooltip comes anew
            if ((what & ~PlainDirty.Look) != 0 && Hover.Part >= WindowPart.First) Hovered?.Invoke(Hover, Hover);
        };
    }

    /// <summary>The model holds something else now.</summary>
    protected virtual void Refreshed(PlainDirty what) { }

    protected static void Put(PlaceList into, int part, int index, in ChatRect box, bool off = false, long thing = 0, FingerHit finger = FingerHit.Target, bool pad = true) =>
        into.Add(part, index, box.X, box.Y, box.W, box.H, thing, off, finger, pad);

    /// <summary>The name of the item slot a part is, null for other parts. An item is looked at only: nothing is pressed on it.</summary>
    public virtual string SlotOf(PlaceHit hit) => null;
    public override string PadWord(PlaceHit hit) => SlotOf(hit) != null ? null : hit.Part == WindowPart.Close ? "close" : "ok";
}
